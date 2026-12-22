using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace IrisToys;

/// <summary>Barra de título noturna nas janelas do app.</summary>
internal static class WindowTheme
{
    private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
    private const int DWMWA_CAPTION_COLOR = 35; // Windows 11
    private const int NightColorRef = 0x00260E10; // #100E26 em 0x00BBGGRR

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    public static void DarkTitle(Window window) => window.SourceInitialized += (_, _) =>
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        var dark = 1;
        var color = NightColorRef;
        DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE, ref dark, sizeof(int));
        DwmSetWindowAttribute(hwnd, DWMWA_CAPTION_COLOR, ref color, sizeof(int));
    };
}
