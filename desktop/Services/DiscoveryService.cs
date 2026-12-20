using System;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace StreamFlow.Services;

public sealed class DiscoveryService : IDisposable
{
    public const int Port = 3002;
    private readonly CancellationTokenSource stop = new();
    private Task? worker;
    private volatile bool broadcasting;
    public bool Broadcasting => broadcasting;
    public static string LocalIp()
    {
        return NetworkInterface.GetAllNetworkInterfaces()
            .Where(n => n.OperationalStatus == OperationalStatus.Up &&
                n.NetworkInterfaceType != NetworkInterfaceType.Loopback &&
                n.NetworkInterfaceType != NetworkInterfaceType.Tunnel)
            .SelectMany(n => n.GetIPProperties().UnicastAddresses)
            .Select(a => a.Address)
            .FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(a))
            ?.ToString() ?? "127.0.0.1";
    }
    public void Start() => worker = Task.Run(async () => {
        using var udp = new UdpClient { EnableBroadcast = true };
        byte[] beacon = Encoding.UTF8.GetBytes($"STREAM_FLOW|{ServerService.Port}|{Environment.MachineName}");
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(2));
        try
        {
            do
            {
                try { await udp.SendAsync(beacon, new IPEndPoint(IPAddress.Broadcast, Port), stop.Token); broadcasting = true; }
                catch (SocketException) { broadcasting = false; }
            } while (await timer.WaitForNextTickAsync(stop.Token));
        }
        catch (OperationCanceledException) { }
        finally { broadcasting = false; }
    });
    public void Dispose()
    {
        stop.Cancel();
        try { worker?.GetAwaiter().GetResult(); } catch (OperationCanceledException) { }
        stop.Dispose();
    }
}
