using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace StreamFlow.Services;

public static class ShortcutArguments
{
    [DllImport("shell32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern IntPtr CommandLineToArgvW(string commandLine, out int count);
    [DllImport("kernel32.dll")] private static extern IntPtr LocalFree(IntPtr pointer);
    public static List<string> Split(string arguments)
    {
        var result = new List<string>();
        if (string.IsNullOrWhiteSpace(arguments)) return result;
        IntPtr ptr = CommandLineToArgvW("shortcut " + arguments, out int count);
        if (ptr == IntPtr.Zero) throw new InvalidOperationException("Could not read shortcut arguments.");
        try
        {
            for (int i = 1; i < count; i++)
                result.Add(Marshal.PtrToStringUni(Marshal.ReadIntPtr(ptr, i * IntPtr.Size)) ?? "");
        }
        finally { LocalFree(ptr); }
        return result;
    }
}
