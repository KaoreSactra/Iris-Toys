using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Shapes;

namespace IrisToys;

/// <summary>
/// Mede em pixels. Parado, o mouse mede até as bordas em volta; arrastar mede um retângulo.
/// Cada clique ou arraste fixa a medida na tela.
/// </summary>
public sealed class RulerWindow : CaptureWindow
{
    private enum Mode { Cross, Horizontal, Vertical }

    private readonly record struct Segment(double X1, double Y1, double X2, double Y2);

    /// <summary>Uma medida, em pixels da foto.</summary>
    private sealed record Measurement(string Text, Point Label, Segment[] Segments, Int32Rect? Box);

    private const int DragThreshold = 3;

    private static Mode _lastMode = Mode.Cross;
    private static int _tolerance = 30; // diferença máxima por canal (0 a 255)

    private readonly List<Measurement> _pinned = [];
    private readonly Canvas _drawing = new() { IsHitTestVisible = false };
    private readonly Loupe _loupe = new();
    private readonly TextBlock _position = Label(12, "#BFB6D6");
    private readonly TextBlock _status = Label(12);
    private readonly Border _card;
    private readonly Border _toolbar;
    private readonly Dictionary<Mode, Button> _modeButtons = [];
    private Mode _mode = _lastMode;
    private (int X, int Y)? _anchor;

    public RulerWindow(ScreenSnapshot snapshot) : base(snapshot)
    {
        _position.Margin = new Thickness(0, 8, 0, 0);
        _card = Card(new StackPanel { Children = { _loupe, _position } });
        _toolbar = BuildToolbar();
        Layer.Children.Add(_drawing);
        Layer.Children.Add(_card);
        Layer.Children.Add(_toolbar);

        MouseLeftButtonDown += (_, _) =>
        {
            _anchor = CursorPixel();
            CaptureMouse();
        };
        MouseLeftButtonUp += (_, _) => Pin();
        LostMouseCapture += (_, _) => _anchor = null;
        MouseWheel += (_, e) =>
        {
            _tolerance = Math.Clamp(_tolerance + Math.Sign(e.Delta) * 5, 0, 255);
            _status.Text = $"Tolerância {_tolerance}";
            Refresh();
        };
    }

    // ----- barra de cima -----

    private Border BuildToolbar()
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal };

        Button Add(string text, Action action)
        {
            var button = new Button
            {
                Content = text,
                Focusable = false,
                Cursor = Cursors.Hand,
                Margin = new Thickness(0, 0, 6, 0),
                Padding = new Thickness(14, 7, 14, 7),
                Style = (Style)Application.Current.Resources["DarkButton"],
            };
            button.Click += (_, _) => action();
            row.Children.Add(button);
            return button;
        }

        _modeButtons[Mode.Cross] = Add("✛  Cruz", () => SetMode(Mode.Cross));
        _modeButtons[Mode.Horizontal] = Add("↔  Horizontal", () => SetMode(Mode.Horizontal));
        _modeButtons[Mode.Vertical] = Add("↕  Vertical", () => SetMode(Mode.Vertical));
        Add("Limpar", Clear).ToolTip = "Delete";
        Add("✕", Close).ToolTip = "Fechar (Esc)";
        _status.VerticalAlignment = VerticalAlignment.Center;
        _status.Margin = new Thickness(8, 0, 0, 0);
        _status.Text = "Clique fixa · arraste mede uma área · 1 2 3 trocam o modo";
        row.Children.Add(_status);

        var card = Card(row);
        card.IsHitTestVisible = true;
        card.Cursor = Cursors.Arrow;
        return card;
    }

    private void SetMode(Mode mode)
    {
        _mode = _lastMode = mode;
        Refresh();
    }

    private void Clear()
    {
        _pinned.Clear();
        Refresh();
    }

    protected override void OnKey(Key key)
    {
        switch (key)
        {
            case Key.D1 or Key.NumPad1: SetMode(Mode.Cross); break;
            case Key.D2 or Key.NumPad2: SetMode(Mode.Horizontal); break;
            case Key.D3 or Key.NumPad3: SetMode(Mode.Vertical); break;
            case Key.Delete: Clear(); break;
            case Key.Back when _pinned.Count > 0:
                _pinned.RemoveAt(_pinned.Count - 1);
                Refresh();
                break;
            case Key.C when Keyboard.Modifiers.HasFlag(ModifierKeys.Control):
                Copy(_pinned.Count > 0
                    ? string.Join(Environment.NewLine, _pinned.Select(m => m.Text))
                    : Current().Text);
                break;
        }
    }

    // ----- medidas -----

    private Measurement Current()
    {
        var (x, y) = CursorPixel();
        if (_anchor is { } a && (Math.Abs(a.X - x) > DragThreshold || Math.Abs(a.Y - y) > DragThreshold))
        {
            var box = new Int32Rect(Math.Min(a.X, x), Math.Min(a.Y, y), Math.Abs(a.X - x) + 1, Math.Abs(a.Y - y) + 1);
            return new Measurement($"{box.Width} × {box.Height}",
                new Point(box.X + box.Width / 2d, box.Y + box.Height / 2d), [], box);
        }

        var segments = new List<Segment>();
        var sizes = new List<int>();
        if (_mode != Mode.Vertical)
        {
            var (left, right) = Edges(x, y, true);
            sizes.Add(right - left + 1);
            segments.Add(new(left, y + .5, right + 1, y + .5));
            segments.Add(new(left, y - 6, left, y + 7));
            segments.Add(new(right + 1, y - 6, right + 1, y + 7));
        }
        if (_mode != Mode.Horizontal)
        {
            var (top, bottom) = Edges(x, y, false);
            sizes.Add(bottom - top + 1);
            segments.Add(new(x + .5, top, x + .5, bottom + 1));
            segments.Add(new(x - 6, top, x + 7, top));
            segments.Add(new(x - 6, bottom + 1, x + 7, bottom + 1));
        }
        return new Measurement(string.Join(" × ", sizes), new Point(x, y - 22), [.. segments], null);
    }

    /// <summary>Anda nas duas direções enquanto a cor continua parecida com a do ponto.</summary>
    private (int From, int To) Edges(int x, int y, bool horizontal)
    {
        var origin = Snapshot.Pixel(x, y);
        var position = horizontal ? x : y;
        var limit = horizontal ? Snapshot.Width : Snapshot.Height;

        bool Similar(int at)
        {
            var color = horizontal ? Snapshot.Pixel(at, y) : Snapshot.Pixel(x, at);
            return Math.Abs((color >> 16) - (origin >> 16)) <= _tolerance
                   && Math.Abs((color >> 8 & 0xFF) - (origin >> 8 & 0xFF)) <= _tolerance
                   && Math.Abs((color & 0xFF) - (origin & 0xFF)) <= _tolerance;
        }

        int from = position, to = position;
        while (from > 0 && Similar(from - 1)) from--;
        while (to < limit - 1 && Similar(to + 1)) to++;
        return (from, to);
    }

    private void Pin()
    {
        if (_anchor is null) return;
        var measurement = Current();
        ReleaseMouseCapture();
        _pinned.Add(measurement);
        Copy(measurement.Text);
        Refresh();
    }

    private void Copy(string text) =>
        _status.Text = !ClipboardText.TryCopy(text) ? "Área de transferência ocupada"
            : text.Contains('\n') ? "Todas as medidas copiadas"
            : $"Copiado: {text}";

    // ----- desenho -----

    protected override void Refresh()
    {
        if (Layer.ActualWidth <= 0) return;

        foreach (var (mode, button) in _modeButtons)
            button.Background = Theme.Brush(mode == _mode ? "#6A45A0" : "#1D2150");

        _toolbar.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        Canvas.SetLeft(_toolbar, Math.Max(0, (Layer.ActualWidth - _toolbar.DesiredSize.Width) / 2));
        Canvas.SetTop(_toolbar, 16);

        _drawing.Children.Clear();
        foreach (var measurement in _pinned) Draw(measurement, "#C7A252");

        // Sobre a barra não faz sentido medir.
        var live = !_toolbar.IsMouseOver;
        _card.Visibility = live ? Visibility.Visible : Visibility.Hidden;
        if (!live) return;

        var (x, y) = CursorPixel();
        Draw(Current(), "#FF3DB4"); // magenta: aparece em fundo claro e escuro
        _loupe.Update(Snapshot, x, y);
        _position.Text = $"x {x}  y {y}\nsetas movem 1 px";
        PlaceNear(_card, x, y);
    }

    private void Draw(Measurement measurement, string color)
    {
        var brush = Theme.Brush(color);
        if (measurement.Box is { } box)
        {
            var rectangle = new Rectangle
            {
                Width = box.Width * Scale,
                Height = box.Height * Scale,
                Stroke = brush,
                StrokeThickness = 1.5,
                Fill = Theme.Brush("#306A45A0"),
            };
            Canvas.SetLeft(rectangle, box.X * Scale);
            Canvas.SetTop(rectangle, box.Y * Scale);
            _drawing.Children.Add(rectangle);
        }

        foreach (var s in measurement.Segments)
            _drawing.Children.Add(new Line
            {
                X1 = s.X1 * Scale,
                Y1 = s.Y1 * Scale,
                X2 = s.X2 * Scale,
                Y2 = s.Y2 * Scale,
                Stroke = brush,
                StrokeThickness = 1.5,
            });

        var text = Label(14, "#100E26");
        text.Text = $"{measurement.Text} px";
        text.FontWeight = FontWeights.Bold;
        var tag = Card(text);
        tag.Padding = new Thickness(10, 4, 10, 4);
        tag.Background = tag.BorderBrush = brush;
        tag.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        Canvas.SetLeft(tag, Math.Clamp(measurement.Label.X * Scale - tag.DesiredSize.Width / 2,
            0, Math.Max(0, Layer.ActualWidth - tag.DesiredSize.Width)));
        Canvas.SetTop(tag, Math.Clamp(measurement.Label.Y * Scale - tag.DesiredSize.Height / 2,
            0, Math.Max(0, Layer.ActualHeight - tag.DesiredSize.Height)));
        _drawing.Children.Add(tag);
    }
}
