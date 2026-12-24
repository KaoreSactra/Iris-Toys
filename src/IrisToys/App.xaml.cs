using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using Microsoft.Win32;
using Forms = System.Windows.Forms;

namespace IrisToys;

public partial class App : Application
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string RunName = "IrisToys";

    private Mutex? _mutex;
    private EventWaitHandle? _openRequest;
    private ZonesSettings _settings = new();
    private DragWatcher? _watcher;
    private Forms.NotifyIcon? _tray;
    private ZonesEditorWindow? _editor;
    private bool _warnedRefused;
    private Hotkeys? _hotkeys;
    private ColorSettings _colors = new();
    private CaptureWindow? _capture;
    private ColorWindow? _colorWindow;
    private bool _capturing;
    private bool _pickerHotkey;
    private bool _rulerHotkey;
    private bool _quickHotkey;
    private HubWindow? _hub;
    private QuickBar? _quick;
    private RenameWindow? _rename;
    private ExplorerMenu? _explorerMenu;
    private bool _renameHotkey;
    private Update? _update;
    private bool _updating;
    private DispatcherTimer? _updateTimer;

    // ----- o que a central e o seletor rápido usam -----

    internal ZonesSettings Zones => _settings;
    internal ColorSettings Colors => _colors;
    internal string? QuickShortcut => _quickHotkey ? "Win+Shift+I" : null;
    internal string? PickerShortcut => _pickerHotkey ? "Win+Shift+C" : null;
    internal string? RulerShortcut => _rulerHotkey ? "Win+Ctrl+Shift+M" : null;
    internal string? RenameShortcut => _renameHotkey ? "Win+Ctrl+Shift+R" : null;

    internal bool ZonesPaused
    {
        get => _watcher!.Paused;
        set => _watcher!.Paused = value;
    }

    internal void UseLayout(string name)
    {
        _settings.Active = name;
        TrySave();
        _editor?.Follow(_settings);
    }

    internal void ShowHub()
    {
        if (_hub is null)
        {
            _hub = new HubWindow(this);
            _hub.Closed += (_, _) => _hub = null;
        }
        _hub.Show();
        if (_hub.WindowState == WindowState.Minimized) _hub.WindowState = WindowState.Normal;
        _hub.Activate();
    }

    internal void ShowQuickBar()
    {
        if (_quick is not null || _capturing || _capture is not null) return;
        var previous = ExplorerSelection.GetForegroundWindow(); // a barra toma o foco do Explorer
        _quick = new QuickBar(
        [
            ("\uEF3C", "Cor", PickColor),
            ("\uED5E", "Régua", MeasureScreen),
            ("\uF0E2", "Zonas", OpenEditor),
            ("\uE8AC", "Renomear", () => RenameFiles(ExplorerSelection.From(previous))),
            ("\uE80F", "Central", ShowHub),
        ]);
        _quick.Closed += (_, _) => _quick = null;
        _quick.Open();
    }

    // ----- atualização pelos releases do GitHub -----

    internal string UpdateStatus { get; private set; } = $"Versão {Updater.Current}";
    internal string UpdateAction => _update is null ? "Procurar atualização" : $"Atualizar para {_update.Version}";
    internal bool CanUpdate => Updater.CanInstall && !_updating;

    /// <summary>Procura uma versão nova; se já achou uma, baixa, instala e reabre o app.</summary>
    internal async void RunUpdate()
    {
        if (!CanUpdate) return;
        if (_update is null) await CheckUpdate(silent: false);
        else await InstallUpdate(_update);
    }

    private async Task CheckUpdate(bool silent)
    {
        if (!CanUpdate) return;
        _updating = true;
        if (!silent) SetUpdateStatus("Procurando atualização…");
        try
        {
            var known = _update?.Version;
            _update = await Updater.CheckAsync();
            _updating = false;
            SetUpdateStatus(_update is null
                ? $"Versão {Updater.Current} (a mais recente)"
                : $"Versão {Updater.Current} · {_update.Version} disponível");
            if (silent && _update is not null && _update.Version != known)
                _tray?.ShowBalloonTip(6000, "Iris Toys",
                    $"Versão {_update.Version} disponível. Atualize pela central ou pelo menu da bandeja.",
                    Forms.ToolTipIcon.Info);
        }
        catch (Exception e)
        {
            _updating = false;
            // Sem internet na checagem automática não é motivo para incomodar.
            if (!silent) UpdateFailed("Não consegui procurar atualização.", e);
        }
    }

    private async Task InstallUpdate(Update update)
    {
        if (WorkBlocksUpdate()) return;
        _updating = true;
        SetUpdateStatus($"Baixando a versão {update.Version}…");
        try
        {
            var file = await Updater.DownloadAsync(update);
            if (WorkBlocksUpdate()) // aberto durante o download
            {
                _updating = false;
                SetUpdateStatus($"Versão {Updater.Current} · {update.Version} disponível");
                return;
            }
            Updater.StartInstall(file);
            Shutdown();
        }
        catch (Exception e)
        {
            _updating = false;
            UpdateFailed("Não consegui baixar a atualização.", e);
        }
    }

    private bool WorkBlocksUpdate()
    {
        if (RenameInProgress()) return true;
        if (_editor is null) return false;
        Dialogs.Show("Salve e feche o editor de layouts antes de atualizar.");
        return true;
    }

    private void UpdateFailed(string message, Exception e)
    {
        SetUpdateStatus($"Versão {Updater.Current}");
        Dialogs.Show($"{message}\n{e.Message}");
    }

    private void SetUpdateStatus(string status)
    {
        UpdateStatus = status;
        _hub?.RefreshUpdate();
    }

    /// <summary>Procura pouco depois de abrir e uma vez por dia; só avisa, quem instala é o usuário.</summary>
    private void ScheduleUpdateChecks()
    {
        if (!Updater.CanInstall) return;
        _updateTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(15) };
        _updateTimer.Tick += async (_, _) =>
        {
            _updateTimer.Interval = TimeSpan.FromDays(1);
            if (!_updating) Updater.CleanUp();
            await CheckUpdate(silent: true);
        };
        _updateTimer.Start();
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        if (Updater.TryInstall(e.Args, out var updateError))
        {
            if (updateError is not null) Dialogs.Show(updateError);
            Shutdown();
            return;
        }

        _mutex = new Mutex(true, @"Local\IrisToys", out var first);
        _openRequest = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\IrisToys.Open");
        if (!first)
        {
            _openRequest.Set(); // abrir de novo mostra a central da instância que já roda
            Shutdown();
            return;
        }
        ThreadPool.RegisterWaitForSingleObject(_openRequest, (_, _) => Dispatcher.BeginInvoke(ShowHub), null,
            Timeout.Infinite, false);

        var firstRun = !ZonesSettings.Exists;
        _settings = ZonesSettings.Load();
        _watcher = new DragWatcher(() => _settings);
        _watcher.SnapRefused += OnSnapRefused;
        _colors = ColorSettings.Load();
        _hotkeys = new Hotkeys();
        _pickerHotkey = _hotkeys.Register(ModifierKeys.Windows | ModifierKeys.Shift, Key.C, PickColor);
        _rulerHotkey = _hotkeys.Register(ModifierKeys.Windows | ModifierKeys.Control | ModifierKeys.Shift, Key.M,
            MeasureScreen);
        _quickHotkey = _hotkeys.Register(ModifierKeys.Windows | ModifierKeys.Shift, Key.I, ShowQuickBar);
        _renameHotkey = _hotkeys.Register(ModifierKeys.Windows | ModifierKeys.Control | ModifierKeys.Shift, Key.R,
            () => RenameFiles(ExplorerSelection.From(ExplorerSelection.GetForegroundWindow())));
        _explorerMenu = new ExplorerMenu(RenameFiles);
        CreateTray();
        if (!_pickerHotkey || !_rulerHotkey || !_quickHotkey || !_renameHotkey)
            _tray!.ShowBalloonTip(6000, "Iris Toys",
                "Há atalho já em uso (o PowerToys está aberto?). Use o menu da bandeja.", Forms.ToolTipIcon.Warning);

        if (!_watcher.Active)
            Dialogs.Show("O Windows não deixou o Iris Toys acompanhar as janelas.");
        if (firstRun) ShowHub();
        ScheduleUpdateChecks();
        EnableExplorerMenuOnce();
    }

    /// <summary>Na primeira vez, põe o Iris Rename no menu do Explorer; depois vale a escolha feita na central.</summary>
    private async void EnableExplorerMenuOnce()
    {
        // No "dotnet run" o item ficaria apontando para a versão de desenvolvimento.
        if (!Updater.CanInstall || !ExplorerMenu.NeverChosen) return;
        var notice = await ExplorerMenu.EnableAsync();
        _hub?.Refresh();
        _tray?.ShowBalloonTip(8000, "Iris Rename", notice is null
            ? "Entrou no menu do Explorer. Se não aparecer: botão direito, Personalizar menu, Extensões de aplicativo, Iris Toys."
            : "Entrou no menu do Explorer, em \"Mostrar mais opções\".", Forms.ToolTipIcon.Info);
    }

    private void CreateTray()
    {
        using var icon = typeof(App).Assembly.GetManifestResourceStream("IrisToys.ico")!;
        _tray = new Forms.NotifyIcon
        {
            Icon = new System.Drawing.Icon(icon),
            Text = "Iris Toys",
            Visible = true,
            ContextMenuStrip = new Forms.ContextMenuStrip(),
        };
        Forms.ToolStripManager.Renderer = new TrayRenderer();
        _tray.MouseClick += (_, args) =>
        {
            if (args.Button == Forms.MouseButtons.Left) ShowQuickBar();
        };
        _tray.ContextMenuStrip.Opening += (_, args) =>
        {
            BuildMenu(_tray.ContextMenuStrip);
            args.Cancel = false;
        };
        BuildMenu(_tray.ContextMenuStrip);
    }

    private void BuildMenu(Forms.ContextMenuStrip menu)
    {
        menu.Items.Clear();
        menu.Items.Add("Abrir Iris Toys", null, (_, _) => ShowHub());
        menu.Items.Add(new Forms.ToolStripMenuItem("Seletor rápido", null, (_, _) => ShowQuickBar())
        {
            ShortcutKeyDisplayString = QuickShortcut,
        });
        menu.Items.Add(new Forms.ToolStripSeparator());
        var zones = new Forms.ToolStripMenuItem("Zonas");
        foreach (var layout in _settings.Layouts)
        {
            var name = layout.Name;
            var item = new Forms.ToolStripMenuItem(name.Replace("&", "&&"))
            {
                Checked = name == _settings.ActiveLayout.Name,
            };
            item.Click += (_, _) => UseLayout(name);
            zones.DropDownItems.Add(item);
        }

        zones.DropDownItems.Add(new Forms.ToolStripSeparator());
        zones.DropDownItems.Add("Editar layouts…", null, (_, _) => OpenEditor());

        var pause = new Forms.ToolStripMenuItem("Pausar") { Checked = _watcher!.Paused };
        pause.Click += (_, _) => _watcher.Paused = !_watcher.Paused;
        zones.DropDownItems.Add(pause);

        menu.Items.Add(zones);
        menu.Items.Add(ColorMenu());
        var ruler = new Forms.ToolStripMenuItem("Régua de tela", null, (_, _) => MeasureScreen())
        {
            ShortcutKeyDisplayString = _rulerHotkey ? "Win+Ctrl+Shift+M" : null,
        };
        menu.Items.Add(ruler);
        menu.Items.Add(new Forms.ToolStripMenuItem("Iris Rename", null, (_, _) => RenameFiles([]))
        {
            ShortcutKeyDisplayString = RenameShortcut,
        });
        menu.Items.Add(new Forms.ToolStripSeparator());

        var startup = new Forms.ToolStripMenuItem("Iniciar com o Windows") { Checked = StartsWithWindows() };
        startup.Click += (_, _) => SetStartWithWindows(!StartsWithWindows());
        menu.Items.Add(startup);
        menu.Items.Add(new Forms.ToolStripMenuItem(UpdateAction, null, (_, _) =>
        {
            ShowHub(); // o andamento aparece na central
            RunUpdate();
        }) { Enabled = CanUpdate });
        menu.Items.Add("Sair", null, (_, _) =>
        {
            if (RenameInProgress()) return;
            _editor?.Close(); // pergunta se há mudanças sem salvar
            if (_editor is null) Shutdown();
        });
    }

    private Forms.ToolStripMenuItem ColorMenu()
    {
        var colors = new Forms.ToolStripMenuItem("Seletor de cores");
        colors.DropDownItems.Add(new Forms.ToolStripMenuItem("Escolher cor", null, (_, _) => PickColor())
        {
            ShortcutKeyDisplayString = _pickerHotkey ? "Win+Shift+C" : null,
        });

        colors.DropDownItems.Add("Histórico e paletas…", null, (_, _) => ShowColors());

        colors.DropDownItems.Add(new Forms.ToolStripSeparator());
        foreach (var format in Enum.GetValues<ColorFormat>())
        {
            var item = new Forms.ToolStripMenuItem($"Formato principal: {format.ToString().ToUpperInvariant()}")
            {
                Checked = format == _colors.Format,
            };
            item.Click += (_, _) =>
            {
                _colors.Format = format;
                _colors.Save();
            };
            colors.DropDownItems.Add(item);
        }
        return colors;
    }

    internal void ShowColors()
    {
        if (_colorWindow is null)
        {
            _colorWindow = new ColorWindow(_colors, PickColor);
            _colorWindow.Closed += (_, _) => _colorWindow = null;
        }
        _colorWindow.Show();
        if (_colorWindow.WindowState == WindowState.Minimized) _colorWindow.WindowState = WindowState.Normal;
        _colorWindow.Activate();
    }

    internal void PickColor()
    {
        // A janela de cores sai da frente para não aparecer na foto.
        var reopen = _colorWindow?.IsVisible == true;
        var picked = false;
        var started = StartCapture(snapshot =>
        {
            var picker = new ColorPickerWindow(snapshot, _colors);
            picker.Picked += rgb =>
            {
                picked = true;
                ShowColors();
                _colorWindow!.ShowPicked(rgb);
            };
            picker.Closed += (_, _) =>
            {
                if (reopen && !picked) _colorWindow?.Show();
            };
            return picker;
        });
        if (started && reopen) _colorWindow!.Hide();
    }

    /// <summary>Abre o Iris Rename. Sem caminhos, mantém a lista que já estiver na janela.</summary>
    internal void RenameFiles(IReadOnlyList<string> paths)
    {
        if (_rename is null)
        {
            _rename = new RenameWindow();
            _rename.Closed += (_, _) => _rename = null;
        }
        _rename.Show();
        if (_rename.WindowState == WindowState.Minimized) _rename.WindowState = WindowState.Normal;
        if (!_rename.Activate())
        {
            // Chamado pelo Explorer, o Windows pode negar o foco: ao menos traz a janela para a frente.
            _rename.Topmost = true;
            _rename.Topmost = false;
        }
        if (paths.Count > 0) _rename.Open(paths);
    }

    private bool RenameInProgress()
    {
        if (_rename?.Busy != true) return false;
        Dialogs.Show("Espere o Iris Rename terminar de renomear.");
        return true;
    }

    internal void MeasureScreen() => StartCapture(snapshot => new RulerWindow(snapshot));

    /// <summary>Fotografa o monitor do mouse e abre a ferramenta em cima. Uma de cada vez.</summary>
    private bool StartCapture(Func<ScreenSnapshot, CaptureWindow> create)
    {
        if (_capturing || _capture is not null || !Native.GetCursorPos(out var point)
            || Native.MonitorAt(point) is not { } bounds)
            return false;

        // Espera o menu da bandeja sumir para ele não sair na foto.
        _capturing = true;
        var delay = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(180) };
        delay.Tick += (_, _) =>
        {
            delay.Stop();
            _capturing = false;
            try
            {
                _capture = create(ScreenSnapshot.Capture(bounds));
            }
            catch (System.ComponentModel.Win32Exception)
            {
                return; // tela bloqueada ou área protegida do Windows
            }
            _capture.Closed += (_, _) => _capture = null;
            _capture.Open();
        };
        delay.Start();
        return true;
    }

    internal void OpenEditor()
    {
        if (_editor is null)
        {
            _editor = new ZonesEditorWindow(_settings, saved =>
            {
                _settings = saved;
                return TrySave();
            });
            _editor.Closed += (_, _) => _editor = null;
            _editor.Show();
        }
        if (_editor.WindowState == WindowState.Minimized) _editor.WindowState = WindowState.Normal;
        _editor.Activate();
    }

    private bool TrySave()
    {
        try
        {
            _settings.Save();
            return true;
        }
        catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException)
        {
            Dialogs.Show($"Não consegui salvar as configurações.\n{e.Message}");
            return false;
        }
    }

    private void OnSnapRefused()
    {
        if (_warnedRefused) return;
        _warnedRefused = true;
        _tray?.ShowBalloonTip(5000, "Iris Toys",
            "Essa janela roda como administrador e não pode ser encaixada.", Forms.ToolTipIcon.Info);
    }

    internal static bool StartsWithWindows()
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKey);
        return key?.GetValue(RunName) is string;
    }

    internal static void SetStartWithWindows(bool enabled)
    {
        using var key = Registry.CurrentUser.CreateSubKey(RunKey);
        if (enabled) key.SetValue(RunName, $"\"{Environment.ProcessPath}\"");
        else key.DeleteValue(RunName, false);
    }

    /// <summary>O Windows está desligando: não é hora de perguntar nada.</summary>
    internal bool TurningOff { get; private set; }

    protected override void OnSessionEnding(SessionEndingCancelEventArgs e)
    {
        TurningOff = true;
        base.OnSessionEnding(e);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _watcher?.Dispose();
        _hotkeys?.Dispose();
        _explorerMenu?.Dispose();
        if (_tray is not null)
        {
            _tray.Visible = false;
            _tray.Dispose();
        }
        _mutex?.Dispose();
        base.OnExit(e);
    }
}
