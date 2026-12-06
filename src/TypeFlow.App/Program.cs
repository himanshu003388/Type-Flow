using TypeFlow.App.Platform;
using TypeFlow.App.UI;
using TypeFlow.Core.Models;
using TypeFlow.Core.Services;

namespace TypeFlow.App;

internal static class Program
{
    internal const string SingleInstanceMutexName = @"Local\Type Flow.SingleInstance.v1";
    internal const string ShowDashboardEventName = @"Local\Type Flow.ShowDashboard.v1";

    [STAThread]
    private static void Main(string[] args)
    {
        if (args.Any(a => string.Equals(a, "--uninstall", StringComparison.OrdinalIgnoreCase)))
        {
            ApplicationConfiguration.Initialize();
            AppUninstaller.Run(args);
            return;
        }

        bool startMinimized = args.Any(a => string.Equals(a, "--minimized", StringComparison.OrdinalIgnoreCase));
        bool skipStartupPrompt = args.Any(a => string.Equals(a, "--no-startup-prompt", StringComparison.OrdinalIgnoreCase));

        using var singleInstance = new Mutex(initiallyOwned: true, SingleInstanceMutexName, out bool createdNew);
        if (!createdNew)
        {
            if (!startMinimized && !SignalExistingInstance())
            {
                MessageBox.Show(
                    "Type Flow is already running in your system tray.",
                    "Type Flow",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
            }
            return;
        }

        ApplicationConfiguration.Initialize();
        Application.Run(new TypeFlowTrayContext(startMinimized, skipStartupPrompt));
    }

    private static bool SignalExistingInstance()
    {
        for (int attempt = 0; attempt < 5; attempt++)
        {
            if (EventWaitHandle.TryOpenExisting(ShowDashboardEventName, out var wakeSignal))
            {
                using (wakeSignal)
                {
                    wakeSignal.Set();
                }
                return true;
            }

            if (attempt < 4)
            {
                Thread.Sleep(60);
            }
        }

        return false;
    }
}

internal sealed class TypeFlowTrayContext : ApplicationContext
{
    private readonly EventWaitHandle _showDashboardEvent;
    private readonly RegisteredWaitHandle _showDashboardWait;
    private readonly AppPaths _paths = new();
    private readonly SettingsStore _settingsStore;
    private readonly HistoryStore _historyStore;
    private readonly HttpClient _httpClient;
    private readonly WhisperModelManager _modelManager;
    private readonly LocalWhisperTranscriber _localTranscriber;
    private readonly CloudWhisperTranscriber _cloudTranscriber;
    private readonly LlmTextCleaner _textCleaner;
    private readonly AudioCaptureService _audioCapture;
    private readonly WindowsAppContextDetector _contextDetector = new();

    private readonly FloatingPillForm _pillForm;
    private readonly ClipboardTextInjector _textInjector;
    private readonly GlobalHotkeyManager _hotkeyManager;
    private readonly DictationCoordinator _coordinator;
    private readonly NotifyIcon _trayIcon;
    private readonly ToolStripMenuItem _pauseMenuItem;
    private readonly ToolStripMenuItem _modeCloudItem;
    private readonly ToolStripMenuItem _modeLocalItem;

    private AppSettings _settings;
    private MainDashboardForm? _dashboardForm;
    private Icon _readyIcon;
    private Icon _listeningIcon;
    private Icon _processingIcon;
    private Icon _pausedIcon;

    public TypeFlowTrayContext(bool startMinimized = false, bool skipStartupPrompt = false)
    {
        _settingsStore = new SettingsStore(_paths);
        _historyStore = new HistoryStore(_paths);
        _settings = _settingsStore.Load();
        StudioTheme.ApplyPreference(_settings.Appearance);

        var httpHandler = new SocketsHttpHandler
        {
            PooledConnectionLifetime = TimeSpan.FromMinutes(2),
            ConnectTimeout = TimeSpan.FromSeconds(5)
        };
        _httpClient = new HttpClient(httpHandler) { Timeout = TimeSpan.FromSeconds(30) };
        _modelManager = new WhisperModelManager(_paths, _httpClient);
        _localTranscriber = new LocalWhisperTranscriber(_modelManager);
        _cloudTranscriber = new CloudWhisperTranscriber(_httpClient);
        _textCleaner = new LlmTextCleaner(_httpClient);
        _audioCapture = new AudioCaptureService();

        _pillForm = new FloatingPillForm();
        _pillForm.SetOverlayPosition(_settings.PillPosition);
        _ = _pillForm.Handle; // Create lightweight handle on STA UI thread for marshaling & layered rendering
        _textInjector = new ClipboardTextInjector(_pillForm);

        _coordinator = new DictationCoordinator(
            _audioCapture,
            _cloudTranscriber,
            _localTranscriber,
            _textCleaner,
            _contextDetector,
            _textInjector,
            _historyStore,
            () => _settings);

        var uiContext = SynchronizationContext.Current ?? new WindowsFormsSynchronizationContext();
        _hotkeyManager = new GlobalHotkeyManager(uiContext);
        _hotkeyManager.UpdateHotkeys(_settings.GetHoldShortcut(), _settings.GetToggleShortcut());
        _hotkeyManager.HoldStarted += OnHoldStarted;
        _hotkeyManager.HoldReleased += OnHoldReleased;
        _hotkeyManager.ToggleTriggered += OnToggleTriggered;
        if (!_hotkeyManager.Install())
        {
            // A failed global hook means no hotkeys at all. Surface it instead of
            // leaving the app silently unusable.
            MessageBox.Show(
                "Type Flow could not install its global keyboard hook, so dictation hotkeys are disabled.\n\n" +
                "Try restarting Type Flow. If it keeps happening, another app may be blocking low-level keyboard hooks.",
                "Type Flow — Hotkeys unavailable",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
        }

        _readyIcon = TrayIconFactory.CreateIcon(TrayIconFactory.TrayVisualState.Ready);
        _listeningIcon = TrayIconFactory.CreateIcon(TrayIconFactory.TrayVisualState.Listening);
        _processingIcon = TrayIconFactory.CreateIcon(TrayIconFactory.TrayVisualState.Processing);
        _pausedIcon = TrayIconFactory.CreateIcon(TrayIconFactory.TrayVisualState.Paused);

        var menu = new ContextMenuStrip { Font = StudioTheme.Ui(9.5f), BackColor = StudioTheme.CardBg, ForeColor = StudioTheme.Ink, Renderer = new StudioDropdown.StudioMenuRenderer() };
        var openItem = new ToolStripMenuItem("Open Type Flow", null, (_, _) => ShowDashboard());
        openItem.Font = new Font(openItem.Font, FontStyle.Bold);

        _modeCloudItem = new ToolStripMenuItem("Cloud transcription", null, (_, _) => SwitchEngineMode(SpeechEngineMode.Cloud));
        _modeLocalItem = new ToolStripMenuItem("On-device transcription", null, (_, _) => SwitchEngineMode(SpeechEngineMode.Local));
        _pauseMenuItem = new ToolStripMenuItem("Pause Hotkeys", null, (_, _) => TogglePause());
        var exitItem = new ToolStripMenuItem("Exit Type Flow", null, (_, _) => ExitThread());

        menu.Items.Add(openItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(_modeCloudItem);
        menu.Items.Add(_modeLocalItem);
        menu.Items.Add(_pauseMenuItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(exitItem);

        _trayIcon = new NotifyIcon
        {
            Icon = _readyIcon,
            Visible = true,
            ContextMenuStrip = menu
        };
        _pillForm.WindowsAppearanceChanged += OnWindowsAppearanceChanged;
        _trayIcon.DoubleClick += (_, _) => ShowDashboard();
        UpdateTrayStateVisuals(DictationState.Idle);

        _coordinator.StateChanged += OnCoordinatorStateChanged;
        _coordinator.AudioLevelUpdated += level =>
        {
            if (!_pillForm.IsDisposed && _pillForm.IsHandleCreated)
            {
                try
                {
                    _pillForm.BeginInvoke(() => _pillForm.UpdateAudioLevel(level));
                }
                catch (Exception ex) when (ex is ObjectDisposedException or InvalidOperationException)
                {
                }
            }
        };

        _showDashboardEvent = new EventWaitHandle(false, EventResetMode.AutoReset, Program.ShowDashboardEventName);
        _showDashboardWait = ThreadPool.RegisterWaitForSingleObject(
            _showDashboardEvent,
            (_, _) =>
            {
                if (!_pillForm.IsDisposed && _pillForm.IsHandleCreated)
                {
                    try { _pillForm.BeginInvoke(ShowDashboard); } catch { }
                }
            },
            null,
            Timeout.Infinite,
            executeOnlyOnce: false);

        if (!startMinimized)
        {
            ShowDashboard();
        }

        if (!startMinimized && !skipStartupPrompt && !_settings.StartupPromptAsked)
        {
            _pillForm.BeginInvoke(PromptFirstRunStartup);
        }
    }

    private void PromptFirstRunStartup()
    {
        if (_settings.StartupPromptAsked)
        {
            return;
        }

        if (StartupManager.IsEnabled())
        {
            _settings.LaunchAtStartup = true;
            _settings.StartupPromptAsked = true;
            _settingsStore.Save(_settings);
            return;
        }

        using var prompt = new StartupPromptForm(_settings.GetHoldShortcut());
        DialogResult res = _dashboardForm is { IsDisposed: false, Visible: true }
            ? prompt.ShowDialog(_dashboardForm)
            : prompt.ShowDialog();

        bool enable = res == DialogResult.OK && prompt.EnableStartupSelected;
        StartupManager.SetEnabled(enable);
        _settings.LaunchAtStartup = enable;
        _settings.StartupPromptAsked = true;
        _settingsStore.Save(_settings);

        if (_dashboardForm is { IsDisposed: false })
        {
            _dashboardForm.RefreshStartupStateFromSettings(enable);
        }
    }

    private void OnHoldStarted()
    {
        if (_dashboardForm?.IsTestingMic == true) return;
        if (_coordinator.CurrentState == DictationState.Idle)
        {
            _coordinator.TryStartRecording(handsFree: false);
        }
    }

    private void OnHoldReleased()
    {
        if (_dashboardForm?.IsTestingMic == true) return;
        if (_coordinator.CurrentState == DictationState.Listening && !_coordinator.IsHandsFreeActive)
        {
            _ = _coordinator.StopAndProcessAsync(applyTail: false);
        }
    }

    private void OnToggleTriggered()
    {
        if (_dashboardForm?.IsTestingMic == true) return;
        if (_coordinator.CurrentState == DictationState.Idle)
        {
            _coordinator.TryStartRecording(handsFree: true);
        }
        else if (_coordinator.CurrentState == DictationState.Listening)
        {
            _ = _coordinator.StopAndProcessAsync(applyTail: true);
        }
    }

    private void OnCoordinatorStateChanged(DictationStatusChanged status)
    {
        if (_pillForm.IsDisposed || !_pillForm.IsHandleCreated)
        {
            return;
        }

        try
        {
            _pillForm.BeginInvoke(() =>
            {
                _pillForm.ApplyState(status, _coordinator.IsHandsFreeActive);
                UpdateTrayStateVisuals(status.State);
            });
        }
        catch (Exception ex) when (ex is ObjectDisposedException or InvalidOperationException)
        {
        }
    }

    private void UpdateTrayStateVisuals(DictationState state)
    {
        _modeCloudItem.Checked = _settings.EngineMode == SpeechEngineMode.Cloud;
        _modeLocalItem.Checked = _settings.EngineMode == SpeechEngineMode.Local;
        _pauseMenuItem.Checked = _hotkeyManager.IsPaused;

        _trayIcon.Icon = _hotkeyManager.IsPaused
            ? _pausedIcon
            : state switch
            {
                DictationState.Listening => _listeningIcon,
                DictationState.Transcribing or DictationState.Cleaning or DictationState.Injecting => _processingIcon,
                _ => _readyIcon
            };

        string modeLabel = _settings.EngineMode == SpeechEngineMode.Cloud ? "Cloud" : "Local";
        var hold = _settings.GetHoldShortcut();
        string label = hold.Enabled ? $"Type Flow ({modeLabel}) — Hold {ShortcutEditor.Display(hold)}" : $"Type Flow ({modeLabel})";
        _trayIcon.Text = _hotkeyManager.IsPaused
            ? "Type Flow (Paused)"
            : label.Length > 63 ? label[..62] + "…" : label;
    }

    private void SwitchEngineMode(SpeechEngineMode mode)
    {
        _settings.EngineMode = mode;
        _settingsStore.Save(_settings);
        if (mode == SpeechEngineMode.Cloud)
        {
            _localTranscriber.Unload();
        }

        UpdateTrayStateVisuals(_coordinator.CurrentState);
    }

    private void TogglePause()
    {
        _hotkeyManager.IsPaused = !_hotkeyManager.IsPaused;
        if (_hotkeyManager.IsPaused && _dashboardForm?.IsTestingMic != true)
            _coordinator.CancelRecording();
        UpdateTrayStateVisuals(_coordinator.CurrentState);
    }

    private void ShowDashboard()
    {
        if (_dashboardForm is { IsDisposed: false })
        {
            if (!_dashboardForm.Visible)
            {
                _dashboardForm.Show();
            }

            if (_dashboardForm.WindowState == FormWindowState.Minimized)
            {
                _dashboardForm.WindowState = FormWindowState.Normal;
            }

            _dashboardForm.BringToFront();
            bool prevTop = _dashboardForm.TopMost;
            _dashboardForm.TopMost = true;
            _dashboardForm.TopMost = prevTop;
            _dashboardForm.Activate();
            return;
        }

        _dashboardForm = new MainDashboardForm(
            _settings,
            _settingsStore,
            _historyStore,
            _modelManager,
            _coordinator,
            () => _httpClient,
            ApplyUpdatedSettings,
            () => _localTranscriber.Unload(),
            () => ExitThread(),
            ChangeAppearance,
            _hotkeyManager);

        _dashboardForm.FormClosed += (_, _) =>
        {
            _dashboardForm = null;
        };

        _dashboardForm.Show();
        _dashboardForm.BringToFront();
        _dashboardForm.Activate();
    }

    private void ChangeAppearance(ThemePreference preference)
    {
        var updated = _settings.Clone();
        updated.Appearance = preference;
        _settingsStore.Save(updated);
        _settings = updated;
        RefreshAppearance();
    }

    private void OnWindowsAppearanceChanged()
    {
        if (_settings.Appearance == ThemePreference.SystemDefault) RefreshAppearance();
    }

    private void RefreshAppearance()
    {
        if (!StudioTheme.ApplyPreference(_settings.Appearance)) return;
        foreach (Form form in Application.OpenForms.Cast<Form>().ToArray())
        {
            if (!form.IsDisposed && form != _pillForm) StudioTheme.RefreshColors(form);
        }
        var menu = _trayIcon.ContextMenuStrip!;
        menu.BackColor = StudioTheme.CardBg;
        menu.ForeColor = StudioTheme.Ink;
        menu.Invalidate();
    }

    private void ApplyUpdatedSettings(AppSettings updated)
    {
        _settings = updated;
        _pillForm.SetOverlayPosition(_settings.PillPosition);
        _hotkeyManager.UpdateHotkeys(_settings.GetHoldShortcut(), _settings.GetToggleShortcut());
        if (_settings.EngineMode == SpeechEngineMode.Cloud)
        {
            _localTranscriber.Unload();
        }

        UpdateTrayStateVisuals(_coordinator.CurrentState);
    }

    protected override void ExitThreadCore()
    {
        _showDashboardWait.Unregister(null);
        _showDashboardEvent.Dispose();
        _trayIcon.Visible = false;
        _trayIcon.Dispose();
        _hotkeyManager.Dispose();
        _coordinator.Dispose();
        _audioCapture.Dispose();
        _localTranscriber.Dispose();
        _pillForm.Dispose();
        _dashboardForm?.Dispose();
        _httpClient.Dispose();

        _readyIcon.Dispose();
        _listeningIcon.Dispose();
        _processingIcon.Dispose();
        _pausedIcon.Dispose();

        base.ExitThreadCore();
    }
}
