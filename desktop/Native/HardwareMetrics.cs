using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;

namespace StreamFlow.Native;

// Reads Windows performance counters and hardware monitor WMI sensors in process.
public static class HardwareMetrics
{
    [StructLayout(LayoutKind.Sequential)]
    private struct FileTime { public uint Low; public uint High; public readonly ulong Value => ((ulong)High << 32) | Low; }
    [DllImport("kernel32.dll")] private static extern bool GetSystemTimes(out FileTime idle, out FileTime kernel, out FileTime user);
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
    private struct MemoryStatus
    {
        public uint Length, Load;
        public ulong TotalPhysical, AvailablePhysical, TotalPageFile, AvailablePageFile, TotalVirtual, AvailableVirtual, AvailableExtendedVirtual;
    }
    [DllImport("kernel32.dll", CharSet = CharSet.Auto)] private static extern bool GlobalMemoryStatusEx(ref MemoryStatus status);
    private static readonly object CpuGate = new();
    private static ulong previousIdle, previousTotal;

    public static object Sample(double? gpuLoad = null)
    {
        double cpu = 0;
        if (GetSystemTimes(out var idle, out var kernel, out var user))
        {
            ulong total = kernel.Value + user.Value;
            lock (CpuGate)
            {
                if (previousTotal != 0 && total > previousTotal)
                    cpu = Math.Clamp(100.0 * (1 - (double)(idle.Value - previousIdle) / (total - previousTotal)), 0, 100);
                previousIdle = idle.Value;
                previousTotal = total;
            }
        }
        var memory = new MemoryStatus { Length = (uint)Marshal.SizeOf<MemoryStatus>() };
        GlobalMemoryStatusEx(ref memory);
        const double gib = 1073741824;
        return new {
            cpu = Math.Round(cpu), gpu = (gpuLoad ?? GpuLoad() ?? AmdTemperature.ReadUtilization()) is double gpu ? Math.Round(gpu) : (double?)null,
            ramUsed = Math.Round((memory.TotalPhysical - memory.AvailablePhysical) / gib, 1),
            ramTotal = Math.Round(memory.TotalPhysical / gib, 1),
            temp = GpuTemperature() is double temp ? Math.Round(temp) : (double?)null
        };
    }

    private static void Query(string ns, string query, Action<dynamic> visit)
    {
        object? locator = null, services = null, results = null;
        try
        {
            var type = Type.GetTypeFromProgID("WbemScripting.SWbemLocator");
            if (type == null) return;
            locator = Activator.CreateInstance(type);
            services = ((dynamic)locator!).ConnectServer(".", ns);
            results = ((dynamic)services).ExecQuery(query);
            foreach (object item in (System.Collections.IEnumerable)results)
            {
                try { visit(item); }
                finally { if (Marshal.IsComObject(item)) Marshal.ReleaseComObject(item); }
            }
        }
        catch (Exception) { /* Optional counters and sensor providers may be unavailable. */ }
        finally
        {
            foreach (var obj in new[] { results, services, locator })
                if (obj != null && Marshal.IsComObject(obj)) Marshal.ReleaseComObject(obj);
        }
    }

    private static double? GpuLoad()
    {
        var readings = new List<(string Name, double Value)>();
        Query(@"root\cimv2", "SELECT Name, UtilizationPercentage FROM Win32_PerfFormattedData_GPUPerformanceCounters_GPUEngine", item => {
            string name = Convert.ToString(item.Name) ?? "";
            readings.Add((name, Convert.ToDouble(item.UtilizationPercentage)));
        });
        return BusiestEngine(readings);
    }

    public static double? BusiestEngine(IEnumerable<(string Name, double Value)> readings)
    {
        var engines = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        foreach (var (name, value) in readings)
        {
            int start = name.IndexOf("_luid_", StringComparison.OrdinalIgnoreCase);
            if (start < 0 || !double.IsFinite(value) || value < 0) continue;
            string engine = name[start..];
            engines[engine] = engines.GetValueOrDefault(engine) + value;
        }
        if (engines.Count == 0) return null;
        double max = 0;
        foreach (double value in engines.Values) max = Math.Max(max, value);
        return Math.Min(100, max);
    }

    private static double? GpuTemperature()
    {
        double? amd = AmdTemperature.Read();
        if (amd.HasValue) return amd;
        foreach (string ns in new[] { @"root\LibreHardwareMonitor", @"root\OpenHardwareMonitor" })
        {
            double? preferred = null, maximum = null;
            Query(ns, "SELECT Name, Parent, Value FROM Sensor WHERE SensorType = 'Temperature'", item => {
                string parent = (Convert.ToString(item.Parent) ?? "").ToLowerInvariant();
                if (!parent.StartsWith("/gpu-") && !parent.StartsWith("/gpu/")) return;
                if (item.Value == null) return;
                double value = Convert.ToDouble(item.Value);
                if (value <= 0 || value > 150) return;
                string name = (Convert.ToString(item.Name) ?? "").ToLowerInvariant();
                if (name == "gpu core" || name == "gpu temperature") preferred = value;
                maximum = Math.Max(maximum ?? 0, value);
            });
            if (preferred.HasValue || maximum.HasValue) return preferred ?? maximum;
        }
        return null;
    }
}
