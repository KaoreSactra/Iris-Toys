using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace IrisToys;

/// <summary>A cor escolhida: formatos para copiar, tons, combinações, histórico e paletas.</summary>
public partial class ColorWindow : Window
{
    private readonly ColorSettings _settings;
    private readonly Action _pick;
    private int _color;

    public ColorWindow(ColorSettings settings, Action pick)
    {
        _settings = settings;
        _pick = pick;
        InitializeComponent();
        WindowTheme.DarkTitle(this);
        _color = settings.History.FirstOrDefault(0x6A45A0);
        Select(_color);
        RefreshHistory();
        RefreshPalettes();
    }

    /// <summary>Chamado depois de o seletor escolher uma cor.</summary>
    public void ShowPicked(int rgb)
    {
        RefreshHistory();
        Select(rgb);
    }

    private void Select(int rgb)
    {
        _color = rgb;
        Status.Text = "";
        Swatch.Background = Theme.Brush(ColorText.Format(rgb, ColorFormat.Hex));
        SwatchText.Text = ColorText.Format(rgb, ColorFormat.Hex);
        // texto escuro em cor clara, claro em cor escura
        var light = (0.299 * (rgb >> 16 & 0xFF) + 0.587 * (rgb >> 8 & 0xFF) + 0.114 * (rgb & 0xFF)) > 150;
        SwatchText.Foreground = Theme.Brush(light ? "#100E26" : "#F5F1FB");

        FormatsPanel.Children.Clear();
        // O formato preferido vem primeiro.
        foreach (var format in Enum.GetValues<ColorFormat>().OrderBy(f => f != _settings.Format))
        {
            var text = ColorText.Format(rgb, format);
            var row = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
            var copy = new Button { Content = "Copiar", Margin = new Thickness(8, 0, 0, 0), Padding = new Thickness(12, 5, 12, 5) };
            copy.Click += (_, _) => Copy(text);
            DockPanel.SetDock(copy, Dock.Right);
            var name = new TextBlock
            {
                Text = format.ToString().ToUpperInvariant(),
                Width = 48,
                VerticalAlignment = VerticalAlignment.Center,
                Foreground = Theme.Brush("#5D5675"),
            };
            row.Children.Add(copy);
            row.Children.Add(name);
            row.Children.Add(new TextBox
            {
                Text = text,
                IsReadOnly = true,
                Padding = new Thickness(8, 5, 8, 5),
                BorderBrush = Theme.Brush("#D9CFE8"),
                FontFamily = new FontFamily("Cascadia Mono, Consolas"),
            });
            FormatsPanel.Children.Add(row);
        }

        ShadesPanel.Children.Clear();
        foreach (var shade in ColorText.Shades(rgb))
        {
            var button = ColorButton(shade);
            button.Width = double.NaN; // ocupa a faixa inteira
            button.Height = 52;
            button.Margin = new Thickness(0, 0, 4, 8);
            ShadesPanel.Children.Add(button);
        }

        HarmoniesPanel.Children.Clear();
        foreach (var (name, other) in ColorText.Harmonies(rgb))
            HarmoniesPanel.Children.Add(ColorButton(other, name));
    }

    private Button ColorButton(int rgb, string? caption = null)
    {
        var hex = ColorText.Format(rgb, ColorFormat.Hex);
        var button = new Button
        {
            Width = 44,
            Height = 44,
            Padding = new Thickness(0),
            Margin = new Thickness(0, 0, 8, 8),
            Background = Theme.Brush(hex),
            ToolTip = caption is null ? hex : $"{caption} · {hex}",
        };
        System.Windows.Automation.AutomationProperties.SetName(button, caption is null ? hex : $"{caption} {hex}");
        button.Click += (_, _) => Select(rgb);
        return button;
    }

    private void Copy(string text) =>
        Status.Text = ClipboardText.TryCopy(text)
            ? text.Contains('\n') ? "Paleta copiada." : $"Copiado: {text}"
            : "Área de transferência ocupada. Tente de novo.";

    private void Save()
    {
        if (!_settings.Save()) Status.Text = "Não consegui salvar em disco.";
    }

    private void Pick_Click(object sender, RoutedEventArgs e) => _pick();

    private void RefreshHistory()
    {
        HistoryPanel.Children.Clear();
        foreach (var rgb in _settings.History)
            HistoryPanel.Children.Add(ColorButton(rgb));
    }

    private void ClearHistory_Click(object sender, RoutedEventArgs e)
    {
        _settings.History.Clear();
        Save();
        RefreshHistory();
    }

    // ----- paletas -----

    private void NewPalette_Click(object sender, RoutedEventArgs e)
    {
        var name = PaletteName.Text.Trim();
        if (name.Length == 0) name = $"Paleta {_settings.Palettes.Count + 1}";
        _settings.Palettes.Insert(0, new Palette { Name = name, Colors = [_color] });
        PaletteName.Text = "";
        Save();
        RefreshPalettes();
    }

    private void RefreshPalettes()
    {
        PalettesPanel.Children.Clear();
        foreach (var palette in _settings.Palettes)
        {
            var colors = new WrapPanel();
            foreach (var rgb in palette.Colors)
            {
                var button = ColorButton(rgb);
                void Remove()
                {
                    palette.Colors.Remove(rgb);
                    Save();
                    RefreshPalettes();
                }
                button.MouseRightButtonUp += (_, _) => Remove();
                button.KeyDown += (_, args) =>
                {
                    if (args.Key == Key.Delete) Remove();
                };
                colors.Children.Add(button);
            }

            var actions = new WrapPanel();
            actions.Children.Add(ActionButton("Adicionar cor atual", () =>
            {
                if (palette.Colors.Contains(_color))
                {
                    Status.Text = "Essa cor já está na paleta.";
                    return;
                }
                palette.Colors.Add(_color);
                Save();
                RefreshPalettes();
            }));
            actions.Children.Add(ActionButton("Copiar como CSS", () => Copy(Css(palette))));
            actions.Children.Add(ActionButton("Excluir", () =>
            {
                var answer = MessageBox.Show(this, $"Excluir a paleta \"{palette.Name}\"?", "Iris Toys",
                    MessageBoxButton.YesNo, MessageBoxImage.Question);
                if (answer != MessageBoxResult.Yes) return;
                _settings.Palettes.Remove(palette);
                Save();
                RefreshPalettes();
            }));

            var body = new StackPanel
            {
                Children =
                {
                    new TextBlock { Text = palette.Name, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 0, 8) },
                    colors,
                    actions,
                },
            };
            PalettesPanel.Children.Add(new Border
            {
                Style = (Style)FindResource("Card"),
                MinHeight = 0,
                Margin = new Thickness(0, 0, 0, 12),
                Padding = new Thickness(16, 14, 16, 6),
                Child = body,
            });
        }
    }

    private static Button ActionButton(string text, Action action)
    {
        var button = new Button { Content = text, Padding = new Thickness(12, 5, 12, 5) };
        button.Click += (_, _) => action();
        return button;
    }

    private static string Css(Palette palette) =>
        string.Join("\n", palette.Colors.Select((rgb, i) => $"--cor-{i + 1}: {ColorText.Format(rgb, ColorFormat.Hex)};"));
}
