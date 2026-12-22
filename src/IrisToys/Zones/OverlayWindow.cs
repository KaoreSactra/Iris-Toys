using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace IrisToys;

/// <summary>Desenho das zonas por cima da tela. Não recebe foco nem cliques.</summary>
public sealed class OverlayWindow : Window
{
    private readonly Canvas _canvas = new();
    private Layout? _layout;
    private PixelRect _area;
    private int _gap;
    private int _active = -1;

    public OverlayWindow()
    {
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        Content = _canvas;
        _canvas.SizeChanged += (_, _) => Draw();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var hwnd = new WindowInteropHelper(this).Handle;
        var style = Native.GetWindowLongPtr(hwnd, Native.GWL_EXSTYLE).ToInt64();
        style |= Native.WS_EX_TRANSPARENT | Native.WS_EX_NOACTIVATE | Native.WS_EX_TOOLWINDOW;
        Native.SetWindowLongPtr(hwnd, Native.GWL_EXSTYLE, (IntPtr)style);
    }

    public void ShowZones(Layout layout, PixelRect area, int gap, int active)
    {
        if (IsVisible && ReferenceEquals(layout, _layout) && area == _area && gap == _gap && active == _active) return;

        if (!IsVisible && SystemParameters.ClientAreaAnimation) // respeita "sem animações" do Windows
            _canvas.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(120)));

        var moved = !IsVisible || area != _area;
        (_layout, _area, _gap, _active) = (layout, area, gap, active);

        if (moved)
        {
            var hwnd = new WindowInteropHelper(this).EnsureHandle();
            void Place() => Native.SetWindowPos(hwnd, new IntPtr(-1), area.Left, area.Top, area.Width, area.Height,
                Native.SWP_NOACTIVATE);
            Place();
            Show();
            Place(); // o WPF pode reajustar o tamanho ao mostrar ou ao trocar de DPI
        }

        Draw();
    }

    private void Draw()
    {
        _canvas.Children.Clear();
        if (_layout is null || _area.Width <= 0 || _canvas.ActualWidth <= 0) return;

        var scale = _canvas.ActualWidth / _area.Width; // pixels físicos para unidades do WPF
        foreach (var i in ZoneMath.DrawOrder(_layout))
        {
            var r = ZoneMath.ToPixels(_layout.Zones[i], _area, _gap);
            var active = i == _active;
            var badge = new Border
            {
                Width = 40,
                Height = 40,
                CornerRadius = new CornerRadius(20),
                Margin = new Thickness(14),
                Background = Theme.Brush(active ? "#C7A252" : "#CC100E26"),
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Top, // no centro, zonas sobrepostas esconderiam o número
                Child = new TextBlock
                {
                    Text = (i + 1).ToString(),
                    FontSize = 20,
                    FontWeight = FontWeights.Bold,
                    Foreground = Theme.Brush(active ? "#100E26" : "#F5F1FB"),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                },
            };
            var content = new Grid { Children = { badge } };
            if (active)
                content.Children.Add(new Border
                {
                    Background = Theme.Brush("#E6100E26"),
                    CornerRadius = new CornerRadius(18),
                    Padding = new Thickness(18, 8, 18, 8),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                    Child = new TextBlock
                    {
                        Text = $"Solte aqui · {r.Width} × {r.Height}",
                        FontSize = 16,
                        Foreground = Theme.Brush("#F5F1FB"),
                    },
                });
            var box = new Border
            {
                Width = Math.Max(0, r.Width * scale),
                Height = Math.Max(0, r.Height * scale),
                CornerRadius = new CornerRadius(18),
                BorderThickness = new Thickness(active ? 3 : 1.5),
                BorderBrush = Theme.Brush(active ? "#C7A252" : "#B79AD9"),
                Background = Theme.Brush(active ? "#A06A45A0" : "#60100E26"),
                Child = content,
            };
            Canvas.SetLeft(box, (r.Left - _area.Left) * scale);
            Canvas.SetTop(box, (r.Top - _area.Top) * scale);
            _canvas.Children.Add(box);
        }
    }
}
