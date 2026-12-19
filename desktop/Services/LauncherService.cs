using System;
using System.Diagnostics;
using System.IO;
using Microsoft.Win32;

namespace StreamFlow.Services;

public sealed class LauncherService
{
    public void Launch(string command, string[]? args = null)
    {
        if (string.IsNullOrWhiteSpace(command)) throw new ArgumentException("A launch command is required.");
        if (command.StartsWith("steam://", StringComparison.OrdinalIgnoreCase))
        {
            string? steam = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamExe", null) as string;
            if (string.IsNullOrEmpty(steam) || !File.Exists(steam))
                steam = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), @"Steam\steam.exe");
            const string prefix = "steam://rungameid/";
            if (File.Exists(steam) && command.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
                && ulong.TryParse(command[prefix.Length..], out ulong id))
            {
                var steamStart = new ProcessStartInfo(steam) { UseShellExecute = true };
                steamStart.ArgumentList.Add("-applaunch");
                steamStart.ArgumentList.Add(id.ToString());
                Process.Start(steamStart);
                return;
            }
        }
        var start = new ProcessStartInfo(command) { UseShellExecute = true };
        if (args != null) foreach (string arg in args) start.ArgumentList.Add(arg);
        Process.Start(start);
    }
}
