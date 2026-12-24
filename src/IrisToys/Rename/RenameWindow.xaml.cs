using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Microsoft.Win32;

namespace IrisToys;

/// <summary>Uma linha da prévia.</summary>
public sealed class RenameRow(string path, bool isFolder) : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    public string Path { get; } = path;
    public bool IsFolder { get; } = isFolder;
    public bool Include { get; set; } = true;
    public string OldName { get; } = System.IO.Path.GetFileName(path);
    public string NewName { get; private set; } = System.IO.Path.GetFileName(path);
    public string? Error { get; private set; }

    public string Icon => IsFolder ? "\uE8B7" : "\uE8A5";
    public bool Changes => NewName != OldName;
    public Visibility ChangeVisibility => Changes ? Visibility.Visible : Visibility.Hidden;
    public Visibility ErrorVisibility => Error is null ? Visibility.Collapsed : Visibility.Visible;

    internal void Show(RenameResult result)
    {
        if (NewName == result.NewName && Error == result.Error) return;
        NewName = result.NewName;
        Error = result.Error;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(null)); // null: tudo mudou
    }
}

/// <summary>Iris Rename: regras à esquerda, prévia à direita.</summary>
public partial class RenameWindow : Window
{
    private const int MaxItems = 20_000;

    private readonly DispatcherTimer _previewDelay = new() { Interval = TimeSpan.FromMilliseconds(120) };
    private List<string> _inputs = [];
    private List<RenameRow> _rows = [];
    private int _loadVersion;
    private int _previewVersion;
    private string? _notice; // resultado da última ação, até a próxima mudança

    public RenameWindow()
    {
        InitializeComponent();
        WindowTheme.DarkTitle(this);
        _previewDelay.Tick += async (_, _) =>
        {
            _previewDelay.Stop();
            await Preview();
        };
        Closed += (_, _) => _previewDelay.Stop();
        Loaded += (_, _) => SearchBox.Focus();
        UpdateUndo();
    }

    /// <summary>Renomeando agora: fechar no meio deixaria a lista pela metade.</summary>
    internal bool Busy { get; private set; }

    /// <summary>Troca a lista pela seleção que veio do Explorer.</summary>
    internal async void Open(IReadOnlyList<string> paths)
    {
        if (Busy) return;
        _notice = null;
        _inputs = [];
        _rows = []; // seleção nova: nada começa desmarcado
        await Add(paths);
    }

    private async Task Add(IEnumerable<string> paths)
    {
        _inputs = _inputs
            .Concat(paths.Select(Path.TrimEndingDirectorySeparator))
            .Where(p => Path.IsPathFullyQualified(p) && Path.GetDirectoryName(p) is not null && Path.Exists(p)) // sem raiz de disco
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        await LoadRows();
    }

    private async Task LoadRows()
    {
        var version = ++_loadVersion;
        var inputs = _inputs;
        var contents = ContentsToggle.IsChecked == true;
        var files = FilesToggle.IsChecked == true;
        var folders = FoldersToggle.IsChecked == true;

        var excluded = _rows.Where(r => !r.Include).Select(r => r.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var (rows, truncated) = await Task.Run(() => ListItems(inputs, contents, files, folders));
        if (version != _loadVersion) return;

        foreach (var row in rows) row.Include = !excluded.Contains(row.Path);
        _rows = rows;
        RowsList.ItemsSource = rows;
        EmptyHint.Visibility = rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        if (truncated) _notice = $"Lista limitada aos primeiros {MaxItems} itens.";
        await Preview();
    }

    private static (List<RenameRow> Rows, bool Truncated) ListItems(
        List<string> inputs, bool contents, bool files, bool folders)
    {
        var options = new EnumerationOptions
        {
            RecurseSubdirectories = true,
            IgnoreInaccessible = true,
            AttributesToSkip = FileAttributes.System | FileAttributes.ReparsePoint, // atalhos de pasta podem dar volta
        };
        var rows = new Dictionary<string, RenameRow>(StringComparer.OrdinalIgnoreCase);
        var truncated = false;

        foreach (var input in inputs)
        {
            var isFolder = Directory.Exists(input);
            if (!TryAdd(input, isFolder)) break;
            if (!isFolder || !contents) continue;
            try
            {
                foreach (var entry in new DirectoryInfo(input).EnumerateFileSystemInfos("*", options))
                    if (!TryAdd(entry.FullName, entry is DirectoryInfo)) break;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // A pasta sumiu no meio da leitura.
            }
            if (truncated) break;
        }

        var sorted = rows.Values.ToList();
        sorted.Sort((a, b) => StrCmpLogicalW(a.Path, b.Path)); // "foto 2" antes de "foto 10", como no Explorer
        return (sorted, truncated);

        bool TryAdd(string path, bool isFolder)
        {
            if (isFolder ? !folders : !files) return true;
            if (rows.Count >= MaxItems)
            {
                truncated = true;
                return false;
            }
            rows.TryAdd(path, new RenameRow(path, isFolder));
            return true;
        }
    }

    [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)]
    private static extern int StrCmpLogicalW(string a, string b);

    // ----- prévia -----

    private RenameRules ReadRules() => new(
        SearchBox.Text, ReplaceBox.Text,
        RegexToggle.IsChecked == true, CaseToggle.IsChecked == true, AllToggle.IsChecked == true,
        (RenamePart)PartBox.SelectedIndex, (RenameCase)LettersBox.SelectedIndex);

    /// <returns>Falso quando a regra é inválida ou outra prévia mais nova começou.</returns>
    private async Task<bool> Preview()
    {
        var version = ++_previewVersion;
        var rows = _rows;
        var rules = ReadRules();
        var items = rows.Select(r => new RenameItem(r.Path, r.IsFolder, r.Include)).ToArray();

        RenameResult[] results;
        try
        {
            results = await Task.Run(() => RenamePlanner.Plan(items, rules));
        }
        catch (Exception e) when (e is ArgumentException or RegexMatchTimeoutException)
        {
            if (version != _previewVersion) return false;
            foreach (var row in rows) row.Show(new RenameResult(row.OldName, null));
            ApplyButton.IsEnabled = false;
            Status.Text = e is RegexMatchTimeoutException
                ? "Essa expressão regular demora demais. Simplifique."
                : $"Expressão regular inválida: {e.Message}";
            return false;
        }
        if (version != _previewVersion) return false;

        for (var i = 0; i < rows.Count; i++) rows[i].Show(results[i]);
        ShowSummary();
        return true;
    }

    private void ShowSummary()
    {
        var changes = _rows.Count(r => r.Changes);
        var errors = _rows.Count(r => r.Error is not null);
        ApplyButton.IsEnabled = !Busy && changes > 0 && errors == 0;
        ApplyButton.Content = changes > 0 ? $"Renomear {changes}" : "Renomear";
        Status.Text = errors > 0
            ? $"{errors} com problema. Ajuste a regra ou desmarque esses itens."
            : _notice ?? (_rows.Count == 0 ? "" : $"{changes} de {_rows.Count} vão mudar.");
    }

    private void Rules_Changed(object sender, RoutedEventArgs e)
    {
        if (!IsInitialized) return; // os controles disparam enquanto a janela é montada
        if (sender is ListBox { SelectedIndex: < 0 } choice)
        {
            choice.SelectedIndex = 0; // Ctrl+clique desmarca; sempre há uma opção valendo
            return;
        }
        _notice = null;
        ApplyButton.IsEnabled = false; // até a prévia alcançar a regra nova
        _previewDelay.Stop();
        _previewDelay.Start();
    }

    /// <summary>Insere {n}, {n:001} ou {data} onde está o cursor.</summary>
    private void Token_Click(object sender, RoutedEventArgs e)
    {
        var token = (string)((Button)sender).Content;
        var start = ReplaceBox.SelectionStart;
        ReplaceBox.SelectedText = token;
        ReplaceBox.Select(start + token.Length, 0);
        ReplaceBox.Focus();
    }

    private async void Source_Changed(object sender, RoutedEventArgs e)
    {
        _notice = null;
        ApplyButton.IsEnabled = false;
        await LoadRows();
    }

    // ----- ações -----

    private async void Apply_Click(object sender, RoutedEventArgs e)
    {
        if (Busy) return;
        SetBusy(true);
        try
        {
            // Refaz a conta agora: a pasta pode ter mudado desde a prévia.
            if (!await Preview() || _rows.Any(r => r.Error is not null)) return;
            var changes = _rows.Where(r => r.Changes).Select(r => (r.Path, r.NewName)).ToList();
            if (changes.Count == 0) return;

            var inputs = _inputs;
            await Task.Run(() => RenameEngine.Apply(changes, inputs));

            var names = changes.ToDictionary(c => c.Path, c => c.NewName, StringComparer.OrdinalIgnoreCase);
            _inputs = inputs.Select(p => PathAfter(p, names)).ToList();
            SearchBox.Text = "";
            ReplaceBox.Text = "";
            LettersBox.SelectedIndex = 0;
            _previewDelay.Stop();
            _notice = $"{changes.Count} renomeado(s).";
            await LoadRows();
        }
        catch (IOException error)
        {
            Dialogs.Show(error.Message, this);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async void Undo_Click(object sender, RoutedEventArgs e)
    {
        if (Busy || RenameEngine.Last is null) return;
        SetBusy(true);
        try
        {
            var batch = await Task.Run(RenameEngine.Undo);
            _inputs = [.. batch.Inputs];
            _notice = $"{batch.Count} voltaram ao nome anterior.";
            await LoadRows();
        }
        catch (IOException error)
        {
            Dialogs.Show(error.Message, this);
        }
        finally
        {
            SetBusy(false);
        }
    }

    /// <summary>Caminho novo de um item, contando as pastas acima dele que também mudaram.</summary>
    private static string PathAfter(string path, Dictionary<string, string> names)
    {
        if (Path.GetDirectoryName(path) is not { } parent) return path;
        return Path.Combine(PathAfter(parent, names), names.GetValueOrDefault(path) ?? Path.GetFileName(path));
    }

    private void SetBusy(bool busy)
    {
        Busy = busy;
        RulesPanel.IsEnabled = SourcePanel.IsEnabled = RowsList.IsEnabled = !busy;
        UpdateUndo();
        if (busy) ApplyButton.IsEnabled = false;
        else ShowSummary();
    }

    private void UpdateUndo() => UndoButton.IsEnabled = !Busy && RenameEngine.Last is not null;

    protected override void OnClosing(CancelEventArgs e)
    {
        e.Cancel = Busy;
        base.OnClosing(e);
    }

    // ----- origem dos arquivos -----

    private async void AddFiles_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Multiselect = true, Title = "Arquivos para renomear", DereferenceLinks = false };
        if (dialog.ShowDialog(this) == true) await Add(dialog.FileNames);
    }

    private async void AddFolders_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog { Multiselect = true, Title = "Pastas para renomear" };
        if (dialog.ShowDialog(this) == true) await Add(dialog.FolderNames);
    }

    private async void Clear_Click(object sender, RoutedEventArgs e)
    {
        _notice = null;
        _inputs = [];
        await LoadRows();
    }

    private void Files_DragOver(object sender, DragEventArgs e)
    {
        e.Effects = !Busy && e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private async void Files_Drop(object sender, DragEventArgs e)
    {
        if (Busy || e.Data.GetData(DataFormats.FileDrop) is not string[] paths) return;
        _notice = null;
        await Add(paths);
    }
}
