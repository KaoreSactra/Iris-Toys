using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;

namespace IrisToys;

/// <summary>Mostra a foto do monitor em tela cheia para uma ferramenta trabalhar em cima. Esc fecha.</summary>
public abstract class CaptureWindow : Window
{
    protected ScreenSnapshot Snapshot { get; }

    /// <summary>Camada de desenho, em unidades do WPF.</summary>
    protected Canvas Layer { get; } = new();

    /// <summary>Unidades do WPF por pixel físico.</summary>
    protected double Scale => Layer.ActualWidth / Snapshot.Width;

    protected CaptureWindow(ScreenSnapshot snapshot)
    {
        Snapshot = snapshot;
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        Topmost = true;
        Cursor = Cursors.Cross;
        Background = Brushes.Black;
        Title = "Iris Toys";

        var image = new Image { Source = snapshot.Image, Stretch = Stretch.Fill };
        RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.NearestNeighbor);
        Content = new Grid { Children = { image, Layer } };

        Layer.Background = Brushes.Transparent;
        Layer.SizeChanged += (_, _) => Refresh();
        MouseMove += (_, _) => Refresh();
        MouseRightButtonUp += (_, _) => Close();
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) Close();
            else if (!Nudge(e.Key)) OnKey(e.Key);
        };
    }

    /// <summary>As setas andam o mouse um pixel.</summary>
    private static bool Nudge(Key key)
    {
        var (dx, dy) = key switch
        {
            Key.Left => (-1, 0),
            Key.Right => (1, 0),
            Key.Up => (0, -1),
            Key.Down => (0, 1),
            _ => (0, 0),
        };
        if ((dx, dy) == (0, 0)) return false;
        if (Native.GetCursorPos(out var p)) Native.SetCursorPos(p.X + dx, p.Y + dy);
        return true;
    }

    public void Open()
    {
        var hwnd = new WindowInteropHelper(this).EnsureHandle();
        var b = Snapshot.Bounds;
        void Place() => Native.SetWindowPos(hwnd, new IntPtr(-1), b.Left, b.Top, b.Width, b.Height, 0);
        Place();
        Show();
        Place(); // o WPF pode reajustar o tamanho ao mostrar ou ao trocar de DPI
        Native.SetForegroundWindow(hwnd);
        Activate();
        Focus();
        Refresh();
    }

    /// <summary>Pixel sob o mouse, relativo ao monitor e limitado a ele.</summary>
    protected (int X, int Y) CursorPixel()
    {
        Native.GetCursorPos(out var p);
        return (Math.Clamp(p.X - Snapshot.Bounds.Left, 0, Snapshot.Width - 1),
                Math.Clamp(p.Y - Snapshot.Bounds.Top, 0, Snapshot.Height - 1));
    }

    /// <summary>Põe um cartão perto do ponto, sem deixar sair da tela.</summary>
    protected void PlaceNear(FrameworkElement card, int x, int y)
    {
        card.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        var size = card.DesiredSize;
        double left = x * Scale + 24, top = y * Scale + 24;
        if (left + size.Width > Layer.ActualWidth) left = x * Scale - size.Width - 24;
        if (top + size.Height > Layer.ActualHeight) top = y * Scale - size.Height - 24;
        Canvas.SetLeft(card, Math.Max(0, left));
        Canvas.SetTop(card, Math.Max(0, top));
    }

    protected static Border Card(UIElement child) => new()
    {
        Background = Theme.Brush("#F0100E26"),
        BorderBrush = Theme.Brush("#B79AD9"),
        BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(18),
        Padding = new Thickness(14),
        Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 24, ShadowDepth = 6, Opacity = 0.45 },
        Child = child,
        IsHitTestVisible = false,
    };

    protected static TextBlock Label(double size = 14, string color = "#F5F1FB") => new()
    {
        FontSize = size,
        Foreground = Theme.Brush(color),
        FontFamily = new FontFamily("Cascadia Mono, Consolas"),
    };

    protected abstract void Refresh();
    protected virtual void OnKey(Key key) { }
}
