using System.Windows;
using System.Windows.Controls;

namespace IrisToys;

/// <summary>Central do app: um cartão por ferramenta.</summary>
public partial class HubWindow : Window
{
    private readonly App _app;

    public HubWindow(App app)
    {
        _app = app;
        InitializeComponent();
        WindowTheme.DarkTitle(this);
        Activated += (_, _) => Refresh(); // o estado pode ter mudado pela bandeja ou por atalho
        Refresh();
    }

    public void Refresh()
    {
        static string Hint(string? shortcut, string fallback) =>
            shortcut is null ? fallback : $"Atalho: {shortcut}";

        QuickHint.Text = Hint(_app.QuickShortcut, "Suas ferramentas do dia a dia.");
        ColorHint.Text = Hint(_app.PickerShortcut, "Copie qualquer cor da tela.");
        RulerHint.Text = Hint(_app.RulerShortcut, "Meça qualquer coisa na tela.");
        RenameHint.Text = Hint(_app.RenameShortcut, "Renomeie vários de uma vez.");
        if (ExplorerOn.IsEnabled) ExplorerOn.IsChecked = ExplorerMenu.Enabled;
        ZonesOn.IsChecked = !_app.ZonesPaused;
        Startup.IsChecked = App.StartsWithWindows();
        RefreshUpdate();

        LayoutChips.Children.Clear();
        foreach (var layout in _app.Zones.Layouts)
        {
            var name = layout.Name;
            var active = name == _app.Zones.ActiveLayout.Name;
            var chip = new Button
            {
                Content = new TextBlock { Text = name },
                Padding = new Thickness(12, 5, 12, 5),
                Margin = new Thickness(0, 0, 6, 6),
            };
            if (active) chip.Style = (Style)FindResource("Primary");
            chip.Margin = new Thickness(0, 0, 6, 6);
            chip.Click += (_, _) =>
            {
                _app.UseLayout(name);
                Refresh();
            };
            LayoutChips.Children.Add(chip);
        }

        RecentColors.Children.Clear();
        foreach (var rgb in _app.Colors.History.Take(12))
        {
            var text = ColorText.Format(rgb, _app.Colors.Format);
            var swatch = new Button
            {
                Width = 34,
                Height = 34,
                Padding = new Thickness(0),
                Margin = new Thickness(0, 0, 6, 6),
                Background = Theme.Brush(ColorText.Format(rgb, ColorFormat.Hex)),
                ToolTip = $"Copiar {text}",
            };
            System.Windows.Automation.AutomationProperties.SetName(swatch, $"Copiar {text}");
            swatch.Click += (_, _) =>
                ColorStatus.Text = ClipboardText.TryCopy(text) ? $"Copiado: {text}" : "Área de transferência ocupada.";
            RecentColors.Children.Add(swatch);
        }
    }

    public void RefreshUpdate()
    {
        UpdateText.Text = _app.UpdateStatus;
        UpdateButton.Content = _app.UpdateAction;
        UpdateButton.IsEnabled = _app.CanUpdate;
    }

    // As ferramentas de tela fecham a central para ela não sair na foto.
    private void Pick_Click(object sender, RoutedEventArgs e)
    {
        Close();
        _app.PickColor();
    }

    private void Measure_Click(object sender, RoutedEventArgs e)
    {
        Close();
        _app.MeasureScreen();
    }

    private void Quick_Click(object sender, RoutedEventArgs e) => _app.ShowQuickBar();
    private void Palettes_Click(object sender, RoutedEventArgs e) => _app.ShowColors();
    private void EditZones_Click(object sender, RoutedEventArgs e) => _app.OpenEditor();
    private void Rename_Click(object sender, RoutedEventArgs e) => _app.RenameFiles([]);

    private async void ExplorerOn_Click(object sender, RoutedEventArgs e)
    {
        ExplorerOn.IsEnabled = false; // registrar o pacote leva alguns segundos
        var notice = ExplorerOn.IsChecked == true ? await ExplorerMenu.EnableAsync() : await ExplorerMenu.DisableAsync();
        ExplorerOn.IsEnabled = true;
        ExplorerOn.IsChecked = ExplorerMenu.Enabled;
        if (notice is not null) MessageBox.Show(notice, "Iris Toys");
    }

    private void ZonesOn_Click(object sender, RoutedEventArgs e) => _app.ZonesPaused = ZonesOn.IsChecked != true;
    private void Update_Click(object sender, RoutedEventArgs e) => _app.RunUpdate();
    private void Startup_Click(object sender, RoutedEventArgs e) => App.SetStartWithWindows(Startup.IsChecked == true);
}
