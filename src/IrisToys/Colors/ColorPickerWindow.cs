using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace IrisToys;

/// <summary>Lupa que segue o mouse; o clique escolhe a cor do pixel.</summary>
public sealed class ColorPickerWindow : CaptureWindow
{
    private readonly ColorSettings _settings;
    private readonly Loupe _loupe = new();
    private readonly Border _swatch = new() { Height = 10, CornerRadius = new CornerRadius(5), Margin = new Thickness(0, 12, 0, 8) };
    private readonly TextBlock _main = Label(22);
    private readonly TextBlock _others = Label(11, "#BFB6D6");
    private readonly Border _card;

    /// <summary>Disparado depois de a lupa fechar com uma cor escolhida.</summary>
    public event Action<int>? Picked;

    public ColorPickerWindow(ScreenSnapshot snapshot, ColorSettings settings) : base(snapshot)
    {
        _settings = settings;

        _main.HorizontalAlignment = _others.HorizontalAlignment = HorizontalAlignment.Center;
        _others.TextAlignment = TextAlignment.Center;
        var hint = Label(11, "#C7A252");
        hint.Text = "clique escolhe · Esc sai";
        hint.HorizontalAlignment = HorizontalAlignment.Center;
        hint.Margin = new Thickness(0, 8, 0, 0);
        _card = Card(new StackPanel { Width = 200, Children = { _loupe, _swatch, _main, _others, hint } });
        Layer.Children.Add(_card);

        MouseLeftButtonUp += (_, _) => Pick();
    }

    private int ColorAtCursor()
    {
        var (x, y) = CursorPixel();
        return Snapshot.Pixel(x, y);
    }

    protected override void Refresh()
    {
        if (Layer.ActualWidth <= 0) return;
        var (x, y) = CursorPixel();

        _loupe.Update(Snapshot, x, y);

        var rgb = Snapshot.Pixel(x, y);
        _swatch.Background = Theme.Brush(ColorText.Format(rgb, ColorFormat.Hex));
        _main.Text = ColorText.Format(rgb, _settings.Format);
        _others.Text = string.Join("\n", Enum.GetValues<ColorFormat>()
            .Where(f => f != _settings.Format)
            .Select(f => ColorText.Format(rgb, f)));
        PlaceNear(_card, x, y);
    }

    private void Pick()
    {
        var rgb = ColorAtCursor();
        _settings.Remember(rgb);
        Close();
        Dispatcher.BeginInvoke(() => Picked?.Invoke(rgb));
    }

    protected override void OnKey(Key key)
    {
        if (key == Key.Enter) Pick();
    }
}
