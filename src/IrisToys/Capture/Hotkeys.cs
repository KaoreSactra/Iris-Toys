using System.Windows.Input;
using System.Windows.Interop;

namespace IrisToys;

/// <summary>Atalhos globais, recebidos por uma janela só de mensagens.</summary>
public sealed class Hotkeys : IDisposable
{
    private const int WM_HOTKEY = 0x0312;
    private const uint MOD_NOREPEAT = 0x4000;

    private readonly HwndSource _source;
    private readonly Dictionary<int, Action> _actions = [];

    public Hotkeys()
    {
        _source = new HwndSource(new HwndSourceParameters("IrisToys.Hotkeys") { ParentWindow = new IntPtr(-3) });
        _source.AddHook(Hook);
    }

    /// <summary>Falso quando outro programa (ou o Windows) já usa o atalho.</summary>
    public bool Register(ModifierKeys modifiers, Key key, Action action)
    {
        var id = _actions.Count + 1;
        // Os valores de ModifierKeys são os mesmos dos MOD_* do Windows.
        if (!Native.RegisterHotKey(_source.Handle, id, (uint)modifiers | MOD_NOREPEAT,
                (uint)KeyInterop.VirtualKeyFromKey(key)))
            return false;
        _actions[id] = action;
        return true;
    }

    private IntPtr Hook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WM_HOTKEY && _actions.TryGetValue(wParam.ToInt32(), out var action))
        {
            handled = true;
            action();
        }
        return IntPtr.Zero;
    }

    public void Dispose()
    {
        foreach (var id in _actions.Keys) Native.UnregisterHotKey(_source.Handle, id);
        _source.Dispose();
    }
}
