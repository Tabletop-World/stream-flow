using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Net;
using System.IO;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using StreamFlow.Models;

namespace StreamFlow.Services;

public sealed class ServerService : IAsyncDisposable
{
    public const int Port = 3001;
    private readonly ConfigService config;
    private readonly AudioService audio;
    private readonly MetricsService metrics;
    private readonly ActionService actions;
    private readonly AppIconService icons;
    private readonly PairingService pairing;
    private readonly ConcurrentDictionary<Guid, Channel<string>> clients = new();
    private readonly object broadcastGate = new();
    private readonly CancellationTokenSource stop = new();
    private WebApplication? host;
    private Task? sampler;
    public int ClientCount => clients.Count;
    public string PairingCode => pairing.Code;
    public ServerService(ConfigService config, AudioService audio, MetricsService metrics, ActionService actions, AppIconService icons,
        PairingService pairing)
    {
        this.config = config; this.audio = audio; this.metrics = metrics; this.actions = actions; this.icons = icons; this.pairing = pairing;
        config.Saved += OnSaved;
    }
    private void OnSaved(DeckConfig value) => Broadcast("config", value);
    private static string Message(string type, object data) =>
        JsonSerializer.Serialize(new { type, data }, JsonSettings.Options);
    private void Broadcast(string type, object data)
    {
        string message = Message(type, data);
        lock (broadcastGate)
            foreach (var channel in clients.Values) channel.Writer.TryWrite(message);
    }
    public async Task Start()
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        host = builder.Build();
        host.Urls.Add($"http://0.0.0.0:{Port}");
        // Only the landing page and the unguessable icon URLs are public. A custom header also keeps other websites out.
        host.Use(async (context, next) => {
            bool open = context.Request.Path == "/" || context.Request.Path.StartsWithSegments("/api/icons");
            if (!open && !pairing.Matches(context.Request.Headers[PairingService.Header]))
            {
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                await context.Response.WriteAsJsonAsync(new { error = "Pairing code required." });
                return;
            }
            await next(context);
        });
        host.UseWebSockets();
        host.MapGet("/", (HttpContext context) => {
            string? code = context.Request.Query["code"];
            return Results.Content(LandingPageHtml(context.Request.Host.Value, pairing.Matches(code) ? code : null), "text/html");
        });
        host.MapGet("/api/config", () => Results.Json(config.Get(), JsonSettings.Options));
        host.MapGet("/api/icons/{key}", (string key, HttpContext context) => {
            string? path = icons.Find(key);
            if (path == null) return Results.NotFound();
            context.Response.Headers.CacheControl = "public, max-age=31536000, immutable";
            return Results.File(path, "image/png");
        });
        host.MapPost("/api/actions/{id}", async (string id, HttpContext context) => {
            try
            {
                await actions.Execute(id, config.Get(), context.RequestAborted);
                Broadcast("audio", audio.State());
                return Results.Json(new { ok = true });
            }
            catch (KeyNotFoundException) { return Results.Json(new { error = "Unknown button." }, statusCode: 404); }
            catch (Exception ex) { return Results.Json(new { error = ex.Message }, statusCode: 500); }
        });
        host.Map("/ws", async context => {
            if (!context.WebSockets.IsWebSocketRequest) { context.Response.StatusCode = 400; return; }
            using var socket = await context.WebSockets.AcceptWebSocketAsync();
            var channel = Channel.CreateBounded<string>(new BoundedChannelOptions(16)
            {
                SingleReader = true,
                FullMode = BoundedChannelFullMode.DropOldest
            });
            Guid id = Guid.NewGuid();
            object state = audio.State();
            lock (broadcastGate)
            {
                channel.Writer.TryWrite(Message("config", config.Get()));
                channel.Writer.TryWrite(Message("audio", state));
                clients[id] = channel;
            }
            using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(stop.Token, context.RequestAborted);
            async Task Send()
            {
                await foreach (string message in channel.Reader.ReadAllAsync(lifetime.Token))
                    await socket.SendAsync(Encoding.UTF8.GetBytes(message).AsMemory(), WebSocketMessageType.Text, true, lifetime.Token);
            }
            async Task Receive()
            {
                byte[] buffer = new byte[1024];
                while (socket.State == WebSocketState.Open)
                {
                    var result = await socket.ReceiveAsync(buffer.AsMemory(), lifetime.Token);
                    if (result.MessageType == WebSocketMessageType.Close) break;
                }
            }
            try { await Task.WhenAny(Send(), Receive()); }
            catch (Exception) { }
            finally
            {
                lifetime.Cancel();
                clients.TryRemove(id, out _);
                channel.Writer.TryComplete();
                socket.Abort();
            }
        });
        await host.StartAsync();
        sampler = Task.Run(RunSampler);
    }
    private static string LandingPageHtml(string address, string? code)
    {
        string encoded = WebUtility.HtmlEncode(address);
        string link = WebUtility.HtmlEncode("streamflow://connect?address=" + Uri.EscapeDataString(address)
            + (code == null ? "" : "&code=" + code));
        string hint = code == null ? "the pairing code shown on the PC" : $"pairing code <b>{code}</b>";
        return $$"""
            <!doctype html><html><head><meta name="viewport" content="width=device-width,initial-scale=1">
            <title>Stream Flow</title><style>
            body{background:#101722;color:#edf4ff;font:18px system-ui;margin:2rem auto;padding:1rem;max-width:32rem}
            a,button{display:inline-block;background:#30496b;color:white;padding:.7rem 1rem;border:0;border-radius:.5rem;margin:.3rem 0}
            input{font:inherit;width:100%;box-sizing:border-box;padding:.6rem}
            </style></head><body><h1>Stream Flow</h1><p>Connect your phone to this PC.</p>
            <input id="address" readonly value="{{encoded}}" aria-label="PC address">
            <button onclick="let a=document.getElementById('address');a.select();document.execCommand('copy')">Copy address</button>
            <a href="{{link}}">Open Stream Flow</a>
            <p>If the app does not open, enter the address and {{hint}} in Connection settings in Stream Flow.</p>
            </body></html>
            """;
    }
    private async Task RunSampler()
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(2));
        try
        {
            do
            {
                try { Broadcast("audio", audio.State()); Broadcast("metrics", metrics.Sample()); }
                catch (Exception) { /* A missing sensor should not stop subsequent samples. */ }
            } while (await timer.WaitForNextTickAsync(stop.Token));
        }
        catch (OperationCanceledException) { }
    }
    public async ValueTask DisposeAsync()
    {
        config.Saved -= OnSaved;
        stop.Cancel();
        foreach (var client in clients.Values) client.Writer.TryComplete();
        if (host != null) { await host.StopAsync(); await host.DisposeAsync(); }
        if (sampler != null) await sampler;
        metrics.Dispose();
        stop.Dispose();
    }
}
