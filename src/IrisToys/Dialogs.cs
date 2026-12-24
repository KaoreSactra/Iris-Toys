using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace IrisToys;

/// <summary>Avisos e perguntas no tema do app (o MessageBox do Windows é sempre claro).</summary>
internal static class Dialogs
{
    public static void Show(string text, Window? owner = null) => Open(text, owner, "Entendi", null);

    /// <returns>Falso também quando a pessoa fecha a janela ou aperta Esc.</returns>
    public static bool Ask(string text, string confirm, Window? owner = null) => Open(text, owner, confirm, "Cancelar");

    private static bool Open(string text, Window? owner, string confirm, string? cancel)
    {
        var resources = Application.Current.Resources;
        var dialog = new Window
        {
            Title = "Iris Toys",
            Background = (Brush)resources["Panel"],
            Foreground = (Brush)resources["Text"],
            SizeToContent = SizeToContent.WidthAndHeight,
            ResizeMode = ResizeMode.NoResize,
            ShowInTaskbar = owner is null,
            Topmost = owner is null,
            WindowStartupLocation = owner is null ? WindowStartupLocation.CenterScreen : WindowStartupLocation.CenterOwner,
        };
        if (owner is not null) dialog.Owner = owner;
        WindowTheme.DarkTitle(dialog);

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        if (cancel is not null)
            buttons.Children.Add(new Button { Content = cancel, IsCancel = true, Margin = new Thickness(0, 0, 8, 0) });
        var accept = new Button
        {
            Content = confirm,
            IsDefault = true,
            IsCancel = cancel is null, // com um botão só, Esc também fecha
            Margin = new Thickness(0),
            Style = (Style)resources["Primary"],
        };
        accept.Click += (_, _) => dialog.DialogResult = true;
        buttons.Children.Add(accept);

        dialog.Content = new StackPanel
        {
            Margin = new Thickness(24, 22, 24, 20),
            MinWidth = 300,
            Children =
            {
                new TextBlock
                {
                    Text = text,
                    FontSize = 14,
                    MaxWidth = 440,
                    TextWrapping = TextWrapping.Wrap,
                    HorizontalAlignment = HorizontalAlignment.Left,
                    Margin = new Thickness(0, 0, 0, 22),
                },
                buttons,
            },
        };
        accept.Loaded += (_, _) => accept.Focus();
        return dialog.ShowDialog() == true;
    }
}
