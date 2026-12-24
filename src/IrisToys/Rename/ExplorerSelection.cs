using System.Runtime.InteropServices;
using Microsoft.CSharp.RuntimeBinder;

namespace IrisToys;

/// <summary>Lê os itens selecionados numa janela do Explorer.</summary>
internal static class ExplorerSelection
{
    private static readonly Guid TopLevelBrowser = new("4C96BE40-915C-11CF-99D3-00AA004AE837");

    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll", EntryPoint = "FindWindowExW", CharSet = CharSet.Unicode)]
    private static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string className, string? title);

    /// <summary>Vazio quando a janela não é do Explorer ou nada está selecionado.</summary>
    public static List<string> From(IntPtr explorer)
    {
        var paths = new List<string>();
        if (explorer == IntPtr.Zero || Type.GetTypeFromProgID("Shell.Application") is not { } type) return paths;
        try
        {
            // No Windows 11 cada aba é uma entrada com o mesmo HWND; a ativa é a primeira filha.
            var activeTab = FindWindowEx(explorer, IntPtr.Zero, "ShellTabWindowClass", null);
            dynamic shell = Activator.CreateInstance(type)!;
            foreach (dynamic? window in shell.Windows())
            {
                if (window is null || new IntPtr((long)window.HWND) != explorer) continue;
                if (activeTab != IntPtr.Zero && TabOf((object)window) != activeTab) continue;
                foreach (dynamic item in window.Document.SelectedItems()) paths.Add((string)item.Path);
                break;
            }
        }
        catch (Exception e) when (e is COMException or RuntimeBinderException or InvalidCastException)
        {
            // Janela fechando ou que não é uma pasta: segue com o que já leu.
        }
        return paths;
    }

    private static IntPtr TabOf(object window)
    {
        var service = TopLevelBrowser;
        var id = typeof(IShellBrowser).GUID;
        return ((IServiceProvider)window).QueryService(ref service, ref id, out var browser) == 0
               && ((IShellBrowser)browser).GetWindow(out var tab) == 0
            ? tab
            : IntPtr.Zero;
    }

    [ComImport, Guid("6D5140C1-7436-11CE-8034-00AA006009FA"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IServiceProvider
    {
        [PreserveSig]
        int QueryService(ref Guid service, ref Guid id, [MarshalAs(UnmanagedType.IUnknown)] out object result);
    }

    // Só o primeiro método interessa.
    [ComImport, Guid("000214E2-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellBrowser
    {
        [PreserveSig] int GetWindow(out IntPtr hwnd);
    }
}
