using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Media;
using System.Reflection;
using System.Runtime.InteropServices;
using ZzzScanner.Core;
using ZzzScanner.Platform.Windows;
using ZzzScanner.Vision;

namespace ZzzScanner.App;

public sealed class MainForm : Form
{
    private const int PauseAutoHotkeyId = 2;
    private const int SidebarWidth = 320;
    private const int MaxLogCharacters = 64_000;
    private const int ForegroundSettleDelayMs = 180;
    private const int MaxManualCaptureAttempts = 3;
    private const int ManualCaptureRetryDelayMs = 200;

    // Bauhaus & Ulm School Design System Palette
    private static readonly Color CanvasPrimary = Color.FromArgb(255, 255, 255);
    private static readonly Color InstrumentSidebar = Color.FromArgb(245, 246, 247);
    private static readonly Color LogSurface = Color.FromArgb(248, 249, 250);
    private static readonly Color PreviewStage = Color.FromArgb(17, 19, 21);
    private static readonly Color InkPrimary = Color.FromArgb(17, 19, 21);
    private static readonly Color InkBody = Color.FromArgb(44, 48, 53);
    private static readonly Color InkMuted = Color.FromArgb(82, 88, 96);
    private static readonly Color StructuralHairline = Color.FromArgb(216, 220, 224);
    private static readonly Color ActiveBorder = Color.FromArgb(184, 191, 199);
    private static readonly Color ResetBorder = Color.FromArgb(197, 203, 211);

    private static readonly Color PrimaryCobalt = Color.FromArgb(0, 80, 179);
    private static readonly Color PrimaryCobaltHover = Color.FromArgb(0, 61, 138);
    private static readonly Color PrimaryCobaltDown = Color.FromArgb(0, 46, 107);
    private static readonly Color PrimaryCobaltDisabledBg = Color.FromArgb(220, 227, 236);
    private static readonly Color PrimaryCobaltDisabledFg = Color.FromArgb(123, 136, 152);

    private static readonly Color TerminalCharcoal = Color.FromArgb(24, 26, 28);
    private static readonly Color TerminalCharcoalHover = Color.FromArgb(46, 50, 54);
    private static readonly Color TerminalCharcoalDown = Color.FromArgb(11, 12, 13);
    private static readonly Color TerminalCharcoalDisabledBg = Color.FromArgb(230, 232, 235);

    private static readonly Color SignalRed = Color.FromArgb(179, 38, 30);
    private static readonly Color SignalRedHover = Color.FromArgb(143, 29, 22);
    private static readonly Color SignalRedDown = Color.FromArgb(115, 22, 17);
    private static readonly Color ClearBorder = Color.FromArgb(217, 163, 160);
    private static readonly Color ClearHoverBg = Color.FromArgb(253, 242, 242);
    private static readonly Color ClearDownBg = Color.FromArgb(249, 223, 223);

    private static readonly Color SecondaryHover = Color.FromArgb(238, 241, 245);
    private static readonly Color SecondaryDown = Color.FromArgb(226, 230, 236);
    private static readonly Color DisabledSurface = Color.FromArgb(236, 238, 240);
    private static readonly Color DisabledText = Color.FromArgb(140, 147, 157);

    private static readonly Color StatusGreen = Color.FromArgb(22, 101, 52);
    private static readonly Color StatusOchre = Color.FromArgb(138, 83, 0);
    private static readonly Color StatusStripIdleBg = Color.FromArgb(233, 236, 239);
    private static readonly Color StatusStripActiveBg = Color.FromArgb(230, 239, 250);
    private static readonly Color StatusStripPausedBg = Color.FromArgb(254, 243, 199);
    private static readonly Color StatusStripErrorBg = Color.FromArgb(253, 242, 242);

    private static readonly Color AdminBannerBg = Color.FromArgb(253, 242, 242);
    private static readonly Color AdminBannerBorder = Color.FromArgb(229, 180, 177);
    private static readonly Color AdminBannerBody = Color.FromArgb(127, 29, 29);

    private readonly DiscCatalog _catalog;
    private readonly DiscOcrPipeline _pipeline;
    private readonly GameWindowTracker _windowTracker;
    private readonly SettingsStore _settingsStore;
    private readonly GitHubUpdateChecker _updateChecker;
    private readonly FileLogger _logger;
    private readonly string _appVersion;
    private readonly string _catalogPath;
    private readonly string _tessdataDirectory;
    private readonly string _resultsDirectory;
    private readonly string _debugImagesDirectory;
    private readonly List<Disc> _scannedDiscs = [];
    private readonly Icon? _appIcon;

    private readonly Font _baseFont;
    private readonly Font _sectionFont;
    private readonly Font _counterFont;
    private readonly Font _privilegeFont;
    private readonly Font _buttonBoldFont;
    private readonly Font _buttonCompactBoldFont;
    private readonly Font _buttonRegularFont;
    private readonly Font _statusBoldFont;
    private readonly Font _statusRegularFont;
    private readonly Font _monoFont;
    private readonly Font _monoSmallFont;

    private readonly Button _prepareAutoButton;
    private readonly Button _startAutoButton;
    private readonly Button _pauseResumeButton;
    private readonly Button _stopHardButton;
    private readonly Button _addDiscButton;
    private readonly Button _clearButton;
    private readonly Button _exportZodButton;
    private readonly Button _checkUpdatesButton;
    private readonly Button _resetSettingsButton;
    private readonly NumericUpDown _clickWaitInput;
    private readonly NumericUpDown _scrollWaitInput;
    private readonly NumericUpDown _recheckWaitInput;
    private readonly CheckBox _saveDebugImagesCheck;
    private readonly Label _storedCountLabel;
    private readonly Panel _statusStripPanel;
    private readonly Panel _statusAccentBar;
    private readonly Label _autoStatusLabel;
    private readonly Label _autoMetricsLabel;
    private readonly Label _previewMetaLabel;
    private readonly PictureBox _previewBox;
    private readonly TextBox _logTextBox;
    private readonly TableLayoutPanel _outerLayout;
    private readonly TableLayoutPanel _sidebarTable;
    private readonly Panel? _adminBanner;

    private readonly CancellationTokenSource _shutdownCts = new();

    private GlobalHotkey? _pauseAutoHotkey;
    private AutoScanCoordinator? _activeCoordinator;
    private Task? _activeAutoScanTask;
    private Task? _activeManualCaptureTask;
    private Task? _activeUpdateCheckTask;
    private DateTime _nextAllowedHotkeyUtc = DateTime.MinValue;
    private Rectangle _savedScreenGameArea = Rectangle.Empty;
    private Rectangle _savedScreenDiscArea = Rectangle.Empty;
    private bool _isAutoScanPrepared;
    private bool _isManualCaptureInProgress;
    private bool _processHandleInteractions = true;

    private bool _isClosingAfterDrain;
    private bool _allowCloseAfterDrain;
    private bool _isDisposed;
    private int _lastFailedScanCount;
    private bool _rememberSettings = true;

    public MainForm(
        DiscCatalog catalog,
        DiscOcrPipeline pipeline,
        GameWindowTracker windowTracker,
        SettingsStore settingsStore,
        SettingsLoadResult initialSettings,
        GitHubUpdateChecker updateChecker,
        FileLogger logger,
        string appVersion,
        string catalogPath,
        string tessdataDirectory,
        string resultsDirectory,
        string debugImagesDirectory)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(pipeline);
        ArgumentNullException.ThrowIfNull(windowTracker);
        ArgumentNullException.ThrowIfNull(settingsStore);
        ArgumentNullException.ThrowIfNull(initialSettings);
        ArgumentNullException.ThrowIfNull(updateChecker);
        ArgumentNullException.ThrowIfNull(logger);
        ArgumentException.ThrowIfNullOrWhiteSpace(appVersion);
        ArgumentException.ThrowIfNullOrWhiteSpace(catalogPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(tessdataDirectory);
        ArgumentException.ThrowIfNullOrWhiteSpace(resultsDirectory);
        ArgumentException.ThrowIfNullOrWhiteSpace(debugImagesDirectory);

        _catalog = catalog;
        _pipeline = pipeline;
        _windowTracker = windowTracker;
        _settingsStore = settingsStore;
        _updateChecker = updateChecker;
        _logger = logger;
        _appVersion = appVersion;
        _catalogPath = catalogPath;
        _tessdataDirectory = tessdataDirectory;
        _resultsDirectory = resultsDirectory;
        _debugImagesDirectory = debugImagesDirectory;

        _baseFont = new Font("Segoe UI", 9f, FontStyle.Regular);
        _sectionFont = new Font("Segoe UI", 8f, FontStyle.Bold);
        _counterFont = new Font("Segoe UI", 13f, FontStyle.Bold);
        _privilegeFont = new Font("Segoe UI", 13f, FontStyle.Bold);
        _buttonBoldFont = new Font("Segoe UI", 9.5f, FontStyle.Bold);
        _buttonCompactBoldFont = new Font("Segoe UI", 9f, FontStyle.Bold);
        _buttonRegularFont = new Font("Segoe UI", 9f, FontStyle.Regular);
        _statusBoldFont = new Font("Segoe UI", 9f, FontStyle.Bold);
        _statusRegularFont = new Font("Segoe UI", 9f, FontStyle.Regular);
        _monoFont = new Font("Segoe UI", 9f, FontStyle.Regular);
        _monoSmallFont = new Font("Segoe UI", 8.5f, FontStyle.Regular);

        AutoScaleDimensions = new SizeF(96f, 96f);
        AutoScaleMode = AutoScaleMode.Dpi;
        Font = _baseFont;
        BackColor = CanvasPrimary;
        ForeColor = InkPrimary;
        Text = $"Ch3rryScanner V{_appVersion} — Data V{_catalog.DataVersion}";
        _appIcon = LoadAppIcon();
        if (_appIcon is not null)
        {
            Icon = _appIcon;
        }

        bool isAdmin = GameWindowTracker.IsAdministrator();
        ClientSize = new Size(960, isAdmin ? 640 : 690);
        MinimumSize = new Size(860, isAdmin ? 660 : 710);
        StartPosition = FormStartPosition.CenterScreen;

        // Root outer container: Row 0 = conditional non-admin strip, Row 1 = 2-column workspace
        _outerLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            Margin = Padding.Empty,
            Padding = Padding.Empty,
            BackColor = CanvasPrimary,
        };
        _outerLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        _outerLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        _outerLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        if (!isAdmin)
        {
            _adminBanner = BuildAdminWarningBanner();
            _outerLayout.Controls.Add(_adminBanner, 0, 0);
        }

        var workspaceLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 3,
            RowCount = 1,
            Margin = Padding.Empty,
            Padding = Padding.Empty,
            BackColor = CanvasPrimary,
        };
        workspaceLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, SidebarWidth));
        workspaceLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 1));
        workspaceLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        workspaceLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var columnHairline = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = StructuralHairline,
            Margin = Padding.Empty,
        };

        // --- Telemetry & Status controls ---
        _storedCountLabel = new Label
        {
            Text = "0",
            AutoSize = true,
            Font = _counterFont,
            ForeColor = InkPrimary,
            Margin = new Padding(0, 4, 0, 0),
        };

        _statusStripPanel = new Panel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            MinimumSize = new Size(0, 28),
            BackColor = StatusStripIdleBg,
            Margin = new Padding(0, 6, 0, 0),
            Padding = Padding.Empty,
        };

        _statusAccentBar = new Panel
        {
            Dock = DockStyle.Left,
            Width = 3,
            BackColor = DisabledText,
            Margin = Padding.Empty,
        };

        var statusTextStack = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 1,
            RowCount = 2,
            Padding = new Padding(8, 5, 8, 5),
            Margin = Padding.Empty,
            BackColor = Color.Transparent,
        };
        statusTextStack.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        statusTextStack.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        statusTextStack.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        _autoStatusLabel = new Label
        {
            AutoSize = true,
            Text = "Auto-Scan: Not prepared",
            Font = _statusRegularFont,
            ForeColor = InkMuted,
            Margin = Padding.Empty,
        };

        _autoMetricsLabel = new Label
        {
            AutoSize = true,
            Text = string.Empty,
            Font = _monoSmallFont,
            ForeColor = InkPrimary,
            Margin = new Padding(0, 2, 0, 0),
            Visible = false,
        };

        statusTextStack.Controls.Add(_autoStatusLabel, 0, 0);
        statusTextStack.Controls.Add(_autoMetricsLabel, 0, 1);
        _statusStripPanel.Controls.Add(statusTextStack);
        _statusStripPanel.Controls.Add(_statusAccentBar);

        // --- Action buttons ---
        _prepareAutoButton = CreateStyledButton("Prepare Auto Scan", ButtonStyleKind.SecondaryDark, 32, OnPrepareAutoClick);
        _startAutoButton = CreateStyledButton("Start Auto Scan", ButtonStyleKind.PrimaryCobalt, 36, OnStartAutoClick);
        _startAutoButton.Enabled = false;

        _pauseResumeButton = CreateStyledButton("Pause (Esc)", ButtonStyleKind.PauseActive, 30, OnPauseResumeClick);
        _pauseResumeButton.Enabled = false;
        _stopHardButton = CreateStyledButton("Stop Now", ButtonStyleKind.StopDestructive, 30, OnStopHardClick);
        _stopHardButton.Enabled = false;

        _addDiscButton = CreateStyledButton("Add Disc", ButtonStyleKind.SecondaryNeutral, 32, OnAddDiscClick);
        _clearButton = CreateStyledButton("Clear Discs", ButtonStyleKind.ClearDestructive, 32, OnClearClick);
        _exportZodButton = CreateStyledButton("Export ZOD JSON", ButtonStyleKind.TerminalCharcoal, 34, OnExportZodClick);

        _clickWaitInput = CreateTimingInput(20, 5000, 25);
        _scrollWaitInput = CreateTimingInput(50, 10000, 50);
        _recheckWaitInput = CreateTimingInput(50, 5000, 25);

        _saveDebugImagesCheck = new CheckBox
        {
            Text = "Save debug images",
            AutoSize = true,
            Font = _baseFont,
            ForeColor = InkBody,
            BackColor = InstrumentSidebar,
            Margin = new Padding(0, 6, 0, 0),
        };

        _checkUpdatesButton = CreateStyledButton("Check for Updates", ButtonStyleKind.SecondaryNeutral, 30, OnCheckUpdatesClick);
        _resetSettingsButton = CreateStyledButton("Reset Settings", ButtonStyleKind.UtilityMuted, 30, OnResetSettingsClick);

        // --- Left Sidebar TableLayoutPanel (zero scrollbar, flex spacer pins footer) ---
        _sidebarTable = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 6,
            BackColor = InstrumentSidebar,
            Padding = new Padding(16, 10, 16, 10),
            Margin = Padding.Empty,
        };
        _sidebarTable.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        _sidebarTable.RowStyles.Add(new RowStyle(SizeType.AutoSize));     // R0: Telemetry + Status
        _sidebarTable.RowStyles.Add(new RowStyle(SizeType.AutoSize));     // R1: Auto-Scan
        _sidebarTable.RowStyles.Add(new RowStyle(SizeType.AutoSize));     // R2: Manual & Export
        _sidebarTable.RowStyles.Add(new RowStyle(SizeType.AutoSize));     // R3: Timing & Debug
        _sidebarTable.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); // R4: Flex Spacer
        _sidebarTable.RowStyles.Add(new RowStyle(SizeType.AutoSize));     // R5: Bottom Utility Footer

        _sidebarTable.Controls.Add(BuildTelemetryZone(isAdmin), 0, 0);
        _sidebarTable.Controls.Add(BuildAutoScanZone(), 0, 1);
        _sidebarTable.Controls.Add(BuildManualExportZone(), 0, 2);
        _sidebarTable.Controls.Add(BuildTimingZone(), 0, 3);
        _sidebarTable.Controls.Add(BuildFooterZone(), 0, 5);

        // --- Right Workspace TableLayoutPanel (56% preview / 44% activity log) ---
        var rightLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            BackColor = CanvasPrimary,
            Padding = new Padding(16, 10, 16, 12),
            Margin = Padding.Empty,
        };
        rightLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        rightLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 56));
        rightLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 44));

        _previewMetaLabel = new Label
        {
            Text = "IDLE",
            AutoSize = true,
            Font = _monoSmallFont,
            ForeColor = InkMuted,
            Anchor = AnchorStyles.Right | AnchorStyles.Bottom,
            Margin = Padding.Empty,
        };

        _previewBox = new PictureBox
        {
            Dock = DockStyle.Fill,
            BorderStyle = BorderStyle.None,
            SizeMode = PictureBoxSizeMode.Zoom,
            BackColor = PreviewStage,
            Margin = Padding.Empty,
        };

        _logTextBox = new TextBox
        {
            Dock = DockStyle.Fill,
            Multiline = true,
            ReadOnly = true,
            BorderStyle = BorderStyle.None,
            ScrollBars = ScrollBars.Vertical,
            BackColor = LogSurface,
            ForeColor = InkPrimary,
            Font = _monoFont,
            Margin = Padding.Empty,
        };

        rightLayout.Controls.Add(BuildPreviewZone(), 0, 0);
        rightLayout.Controls.Add(BuildActivityLogZone(), 0, 1);

        workspaceLayout.Controls.Add(_sidebarTable, 0, 0);
        workspaceLayout.Controls.Add(columnHairline, 1, 0);
        workspaceLayout.Controls.Add(rightLayout, 2, 0);

        _outerLayout.Controls.Add(workspaceLayout, 0, 1);
        Controls.Add(_outerLayout);

        ApplySettings(initialSettings.Settings);
        UpdateStoredCountAndButtons();

        _logger.MessageLogged += AppendLogLine;
        _logger.Info($"Ready. App V{_appVersion}, Data V{_catalog.DataVersion}, Admin={isAdmin}.");
        if (!string.IsNullOrWhiteSpace(initialSettings.WarningMessage))
        {
            _logger.Warn(initialSettings.WarningMessage);
        }

        Load += (_, _) => EnsureWindowFitsLayout();
        DpiChanged += (_, _) => EnsureWindowFitsLayout();
        if (_adminBanner is not null)
        {
            _adminBanner.SizeChanged += (_, _) => EnsureWindowFitsLayout();
        }

        Shown += OnFormShown;
        Activated += OnFormActivated;
        FormClosing += OnFormClosing;
    }

    private enum ButtonStyleKind
    {
        PrimaryCobalt,
        TerminalCharcoal,
        SecondaryDark,
        SecondaryNeutral,
        UtilityMuted,
        PauseActive,
        StopDestructive,
        ClearDestructive,
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == GlobalHotkey.HotkeyMessageId &&
            DateTime.UtcNow >= _nextAllowedHotkeyUtc &&
            _pauseAutoHotkey is not null &&
            m.WParam == (IntPtr)_pauseAutoHotkey.Id)
        {
            _nextAllowedHotkeyUtc = DateTime.UtcNow.AddMilliseconds(200);
            if (_activeCoordinator is not null && _activeCoordinator.State == AutoScanState.Running)
            {
                PauseAutoScan("Auto-scan paused via Esc hotkey.");
            }
        }

        base.WndProc(ref m);
    }

    protected override void OnHandleDestroyed(EventArgs e)
    {
        if (_pauseAutoHotkey is not null)
        {
            _pauseAutoHotkey.Dispose();
            _pauseAutoHotkey = null;
        }

        base.OnHandleDestroyed(e);
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);

        if (_activeCoordinator is not null &&
            _activeCoordinator.State == AutoScanState.Running &&
            _pauseAutoHotkey is null &&
            !IsDisposed &&
            !Disposing)
        {
            _pauseAutoHotkey = new GlobalHotkey(Handle, PauseAutoHotkeyId, Keys.Escape);
            if (!_pauseAutoHotkey.Register())
            {
                _logger.Warn($"Could not re-register Esc hotkey after handle recreation (Win32 error {_pauseAutoHotkey.LastWin32Error}).");
            }
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && !_isDisposed)
        {
            _isDisposed = true;
            _logger.MessageLogged -= AppendLogLine;
            try
            {
                _shutdownCts.Cancel();
            }
            catch (ObjectDisposedException)
            {
                // Shutdown CTS was already disposed.
            }

            _activeCoordinator?.RequestHardStop();
            _pauseAutoHotkey?.Dispose();
            _shutdownCts.Dispose();
            _appIcon?.Dispose();
            _baseFont.Dispose();
            _sectionFont.Dispose();
            _counterFont.Dispose();
            _privilegeFont.Dispose();
            _buttonBoldFont.Dispose();
            _buttonCompactBoldFont.Dispose();
            _buttonRegularFont.Dispose();
            _statusBoldFont.Dispose();
            _statusRegularFont.Dispose();
            _monoFont.Dispose();
            _monoSmallFont.Dispose();
            Image? preview = _previewBox.Image;
            _previewBox.Image = null;
            preview?.Dispose();
        }

        base.Dispose(disposing);
    }

    private void EnsureWindowFitsLayout()
    {
        if (_isDisposed || !IsHandleCreated)
        {
            return;
        }

        _outerLayout.PerformLayout();
        _sidebarTable.PerformLayout();

        int sidebarContentHeight = _sidebarTable.Padding.Vertical;
        for (int row = 0; row < _sidebarTable.RowCount; row++)
        {
            if (_sidebarTable.GetControlFromPosition(0, row) is Control zone)
            {
                Size pref = zone.GetPreferredSize(new Size(Math.Max(1, _sidebarTable.ClientSize.Width - _sidebarTable.Padding.Horizontal), 0));
                sidebarContentHeight += Math.Max(zone.Height, pref.Height) + zone.Margin.Vertical;
            }
        }

        // Reserve headroom for the conditional second status line (_autoMetricsLabel) when auto-scan runs.
        int metricsHeadroom = (int)Math.Ceiling(24f * (DeviceDpi / 96f));
        int bannerHeight = _adminBanner?.Height ?? 0;
        int requiredClientHeight = sidebarContentHeight + bannerHeight + metricsHeadroom;
        int chromeHeight = Math.Max(0, Height - ClientSize.Height);
        int requiredWindowHeight = requiredClientHeight + chromeHeight;

        if (MinimumSize.Height < requiredWindowHeight)
        {
            MinimumSize = new Size(MinimumSize.Width, requiredWindowHeight);
        }

        if (ClientSize.Height < requiredClientHeight)
        {
            ClientSize = new Size(ClientSize.Width, requiredClientHeight);
        }
    }

    private Panel BuildAdminWarningBanner()
    {
        var banner = new Panel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            MinimumSize = new Size(0, 32),
            BackColor = AdminBannerBg,
            Margin = Padding.Empty,
            Padding = Padding.Empty,
        };

        var leftAccent = new Panel
        {
            Dock = DockStyle.Left,
            Width = 4,
            BackColor = SignalRed,
            Margin = Padding.Empty,
        };

        var bottomRule = new Panel
        {
            Dock = DockStyle.Bottom,
            Height = 1,
            BackColor = AdminBannerBorder,
            Margin = Padding.Empty,
        };

        var textFlow = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = true,
            Padding = new Padding(12, 6, 12, 6),
            Margin = Padding.Empty,
            BackColor = AdminBannerBg,
        };

        var titleLabel = new Label
        {
            Text = "Administrator privileges required",
            AutoSize = true,
            Font = _statusBoldFont,
            ForeColor = SignalRedHover,
            Margin = new Padding(0, 0, 4, 0),
        };

        var detailLabel = new Label
        {
            Text = "— Game capture, Esc hotkey, and auto-scan will not work properly. Restart as Administrator.",
            AutoSize = true,
            Font = _baseFont,
            ForeColor = AdminBannerBody,
            Margin = Padding.Empty,
        };

        textFlow.Controls.Add(titleLabel);
        textFlow.Controls.Add(detailLabel);
        banner.Controls.Add(textFlow);
        banner.Controls.Add(leftAccent);
        banner.Controls.Add(bottomRule);
        return banner;
    }

    private TableLayoutPanel BuildTelemetryZone(bool isAdmin)
    {
        var zone = CreateSidebarZonePanel(3);

        // Symmetrical 2-cell telemetry matrix separated by 1px vertical hairline
        var matrix = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 3,
            RowCount = 1,
            BackColor = InstrumentSidebar,
            Margin = Padding.Empty,
            Padding = Padding.Empty,
        };
        matrix.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        matrix.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 1));
        matrix.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        matrix.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var discsCell = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 1,
            RowCount = 2,
            BackColor = InstrumentSidebar,
            Margin = Padding.Empty,
            Padding = Padding.Empty,
        };
        discsCell.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        discsCell.Controls.Add(CreateSectionHeader("STORED DISCS", bottomMargin: 0), 0, 0);
        discsCell.Controls.Add(_storedCountLabel, 0, 1);

        var verticalRule = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = StructuralHairline,
            Margin = new Padding(0, 2, 0, 2),
        };

        var privilegeCell = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 1,
            RowCount = 2,
            BackColor = InstrumentSidebar,
            Margin = Padding.Empty,
            Padding = new Padding(12, 0, 0, 0),
        };
        privilegeCell.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        privilegeCell.Controls.Add(CreateSectionHeader("PRIVILEGES", bottomMargin: 0), 0, 0);
        privilegeCell.Controls.Add(new Label
        {
            Text = isAdmin ? "Admin \u2713" : "Admin \u2715",
            AutoSize = true,
            Font = _privilegeFont,
            ForeColor = isAdmin ? StatusGreen : SignalRed,
            Margin = new Padding(0, 4, 0, 0),
        }, 0, 1);

        matrix.Controls.Add(discsCell, 0, 0);
        matrix.Controls.Add(verticalRule, 1, 0);
        matrix.Controls.Add(privilegeCell, 2, 0);

        zone.Controls.Add(matrix, 0, 0);
        zone.Controls.Add(_statusStripPanel, 0, 1);
        zone.Controls.Add(CreateHairlineDivider(topMargin: 8, bottomMargin: 8), 0, 2);
        return zone;
    }

    private TableLayoutPanel BuildAutoScanZone()
    {
        var zone = CreateSidebarZonePanel(5);
        _prepareAutoButton.Margin = new Padding(0, 0, 0, 6);
        _startAutoButton.Margin = new Padding(0, 0, 0, 6);

        TableLayoutPanel pairRow = CreateButtonPairRow(_pauseResumeButton, _stopHardButton, 30);

        zone.Controls.Add(CreateSectionHeader("AUTO-SCAN", bottomMargin: 6), 0, 0);
        zone.Controls.Add(_prepareAutoButton, 0, 1);
        zone.Controls.Add(_startAutoButton, 0, 2);
        zone.Controls.Add(pairRow, 0, 3);
        zone.Controls.Add(CreateHairlineDivider(topMargin: 8, bottomMargin: 8), 0, 4);
        return zone;
    }

    private TableLayoutPanel BuildManualExportZone()
    {
        var zone = CreateSidebarZonePanel(4);
        TableLayoutPanel pairRow = CreateButtonPairRow(_addDiscButton, _clearButton, 32);
        pairRow.Margin = new Padding(0, 0, 0, 6);
        _exportZodButton.Margin = Padding.Empty;

        zone.Controls.Add(CreateSectionHeader("MANUAL & EXPORT", bottomMargin: 6), 0, 0);
        zone.Controls.Add(pairRow, 0, 1);
        zone.Controls.Add(_exportZodButton, 0, 2);
        zone.Controls.Add(CreateHairlineDivider(topMargin: 8, bottomMargin: 8), 0, 3);
        return zone;
    }

    private TableLayoutPanel BuildTimingZone()
    {
        var zone = CreateSidebarZonePanel(3);

        var timingTable = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 2,
            RowCount = 3,
            BackColor = InstrumentSidebar,
            Margin = Padding.Empty,
            Padding = Padding.Empty,
        };
        timingTable.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        timingTable.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 84));

        AddTimingRow(timingTable, 0, "Click wait", _clickWaitInput);
        AddTimingRow(timingTable, 1, "Scroll wait", _scrollWaitInput);
        AddTimingRow(timingTable, 2, "Fade recheck", _recheckWaitInput);

        zone.Controls.Add(CreateSectionHeader("TIMING (MS)", bottomMargin: 4), 0, 0);
        zone.Controls.Add(timingTable, 0, 1);
        zone.Controls.Add(_saveDebugImagesCheck, 0, 2);
        return zone;
    }

    private void AddTimingRow(TableLayoutPanel table, int rowIndex, string labelText, NumericUpDown input)
    {
        table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        var label = new Label
        {
            Text = labelText,
            AutoSize = true,
            Font = _baseFont,
            ForeColor = InkBody,
            Anchor = AnchorStyles.Left,
            Margin = new Padding(0, 3, 8, 3),
        };
        table.Controls.Add(label, 0, rowIndex);
        table.Controls.Add(input, 1, rowIndex);
    }

    private TableLayoutPanel BuildFooterZone()
    {
        var zone = CreateSidebarZonePanel(2);
        TableLayoutPanel pairRow = CreateButtonPairRow(_checkUpdatesButton, _resetSettingsButton, 30);

        zone.Controls.Add(CreateHairlineDivider(topMargin: 4, bottomMargin: 8), 0, 0);
        zone.Controls.Add(pairRow, 0, 1);
        return zone;
    }

    private TableLayoutPanel BuildPreviewZone()
    {
        var zone = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            BackColor = CanvasPrimary,
            Margin = Padding.Empty,
            Padding = Padding.Empty,
        };
        zone.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        zone.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        zone.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var headerBar = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = CanvasPrimary,
            Margin = new Padding(0, 0, 0, 4),
            Padding = Padding.Empty,
        };
        headerBar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 60));
        headerBar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 40));
        headerBar.Controls.Add(CreateSectionHeader("DISC CAPTURE PREVIEW", bottomMargin: 0), 0, 0);
        headerBar.Controls.Add(_previewMetaLabel, 1, 0);

        var stagePanel = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = PreviewStage,
            Margin = Padding.Empty,
            Padding = Padding.Empty,
        };
        stagePanel.Controls.Add(_previewBox);

        zone.Controls.Add(headerBar, 0, 0);
        zone.Controls.Add(stagePanel, 0, 1);
        return zone;
    }

    private TableLayoutPanel BuildActivityLogZone()
    {
        var zone = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            BackColor = CanvasPrimary,
            Margin = Padding.Empty,
            Padding = new Padding(0, 10, 0, 0),
        };
        zone.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        zone.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        zone.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var logBorder = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = StructuralHairline,
            Padding = new Padding(1),
            Margin = Padding.Empty,
        };

        var logInner = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = LogSurface,
            Padding = new Padding(10, 6, 4, 6),
        };
        logInner.Controls.Add(_logTextBox);
        logBorder.Controls.Add(logInner);

        zone.Controls.Add(CreateSectionHeader("ACTIVITY LOG", bottomMargin: 4), 0, 0);
        zone.Controls.Add(logBorder, 0, 1);
        return zone;
    }

    private static TableLayoutPanel CreateSidebarZonePanel(int rowCount)
    {
        var panel = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 1,
            RowCount = rowCount,
            BackColor = InstrumentSidebar,
            Margin = Padding.Empty,
            Padding = Padding.Empty,
        };
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        for (int i = 0; i < rowCount; i++)
        {
            panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        }

        return panel;
    }

    private Label CreateSectionHeader(string text, int bottomMargin) => new()
    {
        Text = text,
        AutoSize = true,
        Font = _sectionFont,
        ForeColor = InkMuted,
        Margin = new Padding(0, 0, 0, bottomMargin),
    };

    private static Panel CreateHairlineDivider(int topMargin, int bottomMargin) => new()
    {
        Dock = DockStyle.Top,
        Height = 1,
        BackColor = StructuralHairline,
        Margin = new Padding(0, topMargin, 0, bottomMargin),
    };

    private NumericUpDown CreateTimingInput(decimal min, decimal max, decimal increment) => new()
    {
        Minimum = min,
        Maximum = max,
        Increment = increment,
        Width = 80,
        Height = 24,
        Font = _monoFont,
        TextAlign = HorizontalAlignment.Right,
        BackColor = CanvasPrimary,
        ForeColor = InkPrimary,
        BorderStyle = BorderStyle.FixedSingle,
        Anchor = AnchorStyles.Right,
        Margin = new Padding(0, 2, 0, 2),
    };

    private Button CreateStyledButton(string text, ButtonStyleKind kind, int height, EventHandler onClick)
    {
        var button = new Button
        {
            Text = text,
            Dock = DockStyle.Fill,
            Height = height,
            FlatStyle = FlatStyle.Flat,
            UseVisualStyleBackColor = false,
            Margin = Padding.Empty,
            Cursor = Cursors.Hand,
        };

        ApplyButtonPalette(button, kind);
        button.EnabledChanged += (_, _) => ApplyButtonPalette(button, kind);
        button.Paint += (_, e) => PaintDisabledFlatButton(button, kind, e.Graphics);
        button.Click += onClick;
        return button;
    }

    private void ApplyButtonPalette(Button button, ButtonStyleKind kind)
    {
        bool enabled = button.Enabled;
        switch (kind)
        {
            case ButtonStyleKind.PrimaryCobalt:
                button.Font = _buttonBoldFont;
                button.BackColor = enabled ? PrimaryCobalt : PrimaryCobaltDisabledBg;
                button.ForeColor = enabled ? CanvasPrimary : PrimaryCobaltDisabledFg;
                button.FlatAppearance.BorderSize = 0;
                button.FlatAppearance.MouseOverBackColor = PrimaryCobaltHover;
                button.FlatAppearance.MouseDownBackColor = PrimaryCobaltDown;
                break;

            case ButtonStyleKind.TerminalCharcoal:
                button.Font = _buttonBoldFont;
                button.BackColor = enabled ? TerminalCharcoal : TerminalCharcoalDisabledBg;
                button.ForeColor = enabled ? CanvasPrimary : DisabledText;
                button.FlatAppearance.BorderSize = 0;
                button.FlatAppearance.MouseOverBackColor = TerminalCharcoalHover;
                button.FlatAppearance.MouseDownBackColor = TerminalCharcoalDown;
                break;

            case ButtonStyleKind.SecondaryDark:
                button.Font = _buttonRegularFont;
                button.BackColor = enabled ? CanvasPrimary : DisabledSurface;
                button.ForeColor = enabled ? InkPrimary : DisabledText;
                button.FlatAppearance.BorderSize = 1;
                button.FlatAppearance.BorderColor = enabled ? InkPrimary : StructuralHairline;
                button.FlatAppearance.MouseOverBackColor = SecondaryHover;
                button.FlatAppearance.MouseDownBackColor = SecondaryDown;
                break;

            case ButtonStyleKind.PauseActive:
                button.Font = enabled ? _buttonCompactBoldFont : _buttonRegularFont;
                button.BackColor = enabled ? CanvasPrimary : DisabledSurface;
                button.ForeColor = enabled ? InkPrimary : DisabledText;
                button.FlatAppearance.BorderSize = 1;
                button.FlatAppearance.BorderColor = enabled ? InkPrimary : StructuralHairline;
                button.FlatAppearance.MouseOverBackColor = SecondaryHover;
                button.FlatAppearance.MouseDownBackColor = SecondaryDown;
                break;

            case ButtonStyleKind.StopDestructive:
                button.Font = enabled ? _buttonCompactBoldFont : _buttonRegularFont;
                button.BackColor = enabled ? SignalRed : DisabledSurface;
                button.ForeColor = enabled ? CanvasPrimary : DisabledText;
                button.FlatAppearance.BorderSize = enabled ? 0 : 1;
                button.FlatAppearance.BorderColor = StructuralHairline;
                button.FlatAppearance.MouseOverBackColor = SignalRedHover;
                button.FlatAppearance.MouseDownBackColor = SignalRedDown;
                break;

            case ButtonStyleKind.ClearDestructive:
                button.Font = _buttonRegularFont;
                button.BackColor = enabled ? CanvasPrimary : DisabledSurface;
                button.ForeColor = enabled ? SignalRedHover : DisabledText;
                button.FlatAppearance.BorderSize = 1;
                button.FlatAppearance.BorderColor = enabled ? ClearBorder : StructuralHairline;
                button.FlatAppearance.MouseOverBackColor = ClearHoverBg;
                button.FlatAppearance.MouseDownBackColor = ClearDownBg;
                break;

            case ButtonStyleKind.UtilityMuted:
                button.Font = _buttonRegularFont;
                button.BackColor = enabled ? InstrumentSidebar : DisabledSurface;
                button.ForeColor = enabled ? InkMuted : DisabledText;
                button.FlatAppearance.BorderSize = 1;
                button.FlatAppearance.BorderColor = enabled ? ResetBorder : StructuralHairline;
                button.FlatAppearance.MouseOverBackColor = SecondaryHover;
                button.FlatAppearance.MouseDownBackColor = SecondaryDown;
                break;

            default:
                button.Font = _buttonRegularFont;
                button.BackColor = enabled ? CanvasPrimary : DisabledSurface;
                button.ForeColor = enabled ? InkPrimary : DisabledText;
                button.FlatAppearance.BorderSize = 1;
                button.FlatAppearance.BorderColor = enabled ? ActiveBorder : StructuralHairline;
                button.FlatAppearance.MouseOverBackColor = SecondaryHover;
                button.FlatAppearance.MouseDownBackColor = SecondaryDown;
                break;
        }
    }

    private static void PaintDisabledFlatButton(Button button, ButtonStyleKind kind, Graphics graphics)
    {
        if (button.Enabled)
        {
            return;
        }

        Color bg = kind switch
        {
            ButtonStyleKind.PrimaryCobalt => PrimaryCobaltDisabledBg,
            ButtonStyleKind.TerminalCharcoal => TerminalCharcoalDisabledBg,
            _ => DisabledSurface,
        };

        Color fg = kind == ButtonStyleKind.PrimaryCobalt ? PrimaryCobaltDisabledFg : DisabledText;
        bool hasBorder = kind is not (ButtonStyleKind.PrimaryCobalt or ButtonStyleKind.TerminalCharcoal);

        Rectangle rect = button.ClientRectangle;
        using var bgBrush = new SolidBrush(bg);
        graphics.FillRectangle(bgBrush, rect);

        if (hasBorder)
        {
            ControlPaint.DrawBorder(graphics, rect, StructuralHairline, ButtonBorderStyle.Solid);
        }

        TextRenderer.DrawText(
            graphics,
            button.Text,
            button.Font,
            rect,
            fg,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
    }

    private static TableLayoutPanel CreateButtonPairRow(Button leftButton, Button rightButton, int height)
    {
        var row = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = height,
            ColumnCount = 3,
            RowCount = 1,
            BackColor = InstrumentSidebar,
            Margin = Padding.Empty,
            Padding = Padding.Empty,
        };
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 8));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        row.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        row.Controls.Add(leftButton, 0, 0);
        row.Controls.Add(rightButton, 2, 0);
        return row;
    }

    private void TryCancelShutdown()
    {
        if (_isDisposed)
        {
            return;
        }

        try
        {
            _shutdownCts.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // Shutdown CTS was already disposed during teardown.
        }
    }

    private bool IsShutdownRequested()
    {
        if (_isDisposed)
        {
            return true;
        }

        try
        {
            return _shutdownCts.IsCancellationRequested;
        }
        catch (ObjectDisposedException)
        {
            return true;
        }
    }

    private bool TryGetShutdownToken(out CancellationToken token)
    {
        if (_isDisposed)
        {
            token = CancellationToken.None;
            return false;
        }

        try
        {
            token = _shutdownCts.Token;
            return !token.IsCancellationRequested;
        }
        catch (ObjectDisposedException)
        {
            token = CancellationToken.None;
            return false;
        }
    }

    private static Icon? LoadAppIcon()
    {
        using Stream? stream = Assembly
            .GetExecutingAssembly()
            .GetManifestResourceStream("ZzzScanner.App.Ch3rryScanner.ico");
        return stream is not null ? new Icon(stream) : null;
    }

    private void OnFormShown(object? sender, EventArgs e)
    {
        try
        {
            if (!GameWindowTracker.IsAdministrator())
            {
                string adminWarning =
                    $"Ch3rryScanner is not running as Administrator.{Environment.NewLine}{Environment.NewLine}" +
                    "Game window capture, global hotkeys, and automated disc scanning will not work properly without elevation. " +
                    "Please close and restart the app as Administrator.";
                _logger.Warn("Application started without Administrator privileges.");
                MessageBox.Show(
                    this,
                    adminWarning,
                    "Ch3rryScanner — Administrator Required",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
            }
        }
        catch (Exception ex)
        {
            _logger.Error($"Startup check error: {ex.Message}");
        }
    }

    private void OnFormActivated(object? sender, EventArgs e)
    {
        if (_activeCoordinator is not null && _activeCoordinator.State == AutoScanState.Running)
        {
            PauseAutoScan("Auto-scan paused because scanner window regained focus.");
        }
    }

    private async void OnFormClosing(object? sender, FormClosingEventArgs e)
    {
        try
        {
            if (_allowCloseAfterDrain)
            {
                return;
            }

            if (_isClosingAfterDrain)
            {
                e.Cancel = e.CloseReason is not (CloseReason.WindowsShutDown or CloseReason.ApplicationExitCall);
                return;
            }

            TryCancelShutdown();
            _activeCoordinator?.RequestHardStop();
            _pauseAutoHotkey?.Unregister();
            TrySaveSettings();

            if (e.CloseReason is CloseReason.WindowsShutDown or CloseReason.ApplicationExitCall)
            {
                _allowCloseAfterDrain = true;
                return;
            }

            List<Task> pending = GetPendingBackgroundTasks();
            if (pending.Count > 0)
            {
                e.Cancel = true;
                _isClosingAfterDrain = true;
                Enabled = false;
                try
                {
                    await Task.WhenAll(pending).WaitAsync(TimeSpan.FromSeconds(5));
                }
                catch
                {
                    // Logged and handled by the owning background task methods or bounded shutdown timeout.
                }

                _allowCloseAfterDrain = true;
                if (!IsDisposed && !Disposing)
                {
                    Close();
                }
            }
        }
        catch (Exception ex)
        {
            _logger.Error($"Form closing error: {ex.Message}");
        }
    }

    private List<Task> GetPendingBackgroundTasks()
    {
        var pending = new List<Task>(3);
        if (_activeAutoScanTask is { IsCompleted: false })
        {
            pending.Add(_activeAutoScanTask);
        }

        if (_activeManualCaptureTask is { IsCompleted: false })
        {
            pending.Add(_activeManualCaptureTask);
        }

        if (_activeUpdateCheckTask is { IsCompleted: false })
        {
            pending.Add(_activeUpdateCheckTask);
        }

        return pending;
    }

    private async void OnCheckUpdatesClick(object? sender, EventArgs e)
    {
        try
        {
            await RunUpdateCheckAsync();
        }
        catch (Exception ex)
        {
            _logger.Error($"Manual update check error: {ex.Message}");
        }
    }

    private async Task RunUpdateCheckAsync()
    {
        if (_activeUpdateCheckTask is { IsCompleted: false } || _isClosingAfterDrain)
        {
            return;
        }

        _checkUpdatesButton.Enabled = false;
        try
        {
            var options = new UpdateCheckOptions(
                CurrentProgramVersion: _appVersion,
                CurrentDataVersion: _catalog.DataVersion);

            if (!TryGetShutdownToken(out CancellationToken shutdownToken))
            {
                return;
            }

            Task<UpdateCheckResult> checkTask = _updateChecker.CheckForUpdatesAsync(options, shutdownToken);
            _activeUpdateCheckTask = checkTask;
            UpdateCheckResult result = await checkTask;
            if (IsDisposed || Disposing || _isClosingAfterDrain || IsShutdownRequested())
            {
                return;
            }

            foreach (string warning in result.Warnings)
            {
                _logger.Warn(warning);
            }

            if (result.HasAnyUpdate)
            {
                using var prompt = new UpdatePromptDialog(result.ProgramUpdate, result.DataUpdate);
                prompt.ShowDialog(this);
                if (!IsDisposed && !Disposing && !_isClosingAfterDrain)
                {
                    HandleUpdatePromptOutcome(prompt.Outcome);
                }
            }
            else if (result.Warnings.Count > 0)
            {
                MessageBox.Show(
                    this,
                    "The update check could not complete. See the Activity Log for details.",
                    "Ch3rryScanner — Update Checker",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
            }
            else
            {
                MessageBox.Show(
                    this,
                    "You are up to date — no updates were found.",
                    "Ch3rryScanner — Update Checker",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
            }
        }
        catch (OperationCanceledException) when (IsShutdownRequested())
        {
            // Form is closing; suppress shutdown cancellation noise.
        }
        catch (Exception ex)
        {
            _logger.Error($"Update check failed: {ex.Message}");
            if (!IsDisposed && !Disposing && !_isClosingAfterDrain)
            {
                MessageBox.Show(
                    this,
                    $"Update check failed: {ex.Message}",
                    "Ch3rryScanner — Update Checker",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
            }
        }
        finally
        {
            _activeUpdateCheckTask = null;
            if (!IsDisposed && !Disposing && !_isClosingAfterDrain)
            {
                _checkUpdatesButton.Enabled = _activeCoordinator is null && !_isManualCaptureInProgress;
            }
        }
    }

    private void HandleUpdatePromptOutcome(UpdatePromptOutcome outcome)
    {
        if (outcome.OpenReleasePage && outcome.ReleasePageUri is not null)
        {
            if (!GitHubUpdateChecker.IsTrustedReleasePageUri(outcome.ReleasePageUri))
            {
                _logger.Warn($"Blocked untrusted release URL: {outcome.ReleasePageUri}");
            }
            else
            {
                try
                {
                    using var browser = Process.Start(new ProcessStartInfo(outcome.ReleasePageUri.AbsoluteUri)
                    {
                        UseShellExecute = true,
                    });
                }
                catch (Win32Exception ex)
                {
                    _logger.Error($"Failed to open release page: {ex.Message}");
                    MessageBox.Show(
                        this,
                        $"Could not open the release page in your browser: {ex.Message}",
                        "Open Release Page Failed",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Warning);
                }
            }
        }

        if (outcome.ApplyDataUpdate && !string.IsNullOrWhiteSpace(outcome.NewDataJson))
        {
            ApplyDataUpdateAndRestart(outcome.NewDataJson);
        }
    }

    private void ApplyDataUpdateAndRestart(string newDataJson)
    {
        if (_scannedDiscs.Count > 0)
        {
            DialogResult confirm = MessageBox.Show(
                this,
                $"You have {_scannedDiscs.Count} unexported scanned disc(s). Updating game data will restart Ch3rryScanner and clear them.{Environment.NewLine}{Environment.NewLine}Continue and restart?",
                "Unsaved Scanned Discs",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning);

            if (confirm != DialogResult.Yes)
            {
                return;
            }
        }

        try
        {
            _ = DiscCatalog.LoadFromJson(newDataJson);

            string tempPath = $"{_catalogPath}.{Guid.NewGuid():N}.tmp";
            try
            {
                File.WriteAllText(tempPath, newDataJson);
                File.Move(tempPath, _catalogPath, overwrite: true);
            }
            catch
            {
                TryDeleteTempFile(tempPath);
                throw;
            }

            TrySaveSettings();
            _logger.Info("Updated ArtifactInfo.json; restarting application.");
            Application.Restart();
        }
        catch (InvalidDataException ex)
        {
            _logger.Error($"Rejected invalid ArtifactInfo.json update: {ex.Message}");
            MessageBox.Show(this, $"Downloaded data failed validation: {ex.Message}", "Update Failed", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        catch (IOException ex)
        {
            _logger.Error($"Failed writing ArtifactInfo.json update: {ex.Message}");
            MessageBox.Show(this, $"Could not write updated ArtifactInfo.json: {ex.Message}", "Update Failed", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        catch (UnauthorizedAccessException ex)
        {
            _logger.Error($"Access denied writing ArtifactInfo.json update: {ex.Message}");
            MessageBox.Show(this, $"Access denied writing ArtifactInfo.json: {ex.Message}", "Update Failed", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private void OnResetSettingsClick(object? sender, EventArgs e)
    {
        DialogResult confirm = MessageBox.Show(
            this,
            $"This will reset all settings to defaults the next time Ch3rryScanner starts.{Environment.NewLine}Are you sure?",
            "Reset Saved Settings",
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Question);

        if (confirm != DialogResult.Yes)
        {
            return;
        }

        try
        {
            if (File.Exists(_settingsStore.FilePath))
            {
                File.Delete(_settingsStore.FilePath);
            }

            _rememberSettings = false;
            _logger.Info("Deleted settings.json; defaults will be restored on next launch.");
        }
        catch (IOException ex)
        {
            _logger.Error($"Failed to delete settings.json: {ex.Message}");
        }
        catch (UnauthorizedAccessException ex)
        {
            _logger.Error($"Access denied deleting settings.json: {ex.Message}");
        }
    }

    private async void OnPrepareAutoClick(object? sender, EventArgs e)
    {
        try
        {
            await CaptureAndScanCurrentDiscAsync(addToStoredList: false);
        }
        catch (Exception ex)
        {
            _logger.Error($"Prepare Auto Scan error: {ex.Message}");
        }
    }

    private async void OnAddDiscClick(object? sender, EventArgs e)
    {
        try
        {
            await CaptureAndScanCurrentDiscAsync(addToStoredList: true);
        }
        catch (Exception ex)
        {
            _logger.Error($"Add Disc error: {ex.Message}");
        }
    }

    private async Task CaptureAndScanCurrentDiscAsync(bool addToStoredList)
    {
        if (_activeCoordinator is not null || _isManualCaptureInProgress || _isClosingAfterDrain)
        {
            return;
        }

        string actionName = addToStoredList ? "Add Disc" : "Prepare Auto Scan";
        _isManualCaptureInProgress = true;
        SetControlsForBusyCapture(isBusy: true);

        string? screenDebugPath = _saveDebugImagesCheck.Checked
            ? BuildDebugImagePath("screen")
            : null;
        IntPtr formHandle = Handle;

        try
        {
            if (!TryGetShutdownToken(out CancellationToken shutdownToken))
            {
                return;
            }

            Task<(Bitmap CardBitmap, Rectangle ScreenGameBounds, Rectangle ScreenDiscBounds, DiscScanResult ScanResult)> workerTask =
                Task.Run(() => CaptureAndScanDiscOnWorker(screenDebugPath, formHandle, shutdownToken), shutdownToken);
            _activeManualCaptureTask = workerTask;

            (Bitmap cardBitmap, Rectangle screenGameBounds, Rectangle screenDiscBounds, DiscScanResult result) =
                await workerTask;

            using (cardBitmap)
            {
                if (IsDisposed || Disposing || _isClosingAfterDrain || IsShutdownRequested())
                {
                    return;
                }

                UpdatePreview(cardBitmap);
                _logger.Info($"Captured disc area ({screenDiscBounds.Width}x{screenDiscBounds.Height}px).");

                if (result.IsSuccess && result.Disc is not null)
                {
                    _savedScreenGameArea = screenGameBounds;
                    _savedScreenDiscArea = screenDiscBounds;
                    _isAutoScanPrepared = true;
                    SetAutoStatus("Auto-Scan: Ready", StatusStripIdleBg, StatusGreen, InkPrimary, bold: true);

                    if (addToStoredList)
                    {
                        _scannedDiscs.Add(result.Disc);
                        UpdateStoredCountAndButtons();
                        _logger.Info(
                            $"Added {result.Disc.SetAndSlot?.PlainText} ({result.Disc.LevelAndRarity?.PlainText}) " +
                            $"via '{result.UsedPass}'. Total stored: {_scannedDiscs.Count}.");
                    }
                    else
                    {
                        _logger.Info(
                            $"Prepared OK — detected {result.Disc.SetAndSlot?.PlainText} ({result.Disc.LevelAndRarity?.PlainText}) " +
                            $"via '{result.UsedPass}' (not added to stored list). Ready for Auto Scan.");
                    }
                }
                else
                {
                    if (!addToStoredList)
                    {
                        _isAutoScanPrepared = false;
                        SetAutoStatus("Auto-Scan: Prepare failed", StatusStripErrorBg, SignalRed, SignalRedHover, bold: true);
                    }

                    _logger.Warn($"{actionName} OCR failed: {result.Validation.Message}");
                    foreach (string diag in result.Diagnostics)
                    {
                        _logger.Warn($"  {diag}");
                    }
                }
            }
        }
        catch (OperationCanceledException) when (IsShutdownRequested() || _isClosingAfterDrain)
        {
            // Form is closing; suppress error dialogs.
        }
        catch (InvalidOperationException ex)
        {
            HandleManualCaptureFailure(actionName, addToStoredList, ex.Message, showDialog: true);
        }
        catch (IOException ex)
        {
            HandleManualCaptureFailure(actionName, addToStoredList, $"I/O error: {ex.Message}", showDialog: true);
        }
        catch (UnauthorizedAccessException ex)
        {
            HandleManualCaptureFailure(actionName, addToStoredList, $"Access denied: {ex.Message}", showDialog: true);
        }
        catch (Win32Exception ex)
        {
            HandleManualCaptureFailure(actionName, addToStoredList, $"Screen capture error: {ex.Message}", showDialog: true);
        }
        catch (ExternalException ex)
        {
            HandleManualCaptureFailure(actionName, addToStoredList, $"Graphics capture error: {ex.Message}", showDialog: true);
        }
        catch (Exception ex)
        {
            HandleManualCaptureFailure(actionName, addToStoredList, $"Unexpected error: {ex.Message}", showDialog: true);
        }
        finally
        {
            _activeManualCaptureTask = null;
            _isManualCaptureInProgress = false;
            if (!IsDisposed && !Disposing && !_isClosingAfterDrain)
            {
                SetControlsForBusyCapture(isBusy: false);
            }
        }
    }

    private (Bitmap CardBitmap, Rectangle ScreenGameBounds, Rectangle ScreenDiscBounds, DiscScanResult ScanResult)
        CaptureAndScanDiscOnWorker(string? screenDebugPath, IntPtr formHandle, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        bool attached = _windowTracker.TryAttachGameProcess();
        Bitmap? cardBitmap = null;
        Rectangle screenGameBounds = Rectangle.Empty;
        Rectangle screenDiscBounds = Rectangle.Empty;

        try
        {
            try
            {
                if (attached)
                {
                    if (!_windowTracker.BringGameToFront())
                    {
                        if (cancellationToken.WaitHandle.WaitOne(ManualCaptureRetryDelayMs))
                        {
                            cancellationToken.ThrowIfCancellationRequested();
                        }

                        _ = _windowTracker.BringGameToFront();
                    }

                    if (cancellationToken.WaitHandle.WaitOne(ForegroundSettleDelayMs))
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                    }
                }

                for (int attempt = 1; attempt <= MaxManualCaptureAttempts; attempt++)
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    Rectangle captureBounds = Rectangle.Empty;
                    bool hasDirectBounds = attached && _windowTracker.TryGetGameBounds(out captureBounds);

                    using Bitmap rawFrame = hasDirectBounds
                        ? Win32ScreenCapture.CaptureRegion(captureBounds, screenDebugPath)
                        : Win32ScreenCapture.CapturePrimaryScreen(screenDebugPath);

                    var relativeGameRect = new Rectangle(0, 0, rawFrame.Width, rawFrame.Height);
                    Rectangle relativeDiscRect;
                    try
                    {
                        relativeDiscRect = DiscRegionDetector.FindDiscArea(rawFrame, relativeGameRect);
                    }
                    catch (InvalidOperationException) when (attempt < MaxManualCaptureAttempts)
                    {
                        if (attached && _windowTracker.IsGameFocused() != true)
                        {
                            _ = _windowTracker.BringGameToFront();
                        }

                        if (cancellationToken.WaitHandle.WaitOne(ManualCaptureRetryDelayMs))
                        {
                            cancellationToken.ThrowIfCancellationRequested();
                        }

                        continue;
                    }

                    cardBitmap = new Bitmap(relativeDiscRect.Width, relativeDiscRect.Height);
                    using (var g = Graphics.FromImage(cardBitmap))
                    {
                        g.DrawImage(rawFrame, 0, 0, relativeDiscRect, GraphicsUnit.Pixel);
                    }

                    screenGameBounds = hasDirectBounds
                        ? captureBounds
                        : Win32ScreenCapture.GetPrimaryScreenBounds();

                    screenDiscBounds = new Rectangle(
                        screenGameBounds.X + relativeDiscRect.X,
                        screenGameBounds.Y + relativeDiscRect.Y,
                        relativeDiscRect.Width,
                        relativeDiscRect.Height);
                    break;
                }
            }
            finally
            {
                if (attached && !cancellationToken.IsCancellationRequested)
                {
                    GameWindowTracker.BringWindowToFront(formHandle);
                }
            }

            if (cardBitmap is null)
            {
                throw new InvalidOperationException("Could not detect a Drive Disc card in the game window.");
            }

            DiscScanResult result = _pipeline.ScanDiscCard(cardBitmap, cancellationToken: cancellationToken);
            Bitmap completedBitmap = cardBitmap;
            cardBitmap = null;
            return (completedBitmap, screenGameBounds, screenDiscBounds, result);
        }
        finally
        {
            cardBitmap?.Dispose();
        }
    }

    private void HandleManualCaptureFailure(string actionName, bool addToStoredList, string message, bool showDialog)
    {
        bool canUpdateUi = !IsDisposed && !Disposing && !_isClosingAfterDrain && !IsShutdownRequested();
        if (!addToStoredList && canUpdateUi)
        {
            _isAutoScanPrepared = false;
            SetAutoStatus("Auto-Scan: Prepare failed", StatusStripErrorBg, SignalRed, SignalRedHover, bold: true);
        }

        _logger.Error($"{actionName} failed: {message}");
        if (showDialog && canUpdateUi)
        {
            MessageBox.Show(this, message, $"{actionName} Failed", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private async void OnStartAutoClick(object? sender, EventArgs e)
    {
        if (_activeCoordinator is not null || _isManualCaptureInProgress || _isClosingAfterDrain)
        {
            return;
        }

        AutoScanResult? result = null;
        bool started = false;
        try
        {
            if (!GameWindowTracker.IsAdministrator())
            {
                MessageBox.Show(
                    this,
                    "Auto-scan requires running Ch3rryScanner as Administrator so input can reach Zenless Zone Zero.",
                    "Administrator Required",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
                return;
            }

            if (!_isAutoScanPrepared || _savedScreenGameArea == Rectangle.Empty || _savedScreenDiscArea == Rectangle.Empty)
            {
                MessageBox.Show(
                    this,
                    "Run 'Prepare Auto Scan' first to verify the game window and disc card OCR.",
                    "Preparation Required",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
                return;
            }

            if (!TryRevalidateGameWindowBeforeAutoScan())
            {
                return;
            }

            AppSettings settings = ReadCurrentSettings();
            int workerCount = Math.Clamp(Environment.ProcessorCount, 2, 6);
            var options = new AutoScanOptions(
                GameArea: new GridRect(
                    _savedScreenGameArea.X,
                    _savedScreenGameArea.Y,
                    _savedScreenGameArea.Width,
                    _savedScreenGameArea.Height),
                DiscArea: new GridRect(
                    _savedScreenDiscArea.X,
                    _savedScreenDiscArea.Y,
                    _savedScreenDiscArea.Width,
                    _savedScreenDiscArea.Height),
                ClickSleepWaitMs: settings.ClickSleepWaitMs,
                ScrollSleepWaitMs: settings.ScrollSleepWaitMs,
                RecheckWaitMs: settings.RecheckWaitMs,
                WorkerCount: workerCount,
                SaveDebugImages: settings.SaveDebugImages);

            var captureAdapter = new Win32AutoScanCaptureAdapter(_windowTracker, _savedScreenGameArea, _debugImagesDirectory, _logger);
            var workerFactory = new TesseractOcrWorkerFactory(_tessdataDirectory, _catalog);
            var coordinator = new AutoScanCoordinator(captureAdapter, workerFactory);
            _activeCoordinator = coordinator;
            started = true;

            _pauseAutoHotkey = new GlobalHotkey(Handle, PauseAutoHotkeyId, Keys.Escape);
            if (!_pauseAutoHotkey.Register())
            {
                _logger.Warn($"Could not register Esc hotkey for auto-scan pause (Win32 error {_pauseAutoHotkey.LastWin32Error}).");
            }

            SetControlsForAutoScan(isActive: true);
            UpdateAutoButtonsForState(AutoScanState.Running);
            SetAutoStatus(
                "Auto-Scan: Running",
                StatusStripActiveBg,
                PrimaryCobalt,
                PrimaryCobaltHover,
                bold: true,
                metrics: "Cap 0  ·  OK 0  ·  Fail 0");

            var progress = new Progress<AutoScanProgress>(p =>
            {
                if (IsDisposed || Disposing || _isClosingAfterDrain || !ReferenceEquals(_activeCoordinator, coordinator))
                {
                    return;
                }

                AutoScanState liveState = coordinator.State;
                if (liveState == AutoScanState.Paused)
                {
                    _pauseAutoHotkey?.Unregister();
                }

                string metrics = $"Cap {p.CapturedCount}  ·  OK {p.SucceededCount}  ·  Fail {p.FailedCount}";
                if (liveState == AutoScanState.Paused)
                {
                    SetAutoStatus("Auto-Scan: Paused", StatusStripPausedBg, StatusOchre, StatusOchre, bold: true, metrics: metrics);
                }
                else
                {
                    SetAutoStatus($"Auto-Scan: {liveState}", StatusStripActiveBg, PrimaryCobalt, PrimaryCobaltHover, bold: true, metrics: metrics);
                }

                UpdateAutoButtonsForState(liveState);
            });

            if (!TryGetShutdownToken(out CancellationToken shutdownToken))
            {
                return;
            }

            _logger.Info($"Starting auto-scan with {workerCount} OCR worker(s)...");
            Task<AutoScanResult> scanTask = coordinator.RunAsync(options, progress, shutdownToken);
            _activeAutoScanTask = scanTask;
            result = await scanTask;
            if (IsDisposed || Disposing || _isClosingAfterDrain || IsShutdownRequested())
            {
                return;
            }

            _scannedDiscs.AddRange(result.Discs);
            _lastFailedScanCount += result.FailedCount;
            UpdateStoredCountAndButtons();

            _logger.Info(
                $"Auto-scan finished. Added {result.Discs.Count} disc(s), {result.FailedCount} failed, " +
                $"hardCancel={result.WasHardCancelled}.");
        }
        catch (InvalidOperationException ex)
        {
            _logger.Error($"Auto-scan stopped: {ex.Message}");
            if (!IsDisposed && !Disposing && !_isClosingAfterDrain)
            {
                GameWindowTracker.BringWindowToFront(Handle);
                MessageBox.Show(this, ex.Message, "Auto-Scan Stopped", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }
        catch (Exception ex)
        {
            _logger.Error($"Auto-scan error: {ex.Message}");
            if (!IsDisposed && !Disposing && !_isClosingAfterDrain)
            {
                GameWindowTracker.BringWindowToFront(Handle);
                MessageBox.Show(this, $"Auto-scan encountered an error: {ex.Message}", "Auto-Scan Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
        finally
        {
            _activeAutoScanTask = null;
            _pauseAutoHotkey?.Dispose();
            _pauseAutoHotkey = null;
            _activeCoordinator = null;

            if (started && !IsDisposed && !Disposing && !_isClosingAfterDrain)
            {
                SetControlsForAutoScan(isActive: false);
                if (_isAutoScanPrepared)
                {
                    SetAutoStatus("Auto-Scan: Ready", StatusStripIdleBg, StatusGreen, InkPrimary, bold: true);
                }
                else
                {
                    SetAutoStatus("Auto-Scan: Not prepared", StatusStripIdleBg, DisabledText, InkMuted, bold: false);
                }
            }
        }

        if (result is not null && !IsDisposed && !Disposing && !_isClosingAfterDrain)
        {
            NotifyAutoScanCompleted(result);
        }
    }

    private bool TryRevalidateGameWindowBeforeAutoScan()
    {
        if (!_windowTracker.Enabled)
        {
            return true;
        }

        if (!_windowTracker.IsGameWindowValid() && !_windowTracker.TryAttachGameProcess())
        {
            _isAutoScanPrepared = false;
            _startAutoButton.Enabled = false;
            SetAutoStatus("Auto-Scan: Game not found", StatusStripErrorBg, SignalRed, SignalRedHover, bold: true);
            MessageBox.Show(
                this,
                "Zenless Zone Zero is no longer running or its window could not be found. Open the game and run 'Prepare Auto Scan' again.",
                "Game Window Not Found",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
            return false;
        }

        if (!_windowTracker.TryGetGameBounds(out Rectangle currentGameBounds))
        {
            MessageBox.Show(
                this,
                "Could not read the Zenless Zone Zero window bounds (the game may be minimized). Restore the game window and try again.",
                "Game Window Unavailable",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
            return false;
        }

        if (currentGameBounds.Width != _savedScreenGameArea.Width ||
            currentGameBounds.Height != _savedScreenGameArea.Height)
        {
            _isAutoScanPrepared = false;
            _startAutoButton.Enabled = false;
            SetAutoStatus("Auto-Scan: Re-prepare required", StatusStripErrorBg, SignalRed, SignalRedHover, bold: true);
            MessageBox.Show(
                this,
                "Zenless Zone Zero was resized since 'Prepare Auto Scan'. Run 'Prepare Auto Scan' again before starting.",
                "Game Window Resized",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
            return false;
        }

        if (currentGameBounds.Location != _savedScreenGameArea.Location)
        {
            int dx = currentGameBounds.X - _savedScreenGameArea.X;
            int dy = currentGameBounds.Y - _savedScreenGameArea.Y;
            _savedScreenGameArea = currentGameBounds;
            _savedScreenDiscArea = new Rectangle(
                _savedScreenDiscArea.X + dx,
                _savedScreenDiscArea.Y + dy,
                _savedScreenDiscArea.Width,
                _savedScreenDiscArea.Height);
            _logger.Info($"Adjusted saved scan coordinates after game window moved to ({currentGameBounds.X}, {currentGameBounds.Y}).");
        }

        return true;
    }

    private void NotifyAutoScanCompleted(AutoScanResult result)
    {
        SystemSounds.Asterisk.Play();
        GameWindowTracker.BringWindowToFront(Handle);

        string title = result.WasHardCancelled
            ? "Ch3rryScanner — Auto-Scan Stopped"
            : "Ch3rryScanner — Auto-Scan Complete";
        string heading = result.WasHardCancelled
            ? "Auto-scan was stopped."
            : "Auto-scan finished!";
        string failedLine = result.FailedCount > 0
            ? $"{Environment.NewLine}Failed OCR scans (saved in DebugImages): {result.FailedCount}"
            : string.Empty;

        MessageBox.Show(
            this,
            $"{heading}{Environment.NewLine}{Environment.NewLine}" +
            $"Discs scanned this run: {result.Discs.Count}{Environment.NewLine}" +
            $"Total stored discs: {_scannedDiscs.Count}{failedLine}",
            title,
            MessageBoxButtons.OK,
            MessageBoxIcon.Information);
    }

    private void OnPauseResumeClick(object? sender, EventArgs e)
    {
        if (_activeCoordinator is null)
        {
            return;
        }

        if (_activeCoordinator.State == AutoScanState.Running)
        {
            PauseAutoScan("Auto-scan paused.");
        }
        else if (_activeCoordinator.State == AutoScanState.Paused)
        {
            ResumeAutoScan();
        }
    }

    private void PauseAutoScan(string logMessage)
    {
        if (_activeCoordinator is null || _activeCoordinator.State != AutoScanState.Running)
        {
            return;
        }

        _activeCoordinator.Pause();
        _pauseAutoHotkey?.Unregister();
        UpdateAutoButtonsForState(AutoScanState.Paused);
        SetAutoStatus("Auto-Scan: Paused", StatusStripPausedBg, StatusOchre, StatusOchre, bold: true, metrics: _autoMetricsLabel.Text);
        _logger.Info(logMessage);
    }

    private void ResumeAutoScan()
    {
        if (_activeCoordinator is null || _activeCoordinator.State != AutoScanState.Paused)
        {
            return;
        }

        if (_pauseAutoHotkey is not null && !_pauseAutoHotkey.Register())
        {
            _logger.Warn($"Could not re-register Esc hotkey when resuming auto-scan (Win32 error {_pauseAutoHotkey.LastWin32Error}).");
        }

        _activeCoordinator.Resume();
        UpdateAutoButtonsForState(AutoScanState.Running);
        SetAutoStatus("Auto-Scan: Running", StatusStripActiveBg, PrimaryCobalt, PrimaryCobaltHover, bold: true, metrics: _autoMetricsLabel.Text);
        _logger.Info("Auto-scan resumed.");
    }

    private void OnStopHardClick(object? sender, EventArgs e)
    {
        if (_activeCoordinator is null)
        {
            return;
        }

        _activeCoordinator.RequestHardStop();
        UpdateAutoButtonsForState(AutoScanState.Cancelled);
        _logger.Info("Stop Now requested; cancelling auto-scan immediately.");
    }

    private void OnExportZodClick(object? sender, EventArgs e)
    {
        var exportAllFilter = new ZodExportFilter(0, 15, DiscRarity.B, DiscRarity.S);
        ZodExportResult exported = ZodSerializer.Serialize(_scannedDiscs, exportAllFilter);

        string timestamp = DateTime.UtcNow.ToString("yyyy-MM-dd HH-mm-ssff", CultureInfo.InvariantCulture);
        string outputPath = Path.Combine(_resultsDirectory, $"export{timestamp}.ZOD.json");
        string tempPath = outputPath + ".tmp";

        try
        {
            Directory.CreateDirectory(_resultsDirectory);
            File.WriteAllText(tempPath, exported.Json);
            File.Move(tempPath, outputPath, overwrite: true);

            string logSkipped = exported.SkippedCount > 0
                ? $" ({exported.SkippedCount} skipped)"
                : string.Empty;
            _logger.Info($"Exported {exported.ExportedCount} disc(s){logSkipped} to '{outputPath}'.");

            string skippedNote = exported.SkippedCount > 0
                ? $"{Environment.NewLine}Discs skipped (filtered or invalid): {exported.SkippedCount}"
                : string.Empty;

            string failedNote = _lastFailedScanCount > 0
                ? $"{Environment.NewLine}Failed OCR scans (saved in DebugImages): {_lastFailedScanCount}"
                : string.Empty;

            MessageBox.Show(
                this,
                $"Export complete!{Environment.NewLine}{Environment.NewLine}" +
                $"Discs exported: {exported.ExportedCount}{skippedNote}{failedNote}",
                "Ch3rryScanner — Export Summary",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);

            var explorerStartInfo = new ProcessStartInfo("explorer.exe")
            {
                UseShellExecute = false,
            };
            explorerStartInfo.ArgumentList.Add(_resultsDirectory);
            using var explorer = Process.Start(explorerStartInfo);
        }
        catch (IOException ex)
        {
            TryDeleteTempFile(tempPath);
            _logger.Error($"Export failed: {ex.Message}");
            MessageBox.Show(this, $"Failed to write export file: {ex.Message}", "Export Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        catch (UnauthorizedAccessException ex)
        {
            TryDeleteTempFile(tempPath);
            _logger.Error($"Export access denied: {ex.Message}");
            MessageBox.Show(this, $"Access denied writing export file: {ex.Message}", "Export Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        catch (Win32Exception ex)
        {
            _logger.Warn($"Export succeeded, but Explorer could not be opened: {ex.Message}");
        }
    }

    private static void TryDeleteTempFile(string tempPath)
    {
        try
        {
            if (File.Exists(tempPath))
            {
                File.Delete(tempPath);
            }
        }
        catch (IOException)
        {
            // Best-effort cleanup of partial temp export file.
        }
        catch (UnauthorizedAccessException)
        {
            // Best-effort cleanup of partial temp export file.
        }
    }

    private void OnClearClick(object? sender, EventArgs e)
    {
        if (_scannedDiscs.Count == 0 && _lastFailedScanCount == 0)
        {
            return;
        }

        DialogResult confirm = MessageBox.Show(
            this,
            $"Clear {_scannedDiscs.Count} scanned disc(s)?",
            "Clear Results",
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Question);

        if (confirm == DialogResult.Yes)
        {
            int count = _scannedDiscs.Count;
            _scannedDiscs.Clear();
            _lastFailedScanCount = 0;
            UpdateStoredCountAndButtons();
            _logger.Info($"Cleared {count} disc(s).");
        }
    }

    private void SetControlsForBusyCapture(bool isBusy)
    {
        _prepareAutoButton.Enabled = !isBusy;
        _startAutoButton.Enabled = !isBusy && _isAutoScanPrepared && _savedScreenDiscArea != Rectangle.Empty;
        _addDiscButton.Enabled = !isBusy;
        _checkUpdatesButton.Enabled = !isBusy && _activeUpdateCheckTask is not { IsCompleted: false };
        _resetSettingsButton.Enabled = !isBusy;

        bool hasStored = !isBusy && _scannedDiscs.Count > 0;
        _clearButton.Enabled = hasStored;
        _exportZodButton.Enabled = hasStored;
        SetOptionsControlsEnabled(!isBusy);
    }

    private void SetControlsForAutoScan(bool isActive)
    {
        _prepareAutoButton.Enabled = !isActive;
        _startAutoButton.Enabled = !isActive && _isAutoScanPrepared && _savedScreenDiscArea != Rectangle.Empty;
        _addDiscButton.Enabled = !isActive;
        _checkUpdatesButton.Enabled = !isActive && _activeUpdateCheckTask is not { IsCompleted: false };
        _resetSettingsButton.Enabled = !isActive;

        bool hasStored = !isActive && _scannedDiscs.Count > 0;
        _clearButton.Enabled = hasStored;
        _exportZodButton.Enabled = hasStored;

        _pauseResumeButton.Enabled = isActive;
        _stopHardButton.Enabled = isActive;
        SetOptionsControlsEnabled(!isActive);
    }

    private void SetOptionsControlsEnabled(bool enabled)
    {
        _saveDebugImagesCheck.Enabled = enabled;
        _clickWaitInput.Enabled = enabled;
        _scrollWaitInput.Enabled = enabled;
        _recheckWaitInput.Enabled = enabled;
    }

    private void UpdateAutoButtonsForState(AutoScanState state)
    {
        switch (state)
        {
            case AutoScanState.Running:
                _pauseResumeButton.Text = "Pause (Esc)";
                _pauseResumeButton.Enabled = true;
                _stopHardButton.Enabled = true;
                break;
            case AutoScanState.Paused:
                _pauseResumeButton.Text = "Resume";
                _pauseResumeButton.Enabled = true;
                _stopHardButton.Enabled = true;
                break;
            case AutoScanState.Draining:
                _pauseResumeButton.Enabled = false;
                _stopHardButton.Enabled = true;
                break;
            default:
                _pauseResumeButton.Text = "Pause (Esc)";
                _pauseResumeButton.Enabled = false;
                _stopHardButton.Enabled = false;
                break;
        }
    }

    private void SetAutoStatus(
        string text,
        Color stripBg,
        Color accentBar,
        Color textColor,
        bool bold,
        string? metrics = null)
    {
        _statusStripPanel.BackColor = stripBg;
        _statusAccentBar.BackColor = accentBar;
        _autoStatusLabel.Text = text;
        _autoStatusLabel.ForeColor = textColor;
        _autoStatusLabel.Font = bold ? _statusBoldFont : _statusRegularFont;

        bool hasMetrics = !string.IsNullOrWhiteSpace(metrics);
        _autoMetricsLabel.Text = metrics ?? string.Empty;
        _autoMetricsLabel.Visible = hasMetrics;
    }

    private void UpdatePreview(Bitmap cardBitmap)
    {
        Image? oldPreview = _previewBox.Image;
        _previewBox.Image = new Bitmap(cardBitmap);
        oldPreview?.Dispose();
        _previewMetaLabel.Text = $"{cardBitmap.Width} × {cardBitmap.Height} px";
    }

    private void ApplySettings(AppSettings settings)
    {
        AppSettings normalized = settings.Normalized();
        _clickWaitInput.Value = normalized.ClickSleepWaitMs;
        _scrollWaitInput.Value = normalized.ScrollSleepWaitMs;
        _recheckWaitInput.Value = normalized.RecheckWaitMs;
        _saveDebugImagesCheck.Checked = normalized.SaveDebugImages;
        _processHandleInteractions = normalized.ProcessHandleInteractions;
        _windowTracker.Enabled = _processHandleInteractions;
    }

    private AppSettings ReadCurrentSettings()
    {
        return new AppSettings(
            SaveDebugImages: _saveDebugImagesCheck.Checked,
            ProcessHandleInteractions: _processHandleInteractions,
            ClickSleepWaitMs: (int)_clickWaitInput.Value,
            ScrollSleepWaitMs: (int)_scrollWaitInput.Value,
            RecheckWaitMs: (int)_recheckWaitInput.Value).Normalized();
    }

    private void TrySaveSettings()
    {
        if (!_rememberSettings)
        {
            return;
        }

        try
        {
            _settingsStore.Save(ReadCurrentSettings());
        }
        catch (IOException ex)
        {
            _logger.Error($"Failed to save settings: {ex.Message}");
        }
        catch (UnauthorizedAccessException ex)
        {
            _logger.Error($"Access denied saving settings: {ex.Message}");
        }
    }

    private void UpdateStoredCountAndButtons()
    {
        _storedCountLabel.Text = _scannedDiscs.Count.ToString(CultureInfo.InvariantCulture);
        bool hasStored = _activeCoordinator is null && !_isManualCaptureInProgress && _scannedDiscs.Count > 0;
        _clearButton.Enabled = hasStored;
        _exportZodButton.Enabled = hasStored;
    }

    private string BuildDebugImagePath(string prefix)
    {
        string timestamp = DateTime.UtcNow.ToString("yyyy-MM-dd_HH-mm-ss-fff", CultureInfo.InvariantCulture);
        return Path.Combine(_debugImagesDirectory, $"zzz_{prefix}_{timestamp}.png");
    }

    private void AppendLogLine(string line)
    {
        if (IsDisposed || Disposing || !IsHandleCreated)
        {
            return;
        }

        if (InvokeRequired)
        {
            try
            {
                BeginInvoke(new Action<string>(AppendLogLine), line);
            }
            catch (ObjectDisposedException)
            {
                // Form closed while background thread was logging.
            }
            catch (InvalidOperationException)
            {
                // Handle was destroyed before BeginInvoke executed.
            }

            return;
        }

        _logTextBox.AppendText(line + Environment.NewLine);
        if (_logTextBox.TextLength > MaxLogCharacters)
        {
            string currentText = _logTextBox.Text;
            int trimStart = currentText.Length - (MaxLogCharacters / 2);
            int nextNewLine = currentText.IndexOf('\n', trimStart);
            int cutIndex = nextNewLine >= 0 && nextNewLine + 1 < currentText.Length
                ? nextNewLine + 1
                : trimStart;
            _logTextBox.Text = currentText[cutIndex..];
            _logTextBox.SelectionStart = _logTextBox.TextLength;
            _logTextBox.ScrollToCaret();
        }
    }
}
