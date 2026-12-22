using System.Windows.Threading;

namespace IrisToys;

/// <summary>Acompanha o arraste de janelas e encaixa na zona quando Shift está pressionado.</summary>
public sealed class DragWatcher : IDisposable
{
    private readonly Func<ZonesSettings> _settings;
    private readonly OverlayWindow _overlay = new();
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(16) };
    private readonly Native.WinEventProc _proc; // referência mantida para o GC não recolher o callback
    private readonly IntPtr _hook;

    private IntPtr _window;
    private PixelRect? _target;
    private bool _cancelled;

    public bool Paused { get; set; }

    /// <summary>Falso se o Windows recusou o gancho; sem ele o app não faz nada.</summary>
    public bool Active => _hook != IntPtr.Zero;

    public event Action? SnapRefused;

    public DragWatcher(Func<ZonesSettings> settings)
    {
        _settings = settings;
        _proc = OnWinEvent;
        _timer.Tick += (_, _) => Track();
        _hook = Native.SetWinEventHook(Native.EVENT_SYSTEM_MOVESIZESTART, Native.EVENT_SYSTEM_MOVESIZEEND,
            IntPtr.Zero, _proc, 0, 0, 0);
    }

    private void OnWinEvent(IntPtr hook, uint evt, IntPtr hwnd, int idObject, int idChild, uint thread, uint time)
    {
        if (evt == Native.EVENT_SYSTEM_MOVESIZESTART) Start(hwnd);
        else if (hwnd == _window) End();
    }

    private void Start(IntPtr hwnd)
    {
        if (Paused || hwnd == IntPtr.Zero) return;

        // Janelas de tamanho fixo não são encaixadas.
        if ((Native.GetWindowLongPtr(hwnd, Native.GWL_STYLE).ToInt64() & Native.WS_THICKFRAME) == 0) return;

        if (Native.GetCursorPos(out var point) && Native.IsOnResizeBorder(hwnd, point)) return;

        _window = hwnd;
        _target = null;
        _cancelled = false;
        Native.GetAsyncKeyState(Native.VK_ESCAPE); // descarta um Esc antigo
        _timer.Start();
    }

    private void Track()
    {
        if (Native.IsDown(Native.VK_ESCAPE)) _cancelled = true;

        if (_cancelled || !Native.IsDown(Native.VK_SHIFT)
            || !Native.GetCursorPos(out var point) || Native.WorkAreaAt(point) is not { } area)
        {
            _target = null;
            _overlay.Hide();
            return;
        }

        var settings = _settings();
        var layout = settings.ActiveLayout;
        var index = ZoneMath.IndexAt(layout, area, point.X, point.Y);
        _target = index < 0 ? null : ZoneMath.ToPixels(layout.Zones[index], area, settings.Gap);
        _overlay.ShowZones(layout, area, settings.Gap, index);
    }

    private void End()
    {
        Track(); // posição final do mouse
        _timer.Stop();
        _overlay.Hide();

        var window = _window;
        var target = _target;
        _window = IntPtr.Zero;
        _target = null;

        // Espera o Windows terminar o próprio arraste antes de reposicionar.
        if (target is { } rect)
            _overlay.Dispatcher.BeginInvoke(() => Snap(window, rect), DispatcherPriority.Background);
    }

    private void Snap(IntPtr hwnd, PixelRect target)
    {
        if (Native.IsZoomed(hwnd)) Native.ShowWindow(hwnd, Native.SW_RESTORE);

        // Duas passadas: ao mudar de monitor, a escala (DPI) muda o tamanho das bordas.
        for (var pass = 0; pass < 2; pass++)
        {
            var b = Native.InvisibleBorders(hwnd);
            var ok = Native.SetWindowPos(hwnd, IntPtr.Zero,
                target.Left - b.Left, target.Top - b.Top,
                target.Width + b.Left + b.Right, target.Height + b.Top + b.Bottom,
                Native.SWP_NOZORDER | Native.SWP_NOACTIVATE);
            if (!ok)
            {
                SnapRefused?.Invoke();
                return;
            }
        }
    }

    public void Dispose()
    {
        _timer.Stop();
        if (_hook != IntPtr.Zero) Native.UnhookWinEvent(_hook);
        _overlay.Close();
    }
}
