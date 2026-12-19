using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace StreamFlow.Services;

internal static class WindowAppearance
{
    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(nint window, int attribute, ref int value, int size);

    public static void UseDarkTitleBar(Window window)
    {
        window.SourceInitialized += (_, _) => {
            if (SystemParameters.HighContrast) return;
            nint handle = new WindowInteropHelper(window).Handle;
            int enabled = 1;
            if (DwmSetWindowAttribute(handle, 20, ref enabled, sizeof(int)) != 0)
                DwmSetWindowAttribute(handle, 19, ref enabled, sizeof(int));
        };
    }
}
