using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;

namespace IrisToys;

/// <summary>Seletor rápido: uma barra no meio da tela com as ferramentas. Fecha ao perder o foco.</summary>
public sealed class QuickBar : Window
{
    private const uint SWP_NOSIZE = 0x0001;

    private readonly List<(Key Key, Button Button, Action Run)> _tools = [];
    private readonly StackPanel _row = new() { Orientation = Orientation.Horizontal };
    private bool _closing;

    public QuickBar(IEnumerable<(string Icon, string Name, Action Run)> tools)
    {
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        Topmost = true;
        SizeToContent = SizeToContent.WidthAndHeight;
        Title = "Iris Toys";

        foreach (var (icon, name, run) in tools) Add(icon, name, run);

        Content = new Border
        {
            Background = Theme.Brush("#F5100E26"),
            BorderBrush = Theme.Brush("#6A45A0"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(24),
            Padding = new Thickness(14, 14, 6, 6),
            Child = _row,
        };

        Deactivated += (_, _) => Dismiss();
        PreviewKeyDown += OnKey;
        ContentRendered += (_, _) => _tools[0].Button.Focus();
    }

    private void Add(string icon, string name, Action run)
    {
        var number = _tools.Count + 1;
        var content = new StackPanel
        {
            Children =
            {
                new TextBlock
                {
                    Text = icon,
                    FontFamily = (FontFamily)Application.Current.Resources["Icons"],
                    FontSize = 28,
                    HorizontalAlignment = HorizontalAlignment.Center,
                },
                new TextBlock { Text = name, FontSize = 13, Margin = new Thickness(0, 8, 0, 2), HorizontalAlignment = HorizontalAlignment.Center },
                new TextBlock { Text = number.ToString(), FontSize = 11, Opacity = 0.6, HorizontalAlignment = HorizontalAlignment.Center },
            },
        };
        var button = new Button
        {
            Content = content,
            Width = 108,
            Height = 104,
            Padding = new Thickness(4),
            Style = (Style)Application.Current.Resources["Tile"],
        };
        System.Windows.Automation.AutomationProperties.SetName(button, name);
        button.Click += (_, _) => Run(run);
        _tools.Add((Key.D0 + number, button, run));
        _row.Children.Add(button);
    }

    private void OnKey(object sender, KeyEventArgs e)
    {
        var key = e.Key is >= Key.NumPad1 and <= Key.NumPad9 ? Key.D1 + (e.Key - Key.NumPad1) : e.Key;
        if (key == Key.Escape) Dismiss();
        else if (_tools.FirstOrDefault(t => t.Key == key) is { Run: { } run }) Run(run);
        else return;
        e.Handled = true;
    }

    private void Run(Action action)
    {
        Dismiss();
        action();
    }

    private void Dismiss()
    {
        if (!_closing) Close();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        _closing = true;
        base.OnClosing(e);
    }

    /// <summary>Abre centralizado no monitor onde o mouse está.</summary>
    public void Open()
    {
        Opacity = 0;
        Show();
        var hwnd = new WindowInteropHelper(this).Handle;
        if (Native.GetCursorPos(out var point) && Native.WorkAreaAt(point) is { } area)
        {
            // Duas vezes: ao mudar de monitor o tamanho em pixels muda com o DPI.
            for (var pass = 0; pass < 2; pass++)
            {
                Native.GetWindowRect(hwnd, out var r);
                Native.SetWindowPos(hwnd, IntPtr.Zero,
                    area.Left + (area.Width - (r.Right - r.Left)) / 2,
                    area.Top + (area.Height - (r.Bottom - r.Top)) * 2 / 5, 0, 0,
                    SWP_NOSIZE | Native.SWP_NOZORDER);
            }
        }
        Opacity = 1;
        Native.SetForegroundWindow(hwnd);
        Activate();
    }
}
