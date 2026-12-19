using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace StreamFlow.Native;

// PDH keeps the previous sample so rate counters can be calculated on the next tick.
public sealed class GpuEngineCounter : IDisposable
{
    private const uint MoreData = 0x800007D2;
    private const uint FormatDouble = 0x00000200, NoCap100 = 0x00008000;
    private nint query, counter;
    private bool primed;

    [StructLayout(LayoutKind.Sequential)]
    private struct CounterValue { public uint Status; public double Value; }
    [StructLayout(LayoutKind.Sequential)]
    private struct CounterItem { public nint Name; public CounterValue Value; }
    [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
    private static extern uint PdhOpenQueryW(string? source, nuint userData, out nint query);
    [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
    private static extern uint PdhAddEnglishCounterW(nint query, string path, nuint userData, out nint counter);
    [DllImport("pdh.dll")]
    private static extern uint PdhCollectQueryData(nint query);
    [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
    private static extern uint PdhGetFormattedCounterArrayW(nint counter, uint format, ref uint size, out uint count, nint buffer);
    [DllImport("pdh.dll")]
    private static extern uint PdhCloseQuery(nint query);

    public double? Read()
    {
        if (query == 0)
        {
            if (PdhOpenQueryW(null, 0, out query) != 0) { query = 0; return null; }
            if (PdhAddEnglishCounterW(query, @"\GPU Engine(*)\Utilization Percentage", 0, out counter) != 0)
            { Dispose(); return null; }
        }
        if (PdhCollectQueryData(query) != 0) { primed = false; return null; }
        if (!primed) { primed = true; return null; }
        uint size = 0;
        uint status = PdhGetFormattedCounterArrayW(counter, FormatDouble | NoCap100, ref size, out _, 0);
        if (status != MoreData || size == 0 || size > 64 * 1024 * 1024) return null;
        nint buffer = Marshal.AllocHGlobal(checked((int)size));
        try
        {
            if (PdhGetFormattedCounterArrayW(counter, FormatDouble | NoCap100, ref size, out uint count, buffer) != 0)
                return null;
            var engines = new List<(string Name, double Value)>();
            int stride = Marshal.SizeOf<CounterItem>();
            for (int i = 0; i < count; i++)
            {
                var item = Marshal.PtrToStructure<CounterItem>(buffer + i * stride);
                if (item.Value.Status is not (0 or 1)) continue;
                string? name = Marshal.PtrToStringUni(item.Name);
                if (name != null) engines.Add((name, item.Value.Value));
            }
            return HardwareMetrics.BusiestEngine(engines);
        }
        finally { Marshal.FreeHGlobal(buffer); }
    }

    public void Dispose()
    {
        if (query != 0) PdhCloseQuery(query);
        query = counter = 0;
        primed = false;
    }
}
