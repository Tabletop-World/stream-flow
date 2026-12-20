using System;
using System.Diagnostics;
using System.Threading.Tasks;

namespace StreamFlow.Services;

public static class UsbService
{
    public static Task<string> EnableReverseAsync(int port) => Task.Run(async () => {
        using var process = new Process
        {
            StartInfo = new ProcessStartInfo("adb")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            }
        };
        process.StartInfo.ArgumentList.Add("reverse");
        process.StartInfo.ArgumentList.Add($"tcp:{port}");
        process.StartInfo.ArgumentList.Add($"tcp:{port}");
        process.Start();
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();
        string output = await stdout, error = await stderr;
        if (process.ExitCode != 0) throw new InvalidOperationException(error.Trim());
        return output.Trim();
    });
}
