using System.Drawing.Drawing2D;
using System.Drawing.Text;
using TypeFlow.App.Platform;
using TypeFlow.Core.Models;
using TypeFlow.Core.Services;

namespace TypeFlow.App.UI;

internal sealed class MainDashboardForm : Form
{
    private readonly AppSettings _workingSettings;
    private readonly SettingsStore _settingsStore;
    private readonly HistoryStore _historyStore;
    private readonly WhisperModelManager _modelManager;
    private readonly DictationCoordinator _coordinator;
    private readonly Func<HttpClient> _httpFactory;
    private readonly Action<AppSettings> _applySettingsCallback;
    private readonly Action _unloadLocalModelCallback;
    private readonly Action _exitAppCallback;
    private readonly Action<ThemePreference> _changeAppearance;

    private readonly System.Windows.Forms.Timer _telemetryTimer;
    private CancellationTokenSource? _downloadCts;
    private bool _isTestingMic;
    internal bool IsTestingMic => _isTestingMic;
    private bool _isLoadingUi;

    // Header
    private StudioBrandMark _brandMark = null!;
    private string _idleStatus = "";
    private Label _breadcrumb = null!;
    private Panel _settingsFooter = null!;
    private DictationBanner _dictationBanner = null!;
    private StudioCard _testPreview = null!;
    private Label _recentText = null!;
    private Label _recentMeta = null!;
    private Label _lblHeaderStatus = null!;

    // Navigation & Pages
    private readonly List<StudioNavItem> _navItems = [];
    private readonly Panel _contentHost = new() { Dock = DockStyle.Fill, BackColor = StudioTheme.Bg };
    private readonly Panel[] _pages = new Panel[6];
    private Label _lblSideMem = null!;
    private Label _lblSideGuard = null!;

    // Home page
    private StudioCard _readyCard = null!;
    private TableLayoutPanel _readyGrid = null!;
    private FlowLayoutPanel _ctaFlow = null!;
    private Label _lblReadinessBanner = null!;
    private StudioButton _btnReadinessCta = null!;
    private StudioButton _btnReadinessAlt = null!;
    private StudioModeCard _cardCloud = null!;
    private StudioModeCard _cardLocal = null!;
    private StudioButton _btnTestDictate = null!;
    private StudioMeterBar _micMeter = null!;
    private StudioTextBox _txtTestResult = null!;
    private Label _lblTestMeta = null!;

    // Voice & Setup page
    private StudioDropdown _cmbEngineMode = null!;
    private StudioDropdown _cmbLanguage = null!;
    private StudioDropdown _cmbCloudPreset = null!;
    private StudioTextBox _txtCloudKey = null!;
    private StudioButton _btnToggleCloudKey = null!;
    private StudioTextBox _txtCloudUrl = null!;
    private StudioTextBox _txtCloudModel = null!;
    private Label _lblCloudTestResult = null!;
    private StudioCard _voiceAdvancedCard = null!;

    private StudioDropdown _cmbLocalModel = null!;
    private Label _lblLocalModelStatus = null!;
    private StudioMeterBar _dlMeter = null!;
    private StudioButton _btnDownloadModel = null!;
    private StudioButton _btnDeleteModel = null!;
    private StudioDropdown _cmbIdleUnload = null!;
    private StudioDropdown _cmbCpuThreads = null!;
    private StudioSwitchRow _swLowEndPc = null!;
    private StudioSwitchRow _swShowAdvancedVoice = null!;

    // Writing Style page
    private StudioDropdown _cmbCleanupLevel = null!;
    private StudioSwitchRow _swLocalFiller = null!;
    private StudioSwitchRow _swBacktrackLists = null!;
    private StudioSwitchRow _swGrammarPunct = null!;
    private StudioSwitchRow _swAppAware = null!;
    private StudioSwitchRow _swEnableAiCleanup = null!;
    private StudioDropdown _cmbCleanupPreset = null!;
    private StudioTextBox _txtCleanupKey = null!;
    private StudioButton _btnToggleCleanupKey = null!;
    private StudioTextBox _txtCleanupUrl = null!;
    private StudioTextBox _txtCleanupModel = null!;
    private StudioCard _cleanupAdvancedCard = null!;

    // Keys & Mic page
    private readonly GlobalHotkeyManager _hotkeys;
    private KeyboardShortcut _holdDraft = new([]);
    private KeyboardShortcut _toggleDraft = new([]);
    private StudioButton _editHold = null!;
    private StudioButton _editToggle = null!;
    private StudioDropdown _cmbMic = null!;
    private StudioDropdown _cmbPillPos = null!;
    private StudioDropdown _cmbPasteMode = null!;
    private StudioSwitchRow _swAutoStopPause = null!;
    private StudioSwitchRow _swRestoreClip = null!;
    private StudioSwitchRow _swStartup = null!;

    // Saved Words page
    private Panel _dictionaryEmpty = null!;
    private Panel _historyEmpty = null!;
    private Label _emptyHistoryTitle = null!;
    private Label _emptyHistoryHint = null!;
    private StudioButton _clearHistory = null!;
    private ListView _lvDictionary = null!;
    private StudioDropdown _cmbDictKind = null!;
    private StudioTextBox _txtDictTrigger = null!;
    private StudioTextBox _txtDictReplacement = null!;

    // History page
    private StudioTextBox _txtHistorySearch = null!;
    private ListView _lvHistory = null!;
    private StudioTextBox _txtHistoryDetail = null!;

    private int _activePageIndex = -1;
    private readonly int[] _pageLaidOutWidth = new int[6];
    private bool _pagesPrewarmed;
    private string _lastMemText = string.Empty;
    private string _lastGuardText = string.Empty;
    private string _lastTelemetryStateKey = string.Empty;
    private bool? _lastBannerWarn;

    private Label _lblSaveStatus = null!;

    public MainDashboardForm(
        AppSettings currentSettings,
        SettingsStore settingsStore,
        HistoryStore historyStore,
        WhisperModelManager modelManager,
        DictationCoordinator coordinator,
        Func<HttpClient> httpFactory,
        Action<AppSettings> applySettingsCallback,
        Action unloadLocalModelCallback,
        Action exitAppCallback,
        Action<ThemePreference> changeAppearance,
        GlobalHotkeyManager hotkeys)
    {
        _workingSettings = currentSettings.Clone();
        _settingsStore = settingsStore;
        _historyStore = historyStore;
        _modelManager = modelManager;
        _coordinator = coordinator;
        _httpFactory = httpFactory;
        _applySettingsCallback = applySettingsCallback;
        _unloadLocalModelCallback = unloadLocalModelCallback;
        _exitAppCallback = exitAppCallback;
        _changeAppearance = changeAppearance;
        _hotkeys = hotkeys;

        Text = "Type Flow — Voice Dictation";
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        Size = new Size(1120, 810);
        MinimumSize = new Size(860, 590);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = StudioTheme.Bg;
        ForeColor = StudioTheme.Ink;
        Font = StudioTheme.Ui(9.4f);
        Icon = TrayIconFactory.CreateIcon(TrayIconFactory.TrayVisualState.Ready);
        DoubleBuffered = true;

        SuspendLayout();
        BuildShell();
        LoadValuesIntoControls();
        RefreshReadinessAndTelemetry();
        RefreshHistoryList();
        RefreshDictionaryList();
        ResumeLayout(false);
        PerformLayout();

        _telemetryTimer = new System.Windows.Forms.Timer { Interval = 2000 };
        _telemetryTimer.Tick += (_, _) =>
        {
            if (Visible && WindowState != FormWindowState.Minimized)
            {
                RefreshReadinessAndTelemetry();
            }
        };
        _telemetryTimer.Start();

        _coordinator.TranscriptCompleted += OnCoordinatorTranscript;
        _coordinator.StateChanged += OnCoordinatorStateChanged;
        _coordinator.AudioLevelUpdated += OnCoordinatorAudioLevel;

        Shown += (_, _) => BeginInvoke(() =>
        {
            ResetPageScroll(0);
            PrewarmPages();
        });
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        StudioTheme.ApplyWindowChrome(this);
    }

    private void BuildShell()
    {
        var sidebar = new Panel { Dock = DockStyle.Left, Width = 224, BackColor = StudioTheme.SidebarBg };
        sidebar.Paint += (_, e) =>
        {
            StudioTheme.PaintBackdrop(sidebar, e.Graphics, isSidebar: true);
            using var div = new Pen(StudioTheme.Line, 1f);
            e.Graphics.DrawLine(div, sidebar.Width - 1, 0, sidebar.Width - 1, sidebar.Height);
        };
        _brandMark = new StudioBrandMark { Location = new Point(20, 22), Size = new Size(38, 38) };
        sidebar.Controls.Add(_brandMark);
        var brand = StudioTheme.CreateLabel("Type Flow", size: 15.5f, style: FontStyle.Bold, backColor: sidebar.BackColor);
        brand.Location = new Point(68, 26);
        sidebar.Controls.Add(brand);

        void RailHeading(string text, int y)
        {
            var label = StudioTheme.CreateLabel(text, true, 7.8f, FontStyle.Bold, mono: true, backColor: sidebar.BackColor);
            label.Location = new Point(24, y);
            sidebar.Controls.Add(label);
        }
        RailHeading("WORKSPACE", 88);
        RailHeading("PREFERENCES", 264);
        (string Name, NavIconKind Icon, int Y)[] navigation =
        [
            ("Overview", NavIconKind.Home, 114),
            ("Voice setup", NavIconKind.Voice, 290),
            ("Writing style", NavIconKind.Style, 332),
            ("Keys & mic", NavIconKind.Keys, 374),
            ("Dictionary", NavIconKind.Dictionary, 198),
            ("History", NavIconKind.History, 156)
        ];
        foreach (var (name, icon, y) in navigation)
        {
            int index = _navItems.Count;
            var item = new StudioNavItem(name, icon) { Location = new Point(13, y), Size = new Size(198, 38), TabIndex = y };
            item.Click += (_, _) => SelectPage(index);
            _navItems.Add(item);
            sidebar.Controls.Add(item);
        }

        var utilities = new Panel { Dock = DockStyle.Bottom, Height = 104, BackColor = sidebar.BackColor };
        utilities.Paint += (_, e) =>
        {
            StudioTheme.PaintBackdrop(utilities, e.Graphics, isSidebar: true);
            using var linePen = new Pen(StudioTheme.Line, 1f);
            e.Graphics.DrawLine(linePen, 0, 0, utilities.Width - 1, 0);
            e.Graphics.DrawLine(linePen, utilities.Width - 1, 0, utilities.Width - 1, utilities.Height);
        };
        _lblSideMem = StudioTheme.CreateLabel("", true, 8.3f, backColor: sidebar.BackColor);
        _lblSideGuard = StudioTheme.CreateLabel("", true, 8.3f, backColor: sidebar.BackColor);
        _lblSideMem.Location = new Point(20, 10);
        _lblSideGuard.Location = new Point(20, 31);

        var sideActionGrid = new StudioGrid
        {
            Dock = DockStyle.Bottom,
            Height = 46,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = sidebar.BackColor,
            Padding = new Padding(14, 4, 14, 10)
        };
        sideActionGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 56f));
        sideActionGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 44f));
        sideActionGrid.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        var hide = new StudioButton("Hide to tray") { Dock = DockStyle.Fill, Margin = new Padding(0, 0, 6, 0) };
        hide.Click += (_, _) => Close();
        var quit = new StudioButton("Quit") { Dock = DockStyle.Fill, Margin = Padding.Empty, ArmedConfirmation = true };
        quit.ConfirmedClick += (_, _) => _exitAppCallback();
        sideActionGrid.Controls.Add(hide, 0, 0);
        sideActionGrid.Controls.Add(quit, 1, 0);

        utilities.Controls.AddRange([_lblSideMem, _lblSideGuard, sideActionGrid]);
        sidebar.Controls.Add(utilities);

        var workspace = new Panel { Dock = DockStyle.Fill, BackColor = StudioTheme.Bg };
        var header = new Panel { Dock = DockStyle.Top, Height = 54, Padding = new Padding(28, 0, 28, 0), BackColor = StudioTheme.CardBg };
        header.Paint += (_, e) =>
        {
            StudioTheme.DrawAmbientGlow(
                e.Graphics,
                new PointF(header.Width - 120f, header.Height / 2f),
                150f,
                34f,
                Color.FromArgb(StudioTheme.IsDark ? 24 : 14, StudioTheme.Accent));
            using var pen = new Pen(StudioTheme.Line);
            e.Graphics.DrawLine(pen, 0, header.Height - 1, header.Width, header.Height - 1);
        };
        _breadcrumb = new Label { Dock = DockStyle.Left, Width = 280, TextAlign = ContentAlignment.MiddleLeft,
            Font = StudioTheme.Ui(9.2f), ForeColor = StudioTheme.Ink2, UseMnemonic = false };
        _lblHeaderStatus = new Label
        {
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleRight,
            Font = StudioTheme.Ui(8.6f, FontStyle.Bold),
            ForeColor = StudioTheme.Accent,
            BackColor = StudioTheme.CardBg,
            AutoEllipsis = true
        };
        _lblHeaderStatus.Paint += (_, e) =>
        {
            string status = _lblHeaderStatus.Text ?? string.Empty;
            e.Graphics.Clear(StudioTheme.CardBg);
            if (string.IsNullOrEmpty(status)) return;
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            e.Graphics.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            var font = _lblHeaderStatus.Font;
            var measured = TextRenderer.MeasureText(
                e.Graphics,
                status,
                font,
                new Size(int.MaxValue, int.MaxValue),
                TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
            int padX = _lblHeaderStatus.LogicalToDeviceUnits(12);
            int dotGap = _lblHeaderStatus.LogicalToDeviceUnits(7);
            int dotSize = _lblHeaderStatus.LogicalToDeviceUnits(7);
            int maxW = Math.Max(_lblHeaderStatus.LogicalToDeviceUnits(80), _lblHeaderStatus.Width - _lblHeaderStatus.LogicalToDeviceUnits(8));
            int pillW = Math.Min(maxW, Math.Max(_lblHeaderStatus.LogicalToDeviceUnits(72), measured.Width + padX * 2 + dotSize + dotGap));
            int pillH = _lblHeaderStatus.LogicalToDeviceUnits(28);
            int pillX = Math.Max(0, _lblHeaderStatus.Width - pillW - _lblHeaderStatus.LogicalToDeviceUnits(4));
            int pillY = (_lblHeaderStatus.Height - pillH) / 2;
            var pillRect = new Rectangle(pillX, pillY, pillW, pillH);
            Color dotColor = _lblHeaderStatus.ForeColor;
            Color pillBorder = Color.FromArgb(StudioTheme.IsDark ? 95 : 85, StudioTheme.Accent);
            StudioTheme.DrawRoundedCard(e.Graphics, pillRect, pillH / 2f, StudioTheme.AccentSoft, pillBorder, 1f);
            int dotX = pillX + padX;
            int dotY = pillY + (pillH - dotSize) / 2;
            using (var glow = new SolidBrush(Color.FromArgb(75, dotColor)))
            {
                e.Graphics.FillEllipse(glow, dotX - 2, dotY - 2, dotSize + 4, dotSize + 4);
            }
            using (var dotBrush = new SolidBrush(dotColor))
            {
                e.Graphics.FillEllipse(dotBrush, dotX, dotY, dotSize, dotSize);
            }
            int textX = dotX + dotSize + dotGap;
            var textRect = new Rectangle(textX, pillY, Math.Max(20, pillRect.Right - textX - padX / 2), pillH);
            TextRenderer.DrawText(
                e.Graphics,
                status,
                font,
                textRect,
                StudioTheme.Ink,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        };
        var themeSlot = new Panel { Dock = DockStyle.Right, Width = 44, Padding = new Padding(10, 10, 0, 10), BackColor = StudioTheme.CardBg };
        var appearance = new StudioDropdown("Theme") { Dock = DockStyle.Fill, ThemeIconOnly = true };
        appearance.Items.AddRange(["System default", "Light", "Dark"]);
        appearance.SelectedIndex = (int)_workingSettings.Appearance;
        appearance.AccessibleName = $"Theme, {appearance.SelectedItem}";
        appearance.SelectedIndexChanged += (_, _) =>
        {
            var selected = (ThemePreference)appearance.SelectedIndex;
            if (selected == _workingSettings.Appearance) return;
            try
            {
                _changeAppearance(selected);
                _workingSettings.Appearance = selected;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                appearance.SelectedIndex = (int)_workingSettings.Appearance;
                MessageBox.Show(this, ex.Message, "Could not save appearance", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        };
        themeSlot.Controls.Add(appearance);
        header.Controls.Add(_lblHeaderStatus);
        header.Controls.Add(themeSlot);
        header.Controls.Add(_breadcrumb);

        _settingsFooter = new Panel { Dock = DockStyle.Bottom, Height = 60, Padding = new Padding(28, 12, 28, 12), BackColor = StudioTheme.CardBg };
        _settingsFooter.Paint += (_, e) =>
        {
            using var pen = new Pen(StudioTheme.Line);
            e.Graphics.DrawLine(pen, 0, 0, _settingsFooter.Width, 0);
        };
        _lblSaveStatus = new Label { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, ForeColor = StudioTheme.Ink2 };
        var save = new StudioButton("Save changes", primary: true) { Dock = DockStyle.Right, Width = 138 };
        save.Click += (_, _) => SaveAndApplySettings();
        _settingsFooter.Controls.Add(_lblSaveStatus);
        _settingsFooter.Controls.Add(save);

        _pages[0] = BuildHomePage();
        _pages[1] = BuildVoiceSetupPage();
        _pages[2] = BuildWritingStylePage();
        _pages[3] = BuildKeysMicPage();
        _pages[4] = BuildDictionaryPage();
        _pages[5] = BuildHistoryPage();

        foreach (var page in _pages)
        {
            page.Dock = DockStyle.Fill;
            page.Visible = false;
            _contentHost.Controls.Add(page);
        }

        workspace.Controls.Add(_contentHost);
        workspace.Controls.Add(_settingsFooter);
        workspace.Controls.Add(header);
        Controls.Add(workspace);
        Controls.Add(sidebar);

        SelectPage(0);
    }

    private void SelectPage(int index)
    {
        if ((uint)index >= (uint)_pages.Length || _activePageIndex == index)
        {
            return;
        }

        _contentHost.SuspendLayout();
        if (_activePageIndex >= 0)
        {
            var prevPage = _pages[_activePageIndex];
            SetTreeSuspended(prevPage, true);
            prevPage.Visible = false;
            SetTreeSuspended(prevPage, false, performLayout: false);
            _navItems[_activePageIndex].Active = false;
        }

        _activePageIndex = index;
        _breadcrumb.Text = (index is >= 1 and <= 3 ? "Preferences" : "Workspace") + "    /    " + _navItems[index].Text;
        _settingsFooter.Visible = index is >= 1 and <= 3;
        _lblSaveStatus.Text = "Save to apply your preferences.";
        var nextPage = _pages[index];
        int hostW = _contentHost.ClientSize.Width;
        bool needsLayout = hostW > 0 && _pageLaidOutWidth[index] != hostW;

        SetTreeSuspended(nextPage, true);
        int hostH = _contentHost.ClientSize.Height;
        if (hostW > 0 && hostH > 0)
        {
            nextPage.Bounds = new Rectangle(0, 0, hostW, hostH);
        }
        nextPage.Visible = true;
        ResetPageScroll(index);
        if (needsLayout)
        {
            _pageLaidOutWidth[index] = hostW;
        }

        SetTreeSuspended(nextPage, false, performLayout: needsLayout);
        _navItems[index].Active = true;
        _contentHost.ResumeLayout(true);
    }

    private static void SetTreeSuspended(Control root, bool suspend, bool performLayout = false)
    {
        if (suspend)
        {
            root.SuspendLayout();
            foreach (Control child in root.Controls)
            {
                if (child.HasChildren)
                {
                    SetTreeSuspended(child, true);
                }
            }
        }
        else
        {
            foreach (Control child in root.Controls)
            {
                if (child.HasChildren)
                {
                    SetTreeSuspended(child, false, performLayout);
                }
            }

            root.ResumeLayout(performLayout);
        }
    }

    private void PrewarmPages()
    {
        if (_pagesPrewarmed || IsDisposed)
        {
            return;
        }

        _pagesPrewarmed = true;
        int contentWidth = Math.Max(420, _contentHost.ClientSize.Width);
        int contentHeight = Math.Max(400, _contentHost.ClientSize.Height);
        for (int i = 1; i < _pages.Length; i++)
        {
            var page = _pages[i];
            page.Bounds = new Rectangle(0, 0, contentWidth, contentHeight);
            page.CreateControl();
            page.PerformLayout();
        }
    }

    private void ResetPageScroll(int index)
    {
        if ((uint)index < (uint)_pages.Length && _pages[index] is ScrollableControl sc && sc.AutoScrollPosition != Point.Empty)
        {
            sc.AutoScrollPosition = Point.Empty;
        }
    }

    private static (Panel Page, TableLayoutPanel Stack) CreateScrollablePage()
    {
        var page = new StudioScrollPanel
        {
            Dock = DockStyle.Fill,
            AutoScroll = true,
            BackColor = StudioTheme.Bg,
            Padding = new Padding(28, 20, 24, 22)
        };
        StudioTheme.ApplyScrollbars(page);

        var stack = new StudioGrid
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 1,
            RowCount = 0,
            BackColor = StudioTheme.Bg,
            Padding = new Padding(0, 0, 4, 14)
        };
        stack.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        page.Controls.Add(stack);
        return (page, stack);
    }

    private static void AddRow(TableLayoutPanel stack, Control ctrl)
    {
        int row = stack.RowCount++;
        stack.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        stack.Controls.Add(ctrl, 0, row);
    }

    private static void AddSectionHeader(TableLayoutPanel stack, string title, string description)
    {
        var lblTitle = StudioTheme.CreateLabel(title, false, 21f, FontStyle.Bold, wrap: true);
        lblTitle.Font = StudioTheme.Display(21f, FontStyle.Bold);
        lblTitle.ForeColor = StudioTheme.Ink;
        lblTitle.BackColor = StudioTheme.Bg;
        lblTitle.Dock = DockStyle.Fill;
        lblTitle.Margin = new Padding(0, 0, 0, 2);
        AddRow(stack, lblTitle);

        var lblDesc = StudioTheme.CreateLabel(description, true, 9.2f, wrap: true);
        lblDesc.BackColor = StudioTheme.Bg;
        lblDesc.Dock = DockStyle.Fill;
        lblDesc.Margin = new Padding(0, 0, 0, 14);
        AddRow(stack, lblDesc);
    }

    private static TableLayoutPanel CreateCardGrid(int columns, Color? bg = null)
    {
        var grid = new StudioGrid
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = columns,
            RowCount = 0,
            BackColor = bg ?? StudioTheme.CardBg
        };
        return grid;
    }

    private static int AppendAutoRow(TableLayoutPanel grid, params (Control? Control, int ColSpan)[] cells)
    {
        int row = grid.RowCount++;
        grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        for (int col = 0; col < cells.Length; col++)
        {
            var (ctrl, span) = cells[col];
            if (ctrl is null) continue;
            grid.Controls.Add(ctrl, col, row);
            if (span > 1) grid.SetColumnSpan(ctrl, span);
        }

        return row;
    }

    private Panel BuildHomePage()
    {
        var (page, stack) = CreateScrollablePage();

        AddSectionHeader(stack, "Dictation studio", "Use your voice to write in any Windows app.");

        _btnTestDictate = new StudioButton("Test microphone", primary: true) { Size = new Size(156, 36) };
        _btnTestDictate.Click += async (_, _) => await ToggleMicTestAsync();
        _dictationBanner = new DictationBanner(_btnTestDictate);
        AddRow(stack, _dictationBanner);

        _testPreview = new StudioCard { Visible = false };
        var preview = CreateCardGrid(1);
        preview.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        _lblTestMeta = StudioTheme.CreateLabel("", wrap: true);
        _micMeter = new StudioMeterBar { Dock = DockStyle.Top, Height = 16, Margin = new Padding(0, 6, 0, 8) };
        _txtTestResult = new StudioTextBox(placeholder: "Your test transcript appears here.", multiline: true, readOnly: true)
            { Dock = DockStyle.Top, Height = 72 };
        AppendAutoRow(preview, (_lblTestMeta, 1));
        AppendAutoRow(preview, (_micMeter, 1));
        AppendAutoRow(preview, (_txtTestResult, 1));
        _testPreview.Controls.Add(preview);
        AddRow(stack, _testPreview);

        _readyCard = new StudioCard { Padding = new Padding(18, 12, 18, 12) };
        _readyGrid = CreateCardGrid(2);
        _readyGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        _readyGrid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        _lblReadinessBanner = StudioTheme.CreateLabel("", false, 9.3f, FontStyle.Regular, wrap: true);
        _lblReadinessBanner.Dock = DockStyle.Fill;
        _lblReadinessBanner.Margin = new Padding(0, 6, 14, 6);

        _ctaFlow = new StudioFlowPanel
        {
            Dock = DockStyle.None,
            Anchor = AnchorStyles.Right,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            BackColor = StudioTheme.CardBg,
            Margin = new Padding(0)
        };
        _btnReadinessCta = new StudioButton("Open Setup", primary: true) { Size = new Size(136, 34), Margin = new Padding(0, 0, 8, 0), Visible = false };
        _btnReadinessAlt = new StudioButton("Use offline") { Size = new Size(108, 34), Visible = false };
        _ctaFlow.Controls.Add(_btnReadinessCta);
        _ctaFlow.Controls.Add(_btnReadinessAlt);

        AppendAutoRow(_readyGrid, (_lblReadinessBanner, 1), (_ctaFlow, 1));
        _readyCard.Controls.Add(_readyGrid);
        AddRow(stack, _readyCard);

        var modeTitle = StudioTheme.CreateLabel("Transcription mode", size: 12.5f, style: FontStyle.Bold, backColor: StudioTheme.Bg);
        modeTitle.Margin = new Padding(0, 4, 0, 8);
        AddRow(stack, modeTitle);
        var modeGrid = new StudioGrid
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = StudioTheme.Bg,
            Margin = new Padding(0, 0, 0, 14)
        };
        modeGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
        modeGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
        modeGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, 106));

        _cardCloud = new StudioModeCard(
            "Cloud", "Transcribe with your speech provider.", cloud: true)
        { Margin = new Padding(0, 0, 7, 0) };

        _cardLocal = new StudioModeCard(
            "On-device", "Use a downloaded voice pack offline.", cloud: false)
        { Margin = new Padding(7, 0, 0, 0) };

        _cardCloud.Click += (_, _) => SwitchModeFromCard(SpeechEngineMode.Cloud);
        _cardLocal.Click += (_, _) => SwitchModeFromCard(SpeechEngineMode.Local);

        modeGrid.Controls.Add(_cardCloud, 0, 0);
        modeGrid.Controls.Add(_cardLocal, 1, 0);
        AddRow(stack, modeGrid);

        var recentTitle = StudioTheme.CreateLabel("Latest dictation", size: 12.5f, style: FontStyle.Bold, backColor: StudioTheme.Bg);
        recentTitle.Margin = new Padding(0, 2, 0, 8);
        AddRow(stack, recentTitle);
        var recent = new StudioCard { Padding = new Padding(18, 12, 18, 14) };
        var recentGrid = CreateCardGrid(2);
        recentGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        recentGrid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        _recentText = StudioTheme.CreateLabel("", size: 10.2f, style: FontStyle.Bold);
        _recentText.AutoSize = false;
        _recentText.Height = 24;
        _recentText.Dock = DockStyle.Top;
        _recentText.AutoEllipsis = true;
        _recentText.Margin = new Padding(0, 4, 12, 2);
        _recentMeta = StudioTheme.CreateLabel("", true, 8.8f, wrap: true);
        _recentMeta.Margin = new Padding(0, 4, 0, 0);
        var history = new StudioButton("Open history") { Size = new Size(118, 34), Anchor = AnchorStyles.Right, Margin = new Padding(8, 0, 0, 0) };
        history.Click += (_, _) => SelectPage(5);
        AppendAutoRow(recentGrid, (_recentText, 1), (history, 1));
        AppendAutoRow(recentGrid, (_recentMeta, 2));
        recent.Controls.Add(recentGrid);
        AddRow(stack, recent);

        return page;
    }

    private void SwitchModeFromCard(SpeechEngineMode mode)
    {
        _workingSettings.EngineMode = mode;
        _cmbEngineMode.SelectedIndex = mode == SpeechEngineMode.Local ? 1 : 0;
        SaveAndApplySettings(quiet: true);
    }

    private StudioFlowPanel CreateProviderLinksBar(string caption, (string Label, string Url, Action? OnOpened)[] links)
    {
        var row = new StudioFlowPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = true,
            BackColor = StudioTheme.CardBg,
            Margin = Padding.Empty
        };

        var lbl = StudioTheme.CreateLabel(caption, true, 8.5f);
        lbl.Margin = new Padding(0, 5, 10, 4);
        row.Controls.Add(lbl);

        foreach (var (label, url, onOpened) in links)
        {
            var link = new StudioLink(label, url);
            link.Click += (_, _) =>
            {
                OpenProviderUrl(url);
                onOpened?.Invoke();
            };
            row.Controls.Add(link);
        }

        return row;
    }

    private void OpenProviderUrl(string url)
    {
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            MessageBox.Show(this, $"Could not open {url}\n\n{ex.Message}", "Open Link", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
    }

    private Panel BuildVoiceSetupPage()
    {
        var (page, stack) = CreateScrollablePage();

        AddSectionHeader(stack,
            "Voice setup",
            "Choose where speech is transcribed and which language you speak.");

        // 1. Voice Mode & Language Card
        var engineCard = new StudioCard();
        var eg = CreateCardGrid(2);
        eg.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 48f));
        eg.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 52f));

        var lblMode = StudioTheme.CreateLabel("Transcription mode", false, 8.8f, FontStyle.Bold);
        var lblLang = StudioTheme.CreateLabel("Spoken language", false, 8.8f, FontStyle.Bold);
        lblMode.Margin = new Padding(0, 0, 12, 4);
        lblLang.Margin = new Padding(0, 0, 0, 4);

        _cmbEngineMode = new StudioDropdown();
        _cmbEngineMode.Dock = DockStyle.Fill;
        _cmbEngineMode.Margin = new Padding(0, 0, 12, 8);
        _cmbEngineMode.Items.AddRange(["Cloud provider", "On-device"]);

        _cmbLanguage = new StudioDropdown();
        _cmbLanguage.Dock = DockStyle.Fill;
        _cmbLanguage.Margin = new Padding(0, 0, 0, 8);
        foreach (var opt in LanguageOptions)
        {
            _cmbLanguage.Items.Add(opt);
        }

        var langTip = StudioTheme.CreateLabel(
            "Hinglish keeps Hindi words in Roman letters alongside your English text.",
            true, 8.4f, wrap: true);
        langTip.Margin = new Padding(0, 2, 0, 0);

        AppendAutoRow(eg, (lblMode, 1), (lblLang, 1));
        AppendAutoRow(eg, (_cmbEngineMode, 1), (_cmbLanguage, 1));
        AppendAutoRow(eg, (langTip, 2));
        engineCard.Controls.Add(eg);
        AddRow(stack, engineCard);

        // 2. Cloud API Card
        var cloudCard = new StudioCard();
        var cg = CreateCardGrid(3);
        cg.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 44f));
        cg.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 56f));
        cg.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        var lblSvc = StudioTheme.CreateLabel("Cloud provider", false, 8.8f, FontStyle.Bold);
        var lblKey = StudioTheme.CreateLabel("API key", false, 8.8f, FontStyle.Bold);
        lblSvc.Margin = new Padding(0, 0, 12, 4);
        lblKey.Margin = new Padding(0, 0, 8, 4);

        _cmbCloudPreset = new StudioDropdown();
        _cmbCloudPreset.Dock = DockStyle.Fill;
        _cmbCloudPreset.Margin = new Padding(0, 0, 12, 10);
        _cmbCloudPreset.Items.AddRange(["Groq", "OpenAI", "Custom Server"]);
        _cmbCloudPreset.SelectedIndexChanged += (_, _) =>
        {
            if (_isLoadingUi) return;
            var preset = (CloudProviderPreset)_cmbCloudPreset.SelectedIndex;
            _txtCloudKey.Clear();
            if (_cmbCleanupPreset.SelectedIndex == (int)CleanupProviderPreset.SameAsCloudStt)
            {
                _txtCleanupKey.Clear();
                var cleanup = AppSettings.GetDefaultCleanup(CleanupProviderPreset.SameAsCloudStt, preset);
                _txtCleanupUrl.Text = cleanup.BaseUrl;
                _txtCleanupModel.Text = cleanup.Model;
            }
            if (preset != CloudProviderPreset.Custom)
            {
                var (url, model) = AppSettings.GetDefaultCloudStt(preset);
                _txtCloudUrl.Text = url;
                _txtCloudModel.Text = model;
            }
            else
            {
                _txtCloudUrl.Clear();
                _txtCloudModel.Clear();
                _swShowAdvancedVoice.Checked = true;
            }
        };

        _txtCloudKey = new StudioTextBox(password: true, placeholder: "Enter your provider API key");
        _txtCloudKey.Dock = DockStyle.Fill;
        _txtCloudKey.Margin = new Padding(0, 0, 8, 10);

        _btnToggleCloudKey = new StudioButton("Show") { Size = new Size(76, 36), Margin = new Padding(0, 0, 0, 10) };
        _btnToggleCloudKey.Click += (_, _) =>
        {
            _txtCloudKey.UseSystemPasswordChar = !_txtCloudKey.UseSystemPasswordChar;
            _btnToggleCloudKey.Text = _txtCloudKey.UseSystemPasswordChar ? "Show" : "Hide";
        };

        var testCloudRow = new StudioGrid
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = StudioTheme.CardBg
        };
        testCloudRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        testCloudRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        testCloudRow.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var btnTestCloud = new StudioButton("Check key") { Size = new Size(118, 34), Margin = new Padding(0, 0, 12, 0) };
        btnTestCloud.Click += async (_, _) => await TestCloudConnectionAsync();

        _lblCloudTestResult = StudioTheme.CreateLabel("Windows encrypts your saved API key on this PC.", true, 8.5f, wrap: true);
        _lblCloudTestResult.Margin = new Padding(0, 7, 0, 0);

        testCloudRow.Controls.Add(btnTestCloud, 0, 0);
        testCloudRow.Controls.Add(_lblCloudTestResult, 1, 0);

        var groqLink = AppSettings.GetCloudApiKeyPage(CloudProviderPreset.Groq)!.Value;
        var openAiLink = AppSettings.GetCloudApiKeyPage(CloudProviderPreset.OpenAI)!.Value;
        var cloudLinksRow = CreateProviderLinksBar(
            "Get API key:",
            [
                (groqLink.Label, groqLink.Url, () => _lblCloudTestResult.Text = "Opened Groq Console — create a key and paste it above."),
                (openAiLink.Label, openAiLink.Url, () => _lblCloudTestResult.Text = "Opened OpenAI API Keys — create a key and paste it above.")
            ]);
        cloudLinksRow.Margin = new Padding(0, 10, 0, 0);

        AppendAutoRow(cg, (lblSvc, 1), (lblKey, 2));
        AppendAutoRow(cg, (_cmbCloudPreset, 1), (_txtCloudKey, 1), (_btnToggleCloudKey, 1));
        AppendAutoRow(cg, (testCloudRow, 3));
        AppendAutoRow(cg, (cloudLinksRow, 3));
        cloudCard.Controls.Add(cg);
        AddRow(stack, cloudCard);

        // 3. Offline Voice Pack Card
        var localCard = new StudioCard();
        var lg = CreateCardGrid(2);
        lg.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 60f));
        lg.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 40f));

        var lblPack = StudioTheme.CreateLabel("Offline voice pack", false, 8.8f, FontStyle.Bold);
        var lblStat = StudioTheme.CreateLabel("Download status", false, 8.8f, FontStyle.Bold);
        lblPack.Margin = new Padding(0, 0, 12, 4);
        lblStat.Margin = new Padding(0, 0, 0, 4);

        _cmbLocalModel = new StudioDropdown();
        _cmbLocalModel.Dock = DockStyle.Fill;
        _cmbLocalModel.Margin = new Padding(0, 0, 12, 8);
        foreach (var spec in WhisperModelManager.Catalog)
        {
            _cmbLocalModel.Items.Add($"{spec.DisplayName} ({spec.SizeLabel})");
        }
        _cmbLocalModel.SelectedIndexChanged += (_, _) => UpdateLocalModelStatusUi();

        _lblLocalModelStatus = StudioTheme.CreateLabel("Checking...", false, 8.8f, FontStyle.Regular, wrap: true);
        _lblLocalModelStatus.Margin = new Padding(0, 3, 0, 8);

        _swLowEndPc = new StudioSwitchRow(
            "Reduce memory use",
            "Uses up to two offline inference threads and releases the model after each transcription.");

        var dlRow = new StudioGrid
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            ColumnCount = 4,
            RowCount = 2,
            BackColor = StudioTheme.CardBg,
            Margin = new Padding(0, 8, 0, 0)
        };
        dlRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        dlRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        dlRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        dlRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        dlRow.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        dlRow.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        _btnDownloadModel = new StudioButton("Download voice pack", primary: true) { Size = new Size(168, 34), Margin = new Padding(0, 0, 8, 0) };
        _btnDownloadModel.Click += async (_, _) => await DownloadOrCancelModelAsync();
        _btnDeleteModel = new StudioButton("Remove", danger: true) { Size = new Size(92, 34), Margin = new Padding(0, 0, 8, 0) };
        _btnDeleteModel.Click += (_, _) => DeleteSelectedModel();
        var btnUnloadNow = new StudioButton("Free memory") { Size = new Size(120, 34), Margin = new Padding(0, 0, 0, 0) };
        btnUnloadNow.Click += (_, _) =>
        {
            _unloadLocalModelCallback();
            RefreshReadinessAndTelemetry();
        };

        _dlMeter = new StudioMeterBar { Dock = DockStyle.Top, Height = 18, ShowPercent = true, Visible = false, Margin = new Padding(0, 10, 0, 0) };

        dlRow.Controls.Add(_btnDownloadModel, 0, 0);
        dlRow.Controls.Add(_btnDeleteModel, 1, 0);
        dlRow.Controls.Add(btnUnloadNow, 2, 0);
        dlRow.Controls.Add(_dlMeter, 0, 1);
        dlRow.SetColumnSpan(_dlMeter, 4);

        AppendAutoRow(lg, (lblPack, 1), (lblStat, 1));
        AppendAutoRow(lg, (_cmbLocalModel, 1), (_lblLocalModelStatus, 1));
        AppendAutoRow(lg, (_swLowEndPc, 2));
        AppendAutoRow(lg, (dlRow, 2));
        localCard.Controls.Add(lg);
        AddRow(stack, localCard);

        // 4. Progressive Disclosure: Advanced Toggle & Card
        var advToggleCard = new StudioCard { Padding = new Padding(18, 10, 18, 10) };
        _swShowAdvancedVoice = new StudioSwitchRow(
            "Advanced settings",
            "Configure server endpoints, model IDs, and offline performance.");
        _swShowAdvancedVoice.CheckedChanged += (_, _) => UpdateAdvancedVisibility();
        advToggleCard.Controls.Add(_swShowAdvancedVoice);
        AddRow(stack, advToggleCard);

        _voiceAdvancedCard = new StudioCard { Visible = false };
        var advGrid = CreateCardGrid(2);
        advGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
        advGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));

        var lUrl = StudioTheme.CreateLabel("Cloud API Endpoint URL", true, 8.6f, FontStyle.Bold);
        var lMod = StudioTheme.CreateLabel("Cloud Model ID", true, 8.6f, FontStyle.Bold);
        lUrl.Margin = new Padding(0, 0, 12, 4);
        lMod.Margin = new Padding(0, 0, 0, 4);

        _txtCloudUrl = new StudioTextBox();
        _txtCloudUrl.Dock = DockStyle.Fill;
        _txtCloudUrl.Margin = new Padding(0, 0, 12, 12);

        _txtCloudModel = new StudioTextBox();
        _txtCloudModel.Dock = DockStyle.Fill;
        _txtCloudModel.Margin = new Padding(0, 0, 0, 12);

        var lCache = StudioTheme.CreateLabel("Unload Offline Model After", true, 8.6f, FontStyle.Bold);
        var lThreads = StudioTheme.CreateLabel("Offline CPU Threads", true, 8.6f, FontStyle.Bold);
        lCache.Margin = new Padding(0, 0, 12, 4);
        lThreads.Margin = new Padding(0, 0, 0, 4);

        _cmbIdleUnload = new StudioDropdown();
        _cmbIdleUnload.Dock = DockStyle.Fill;
        _cmbIdleUnload.Margin = new Padding(0, 0, 12, 0);
        _cmbIdleUnload.Items.AddRange(["After 2 minutes", "After 5 minutes idle", "Keep loaded in RAM", "After each dictation"]);

        _cmbCpuThreads = new StudioDropdown();
        _cmbCpuThreads.Dock = DockStyle.Fill;
        _cmbCpuThreads.Items.AddRange(["Automatic", "2 threads", "3 threads", "4 threads", "6 threads"]);

        AppendAutoRow(advGrid, (lUrl, 1), (lMod, 1));
        AppendAutoRow(advGrid, (_txtCloudUrl, 1), (_txtCloudModel, 1));
        AppendAutoRow(advGrid, (lCache, 1), (lThreads, 1));
        AppendAutoRow(advGrid, (_cmbIdleUnload, 1), (_cmbCpuThreads, 1));

        _voiceAdvancedCard.Controls.Add(advGrid);
        AddRow(stack, _voiceAdvancedCard);

        void ShowSelectedEngine()
        {
            bool onDevice = _cmbEngineMode.SelectedIndex == 1;
            localCard.Visible = onDevice;
            cloudCard.Visible = !onDevice;
        }
        _cmbEngineMode.SelectedIndexChanged += (_, _) => ShowSelectedEngine();
        ShowSelectedEngine();
        return page;
    }

    private Panel BuildWritingStylePage()
    {
        var (page, stack) = CreateScrollablePage();

        AddSectionHeader(stack,
            "Writing style",
            "Choose how Type Flow edits your words after transcription.");

        // 1. Cleanup Level Card
        var levelCard = new StudioCard();
        var lg = CreateCardGrid(2);
        lg.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 62f));
        lg.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 38f));

        var lEdit = StudioTheme.CreateLabel("Editing depth", false, 8.8f, FontStyle.Bold);
        var lPerf = StudioTheme.CreateLabel("Rule processing", false, 8.8f, FontStyle.Bold);
        lEdit.Margin = new Padding(0, 0, 12, 4);
        lPerf.Margin = new Padding(0, 0, 0, 4);

        _cmbCleanupLevel = new StudioDropdown();
        _cmbCleanupLevel.Dock = DockStyle.Fill;
        _cmbCleanupLevel.Margin = new Padding(0, 0, 12, 0);
        _cmbCleanupLevel.Items.AddRange(["Off — Type raw speech as-is", "Natural — clean up speech", "Polished — refine phrasing"]);

        var freeBadge = StudioTheme.CreateLabel("On this device", false, 8.8f, FontStyle.Bold, wrap: true);
        freeBadge.ForeColor = StudioTheme.Success;
        freeBadge.Margin = new Padding(0, 4, 0, 0);

        AppendAutoRow(lg, (lEdit, 1), (lPerf, 1));
        AppendAutoRow(lg, (_cmbCleanupLevel, 1), (freeBadge, 1));
        levelCard.Controls.Add(lg);
        AddRow(stack, levelCard);

        // 2. Writing Rule Switches (auto-sized rows -> all 5 switches always fully visible)
        var switchesCard = new StudioCard();
        var sg = CreateCardGrid(1);
        sg.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));

        _swLocalFiller = new StudioSwitchRow("Remove filler words & stutters", "Drops 'um', 'uh', and repeated words like 'I I want'.");
        _swBacktrackLists = new StudioSwitchRow("Fix mid-sentence changes & spoken lists", "Turns 'meet at 2, actually 3' into '3' and formats 'first... second...' lists.") { ShowTopDivider = true };
        _swGrammarPunct = new StudioSwitchRow("Auto-fix grammar, spelling & punctuation", "Fixes contractions, capitalization, Hinglish Romanization, and spoken punctuation.") { ShowTopDivider = true };
        _swAppAware = new StudioSwitchRow("Adapt style to active app", "Professional tone in Email, concise in Chat, preserves code terms in editors.") { ShowTopDivider = true };
        _swEnableAiCleanup = new StudioSwitchRow("Polish transcripts with AI", "Uses your selected provider when available.") { ShowTopDivider = true };

        AppendAutoRow(sg, (_swLocalFiller, 1));
        AppendAutoRow(sg, (_swBacktrackLists, 1));
        AppendAutoRow(sg, (_swGrammarPunct, 1));
        AppendAutoRow(sg, (_swAppAware, 1));
        AppendAutoRow(sg, (_swEnableAiCleanup, 1));
        switchesCard.Controls.Add(sg);
        AddRow(stack, switchesCard);

        // 3. Optional AI Cleanup Service Card
        var llmCard = new StudioCard();
        var cg = CreateCardGrid(3);
        cg.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 44f));
        cg.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 56f));
        cg.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        var lAi = StudioTheme.CreateLabel("AI polish provider", false, 8.8f, FontStyle.Bold);
        var lAiKey = StudioTheme.CreateLabel("API key (optional)", true, 8.6f, FontStyle.Bold);
        lAi.Margin = new Padding(0, 0, 12, 4);
        lAiKey.Margin = new Padding(0, 0, 8, 4);

        _cmbCleanupPreset = new StudioDropdown();
        _cmbCleanupPreset.Dock = DockStyle.Fill;
        _cmbCleanupPreset.Margin = new Padding(0, 0, 12, 0);
        _cmbCleanupPreset.Items.AddRange(["Same as Cloud Voice", "Groq (Free Tier)", "OpenAI", "Google Gemini (Free Tier)", "Ollama (Local PC)", "Custom"]);
        _cmbCleanupPreset.SelectedIndexChanged += (_, _) =>
        {
            if (_isLoadingUi) return;
            var preset = (CleanupProviderPreset)_cmbCleanupPreset.SelectedIndex;
            _txtCleanupKey.Clear();
            if (preset != CleanupProviderPreset.Custom)
            {
                var sttPreset = (CloudProviderPreset)Math.Max(0, _cmbCloudPreset.SelectedIndex);
                var (url, model) = AppSettings.GetDefaultCleanup(preset, sttPreset);
                _txtCleanupUrl.Text = url;
                _txtCleanupModel.Text = model;
            }
            else
            {
                _txtCleanupUrl.Clear();
                _txtCleanupModel.Clear();
                _swShowAdvancedVoice.Checked = true;
            }
        };

        _txtCleanupKey = new StudioTextBox(password: true, placeholder: "Optional separate key");
        _txtCleanupKey.Dock = DockStyle.Fill;
        _txtCleanupKey.Margin = new Padding(0, 0, 8, 0);

        _btnToggleCleanupKey = new StudioButton("Show") { Size = new Size(76, 36) };
        _btnToggleCleanupKey.Click += (_, _) =>
        {
            _txtCleanupKey.UseSystemPasswordChar = !_txtCleanupKey.UseSystemPasswordChar;
            _btnToggleCleanupKey.Text = _txtCleanupKey.UseSystemPasswordChar ? "Show" : "Hide";
        };

        var groqAi = AppSettings.GetCleanupApiKeyPage(CleanupProviderPreset.Groq, CloudProviderPreset.Groq)!.Value;
        var openAi = AppSettings.GetCleanupApiKeyPage(CleanupProviderPreset.OpenAI, CloudProviderPreset.Groq)!.Value;
        var gemini = AppSettings.GetCleanupApiKeyPage(CleanupProviderPreset.GoogleGemini, CloudProviderPreset.Groq)!.Value;
        var ollama = AppSettings.GetCleanupApiKeyPage(CleanupProviderPreset.Ollama, CloudProviderPreset.Groq)!.Value;
        var cleanupLinksRow = CreateProviderLinksBar(
            "Get API key:",
            [
                ("Groq (Free)", groqAi.Url, null),
                ("OpenAI", openAi.Url, null),
                ("Google Gemini (Free)", gemini.Url, null),
                ("Ollama (Local)", ollama.Url, null)
            ]);
        cleanupLinksRow.Margin = new Padding(0, 10, 0, 0);

        AppendAutoRow(cg, (lAi, 1), (lAiKey, 2));
        AppendAutoRow(cg, (_cmbCleanupPreset, 1), (_txtCleanupKey, 1), (_btnToggleCleanupKey, 1));
        AppendAutoRow(cg, (cleanupLinksRow, 3));
        llmCard.Controls.Add(cg);
        AddRow(stack, llmCard);

        _cleanupAdvancedCard = new StudioCard { Visible = false };
        var cAdv = CreateCardGrid(2);
        cAdv.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
        cAdv.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));

        var lCUrl = StudioTheme.CreateLabel("AI Polish Endpoint URL", true, 8.6f, FontStyle.Bold);
        var lCMod = StudioTheme.CreateLabel("AI Polish Model", true, 8.6f, FontStyle.Bold);
        lCUrl.Margin = new Padding(0, 0, 12, 4);
        lCMod.Margin = new Padding(0, 0, 0, 4);

        _txtCleanupUrl = new StudioTextBox();
        _txtCleanupUrl.Dock = DockStyle.Fill;
        _txtCleanupUrl.Margin = new Padding(0, 0, 12, 0);

        _txtCleanupModel = new StudioTextBox();
        _txtCleanupModel.Dock = DockStyle.Fill;

        AppendAutoRow(cAdv, (lCUrl, 1), (lCMod, 1));
        AppendAutoRow(cAdv, (_txtCleanupUrl, 1), (_txtCleanupModel, 1));
        _cleanupAdvancedCard.Controls.Add(cAdv);
        AddRow(stack, _cleanupAdvancedCard);

        return page;
    }

    private Panel BuildKeysMicPage()
    {
        var (page, stack) = CreateScrollablePage();

        AddSectionHeader(stack,
            "Keys & mic",
            "Set your shortcuts, microphone, and typing preferences.");

        var hkCard = new StudioCard();
        var grid = CreateCardGrid(2);
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));

        var lHold = StudioTheme.CreateLabel("Push-to-talk shortcut", false, 8.8f, FontStyle.Bold);
        var lToggle = StudioTheme.CreateLabel("Hands-free shortcut", false, 8.8f, FontStyle.Bold);
        lHold.Margin = new Padding(0, 0, 12, 4);
        lToggle.Margin = new Padding(0, 0, 0, 4);

        _editHold = new StudioButton { Dock = DockStyle.Fill, Height = 36, Margin = new Padding(0, 0, 12, 12) };
        _editToggle = new StudioButton { Dock = DockStyle.Fill, Height = 36, Margin = new Padding(0, 0, 0, 12) };
        _editHold.Click += (_, _) => EditShortcut(true);
        _editToggle.Click += (_, _) => EditShortcut(false);

        var lMic = StudioTheme.CreateLabel("Microphone", false, 8.8f, FontStyle.Bold);
        var lPill = StudioTheme.CreateLabel("Recording indicator", false, 8.8f, FontStyle.Bold);
        lMic.Margin = new Padding(0, 0, 12, 4);
        lPill.Margin = new Padding(0, 0, 0, 4);

        _cmbMic = new StudioDropdown();
        _cmbMic.Dock = DockStyle.Fill;
        _cmbMic.Margin = new Padding(0, 0, 12, 12);
        RefreshMicList();

        _cmbPillPos = new StudioDropdown();
        _cmbPillPos.Dock = DockStyle.Fill;
        _cmbPillPos.Margin = new Padding(0, 0, 0, 12);
        _cmbPillPos.Items.AddRange(["Bottom Center (Above Taskbar)", "Top Center (Compact Pill)"]);

        var lPaste = StudioTheme.CreateLabel("Text insertion", false, 8.8f, FontStyle.Bold);
        lPaste.Margin = new Padding(0, 0, 12, 4);

        _cmbPasteMode = new StudioDropdown();
        _cmbPasteMode.Dock = DockStyle.Fill;
        _cmbPasteMode.Margin = new Padding(0, 0, 12, 0);
        _cmbPasteMode.Items.AddRange(["Clipboard paste", "Unicode typing"]);

        var lPasteHint = StudioTheme.CreateLabel(
            "Clipboard paste is fastest; Unicode typing leaves clipboard history untouched.",
            true, 8.5f, wrap: true);
        lPasteHint.Margin = new Padding(0, 6, 0, 0);

        AppendAutoRow(grid, (lHold, 1), (lToggle, 1));
        AppendAutoRow(grid, (_editHold, 1), (_editToggle, 1));
        var shortcutHint = StudioTheme.CreateLabel("Click a shortcut to change it. Hold push-to-talk while speaking and release to finish.", true, 9f, wrap: true);
        shortcutHint.Margin = new Padding(0, 0, 0, 14);
        AppendAutoRow(grid, (shortcutHint, 2));
        AppendAutoRow(grid, (lMic, 1), (lPill, 1));
        AppendAutoRow(grid, (_cmbMic, 1), (_cmbPillPos, 1));
        AppendAutoRow(grid, (lPaste, 1));
        AppendAutoRow(grid, (_cmbPasteMode, 1), (lPasteHint, 1));
        hkCard.Controls.Add(grid);
        AddRow(stack, hkCard);

        var swCard = new StudioCard();
        var swGrid = CreateCardGrid(1);
        swGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));

        _swAutoStopPause = new StudioSwitchRow("Auto-stop hands-free after silence", "Automatically finishes dictation after 1.5 seconds of quiet.");
        _swRestoreClip = new StudioSwitchRow("Restore previous clipboard after pasting", "Keeps whatever text you had copied before dictating.") { ShowTopDivider = true };
        _swStartup = new StudioSwitchRow("Start with Windows", "Open Type Flow in the system tray when you sign in.") { ShowTopDivider = true };

        AppendAutoRow(swGrid, (_swAutoStopPause, 1));
        AppendAutoRow(swGrid, (_swRestoreClip, 1));
        AppendAutoRow(swGrid, (_swStartup, 1));
        swCard.Controls.Add(swGrid);
        AddRow(stack, swCard);

        return page;
    }

    private void EditShortcut(bool hold)
    {
        string title = hold ? "Push-to-talk shortcut" : "Hands-free shortcut";
        var next = ShortcutEditor.Record(this, _hotkeys, title);
        if (next is null) return;
        if (next.Enabled && next.SameAs(hold ? _toggleDraft : _holdDraft))
        {
            _lblSaveStatus.ForeColor = StudioTheme.Danger;
            _lblSaveStatus.Text = "That shortcut is already assigned. Choose a different combination.";
            return;
        }
        if (hold) _holdDraft = next;
        else _toggleDraft = next;
        UpdateShortcutButtons();
        _lblSaveStatus.ForeColor = StudioTheme.Ink2;
        _lblSaveStatus.Text = "Save changes to use your new shortcuts.";
    }

    private void UpdateShortcutButtons()
    {
        _editHold.Text = ShortcutEditor.Display(_holdDraft);
        _editHold.AccessibleName = $"Change push-to-talk shortcut, {_editHold.Text}";
        _editToggle.Text = ShortcutEditor.Display(_toggleDraft);
        _editToggle.AccessibleName = $"Change hands-free shortcut, {_editToggle.Text}";
    }

    private static Panel CreateEmptyState(string glyph, string title, string detail, out Label name, out Label hint)
    {
        var panel = new Panel { Dock = DockStyle.Fill, BackColor = StudioTheme.CardTop, AccessibleName = title };
        var content = new StudioGrid { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 5, Margin = Padding.Empty };
        content.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        content.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
        content.RowStyles.Add(new RowStyle(SizeType.Absolute, 43));
        content.RowStyles.Add(new RowStyle(SizeType.Absolute, 29));
        content.RowStyles.Add(new RowStyle(SizeType.Absolute, 29));
        content.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
        var icon = new Label { Text = glyph, Font = StudioTheme.Symbol(20), ForeColor = StudioTheme.Accent, TextAlign = ContentAlignment.MiddleCenter, Dock = DockStyle.Fill };
        name = new Label { Text = title, Font = StudioTheme.Display(13), ForeColor = StudioTheme.Ink, TextAlign = ContentAlignment.MiddleCenter, Dock = DockStyle.Fill };
        hint = new Label { Text = detail, Font = StudioTheme.Ui(9.3f), ForeColor = StudioTheme.Ink2, TextAlign = ContentAlignment.TopCenter, Dock = DockStyle.Fill };
        content.Controls.Add(icon, 0, 1);
        content.Controls.Add(name, 0, 2);
        content.Controls.Add(hint, 0, 3);
        panel.Controls.Add(content);
        return panel;
    }

    private Panel BuildDictionaryPage()
    {
        var (page, stack) = CreateScrollablePage();

        AddSectionHeader(stack,
            "Dictionary",
            "Save names, preferred spellings, and phrases you want to expand as you speak.");

        var addCard = new StudioCard();
        var addGrid = CreateCardGrid(4);
        addGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 28f));
        addGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 28f));
        addGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 44f));
        addGrid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        var lType = StudioTheme.CreateLabel("Rule type", false, 8.6f, FontStyle.Bold);
        var lTrig = StudioTheme.CreateLabel("When I say", false, 8.6f, FontStyle.Bold);
        var lRep = StudioTheme.CreateLabel("Type instead", false, 8.6f, FontStyle.Bold);
        lType.Margin = lTrig.Margin = lRep.Margin = new Padding(0, 0, 10, 4);

        _cmbDictKind = new StudioDropdown();
        _cmbDictKind.Dock = DockStyle.Fill;
        _cmbDictKind.Margin = new Padding(0, 0, 10, 0);
        _cmbDictKind.Items.AddRange(["Exact Spelling", "Voice Shortcut"]);
        _cmbDictKind.SelectedIndex = 0;

        _txtDictTrigger = new StudioTextBox(placeholder: "e.g. my email");
        _txtDictTrigger.Dock = DockStyle.Fill;
        _txtDictTrigger.Margin = new Padding(0, 0, 10, 0);

        _txtDictReplacement = new StudioTextBox(placeholder: "e.g. name@company.com");
        _txtDictReplacement.Dock = DockStyle.Fill;
        _txtDictReplacement.Margin = new Padding(0, 0, 10, 0);

        var btnAdd = new StudioButton("Add rule", primary: true) { Size = new Size(104, 36), Margin = Padding.Empty };
        btnAdd.Click += (_, _) => AddDictionaryItem();

        AppendAutoRow(addGrid, (lType, 1), (lTrig, 1), (lRep, 1));
        AppendAutoRow(addGrid, (_cmbDictKind, 1), (_txtDictTrigger, 1), (_txtDictReplacement, 1), (btnAdd, 1));
        addCard.Controls.Add(addGrid);
        AddRow(stack, addCard);

        var listCard = new StudioCard();
        var listGrid = CreateCardGrid(1);
        listGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));

        var dictWrap = new Panel
        {
            Dock = DockStyle.Top,
            Height = 228,
            Padding = new Padding(1),
            BackColor = StudioTheme.Line
        };
        _lvDictionary = new StudioListView
        {
            Dock = DockStyle.Fill,
            View = View.Details,
            FullRowSelect = true,
            Font = StudioTheme.Ui(9.0f)
        };
        _lvDictionary.Columns.Add("Type", 130);
        _lvDictionary.Columns.Add("When I say", 210);
        _lvDictionary.Columns.Add("Result Typed", 320);
        StudioTheme.ApplyTableStyle(_lvDictionary);
        _lvDictionary.SizeChanged += (_, _) => ResizeDictionaryColumns();
        dictWrap.Controls.Add(_lvDictionary);
        _dictionaryEmpty = CreateEmptyState("\uE82D", "Your dictionary is empty", "Add a spelling or a voice shortcut using the fields above.", out _, out _);
        dictWrap.Controls.Add(_dictionaryEmpty);
        _dictionaryEmpty.BringToFront();

        var btnDeleteDict = new StudioButton("Remove selected", danger: true) { Size = new Size(152, 34), Margin = new Padding(0, 12, 0, 0) };
        btnDeleteDict.Enabled = false;
        _lvDictionary.SelectedIndexChanged += (_, _) => btnDeleteDict.Enabled = _lvDictionary.SelectedItems.Count > 0;
        btnDeleteDict.Click += (_, _) => DeleteSelectedDictionaryItem();

        AppendAutoRow(listGrid, (dictWrap, 1));
        AppendAutoRow(listGrid, (btnDeleteDict, 1));
        listCard.Controls.Add(listGrid);
        AddRow(stack, listCard);

        return page;
    }

    private Panel BuildHistoryPage()
    {
        var (page, stack) = CreateScrollablePage();

        AddSectionHeader(stack,
            "History",
            "Search your saved dictations. Select a transcript to read or copy it.");

        var histCard = new StudioCard();
        var hg = CreateCardGrid(1);
        hg.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));

        var searchRow = new StudioGrid
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            ColumnCount = 4,
            RowCount = 1,
            BackColor = StudioTheme.CardBg,
            Margin = new Padding(0, 0, 0, 10)
        };
        searchRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        searchRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        searchRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        searchRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        searchRow.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        _txtHistorySearch = new StudioTextBox(placeholder: "Search past transcripts or app name...");
        _txtHistorySearch.Dock = DockStyle.Fill;
        _txtHistorySearch.Margin = new Padding(0, 0, 10, 0);
        _txtHistorySearch.TextChanged += (_, _) => RefreshHistoryList();

        var btnCopy = new StudioButton("Copy text", primary: true) { Size = new Size(98, 36), Margin = new Padding(0, 0, 6, 0) };
        btnCopy.Click += (_, _) =>
        {
            if (!string.IsNullOrEmpty(_txtHistoryDetail.Text))
            {
                Clipboard.SetText(_txtHistoryDetail.Text);
                btnCopy.Text = "Copied";
            }
        };

        var btnDel = new StudioButton("Delete") { Size = new Size(82, 36), Margin = new Padding(0, 0, 6, 0) };
        btnDel.Click += (_, _) =>
        {
            if (_lvHistory.SelectedItems.Count > 0 && _lvHistory.SelectedItems[0].Tag is TranscriptRecord rec)
            {
                _historyStore.Delete(rec.Id);
                RefreshHistoryList();
            }
        };

        _clearHistory = new StudioButton("Clear all", danger: true)
        {
            Size = new Size(108, 36),
            Margin = Padding.Empty,
            ArmedConfirmation = true,
            ArmedText = "Confirm?"
        };
        _clearHistory.ConfirmedClick += (_, _) =>
        {
            _historyStore.Clear();
            _txtHistoryDetail.Clear();
            RefreshHistoryList();
        };

        searchRow.Controls.Add(_txtHistorySearch, 0, 0);
        searchRow.Controls.Add(btnCopy, 1, 0);
        searchRow.Controls.Add(btnDel, 2, 0);
        searchRow.Controls.Add(_clearHistory, 3, 0);

        var histWrap = new Panel
        {
            Dock = DockStyle.Top,
            Height = 232,
            Padding = new Padding(1),
            BackColor = StudioTheme.Line,
            Margin = new Padding(0, 0, 0, 10)
        };
        _lvHistory = new StudioListView
        {
            Dock = DockStyle.Fill,
            View = View.Details,
            FullRowSelect = true,
            Font = StudioTheme.Ui(8.9f)
        };
        _lvHistory.Columns.Add("When", 110);
        _lvHistory.Columns.Add("App", 90);
        _lvHistory.Columns.Add("Mode", 110);
        _lvHistory.Columns.Add("Speed", 68);
        _lvHistory.Columns.Add("Text", 260);
        StudioTheme.ApplyTableStyle(_lvHistory);
        _lvHistory.SizeChanged += (_, _) => ResizeHistoryColumns();
        _lvHistory.SelectedIndexChanged += (_, _) =>
        {
            var selection = _lvHistory.SelectedItems.Count > 0 ? _lvHistory.SelectedItems[0].Tag as TranscriptRecord : null;
            _txtHistoryDetail.Text = selection?.FinalText ?? "";
            _txtHistoryDetail.Visible = selection is not null;
            btnCopy.Text = "Copy text";
            btnCopy.Enabled = btnDel.Enabled = selection is not null;
        };
        btnCopy.Enabled = btnDel.Enabled = false;
        histWrap.Controls.Add(_lvHistory);
        _historyEmpty = CreateEmptyState("\uE81C", "No dictations yet", "Completed dictations are saved here on this PC.", out _emptyHistoryTitle, out _emptyHistoryHint);
        histWrap.Controls.Add(_historyEmpty);
        _historyEmpty.BringToFront();

        _txtHistoryDetail = new StudioTextBox(placeholder: "Click any row above to read or copy the full text...", multiline: true, readOnly: true)
        {
            Dock = DockStyle.Top,
            Height = 112,
            Visible = false
        };

        AppendAutoRow(hg, (searchRow, 1));
        AppendAutoRow(hg, (histWrap, 1));
        AppendAutoRow(hg, (_txtHistoryDetail, 1));
        histCard.Controls.Add(hg);
        AddRow(stack, histCard);

        return page;
    }

    private static readonly LanguageOption[] LanguageOptions =
    [
        new("hinglish-en", "Hinglish + English"),
        new("auto", "Detect language automatically"),
        new("en", "English"),
        new("hi", "Hindi (Devanagari)"),
        new("es", "Spanish"),
        new("fr", "French"),
        new("de", "German"),
        new("pt", "Portuguese"),
        new("ja", "Japanese"),
        new("zh", "Chinese")
    ];

    private void LoadValuesIntoControls()
    {
        _isLoadingUi = true;
        try
        {
            _cmbEngineMode.SelectedIndex = _workingSettings.EngineMode == SpeechEngineMode.Local ? 1 : 0;
            _cardCloud.Selected = _workingSettings.EngineMode == SpeechEngineMode.Cloud;
            _cardLocal.Selected = _workingSettings.EngineMode == SpeechEngineMode.Local;

            int langIdx = Array.FindIndex(LanguageOptions, l => string.Equals(l.Code, _workingSettings.Language, StringComparison.OrdinalIgnoreCase));
            _cmbLanguage.SelectedIndex = langIdx >= 0 ? langIdx : 0;

            _cmbCloudPreset.SelectedIndex = Math.Clamp((int)_workingSettings.CloudSttPreset, 0, 2);
            _txtCloudKey.Text = _workingSettings.CloudSttApiKey;
            _txtCloudUrl.Text = _workingSettings.CloudSttBaseUrl;
            _txtCloudModel.Text = _workingSettings.CloudSttModel;

            int modelIdx = WhisperModelManager.Catalog
                .Select((m, i) => (m, i))
                .FirstOrDefault(x => string.Equals(x.m.Id, _workingSettings.LocalModelId, StringComparison.OrdinalIgnoreCase)).i;
            _cmbLocalModel.SelectedIndex = modelIdx;
            UpdateLocalModelStatusUi();

            _cmbIdleUnload.SelectedIndex = _workingSettings.LocalModelIdleUnloadSeconds switch
            {
                0 => 3,
                < 0 => 2,
                300 => 1,
                _ => 0
            };

            _cmbCpuThreads.SelectedIndex = _workingSettings.LocalCpuThreads switch
            {
                2 => 1,
                3 => 2,
                4 => 3,
                6 => 4,
                _ => 0
            };

            _swLowEndPc.Checked = _workingSettings.LowEndPcMode;
            _swShowAdvancedVoice.Checked = _workingSettings.CloudSttPreset == CloudProviderPreset.Custom ||
                _workingSettings.CleanupPreset == CleanupProviderPreset.Custom;
            UpdateAdvancedVisibility();

            _cmbCleanupLevel.SelectedIndex = Math.Clamp((int)_workingSettings.CleanupLevel, 0, 2);
            _swLocalFiller.Checked = _workingSettings.EnableLocalFillerRemoval;
            _swBacktrackLists.Checked = _workingSettings.EnableBacktrackingAndLists;
            _swGrammarPunct.Checked = _workingSettings.EnableGrammarAndPunctuation;
            _swAppAware.Checked = _workingSettings.EnableAppAwareFormatting;
            _swEnableAiCleanup.Checked = _workingSettings.EnableAiCleanup;
            _cmbCleanupPreset.SelectedIndex = Math.Clamp((int)_workingSettings.CleanupPreset, 0, 5);
            _txtCleanupUrl.Text = _workingSettings.CleanupBaseUrl;
            _txtCleanupModel.Text = _workingSettings.CleanupModel;
            _txtCleanupKey.Text = _workingSettings.CleanupApiKey;

            _holdDraft = _workingSettings.GetHoldShortcut();
            _toggleDraft = _workingSettings.GetToggleShortcut();
            UpdateShortcutButtons();

            _cmbPillPos.SelectedIndex = _workingSettings.PillPosition == OverlayPosition.TopNotch ? 1 : 0;
            _cmbPasteMode.SelectedIndex = _workingSettings.PasteMode == PasteMode.UnicodeTyping ? 1 : 0;
            _swAutoStopPause.Checked = _workingSettings.EnableAutoStopOnPause;
            _swRestoreClip.Checked = _workingSettings.RestoreClipboardAfterPaste;
            _swStartup.Checked = StartupManager.IsEnabled();
        }
        finally
        {
            _isLoadingUi = false;
        }
    }

    private void UpdateAdvancedVisibility()
    {
        bool show = _swShowAdvancedVoice.Checked;
        if (_voiceAdvancedCard.Visible == show && _cleanupAdvancedCard.Visible == show)
        {
            return;
        }

        _voiceAdvancedCard.Parent?.SuspendLayout();
        _cleanupAdvancedCard.Parent?.SuspendLayout();
        _voiceAdvancedCard.Visible = show;
        _cleanupAdvancedCard.Visible = show;
        _voiceAdvancedCard.Parent?.ResumeLayout(true);
        _cleanupAdvancedCard.Parent?.ResumeLayout(true);
        if (_activePageIndex != 1) _pageLaidOutWidth[1] = 0;
        if (_activePageIndex != 2) _pageLaidOutWidth[2] = 0;
    }

    private void SaveAndApplySettings(bool quiet = false)
    {
        _workingSettings.EngineMode = _cmbEngineMode.SelectedIndex == 1 ? SpeechEngineMode.Local : SpeechEngineMode.Cloud;
        _workingSettings.Language = (_cmbLanguage.SelectedItem as LanguageOption)?.Code ?? "hinglish-en";

        _workingSettings.CloudSttPreset = (CloudProviderPreset)Math.Clamp(_cmbCloudPreset.SelectedIndex, 0, 2);
        _workingSettings.CloudSttApiKey = _txtCloudKey.Text.Trim();
        _workingSettings.CloudSttBaseUrl = _txtCloudUrl.Text.Trim();
        _workingSettings.CloudSttModel = _txtCloudModel.Text.Trim();

        int localModelIdx = Math.Clamp(_cmbLocalModel.SelectedIndex, 0, WhisperModelManager.Catalog.Count - 1);
        _workingSettings.LocalModelId = WhisperModelManager.Catalog[localModelIdx].Id;
        _workingSettings.LocalModelIdleUnloadSeconds = _cmbIdleUnload.SelectedIndex switch
        {
            3 => 0,
            2 => -1,
            1 => 300,
            _ => 120
        };
        _workingSettings.LocalCpuThreads = _cmbCpuThreads.SelectedIndex switch
        {
            1 => 2,
            2 => 3,
            3 => 4,
            4 => 6,
            _ => 0
        };
        _workingSettings.LowEndPcMode = _swLowEndPc.Checked;

        _workingSettings.CleanupLevel = (CleanupLevel)Math.Clamp(_cmbCleanupLevel.SelectedIndex, 0, 2);
        _workingSettings.EnableLocalFillerRemoval = _swLocalFiller.Checked;
        _workingSettings.EnableBacktrackingAndLists = _swBacktrackLists.Checked;
        _workingSettings.EnableGrammarAndPunctuation = _swGrammarPunct.Checked;
        _workingSettings.EnableAppAwareFormatting = _swAppAware.Checked;
        _workingSettings.EnableAiCleanup = _swEnableAiCleanup.Checked;
        _workingSettings.CleanupPreset = (CleanupProviderPreset)Math.Clamp(_cmbCleanupPreset.SelectedIndex, 0, 5);
        _workingSettings.CleanupBaseUrl = _txtCleanupUrl.Text.Trim();
        _workingSettings.CleanupModel = _txtCleanupModel.Text.Trim();
        _workingSettings.CleanupApiKey = _txtCleanupKey.Text.Trim();

        _workingSettings.HoldKeys = [.. _holdDraft.Keys];
        _workingSettings.ToggleKeys = [.. _toggleDraft.Keys];

        if (_cmbMic.SelectedItem is AudioDeviceItem micItem)
        {
            _workingSettings.SelectedMicDeviceNumber = micItem.DeviceNumber;
        }

        _workingSettings.PillPosition = _cmbPillPos.SelectedIndex == 1 ? OverlayPosition.TopNotch : OverlayPosition.BottomCenter;
        _workingSettings.PasteMode = _cmbPasteMode.SelectedIndex == 1 ? PasteMode.UnicodeTyping : PasteMode.ClipboardCtrlV;
        _workingSettings.EnableAutoStopOnPause = _swAutoStopPause.Checked;
        _workingSettings.RestoreClipboardAfterPaste = _swRestoreClip.Checked;
        _workingSettings.LaunchAtStartup = _swStartup.Checked;
        _workingSettings.StartupPromptAsked = true;

        if (StartupManager.IsEnabled() != _workingSettings.LaunchAtStartup)
        {
            StartupManager.SetEnabled(_workingSettings.LaunchAtStartup);
        }
        _settingsStore.Save(_workingSettings);
        _applySettingsCallback(_workingSettings.Clone());

        _cardCloud.Selected = _workingSettings.EngineMode == SpeechEngineMode.Cloud;
        _cardLocal.Selected = _workingSettings.EngineMode == SpeechEngineMode.Local;
        RefreshReadinessAndTelemetry();

        if (!quiet)
        {
            _lblSaveStatus.ForeColor = StudioTheme.Ink3;
            _lblSaveStatus.Text = $"Saved at {DateTime.Now:HH:mm:ss}. Changes are active now.";
        }
    }

    internal void RefreshStartupStateFromSettings(bool enabled)
    {
        if (IsDisposed) return;

        _workingSettings.LaunchAtStartup = enabled;
        _workingSettings.StartupPromptAsked = true;
        _isLoadingUi = true;
        try
        {
            _swStartup.Checked = enabled;
        }
        finally
        {
            _isLoadingUi = false;
        }
    }

    private bool NeedsConfiguration()
    {
        if (_workingSettings.EngineMode == SpeechEngineMode.Cloud)
        {
            return _workingSettings.CloudSttPreset != CloudProviderPreset.Custom &&
                   string.IsNullOrWhiteSpace(_workingSettings.CloudSttApiKey);
        }

        return _modelManager.ResolveActiveModelId(_workingSettings, out _) is null;
    }

    private void RefreshReadinessAndTelemetry()
    {
        if (IsDisposed) return;

        double ramMb = Environment.WorkingSet / (1024.0 * 1024.0);
        string memText = $"Memory   {ramMb:F0} MB";
        if (!string.Equals(_lastMemText, memText, StringComparison.Ordinal))
        {
            _lastMemText = memText;
            _lblSideMem.Text = memText;
        }

        string guardText = _workingSettings.LowEndPcMode ? "Low-memory mode on" : "Low-memory mode off";
        if (!string.Equals(_lastGuardText, guardText, StringComparison.Ordinal))
        {
            _lastGuardText = guardText;
            _lblSideGuard.Text = guardText;
        }

        _dictationBanner.SetShortcuts(_workingSettings.GetHoldShortcut(), _workingSettings.GetToggleShortcut());
        string holdDisp = ShortcutEditor.Display(_workingSettings.GetHoldShortcut());
        bool modelDownloaded = _workingSettings.EngineMode == SpeechEngineMode.Local &&
                               _modelManager.ResolveActiveModelId(_workingSettings, out _) is not null;
        bool multiDownloaded = _workingSettings.EngineMode == SpeechEngineMode.Local &&
                               AppSettings.RequiresMultilingualModel(_workingSettings.Language) &&
                               _workingSettings.LocalModelId.EndsWith(".en", StringComparison.OrdinalIgnoreCase) &&
                               WhisperModelManager.MultilingualModelFallbackOrder.Any(id => _modelManager.IsModelDownloaded(id));
        bool lowEndHeavy = _workingSettings.EngineMode == SpeechEngineMode.Local &&
                           WhisperModelManager.IsHeavyCpuModel(_workingSettings.LocalModelId) &&
                           AppSettings.DetectLowEndHardware();

        string stateKey = string.Create(null, $"{(int)_workingSettings.EngineMode}|{_workingSettings.CloudSttPreset}|{string.IsNullOrWhiteSpace(_workingSettings.CloudSttApiKey)}|{_workingSettings.Language}|{_workingSettings.LocalModelId}|{modelDownloaded}|{multiDownloaded}|{lowEndHeavy}|{_workingSettings.LocalModelIdleUnloadSeconds}|{holdDisp}");
        if (string.Equals(_lastTelemetryStateKey, stateKey, StringComparison.Ordinal))
        {
            return;
        }

        _lastTelemetryStateKey = stateKey;
        bool missingSetup = NeedsConfiguration();
        _navItems[1].AlertDot = missingSetup;

        _btnReadinessCta.Click -= OnCtaOpenVoiceSetup;
        _btnReadinessCta.Click -= OnCtaDownloadNow;
        _btnReadinessCta.Click -= OnCtaOptimizeLocalSpeed;
        _btnReadinessCta.Click -= OnCtaEnableHinglish;
        _btnReadinessAlt.Click -= OnCtaSwitchOffline;

        if (_workingSettings.EngineMode == SpeechEngineMode.Cloud &&
            _workingSettings.CloudSttPreset != CloudProviderPreset.Custom &&
            string.IsNullOrWhiteSpace(_workingSettings.CloudSttApiKey))
        {
            ApplyBannerStyle(warn: true);
            _lblReadinessBanner.Text = "Connect a speech provider or download an offline voice pack to begin.";
            _idleStatus = "Setup required";
            _btnReadinessCta.Text = "Connect provider";
            _btnReadinessCta.Visible = true;
            _btnReadinessCta.Click += OnCtaOpenVoiceSetup;
            _btnReadinessAlt.Text = "Use offline";
            _btnReadinessAlt.Visible = true;
            _btnReadinessAlt.Click += OnCtaSwitchOffline;
        }
        else if (_workingSettings.EngineMode == SpeechEngineMode.Local &&
                 AppSettings.RequiresMultilingualModel(_workingSettings.Language) &&
                 _workingSettings.LocalModelId.EndsWith(".en", StringComparison.OrdinalIgnoreCase) &&
                 !multiDownloaded)
        {
            ApplyBannerStyle(warn: true);
            _lblReadinessBanner.Text = "Selected pack is English-only. Switch to Fast Quantized (English + Hinglish) to dictate both languages.";
            _idleStatus = "Setup required";
            _btnReadinessCta.Text = "Pick Voice Pack";
            _btnReadinessCta.Visible = true;
            _btnReadinessCta.Click += OnCtaOpenVoiceSetup;
            _btnReadinessAlt.Visible = false;
        }
        else if (_workingSettings.EngineMode == SpeechEngineMode.Local && !modelDownloaded)
        {
            var spec = WhisperModelManager.FindSpec(_workingSettings.LocalModelId);
            ApplyBannerStyle(warn: true);
            _lblReadinessBanner.Text = $"Download the offline voice pack ({spec.SizeLabel}) to start dictating.";
            _idleStatus = "Voice pack needed";
            _btnReadinessCta.Text = "Download Now";
            _btnReadinessCta.Visible = true;
            _btnReadinessCta.Click += OnCtaDownloadNow;
            _btnReadinessAlt.Visible = false;
        }
        else if (_workingSettings.EngineMode == SpeechEngineMode.Cloud &&
                 string.Equals(_workingSettings.Language, "auto", StringComparison.OrdinalIgnoreCase))
        {
            ApplyBannerStyle(warn: true);
            _lblReadinessBanner.Text = "For mixed Hindi and English speech, use the Hinglish + English language setting.";
            _idleStatus = "Ready to dictate";
            _btnReadinessCta.Text = "Use Hinglish";
            _btnReadinessCta.Visible = true;
            _btnReadinessCta.Click += OnCtaEnableHinglish;
            _btnReadinessAlt.Visible = false;
        }
        else if (_workingSettings.EngineMode == SpeechEngineMode.Local &&
                 (lowEndHeavy ||
                  string.Equals(_workingSettings.Language, "auto", StringComparison.OrdinalIgnoreCase) ||
                  _workingSettings.LocalModelIdleUnloadSeconds == 0))
        {
            ApplyBannerStyle(warn: true);
            _lblReadinessBanner.Text = "Tune the voice pack, language, and cache for faster offline transcription.";
            _idleStatus = "Ready to dictate";
            _btnReadinessCta.Text = "Optimize Speed";
            _btnReadinessCta.Visible = true;
            _btnReadinessCta.Click += OnCtaOptimizeLocalSpeed;
            _btnReadinessAlt.Visible = false;
        }
        else
        {
            ApplyBannerStyle(warn: false);
            string languageCode = _workingSettings.Language ?? "auto";
            string langText = AppSettings.IsHinglishMode(languageCode)
                ? "English + Hinglish"
                : languageCode.ToUpperInvariant();
            _lblReadinessBanner.Text = $"Your {langText} transcription setup is ready.";
            _idleStatus = "Ready to dictate";
            _btnReadinessCta.Visible = false;
            _btnReadinessAlt.Visible = false;
        }

        if (_coordinator.CurrentState == DictationState.Idle)
        {
            _lblHeaderStatus.Text = _idleStatus;
            _brandMark.SetState(missingSetup ? StudioBrandMark.MarkMode.Alert : StudioBrandMark.MarkMode.Ready);
        }

        if (_activePageIndex != 0)
        {
            _pageLaidOutWidth[0] = 0;
        }
    }

    private void ApplyBannerStyle(bool warn)
    {
        if (_lastBannerWarn == warn) return;
        _lastBannerWarn = warn;

        Color fill = warn ? StudioTheme.CardTop : StudioTheme.CardBg;

        _readyCard.FillColor = fill;
        _readyCard.BorderColor = StudioTheme.Line;
        _readyGrid.BackColor = fill;
        _ctaFlow.BackColor = fill;
        _btnReadinessCta.BackColor = fill;
        _btnReadinessAlt.BackColor = fill;
        _lblReadinessBanner.BackColor = fill;
        _lblReadinessBanner.ForeColor = warn ? StudioTheme.Ink : StudioTheme.AccentCyan;
        _readyCard.Invalidate();
    }

    private async void OnCtaOptimizeLocalSpeed(object? sender, EventArgs e)
    {
        if (string.Equals(_workingSettings.Language, "auto", StringComparison.OrdinalIgnoreCase))
        {
            _workingSettings.Language = "hinglish-en";
        }

        if (_workingSettings.LocalModelIdleUnloadSeconds == 0)
        {
            _workingSettings.LocalModelIdleUnloadSeconds = 120;
        }

        if (WhisperModelManager.IsHeavyCpuModel(_workingSettings.LocalModelId) && AppSettings.DetectLowEndHardware())
        {
            _workingSettings.LocalModelId = "ggml-base-q5_1";
        }

        LoadValuesIntoControls();
        SaveAndApplySettings(quiet: true);

        if (!_modelManager.IsModelDownloaded(_workingSettings.LocalModelId))
        {
            SelectPage(1);
            await DownloadOrCancelModelAsync();
        }
    }

    private void OnCtaEnableHinglish(object? sender, EventArgs e)
    {
        _workingSettings.Language = "hinglish-en";
        LoadValuesIntoControls();
        SaveAndApplySettings(quiet: true);
    }

    private void OnCtaOpenVoiceSetup(object? sender, EventArgs e) => SelectPage(1);

    private void OnCtaSwitchOffline(object? sender, EventArgs e)
    {
        SwitchModeFromCard(SpeechEngineMode.Local);
        SelectPage(1);
    }

    private async void OnCtaDownloadNow(object? sender, EventArgs e)
    {
        SelectPage(1);
        await DownloadOrCancelModelAsync();
    }

    private void RefreshMicList()
    {
        _cmbMic.Items.Clear();
        int selectedIdx = 0;
        var devices = AudioCaptureService.GetInputDevices();
        for (int i = 0; i < devices.Count; i++)
        {
            _cmbMic.Items.Add(new AudioDeviceItem(devices[i].DeviceNumber, devices[i].Name));
            if (devices[i].DeviceNumber == _workingSettings.SelectedMicDeviceNumber)
            {
                selectedIdx = i;
            }
        }

        if (_cmbMic.Items.Count > 0)
        {
            _cmbMic.SelectedIndex = selectedIdx;
        }
    }

    private void UpdateLocalModelStatusUi()
    {
        int idx = Math.Clamp(_cmbLocalModel.SelectedIndex, 0, WhisperModelManager.Catalog.Count - 1);
        var spec = WhisperModelManager.Catalog[idx];
        bool exists = _modelManager.IsModelDownloaded(spec.Id);
        bool enMismatch = AppSettings.RequiresMultilingualModel(_workingSettings.Language) &&
                          spec.Id.EndsWith(".en", StringComparison.OrdinalIgnoreCase);
        bool heavyWarning = !enMismatch &&
                            WhisperModelManager.IsHeavyCpuModel(spec.Id) &&
                            AppSettings.DetectLowEndHardware();

        _lblLocalModelStatus.Text = enMismatch
            ? "English-only (pick Fast Quantized for Hinglish)"
            : heavyWarning
                ? (exists ? $"Heavy ({spec.SizeLabel} · slower on CPU)" : $"Slow on CPU ({spec.SizeLabel})")
                : exists ? $"Ready offline ({spec.SizeLabel})" : $"Not downloaded ({spec.SizeLabel})";
        _lblLocalModelStatus.ForeColor = (enMismatch || heavyWarning)
            ? StudioTheme.Warn
            : exists ? StudioTheme.Success : StudioTheme.Ink3;
        _btnDeleteModel.Enabled = exists;
        _btnDownloadModel.Text = exists ? "Re-download" : "Download voice pack";
    }

    private async Task DownloadOrCancelModelAsync()
    {
        if (_downloadCts is { } active)
        {
            active.Cancel();
            _btnDownloadModel.Text = "Cancelling…";
            return;
        }

        int idx = Math.Clamp(_cmbLocalModel.SelectedIndex, 0, WhisperModelManager.Catalog.Count - 1);
        var spec = WhisperModelManager.Catalog[idx];

        // Keep a local reference so a late/stale continuation can never cancel or
        // dispose a newer download's token source (re-entrancy after cancel).
        var cts = new CancellationTokenSource();
        _downloadCts = cts;
        _dlMeter.Value = 0f;
        _dlMeter.Visible = true;
        _btnDownloadModel.Text = "Cancel";
        _btnDeleteModel.Enabled = false;

        string? downloadError = null;
        var progress = new Progress<ModelDownloadProgress>(p =>
        {
            if (IsDisposed || !ReferenceEquals(_downloadCts, cts))
            {
                return;
            }

            if (p.Percent is double pct)
            {
                _dlMeter.Value = (float)(pct / 100.0);
                _lblLocalModelStatus.Text = $"Downloading: {pct:F0}%";
            }
            else
            {
                _lblLocalModelStatus.Text = $"Downloading: {p.BytesDownloaded / (1024 * 1024)} MB...";
            }
        });

        try
        {
            await _modelManager.DownloadModelAsync(spec.Id, progress, cts.Token);
            if (IsDisposed || !ReferenceEquals(_downloadCts, cts))
            {
                return;
            }

            _lblLocalModelStatus.Text = $"Ready offline ({spec.SizeLabel})";
            _lblLocalModelStatus.ForeColor = StudioTheme.Success;
            SaveAndApplySettings(quiet: true);
        }
        catch (OperationCanceledException)
        {
            if (!IsDisposed && ReferenceEquals(_downloadCts, cts))
            {
                _lblLocalModelStatus.Text = "Download cancelled.";
                _lblLocalModelStatus.ForeColor = StudioTheme.Warn;
            }
        }
        catch (Exception ex)
        {
            if (!IsDisposed && ReferenceEquals(_downloadCts, cts))
            {
                downloadError = $"Download error: {ex.Message}";
                _lblLocalModelStatus.ForeColor = StudioTheme.Danger;
            }
        }
        finally
        {
            if (ReferenceEquals(_downloadCts, cts))
            {
                _downloadCts = null;
            }

            cts.Dispose();

            if (!IsDisposed)
            {
                _dlMeter.Visible = false;
                UpdateLocalModelStatusUi();
                if (downloadError is not null)
                {
                    _lblLocalModelStatus.Text = downloadError;
                    _lblLocalModelStatus.ForeColor = StudioTheme.Danger;
                }
            }
        }
    }

    private void DeleteSelectedModel()
    {
        int idx = Math.Clamp(_cmbLocalModel.SelectedIndex, 0, WhisperModelManager.Catalog.Count - 1);
        var spec = WhisperModelManager.Catalog[idx];
        _unloadLocalModelCallback();
        _modelManager.DeleteModel(spec.Id);
        UpdateLocalModelStatusUi();
        RefreshReadinessAndTelemetry();
    }

    private async Task TestCloudConnectionAsync()
    {
        SaveAndApplySettings(quiet: true);
        _lblCloudTestResult.Text = "Checking key...";
        _lblCloudTestResult.ForeColor = StudioTheme.Ink3;

        byte[] silentPcm = new byte[WavEncoder.TargetSampleRate * 2 * 4 / 10];
        var transcriber = new CloudWhisperTranscriber(_httpFactory());
        var result = await transcriber.TranscribeAsync(silentPcm, _workingSettings, null);
        if (result.Success)
        {
            _lblCloudTestResult.Text = "Connected! Your Cloud key works.";
            _lblCloudTestResult.ForeColor = StudioTheme.Success;
        }
        else
        {
            _lblCloudTestResult.Text = result.ErrorMessage ?? "Connection failed.";
            _lblCloudTestResult.ForeColor = StudioTheme.Danger;
        }
    }

    private async Task ToggleMicTestAsync()
    {
        _testPreview.Visible = true;
        if (!_isTestingMic)
        {
            SaveAndApplySettings(quiet: true);

            // The mic test shares the single recording pipeline with real dictation.
            // If a hotkey or hands-free take already owns it, entering test mode would
            // fight those handlers, so report the conflict instead of desyncing state.
            if (_coordinator.CurrentState != DictationState.Idle)
            {
                _lblTestMeta.Text = "Dictation is already running. Stop it first, then test your voice.";
                return;
            }

            if (_coordinator.TryStartRecording(handsFree: false))
            {
                _isTestingMic = true;
                _btnTestDictate.Text = "Finish test";
                _lblTestMeta.Text = "Listening. Speak a sentence, then select Finish test.";
            }
            else
            {
                _isTestingMic = false;
                _btnTestDictate.Text = "Test microphone";
                _lblTestMeta.Text = "Couldn't start the mic — check the microphone setup above.";
            }

            return;
        }

        _isTestingMic = false;
        _btnTestDictate.Enabled = false;
        _btnTestDictate.Text = "Working...";

        try
        {
            // Transcribe-only: the test must never paste text into whatever app happens
            // to be focused. The result goes straight into the preview box instead.
            var rec = await _coordinator.StopAndTranscribeOnlyAsync();

            if (rec is not null)
            {
                _txtTestResult.Text = rec.FinalText;
                _lblTestMeta.Text = $"Done in {(rec.TranscribeMs + rec.CleanupMs) / 1000.0:F1}s ({rec.WordCount} words)";
            }
            else
            {
                _lblTestMeta.Text = _coordinator.CurrentStatus.Message;
            }
        }
        catch (Exception ex)
        {
            _lblTestMeta.Text = $"Mic test failed: {ex.Message}";
        }
        finally
        {
            // Whatever happens (cancel, error, unexpected throw), the button must come
            // back to a usable state instead of being stuck on "Working...".
            _isTestingMic = false;
            _btnTestDictate.Text = "Test microphone";
            _btnTestDictate.Enabled = true;
            _micMeter.Value = 0f;
        }
    }

    private void AddDictionaryItem()
    {
        string trigger = _txtDictTrigger.Text.Trim();
        string replacement = _txtDictReplacement.Text.Trim();
        if (string.IsNullOrWhiteSpace(trigger)) return;

        var kind = _cmbDictKind.SelectedIndex == 1 ? EntryKind.Snippet : EntryKind.Vocabulary;
        if (kind == EntryKind.Vocabulary && string.IsNullOrWhiteSpace(replacement))
        {
            replacement = trigger;
        }

        _workingSettings.Dictionary.Add(new DictionaryEntry
        {
            Kind = kind,
            Trigger = trigger,
            Replacement = replacement,
            Enabled = true
        });

        _txtDictTrigger.Clear();
        _txtDictReplacement.Clear();
        RefreshDictionaryList();
        SaveAndApplySettings(quiet: true);
    }

    private void DeleteSelectedDictionaryItem()
    {
        if (_lvDictionary.SelectedItems.Count == 0 || _lvDictionary.SelectedItems[0].Tag is not DictionaryEntry entry) return;

        _workingSettings.Dictionary.RemoveAll(e => e.Id == entry.Id);
        RefreshDictionaryList();
        SaveAndApplySettings(quiet: true);
    }

    private void ResizeDictionaryColumns()
    {
        if (_lvDictionary.Columns.Count < 3 || _lvDictionary.ClientSize.Width <= 0) return;
        int w = Math.Max(260, _lvDictionary.ClientSize.Width - 2);
        _lvDictionary.BeginUpdate();
        _lvDictionary.Columns[0].Width = (int)(w * 0.22);
        _lvDictionary.Columns[1].Width = (int)(w * 0.34);
        _lvDictionary.Columns[2].Width = Math.Max(80, w - _lvDictionary.Columns[0].Width - _lvDictionary.Columns[1].Width);
        _lvDictionary.EndUpdate();
    }

    private void ResizeHistoryColumns()
    {
        if (_lvHistory.Columns.Count < 5 || _lvHistory.ClientSize.Width <= 0) return;
        int w = Math.Max(340, _lvHistory.ClientSize.Width - 2);
        _lvHistory.BeginUpdate();
        _lvHistory.Columns[0].Width = (int)(w * 0.18);
        _lvHistory.Columns[1].Width = (int)(w * 0.13);
        _lvHistory.Columns[2].Width = (int)(w * 0.18);
        _lvHistory.Columns[3].Width = (int)(w * 0.13);
        _lvHistory.Columns[4].Width = Math.Max(80, w - _lvHistory.Columns[0].Width - _lvHistory.Columns[1].Width - _lvHistory.Columns[2].Width - _lvHistory.Columns[3].Width);
        _lvHistory.EndUpdate();
    }

    private void RefreshDictionaryList()
    {
        _dictionaryEmpty.Visible = _workingSettings.Dictionary.Count == 0;
        _lvDictionary.Visible = _workingSettings.Dictionary.Count > 0;
        _lvDictionary.BeginUpdate();
        _lvDictionary.Items.Clear();
        foreach (var entry in _workingSettings.Dictionary)
        {
            string kindLabel = entry.Kind == EntryKind.Snippet ? "Voice Shortcut" : "Exact Spelling";
            var item = new ListViewItem(kindLabel) { Tag = entry };
            item.SubItems.Add(entry.Trigger);
            item.SubItems.Add(entry.Replacement);
            _lvDictionary.Items.Add(item);
        }
        _lvDictionary.EndUpdate();
        ResizeDictionaryColumns();
        _lvDictionary.Invalidate(true);
    }

    private void RefreshHistoryList()
    {
        if (IsDisposed) return;

        var all = _historyStore.GetAll();
        var latest = all.FirstOrDefault();
        _recentText.Text = latest?.FinalText.ReplaceLineEndings(" ") ?? "No dictations yet";
        _recentMeta.Text = latest is null ? "Your first completed dictation will appear here." :
            $"{latest.TimestampUtc.ToLocalTime():MMM d, HH:mm}   ·   {latest.WordCount} words   ·   {latest.EngineUsed}";
        bool searching = !string.IsNullOrWhiteSpace(_txtHistorySearch.Text);
        var items = searching ? _historyStore.GetAll(_txtHistorySearch.Text) : all;
        _clearHistory.Enabled = all.Count > 0;
        _historyEmpty.Visible = items.Count == 0;
        _lvHistory.Visible = items.Count > 0;
        _emptyHistoryTitle.Text = searching ? "No matching dictations" : "No dictations yet";
        _emptyHistoryHint.Text = searching ? "Try another word or app name." : "Completed dictations are saved here on this PC.";
        _lvHistory.BeginUpdate();
        _lvHistory.Items.Clear();
        foreach (var rec in items)
        {
            var item = new ListViewItem(rec.TimestampUtc.ToLocalTime().ToString("MMM dd, HH:mm")) { Tag = rec };
            item.SubItems.Add(string.IsNullOrWhiteSpace(rec.ProcessName) ? "Desktop" : rec.ProcessName);
            item.SubItems.Add(rec.EngineUsed);
            item.SubItems.Add($"{(rec.TranscribeMs + rec.CleanupMs) / 1000.0:F1}s");
            item.SubItems.Add(rec.FinalText);
            _lvHistory.Items.Add(item);
        }

        _lvHistory.EndUpdate();
        ResizeHistoryColumns();
        _lvHistory.Invalidate(true);
    }

    private void OnCoordinatorTranscript(TranscriptRecord _)
    {
        if (!IsDisposed && IsHandleCreated)
        {
            try { BeginInvoke(RefreshHistoryList); } catch { }
        }
    }

    private void OnCoordinatorAudioLevel(float dbLevel)
    {
        if (!IsDisposed && IsHandleCreated)
        {
            try
            {
                BeginInvoke(() =>
                {
                    _brandMark.SetState(StudioBrandMark.MarkMode.Listening, dbLevel);
                    if (_isTestingMic)
                    {
                        _micMeter.Value = dbLevel;
                    }
                });
            }
            catch { }
        }
    }

    private void OnCoordinatorStateChanged(DictationStatusChanged status)
    {
        if (!IsDisposed && IsHandleCreated)
        {
            try
            {
                BeginInvoke(() =>
                {
                    var mode = status.State switch
                    {
                        DictationState.Listening => StudioBrandMark.MarkMode.Listening,
                        DictationState.Transcribing or DictationState.Cleaning or DictationState.Injecting => StudioBrandMark.MarkMode.Processing,
                        DictationState.Error => StudioBrandMark.MarkMode.Alert,
                        _ => NeedsConfiguration() ? StudioBrandMark.MarkMode.Alert : StudioBrandMark.MarkMode.Ready
                    };
                    _brandMark.SetState(mode);
                    _lblHeaderStatus.Text = status.State == DictationState.Idle ? _idleStatus : status.State switch
                    {
                        DictationState.Listening => "Listening",
                        DictationState.Transcribing => "Transcribing…",
                        DictationState.Cleaning => "Editing transcript…",
                        DictationState.Injecting => "Inserting text…",
                        _ => "Dictation error"
                    };
                    if (status.State == DictationState.Error)
                    {
                        _lblTestMeta.Text = status.Message;
                    }
                });
            }
            catch { }
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _telemetryTimer.Stop();
            _telemetryTimer.Dispose();
            _downloadCts?.Cancel();
            _downloadCts = null; // The download task owns and disposes its token source.
            _coordinator.TranscriptCompleted -= OnCoordinatorTranscript;
            _coordinator.StateChanged -= OnCoordinatorStateChanged;
            _coordinator.AudioLevelUpdated -= OnCoordinatorAudioLevel;
            if (_isTestingMic)
            {
                _isTestingMic = false;
                _coordinator.CancelRecording();
            }
        }

        base.Dispose(disposing);
    }

    private sealed record AudioDeviceItem(int DeviceNumber, string Name)
    {
        public override string ToString() => Name;
    }

    private sealed record LanguageOption(string Code, string Display)
    {
        public override string ToString() => Display;
    }
}
