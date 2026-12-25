using StreamFlow.Models;
using StreamFlow.Services;
using System.IO;
using System.Net.Http;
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
                    new DeckButton { Id = "pause", Label = "Pause", Action = new ActionSpec { Type = "audioCycle" } },
                    new DeckButton { Id = "louder", Label = "Louder", Action = new ActionSpec { Type = "volume", Direction = "up" } }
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
            changed.Buttons[1].Action.Direction = "sideways";
            bool rejected = false;
            try { config.Save(changed); } catch (InvalidDataException) { rejected = true; }
            Assert(rejected && events == 1, "Invalid actions are rejected before publishing");
            Assert(config.Get().Buttons[1].Action.Direction == "up", "Snapshots are independent");
            string oldPath = Path.Combine(directory, "old.json");
            File.WriteAllText(oldPath, """
                {"categories":["Core","Macros"],"buttons":[
                {"id":"mute","label":"Mute","action":{"type":"toggle","target":"mic"}},
                {"id":"old","label":"Old","category":"Macros","action":{"type":"macro","steps":[{"ref":"mute"},{"type":"delay","ms":5}]}}]}
                """);
            var old = new ConfigService(oldPath).Get();
            File.Delete(oldPath);
            Assert(old.Buttons.Single().Id == "mute" && !old.Categories.Contains("Macros"), "Old macros are dropped on load");
            var merged = ConfigService.MergeDevices(new[] { "Headset" }, new[] { "Speakers", "headset" });
            Assert(merged.SequenceEqual(new[] { "Headset", "Speakers" }), "Disconnected configured devices stay listed once");
            string program = Path.Combine(directory, "program.exe");
            File.WriteAllText(program, "");
            Assert(LauncherService.StartDirectory(program, null) == directory, "Programs start in their own folder");
            Assert(LauncherService.StartDirectory(program, Path.GetTempPath()) == Path.GetTempPath(), "Configured start folder wins");
            Assert(LauncherService.StartDirectory("steam://rungameid/570", null) == "", "URIs have no start folder");
            File.Delete(program);
            string pairingPath = Path.Combine(directory, "pairing-code.txt");
            var pairing = new PairingService(pairingPath);
            Assert(new PairingService(pairingPath).Code == pairing.Code, "Pairing code survives a restart");
            Assert(pairing.Matches(pairing.Code) && !pairing.Matches("") && !pairing.Matches(null), "Pairing code is checked");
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
            var editor = new StreamFlow.ButtonEditor(seed, null, null, null, null, icons);
            Assert(editor.Background != null, "Editor theme loads");
            editor.Close();
            if (args.Contains("--integration")) CheckServer(config, icons, pairing).GetAwaiter().GetResult();
            Console.WriteLine("Stream Flow service checks passed.");
        }
        finally
        {
            File.Delete(path + ".tmp");
            File.Delete(path);
            File.Delete(Path.Combine(directory, "old.json"));
            File.Delete(Path.Combine(directory, "program.exe"));
            File.Delete(Path.Combine(directory, "pairing-code.txt"));
            string iconDirectory = Path.Combine(directory, "icons");
            if (Directory.Exists(iconDirectory))
            {
                foreach (string file in Directory.GetFiles(iconDirectory)) File.Delete(file);
                Directory.Delete(iconDirectory);
            }
            Directory.Delete(directory);
        }
    }
    private static async Task CheckServer(ConfigService config, AppIconService icons, PairingService pairing)
    {
        var audio = new AudioService();
        await using var server = new ServerService(config, audio, new MetricsService(), new ActionService(audio, new LauncherService()), icons, pairing);
        await server.Start();
        using (var http = new HttpClient { BaseAddress = new Uri("http://127.0.0.1:3001") })
        {
            Assert((int)(await http.GetAsync("/api/config")).StatusCode == 401, "Config needs the pairing code");
            Assert((int)(await http.PostAsync("/api/actions/pause", null)).StatusCode == 401, "Actions need the pairing code");
            Assert(!(await http.GetStringAsync("/")).Contains(pairing.Code), "Landing page does not reveal the code");
            Assert((await http.GetStringAsync("/?code=" + pairing.Code)).Contains("&amp;code=" + pairing.Code), "QR page passes the code on");
            http.DefaultRequestHeaders.Add(PairingService.Header, pairing.Code);
            Assert((await http.GetAsync("/api/config")).IsSuccessStatusCode, "Paired config request works");
            Assert((int)(await http.PostAsync("/api/actions/missing", null)).StatusCode == 404, "Paired actions reach the deck");
        }
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        using (var stranger = new ClientWebSocket())
        {
            bool refused = false;
            try { await stranger.ConnectAsync(new Uri("ws://127.0.0.1:3001/ws"), timeout.Token); } catch (WebSocketException) { refused = true; }
            Assert(refused, "WebSocket needs the pairing code");
        }
        using var socket = new ClientWebSocket();
        socket.Options.SetRequestHeader(PairingService.Header, pairing.Code);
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
