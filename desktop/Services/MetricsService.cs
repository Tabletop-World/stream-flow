namespace StreamFlow.Services;

public sealed class MetricsService : System.IDisposable
{
    private readonly StreamFlow.Native.GpuEngineCounter gpu = new();
    public object Sample() => StreamFlow.Native.HardwareMetrics.Sample(gpu.Read());
    public void Dispose() => gpu.Dispose();
}
