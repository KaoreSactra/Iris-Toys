using System.ComponentModel;
using System.Globalization;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace IrisToys;

/// <summary>Edita uma cópia das configurações; só vale depois de "Salvar e usar".</summary>
public partial class ZonesEditorWindow : Window
{
    private const double MinSize = 0.08;
    private const double Tolerance = 0.001;
    private const double GrabDistance = 10;
    private const double SnapDistance = 14;
    private const double HandleSize = 22;
    private const int MaxZones = 30;
    private const int MaxUndo = 100;

    [Flags]
    private enum Edge { None = 0, Left = 1, Top = 2, Right = 4, Bottom = 8, Move = 16 }

    /// <summary>Linha arrastável: zonas que terminam nela (Before) e que começam nela (After).</summary>
    private sealed record Divider(bool Vertical, List<Zone> Before, List<Zone> After);

    private sealed record History(Stack<List<Zone>> Undo, Stack<List<Zone>> Redo);

    private readonly Func<ZonesSettings, bool> _save;
    private readonly Dictionary<Layout, History> _history = [];
    private ZonesSettings _draft = new();
    private string _savedState = "";
    private Layout _layout = new();
    private int _selected;
    private bool _loading;

    // arraste em andamento
    private Divider? _divider;
    private Edge _edges;
    private Zone _origin = new();
    private Point _start;
    private List<Zone>? _before;

    public ZonesEditorWindow(ZonesSettings settings, Func<ZonesSettings, bool> save)
    {
        _save = save;
        InitializeComponent();
        WindowTheme.DarkTitle(this);

        // O quadro tem a proporção do monitor principal; as zonas valem na área sem a barra de tarefas.
        var area = SystemParameters.WorkArea;
        ScreenArea.Width = SystemParameters.PrimaryScreenWidth;
        ScreenArea.Height = SystemParameters.PrimaryScreenHeight;
        Preview.Margin = new Thickness(area.Left, area.Top, 0, 0);
        Height = Math.Min(Height, area.Height - 24);
        Preview.Width = area.Width;
        Preview.Height = area.Height;

        foreach (var box in new[] { XBox, YBox, WBox, HBox })
        {
            box.LostKeyboardFocus += (_, _) => ApplyField(box);
            box.KeyDown += (_, e) =>
            {
                if (e.Key == Key.Enter) ApplyField(box);
            };
        }
        PreviewKeyDown += Window_KeyDown;
        Reload(settings);
    }

    public void Reload(ZonesSettings settings)
    {
        _draft = Copy(settings);
        _draft.Active = settings.ActiveLayout.Name;
        _savedState = State();
        _history.Clear();
        _loading = true;
        GapSlider.Value = _draft.Gap;
        _loading = false;
        GapText.Text = $"{_draft.Gap} px";
        Status.Text = "";
        RefreshList(_draft.ActiveLayout);
    }

    /// <summary>Acompanha uma troca feita na bandeja, sem descartar edições em andamento.</summary>
    public void Follow(ZonesSettings settings)
    {
        if (State() == _savedState) Reload(settings);
    }

    private static ZonesSettings Copy(ZonesSettings source) => new()
    {
        Layouts = source.Layouts.Select(l => l.Clone(l.Name)).ToList(),
        Active = source.Active,
        Gap = source.Gap,
    };

    private string State() => JsonSerializer.Serialize(new { _draft.Layouts, _draft.Gap });

    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        if (State() == _savedState || ((App)Application.Current).TurningOff) return;
        e.Cancel = !Dialogs.Ask("Fechar sem salvar as mudanças?", "Fechar sem salvar", this);
    }

    // ----- layouts -----

    private void RefreshList(Layout select)
    {
        LayoutList.ItemsSource = null;
        LayoutList.ItemsSource = _draft.Layouts;
        LayoutList.SelectedItem = select;
        DeleteButton.IsEnabled = _draft.Layouts.Count > 1;
    }

    private void LayoutList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        // Atualizar a lista ao renomear não pode reiniciar o campo de nome.
        if (LayoutList.SelectedItem is not Layout layout || layout == _layout) return;
        _layout = layout;
        _selected = 0;
        _loading = true;
        NameBox.Text = layout.Name;
        _loading = false;
        Draw();
    }

    private void NameBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_loading) return;
        _layout.Name = NameBox.Text;
        LayoutList.Items.Refresh();
    }

    private void Gap_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_loading || GapText is null) return;
        _draft.Gap = (int)e.NewValue;
        GapText.Text = $"{_draft.Gap} px";
        Draw();
    }

    private void NewFocus_Click(object sender, RoutedEventArgs e) => Add(Templates.Focus());
    private void NewColumns_Click(object sender, RoutedEventArgs e) => Add(Templates.Columns());
    private void NewGrid_Click(object sender, RoutedEventArgs e) => Add(Templates.Grid());
    private void Duplicate_Click(object sender, RoutedEventArgs e) => Add(_layout.Clone(_layout.Name));

    private void Add(Layout layout)
    {
        var baseName = layout.Name;
        for (var n = 2; _draft.Layouts.Any(l => l.Name == layout.Name); n++)
            layout.Name = $"{baseName} {n}";
        _draft.Layouts.Add(layout);
        RefreshList(layout);
    }

    private void Delete_Click(object sender, RoutedEventArgs e)
    {
        if (_draft.Layouts.Count <= 1) return;
        if (!Dialogs.Ask($"Excluir o layout \"{_layout.Name}\"?", "Excluir", this)) return;

        var index = _draft.Layouts.IndexOf(_layout);
        _draft.Layouts.RemoveAt(index);
        RefreshList(_draft.Layouts[Math.Max(0, index - 1)]);
        Status.Text = "Salve para confirmar a exclusão.";
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        foreach (var layout in _draft.Layouts) layout.Name = layout.Name.Trim();
        LayoutList.Items.Refresh();
        var names = _draft.Layouts.Select(l => l.Name).ToList();
        if (names.Any(string.IsNullOrWhiteSpace) || names.Distinct().Count() != names.Count)
        {
            Status.Text = "Cada layout precisa de um nome diferente.";
            return;
        }

        _draft.Active = _layout.Name;
        if (_save(Copy(_draft)))
        {
            _savedState = State();
            Status.Text = "Salvo.";
        }
        else Status.Text = "Não foi salvo.";
    }

    // ----- desfazer -----

    private History Current
    {
        get
        {
            if (!_history.TryGetValue(_layout, out var history))
                _history[_layout] = history = new History(new(), new());
            return history;
        }
    }

    private static List<Zone> Snapshot(IEnumerable<Zone> zones) => zones.Select(z => z.Clone()).ToList();

    /// <summary>Guarda o estado anterior a uma mudança.</summary>
    private void Remember(List<Zone>? zones = null)
    {
        var history = Current;
        history.Undo.Push(zones ?? Snapshot(_layout.Zones));
        history.Redo.Clear();
        if (history.Undo.Count > MaxUndo)
        {
            var newest = history.Undo.Take(MaxUndo).Reverse().ToList();
            history.Undo.Clear();
            newest.ForEach(history.Undo.Push);
        }
    }

    private void Restore(Stack<List<Zone>> from, Stack<List<Zone>> to)
    {
        if (from.Count == 0) return;
        to.Push(Snapshot(_layout.Zones));
        _layout.Zones = from.Pop();
        _selected = Math.Min(_selected, _layout.Zones.Count - 1);
        Status.Text = "";
        Draw();
    }

    private void Undo_Click(object sender, RoutedEventArgs e) => Restore(Current.Undo, Current.Redo);
    private void Redo_Click(object sender, RoutedEventArgs e) => Restore(Current.Redo, Current.Undo);

    // ----- desenho -----

    private PixelRect Area => new(0, 0, (int)Preview.Width, (int)Preview.Height);

    private void Draw()
    {
        Preview.Children.Clear();
        foreach (var i in ZoneMath.DrawOrder(_layout))
        {
            var r = ZoneMath.ToPixels(_layout.Zones[i], Area, _draft.Gap);
            var selected = i == _selected;
            var box = new Border
            {
                Width = Math.Max(0, r.Width),
                Height = Math.Max(0, r.Height),
                CornerRadius = new CornerRadius(14),
                BorderThickness = new Thickness(2),
                BorderBrush = Theme.Brush("#B79AD9"),
                Background = Theme.Brush(selected ? "#E06A45A0" : "#D03D2466"),
                Child = new TextBlock
                {
                    Text = (i + 1).ToString(),
                    FontSize = 44,
                    Margin = new Thickness(18, 6, 18, 6),
                    Foreground = Theme.Brush("#F5F1FB"),
                    HorizontalAlignment = HorizontalAlignment.Left,
                    VerticalAlignment = VerticalAlignment.Top,
                },
            };
            Place(box, r.Left, r.Top);
        }

        // Contorno e alças da selecionada ficam por cima de tudo, mesmo se ela estiver atrás.
        var s = ZoneMath.ToPixels(_layout.Zones[_selected], Area, _draft.Gap);
        Place(new Rectangle
        {
            Width = Math.Max(0, s.Width),
            Height = Math.Max(0, s.Height),
            RadiusX = 14,
            RadiusY = 14,
            Stroke = Theme.Brush("#C7A252"),
            StrokeThickness = 5,
        }, s.Left, s.Top);
        foreach (var (_, point) in Handles(s))
        {
            Place(new Ellipse
            {
                Width = HandleSize,
                Height = HandleSize,
                Fill = Theme.Brush("#C7A252"),
                Stroke = Theme.Brush("#100E26"),
                StrokeThickness = 3,
            }, point.X - HandleSize / 2, point.Y - HandleSize / 2);
        }

        UndoButton.IsEnabled = Current.Undo.Count > 0;
        RedoButton.IsEnabled = Current.Redo.Count > 0;
        ShowFields();
    }

    private void Place(UIElement element, double x, double y)
    {
        Canvas.SetLeft(element, x);
        Canvas.SetTop(element, y);
        Preview.Children.Add(element);
    }

    private static IEnumerable<(Edge Edge, Point Point)> Handles(PixelRect r)
    {
        double midX = (r.Left + r.Right) / 2d, midY = (r.Top + r.Bottom) / 2d;
        yield return (Edge.Left | Edge.Top, new(r.Left, r.Top));
        yield return (Edge.Top, new(midX, r.Top));
        yield return (Edge.Right | Edge.Top, new(r.Right, r.Top));
        yield return (Edge.Right, new(r.Right, midY));
        yield return (Edge.Right | Edge.Bottom, new(r.Right, r.Bottom));
        yield return (Edge.Bottom, new(midX, r.Bottom));
        yield return (Edge.Left | Edge.Bottom, new(r.Left, r.Bottom));
        yield return (Edge.Left, new(r.Left, midY));
    }

    // ----- campos numéricos -----

    private void ShowFields()
    {
        var z = _layout.Zones[_selected];
        ZoneTitle.Text = $"Zona {_selected + 1}";
        static string Percent(double v) => (v * 100).ToString("0.#", CultureInfo.CurrentCulture);
        (XBox.Text, YBox.Text, WBox.Text, HBox.Text) = (Percent(z.X), Percent(z.Y), Percent(z.W), Percent(z.H));
    }

    private void ApplyField(TextBox box)
    {
        var zone = _layout.Zones[_selected];
        var field = (string)box.Tag;
        var old = field switch { "X" => zone.X, "Y" => zone.Y, "W" => zone.W, _ => zone.H };

        // Texto igual ao mostrado não é edição (evita arredondar a zona só por passar pelo campo).
        if (box.Text == (old * 100).ToString("0.#", CultureInfo.CurrentCulture)) return;
        if (!double.TryParse(box.Text.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var percent)
            || !double.IsFinite(percent))
        {
            ShowFields();
            return;
        }

        var value = percent / 100;
        Remember();
        switch (field)
        {
            case "X": zone.X = Math.Clamp(value, 0, 1 - zone.W); break;
            case "Y": zone.Y = Math.Clamp(value, 0, 1 - zone.H); break;
            case "W": zone.W = Math.Clamp(value, MinSize, 1 - zone.X); break;
            default: zone.H = Math.Clamp(value, MinSize, 1 - zone.Y); break;
        }
        Draw();
    }

    // ----- mouse -----

    private (Edge Edges, int Zone, Divider? Divider) HitTest(Point point)
    {
        var selected = ZoneMath.ToPixels(_layout.Zones[_selected], Area, _draft.Gap);
        foreach (var (edge, handle) in Handles(selected))
            if (Math.Abs(point.X - handle.X) <= HandleSize && Math.Abs(point.Y - handle.Y) <= HandleSize)
                return (edge, _selected, null);

        var index = ZoneMath.IndexAt(_layout, Area, (int)point.X, (int)point.Y);
        if (index < 0) return (Edge.None, -1, null);

        // Divisória só vale se a zona sob o mouse fizer parte dela.
        var zone = _layout.Zones[index];
        if (DividerAt(point) is { } divider && (divider.Before.Contains(zone) || divider.After.Contains(zone)))
            return (Edge.None, index, divider);
        return (Edge.Move, index, null);
    }

    private void Preview_MouseDown(object sender, MouseButtonEventArgs e)
    {
        Preview.Focus(); // aplica um campo numérico que estivesse em edição
        var point = e.GetPosition(Preview);
        var (edges, index, divider) = HitTest(point);
        if (index < 0) return;

        _edges = edges;
        _divider = divider;
        if (divider is null) _selected = index;
        _origin = _layout.Zones[_selected].Clone();
        _start = point;
        _before = Snapshot(_layout.Zones);
        Preview.CaptureMouse();
        Draw();
        e.Handled = true;
    }

    private void Preview_MouseMove(object sender, MouseEventArgs e)
    {
        var point = e.GetPosition(Preview);
        if (_before is null)
        {
            var (edges, _, divider) = HitTest(point);
            Preview.Cursor = divider is not null ? divider.Vertical ? Cursors.SizeWE : Cursors.SizeNS : CursorFor(edges);
            return;
        }

        if ((point - _start).Length < 3) return;
        if (_divider is not null) DragDivider(_divider, point);
        else DragZone(point);
        Draw();
    }

    private static Cursor CursorFor(Edge edges) => edges switch
    {
        Edge.Move => Cursors.SizeAll,
        Edge.Left or Edge.Right => Cursors.SizeWE,
        Edge.Top or Edge.Bottom => Cursors.SizeNS,
        Edge.Left | Edge.Top or Edge.Right | Edge.Bottom => Cursors.SizeNWSE,
        Edge.Right | Edge.Top or Edge.Left | Edge.Bottom => Cursors.SizeNESW,
        _ => Cursors.Arrow,
    };

    private void Preview_MouseUp(object sender, MouseButtonEventArgs e) => Preview.ReleaseMouseCapture();

    private void Preview_LostCapture(object sender, MouseEventArgs e)
    {
        // Só entra no histórico se o arraste mudou alguma coisa.
        if (_before is not null && JsonSerializer.Serialize(_before) != JsonSerializer.Serialize(_layout.Zones))
        {
            Remember(_before);
            _before = null;
            Draw();
        }
        _before = null;
        _divider = null;
    }

    /// <summary>Gruda nas bordas da tela, no meio e nas outras zonas; Alt solta.</summary>
    private double Snap(double value, bool horizontal)
    {
        var size = horizontal ? Preview.Width : Preview.Height;
        if (!Keyboard.Modifiers.HasFlag(ModifierKeys.Alt))
        {
            var lines = new List<double> { 0, 0.5, 1 };
            for (var i = 0; i < _layout.Zones.Count; i++)
            {
                if (i == _selected) continue;
                var z = _layout.Zones[i];
                lines.Add(Start(z, horizontal));
                lines.Add(End(z, horizontal));
            }
            var nearest = lines.MinBy(line => Math.Abs(line - value));
            if (Math.Abs(nearest - value) * size <= SnapDistance) return nearest;
        }
        return Math.Round(value * 200) / 200; // passos de 0,5%
    }

    private void DragZone(Point point)
    {
        var dx = (point.X - _start.X) / Preview.Width;
        var dy = (point.Y - _start.Y) / Preview.Height;
        var zone = _layout.Zones[_selected];

        if (_edges == Edge.Move)
        {
            zone.X = MovedStart(_origin.X + dx, _origin.W, true);
            zone.Y = MovedStart(_origin.Y + dy, _origin.H, false);
            return;
        }

        double left = _origin.X, top = _origin.Y, right = _origin.X + _origin.W, bottom = _origin.Y + _origin.H;
        if (_edges.HasFlag(Edge.Left)) left = Math.Clamp(Snap(left + dx, true), 0, right - Math.Min(MinSize, _origin.W));
        if (_edges.HasFlag(Edge.Right)) right = Math.Clamp(Snap(right + dx, true), left + Math.Min(MinSize, _origin.W), 1);
        if (_edges.HasFlag(Edge.Top)) top = Math.Clamp(Snap(top + dy, false), 0, bottom - Math.Min(MinSize, _origin.H));
        if (_edges.HasFlag(Edge.Bottom)) bottom = Math.Clamp(Snap(bottom + dy, false), top + Math.Min(MinSize, _origin.H), 1);
        (zone.X, zone.Y, zone.W, zone.H) = (left, top, right - left, bottom - top);
    }

    /// <summary>Ao mover, qualquer um dos dois lados pode grudar.</summary>
    private double MovedStart(double start, double size, bool horizontal)
    {
        var byStart = Snap(start, horizontal);
        var byEnd = Snap(start + size, horizontal) - size;
        var result = Math.Abs(byStart - start) <= Math.Abs(byEnd - start) ? byStart : byEnd;
        return Math.Clamp(result, 0, Math.Max(0, 1 - size));
    }

    private void DragDivider(Divider d, Point point)
    {
        var horizontal = d.Vertical; // linha vertical anda no eixo X
        var position = horizontal ? point.X / Preview.Width : point.Y / Preview.Height;
        var min = d.Before.Max(z => Start(z, horizontal)) + MinSize;
        var max = d.After.Min(z => End(z, horizontal)) - MinSize;
        if (min > max) return;
        position = Math.Clamp(Math.Round(position * 200) / 200, min, max);

        foreach (var z in d.Before)
        {
            if (horizontal) z.W = position - z.X;
            else z.H = position - z.Y;
        }
        foreach (var z in d.After)
        {
            var end = End(z, horizontal);
            if (horizontal) (z.X, z.W) = (position, end - position);
            else (z.Y, z.H) = (position, end - position);
        }
    }

    private static double Start(Zone z, bool horizontal) => horizontal ? z.X : z.Y;
    private static double End(Zone z, bool horizontal) => horizontal ? z.X + z.W : z.Y + z.H;

    private Divider? DividerAt(Point point)
    {
        // Folga maior quando o vão entre zonas é grande.
        var grab = GrabDistance + _draft.Gap / 2d;
        foreach (var vertical in new[] { true, false })
        {
            var size = vertical ? Preview.Width : Preview.Height;
            var along = vertical ? point.Y / Preview.Height : point.X / Preview.Width;
            var across = vertical ? point.X : point.Y;

            foreach (var zone in _layout.Zones)
            {
                var line = End(zone, vertical);
                if (line > 1 - Tolerance || Math.Abs(line * size - across) > grab) continue;
                if (along < Start(zone, !vertical) || along > End(zone, !vertical)) continue;

                // Junta todas as zonas que encostam no mesmo trecho contínuo da linha.
                var before = new List<Zone> { zone };
                var after = new List<Zone>();
                double from = Start(zone, !vertical), to = End(zone, !vertical);
                bool grew;
                do
                {
                    grew = false;
                    foreach (var other in _layout.Zones)
                    {
                        if (before.Contains(other) || after.Contains(other)) continue;
                        var ends = Math.Abs(End(other, vertical) - line) < Tolerance;
                        var starts = Math.Abs(Start(other, vertical) - line) < Tolerance;
                        if (!ends && !starts) continue;
                        if (Start(other, !vertical) >= to - Tolerance || End(other, !vertical) <= from + Tolerance) continue;

                        (ends ? before : after).Add(other);
                        from = Math.Min(from, Start(other, !vertical));
                        to = Math.Max(to, End(other, !vertical));
                        grew = true;
                    }
                } while (grew);

                if (after.Count > 0) return new Divider(vertical, before, after);
            }
        }
        return null;
    }

    // ----- teclado -----

    private void Window_KeyDown(object sender, KeyEventArgs e)
    {
        // Dentro de um campo de texto, Ctrl+Z é o desfazer do próprio campo.
        if (Keyboard.FocusedElement is TextBox || !Keyboard.Modifiers.HasFlag(ModifierKeys.Control)) return;
        switch (e.Key)
        {
            case Key.Z: Restore(Current.Undo, Current.Redo); break;
            case Key.Y: Restore(Current.Redo, Current.Undo); break;
            case Key.D: DuplicateZone(); break;
            default: return;
        }
        e.Handled = true;
    }

    private void Preview_KeyDown(object sender, KeyEventArgs e)
    {
        var shift = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift);
        var step = shift ? 0.05 : 0.005;
        switch (e.Key)
        {
            case Key.Left: Nudge(-step, 0); break;
            case Key.Right: Nudge(step, 0); break;
            case Key.Up: Nudge(0, -step); break;
            case Key.Down: Nudge(0, step); break;
            case Key.Delete: DeleteZone(); break;
            case Key.Tab:
                var count = _layout.Zones.Count;
                _selected = (_selected + (shift ? count - 1 : 1)) % count;
                Draw();
                break;
            default: return;
        }
        e.Handled = true;
    }

    private void Nudge(double dx, double dy)
    {
        var zone = _layout.Zones[_selected];
        var x = Math.Clamp(zone.X + dx, 0, Math.Max(0, 1 - zone.W));
        var y = Math.Clamp(zone.Y + dy, 0, Math.Max(0, 1 - zone.H));
        if (x == zone.X && y == zone.Y) return;
        Remember();
        (zone.X, zone.Y) = (x, y);
        Draw();
    }

    // ----- botões das zonas -----

    private bool CanAddZone()
    {
        if (_layout.Zones.Count < MaxZones) return true;
        Status.Text = $"Máximo de {MaxZones} zonas.";
        return false;
    }

    private void Insert(Zone zone, int index)
    {
        Remember();
        _layout.Zones.Insert(index, zone);
        _selected = index;
        Status.Text = "";
        Draw();
    }

    private void AddZone_Click(object sender, RoutedEventArgs e)
    {
        if (!CanAddZone()) return;
        var zone = new Zone(0.3, 0.25, 0.4, 0.5);
        // Desloca se já houver uma exatamente no mesmo lugar.
        while (zone.X < 0.55 && _layout.Zones.Any(z => Math.Abs(z.X - zone.X) < Tolerance && Math.Abs(z.Y - zone.Y) < Tolerance))
            (zone.X, zone.Y) = (zone.X + 0.03, zone.Y + 0.03);
        Insert(zone, _layout.Zones.Count);
        Preview.Focus();
    }

    private void DuplicateZone_Click(object sender, RoutedEventArgs e) => DuplicateZone();

    private void DuplicateZone()
    {
        if (!CanAddZone()) return;
        var copy = _layout.Zones[_selected].Clone();
        copy.X = Math.Min(copy.X + 0.03, Math.Max(0, 1 - copy.W));
        copy.Y = Math.Min(copy.Y + 0.03, Math.Max(0, 1 - copy.H));
        Insert(copy, _layout.Zones.Count);
        Preview.Focus();
    }

    private void DeleteZone_Click(object sender, RoutedEventArgs e) => DeleteZone();

    private void DeleteZone()
    {
        if (_layout.Zones.Count <= 1)
        {
            Status.Text = "O layout precisa de pelo menos uma zona.";
            return;
        }
        Remember();
        _layout.Zones.RemoveAt(_selected);
        _selected = Math.Max(0, _selected - 1);
        Status.Text = "";
        Draw();
    }

    private void SplitColumns_Click(object sender, RoutedEventArgs e) => Split(true);
    private void SplitRows_Click(object sender, RoutedEventArgs e) => Split(false);

    private void Split(bool columns)
    {
        var zone = _layout.Zones[_selected];
        var size = columns ? zone.W : zone.H;
        if (size / 2 < MinSize)
        {
            Status.Text = "Zona pequena demais para dividir.";
            return;
        }
        if (!CanAddZone()) return;

        Remember();
        var half = zone.Clone();
        if (columns)
        {
            zone.W = size / 2;
            (half.X, half.W) = (zone.X + zone.W, size - zone.W);
        }
        else
        {
            zone.H = size / 2;
            (half.Y, half.H) = (zone.Y + zone.H, size - zone.H);
        }
        _layout.Zones.Insert(_selected + 1, half);
        Status.Text = "";
        Draw();
    }

    private void Merge_Click(object sender, RoutedEventArgs e)
    {
        static bool Same(double a, double b) => Math.Abs(a - b) < Tolerance;

        var zone = _layout.Zones[_selected];
        foreach (var other in _layout.Zones)
        {
            if (other == zone) continue;
            var sideBySide = Same(zone.Y, other.Y) && Same(zone.H, other.H)
                             && (Same(zone.X + zone.W, other.X) || Same(other.X + other.W, zone.X));
            var stacked = Same(zone.X, other.X) && Same(zone.W, other.W)
                          && (Same(zone.Y + zone.H, other.Y) || Same(other.Y + other.H, zone.Y));
            if (!sideBySide && !stacked) continue;

            Remember();
            if (sideBySide) (zone.X, zone.W) = (Math.Min(zone.X, other.X), zone.W + other.W);
            else (zone.Y, zone.H) = (Math.Min(zone.Y, other.Y), zone.H + other.H);
            _layout.Zones.Remove(other);
            _selected = _layout.Zones.IndexOf(zone);
            Status.Text = "";
            Draw();
            return;
        }
        Status.Text = "Nenhuma vizinha tem o lado do mesmo tamanho.";
    }
}
