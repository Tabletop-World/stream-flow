using System;
using System.Text;
using System.IO;
using System.Diagnostics;
using Microsoft.Win32;

public class AudioMain {
  static void LaunchUri(string uri) {
    if (uri.StartsWith("steam://", StringComparison.OrdinalIgnoreCase)) {
      string steam = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamExe", null) as string;
      if (String.IsNullOrEmpty(steam) || !File.Exists(steam)) {
        steam = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), @"Steam\steam.exe");
      }
      if (File.Exists(steam)) {
        string prefix = "steam://rungameid/";
        string id = uri.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ? uri.Substring(prefix.Length) : "";
        ulong game;
        string arguments = UInt64.TryParse(id, out game) ? "-applaunch " + game : uri;
        Process.Start(new ProcessStartInfo(steam, arguments) { UseShellExecute = true });
        return;
      }
    }
    Process.Start(new ProcessStartInfo(uri) { UseShellExecute = true });
  }
  static string Quote(string value) {
    if (value == null) return "null";
    return "\"" + value.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\r", "\\r").Replace("\n", "\\n").Replace("\t", "\\t") + "\"";
  }
  public static int Main(string[] args) {
    Console.OutputEncoding = new UTF8Encoding(false);
    try {
      string op = args.Length > 0 ? args[0] : "state";
      switch (op) {
        case "state":
          string mic = "null", sound = "null", output = null;
          try { mic = AudioControl.Muted(1) ? "true" : "false"; } catch {}
          try { sound = AudioControl.Muted(0) ? "true" : "false"; } catch {}
          try { output = AudioControl.Output(); } catch {}
          Console.WriteLine("{\"micMuted\":" + mic + ",\"soundMuted\":" + sound + ",\"output\":" + Quote(output) + "}");
          break;
        case "metrics": Console.WriteLine(HardwareMetrics.Json()); break;
        case "amd-diagnostics": Console.WriteLine(AmdTemperature.Diagnose()); break;
        case "mic": AudioControl.Toggle(1); break;
        case "launch": LaunchUri(args[1]); break;
        case "devices": foreach (string name in AudioControl.Outputs()) Console.WriteLine(name); break;
        case "sound": AudioControl.Toggle(0); break;
        case "up": AudioControl.ChangeVolume(0.06f); break;
        case "down": AudioControl.ChangeVolume(-0.06f); break;
        case "output": AudioControl.SetOutput(args[1]); break;
        default: throw new ArgumentException("Unknown operation");
      }
      return 0;
    } catch (Exception e) {
      Console.Error.WriteLine(e.Message);
      return 1;
    }
  }
}
