using StreamFlow.Models;
using StreamFlow.Services;
using System.IO;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        string directory = Path.Combine(Path.GetTempPath(), "StreamFlowTests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        string path = Path.Combine(directory, "config.json");
        try
        {
            var seed = new DeckConfig {
                Buttons = new() {
                    new DeckButton { Id = "pause", Label = "Pause", Action = new ActionSpec { Type = "delay", Ms = 1 } },
                    new DeckButton { Id = "sequence", Label = "Sequence", Category = "Macros",
                        Action = new ActionSpec { Type = "macro", Steps = new() { new ActionSpec { Ref = "pause" } } } }
                }
            };
            File.WriteAllText(path, System.Text.Json.JsonSerializer.Serialize(seed, JsonSettings.FileOptions));
            var config = new ConfigService(path);
            int events = 0;
            config.Saved += _ => events++;
            var changed = config.Get();
            changed.Buttons[0].Label = "Short pause";
            config.Save(changed);
            Assert(events == 1, "Save publishes one change");
            Assert(new ConfigService(path).Get().Buttons[0].Label == "Short pause", "Save persists");
            changed.Buttons[1].Action.Steps![0].Ref = "sequence";
            bool rejected = false;
            try { config.Save(changed); } catch (InvalidDataException) { rejected = true; }
            Assert(rejected && events == 1, "Recursive macros are rejected before publishing");
            Assert(config.Get().Buttons[1].Action.Steps![0].Ref == "pause", "Snapshots are independent");
            var actions = new ActionService(new AudioService(), new LauncherService());
            actions.Execute("sequence", config.Get(), CancellationToken.None).GetAwaiter().GetResult();
            var qr = QrCode.Render("http://192.168.1.10:3001");
            Assert(qr.PixelWidth == qr.PixelHeight && qr.PixelWidth > 0, "QR renders as a square");
            var load = StreamFlow.Native.HardwareMetrics.BusiestEngine(new[] {
                ("pid_1_luid_a_eng_0", 25.0), ("pid_2_luid_a_eng_0", 35.0), ("pid_3_luid_a_eng_1", 42.0)
            });
            Assert(load == 60, "GPU load sums processes per engine and selects the busiest");
            Assert(StreamFlow.Native.HardwareMetrics.BusiestEngine(Array.Empty<(string, double)>()) == null,
                "Missing GPU data stays unavailable");
            var application = new StreamFlow.App();
            application.InitializeComponent();
            var icons = new AppIconService(path);
            Assert(icons.Find("../config.json") == null, "Icon lookup rejects invalid keys");
            string shell = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "shell32.dll");
            string? iconKey = icons.Extract(shell);
            Assert(iconKey != null && File.Exists(icons.Find(iconKey)), "Windows icon is saved as a PNG");
            Assert(File.ReadAllBytes(icons.Find(iconKey)!).Take(4).SequenceEqual(new byte[] { 137, 80, 78, 71 }), "Icon is PNG");
            var editor = new StreamFlow.ButtonEditor(seed, null, false, null, null, null, icons);
            Assert(editor.Background != null, "Editor theme loads");
            editor.Close();
            if (args.Contains("--integration")) CheckServer(config).GetAwaiter().GetResult();
            Console.WriteLine("Stream Flow service checks passed.");
        }
        finally
        {
            File.Delete(path + ".tmp");
            File.Delete(path);
            string iconDirectory = Path.Combine(directory, "icons");
            if (Directory.Exists(iconDirectory))
            {
                foreach (string file in Directory.GetFiles(iconDirectory)) File.Delete(file);
                Directory.Delete(iconDirectory);
            }
            Directory.Delete(directory);
        }
    }
    private static async Task CheckServer(ConfigService config)
    {
        var audio = new AudioService();
        await using var server = new ServerService(config, audio, new MetricsService(), new ActionService(audio, new LauncherService()));
        await server.Start();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        using var socket = new ClientWebSocket();
        await socket.ConnectAsync(new Uri("ws://127.0.0.1:3001/ws"), timeout.Token);
        async Task<JsonDocument> Receive()
        {
            using var stream = new MemoryStream();
            var buffer = new byte[8192];
            WebSocketReceiveResult result;
            do
            {
                result = await socket.ReceiveAsync(new ArraySegment<byte>(buffer), timeout.Token);
                stream.Write(buffer, 0, result.Count);
            } while (!result.EndOfMessage);
            return JsonDocument.Parse(Encoding.UTF8.GetString(stream.ToArray()));
        }
        bool initial = false, updated = false, metrics = false;
        var next = config.Get();
        next.Buttons[0].Label = "Live update";
        while (!updated || !metrics)
        {
            using var message = await Receive();
            var root = message.RootElement;
            string? type = root.GetProperty("type").GetString();
            if (type == "metrics") metrics = true;
            if (type == "config")
            {
                string? label = root.GetProperty("data").GetProperty("buttons")[0].GetProperty("label").GetString();
                if (!initial) { initial = true; config.Save(next); }
                else if (label == "Live update") updated = true;
            }
        }
        socket.Abort();
        Assert(initial && updated && metrics, "Initial config, live config and metrics arrive over WebSocket");
    }
    private static void Assert(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }
}
