using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace StreamFlow.Services;

public sealed class AppIconService
{
    private readonly string directory;
    public AppIconService(string configPath) =>
        directory = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(configPath))!, "icons");

    public string? Find(string? key)
    {
        if (key == null || !Regex.IsMatch(key, @"\A[0-9a-f]{64}\z")) return null;
        string path = Path.Combine(directory, key + ".png");
        return File.Exists(path) ? path : null;
    }

    // Shortcut icon locations may point to a resource in an executable or DLL.
    public string? Extract(string? command, string? shortcut = null)
    {
        try
        {
            if (shortcut == null && command?.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) == true)
                shortcut = command;
            string? location = null;
            if (shortcut != null && File.Exists(shortcut) &&
                Type.GetTypeFromProgID("WScript.Shell") is Type shellType)
            {
                object shell = Activator.CreateInstance(shellType)!;
                object link = ((dynamic)shell).CreateShortcut(shortcut);
                try
                {
                    location = (string)((dynamic)link).IconLocation;
                    if (command == shortcut) command = (string)((dynamic)link).TargetPath;
                }
                finally { Marshal.ReleaseComObject(link); Marshal.ReleaseComObject(shell); }
            }
            if (!string.IsNullOrWhiteSpace(location))
            {
                int index = 0;
                int comma = location.LastIndexOf(',');
                if (comma >= 0 && int.TryParse(location[(comma + 1)..], out int parsed))
                { index = parsed; location = location[..comma]; }
                using var custom = ResourceIcon(Environment.ExpandEnvironmentVariables(location.Trim('"')), index);
                if (custom != null) return Save(custom);
            }
            if (string.IsNullOrWhiteSpace(command) || !File.Exists(command)) return null;
            using var icon = ResourceIcon(command, 0) ?? Icon.ExtractAssociatedIcon(command);
            return icon == null ? null : Save(icon);
        }
        catch (Exception) { return null; } // A missing icon should never prevent editing a button.
    }

    private string Save(Icon icon)
    {
        using var bitmap = icon.ToBitmap();
        using var stream = new MemoryStream();
        bitmap.Save(stream, ImageFormat.Png);
        byte[] bytes = stream.ToArray();
        string key = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
        Directory.CreateDirectory(directory);
        string path = Path.Combine(directory, key + ".png");
        if (!File.Exists(path)) File.WriteAllBytes(path, bytes);
        return key;
    }

    private static Icon? ResourceIcon(string path, int index)
    {
        if (!File.Exists(path)) return null;
        IntPtr[] large = new IntPtr[1];
        IntPtr[] small = new IntPtr[1];
        ExtractIconEx(path, index, large, small, 1);
        try
        {
            IntPtr handle = large[0] != IntPtr.Zero ? large[0] : small[0];
            if (handle == IntPtr.Zero) return null;
            using var borrowed = Icon.FromHandle(handle);
            return (Icon)borrowed.Clone();
        }
        finally
        {
            if (large[0] != IntPtr.Zero) DestroyIcon(large[0]);
            if (small[0] != IntPtr.Zero) DestroyIcon(small[0]);
        }
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern uint ExtractIconEx(string file, int index, IntPtr[] large, IntPtr[] small, uint count);
    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyIcon(IntPtr icon);
}
