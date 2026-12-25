using System;
using System.Windows;
using StreamFlow.Services;
using Forms = System.Windows.Forms;

namespace StreamFlow;

public partial class App : Application
{
    private ServerService? server;
    private DiscoveryService? discovery;
    private Forms.NotifyIcon? tray;
    private bool exiting;
    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        ShutdownMode = ShutdownMode.OnExplicitShutdown;
        try
        {
            var config = new ConfigService();
            var audio = new AudioService();
            var icons = new AppIconService(config.ConfigPath);
            server = new ServerService(config, audio, new MetricsService(), new ActionService(audio, new LauncherService()), icons, new PairingService());
            await server.Start();
            discovery = new DiscoveryService();
            discovery.Start();
            var window = new MainWindow(config, audio, server, discovery, icons);
            MainWindow = window;
            using var iconStream = GetResourceStream(new Uri("pack://application:,,,/StreamFlow;component/Assets/app.ico")).Stream;
            tray = new Forms.NotifyIcon {
                Icon = new System.Drawing.Icon(iconStream, Forms.SystemInformation.SmallIconSize),
                Text = "Stream Flow", Visible = true,
                ContextMenuStrip = new Forms.ContextMenuStrip()
            };
            tray.ContextMenuStrip.Items.Add("Open Stream Flow", null, (_, _) => ShowWindow(window));
            tray.ContextMenuStrip.Items.Add("Exit", null, (_, _) => Dispatcher.Invoke(() => {
                if (!window.ConfirmExit()) { ShowWindow(window); return; }
                exiting = true; window.Close(); Shutdown();
            }));
            tray.DoubleClick += (_, _) => ShowWindow(window);
            window.StateChanged += (_, _) => { if (window.WindowState == WindowState.Minimized) window.Hide(); };
            window.Closing += (_, args) => { if (!exiting) { args.Cancel = true; window.Hide(); } };
            window.Show();
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Stream Flow could not start", MessageBoxButton.OK, MessageBoxImage.Error);
            exiting = true; Shutdown();
        }
    }
    private void ShowWindow(Window window) => Dispatcher.Invoke(() => {
        window.Show(); window.WindowState = WindowState.Normal; window.Activate();
    });
    protected override void OnExit(ExitEventArgs e)
    {
        tray?.Dispose(); discovery?.Dispose();
        if (server != null) System.Threading.Tasks.Task.Run(() => server.DisposeAsync().AsTask()).GetAwaiter().GetResult();
        base.OnExit(e);
    }
}
