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
    private const int SidebarContentWidth = 296;
    private const int MaxLogCharacters = 64_000;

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
    private readonly ToolTip _toolTip = new();
    private readonly Icon? _appIcon;
    private readonly Font _boldFont;
    private readonly Font _monoFont;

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
    private readonly CheckBox _processHandleCheck;
    private readonly CheckBox _checkVersionUpdatesCheck;
    private readonly CheckBox _checkDataUpdatesCheck;
    private readonly Label _storedCountLabel;
    private readonly Label _autoStatusLabel;
    private readonly PictureBox _previewBox;
    private readonly TextBox _logTextBox;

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
    private const int ForegroundSettleDelayMs = 180;

    private bool _isClosingAfterDrain;
    private bool _allowCloseAfterDrain;
    private bool _isDisposed;
    private int _lastFailedScanCount;
    private bool _rememberSettings = true;
    private string _ignoredDataVersion = string.Empty;
    private string _ignoredProgramVersion = string.Empty;
    private string _lastUpdateCheckDate = string.Empty;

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

        Text = $"Ch3rryScanner V{_appVersion} — Data V{_catalog.DataVersion}";
        _appIcon = LoadAppIcon();
        if (_appIcon is not null)
        {
            Icon = _appIcon;
        }

        _boldFont = new Font(Font, FontStyle.Bold);
        _monoFont = new Font("Consolas", 9.5f);

        Size = new Size(920, 630);
        MinimumSize = new Size(840, 600);
        StartPosition = FormStartPosition.CenterScreen;

        var rootLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            Padding = new Padding(8),
        };
        rootLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 326));
        rootLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        var leftPanel = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            AutoScroll = true,
            Padding = new Padding(0),
        };

        bool isAdmin = GameWindowTracker.IsAdministrator();
        if (!isAdmin)
        {
            var adminWarningBanner = new Label
            {
                Text = "Warning: Not running as Administrator. Game capture, hotkeys, and auto-scan will not work properly. Restart as Administrator.",
                AutoSize = true,
                MaximumSize = new Size(SidebarContentWidth, 0),
                BackColor = Color.FromArgb(255, 243, 205),
                ForeColor = Color.FromArgb(133, 100, 4),
                BorderStyle = BorderStyle.FixedSingle,
                Padding = new Padding(6, 5, 6, 5),
                Margin = new Padding(0, 0, 0, 6),
            };
            leftPanel.Controls.Add(adminWarningBanner);
        }

        var headerRow = new FlowLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            Margin = new Padding(0, 0, 0, 2),
        };

        var adminStatusLabel = new Label
        {
            Text = isAdmin ? "Admin: OK" : "Admin: Required",
            AutoSize = true,
            Font = _boldFont,
            ForeColor = isAdmin ? Color.DarkGreen : Color.Firebrick,
            Margin = new Padding(0, 0, 6, 0),
        };

        _storedCountLabel = new Label
        {
            AutoSize = true,
            Font = _boldFont,
            Margin = new Padding(0),
        };

        headerRow.Controls.Add(adminStatusLabel);
        headerRow.Controls.Add(_storedCountLabel);

        _autoStatusLabel = new Label
        {
            AutoSize = true,
            Text = "Auto-Scan: Not prepared",
            Margin = new Padding(0, 0, 0, 6),
        };

        _prepareAutoButton = CreateActionButton("Prepare Auto Scan", OnPrepareAutoClick);
        _startAutoButton = CreateActionButton("Start Auto Scan", OnStartAutoClick);
        _startAutoButton.Enabled = false;

        _pauseResumeButton = CreateCompactButton("Pause (Esc)", OnPauseResumeClick);
        _pauseResumeButton.Enabled = false;
        _stopHardButton = CreateCompactButton("Stop Now", OnStopHardClick);
        _stopHardButton.Enabled = false;
        TableLayoutPanel autoControlRow = CreateButtonPairRow(_pauseResumeButton, _stopHardButton);

        _addDiscButton = CreateActionButton("Add Disc", OnAddDiscClick);
        _clearButton = CreateActionButton("Clear Scanned Discs", OnClearClick);
        _exportZodButton = CreateActionButton("Export ZOD JSON", OnExportZodClick);

        _clickWaitInput = new NumericUpDown { Minimum = 20, Maximum = 5000, Increment = 25, Width = 84, Anchor = AnchorStyles.Right, Margin = new Padding(0, 2, 0, 2) };
        _scrollWaitInput = new NumericUpDown { Minimum = 50, Maximum = 10000, Increment = 50, Width = 84, Anchor = AnchorStyles.Right, Margin = new Padding(0, 2, 0, 2) };
        _recheckWaitInput = new NumericUpDown { Minimum = 50, Maximum = 5000, Increment = 25, Width = 84, Anchor = AnchorStyles.Right, Margin = new Padding(0, 2, 0, 2) };

        GroupBox timingGroup = BuildTimingGroup();

        _saveDebugImagesCheck = new CheckBox { Text = "Save debug images", AutoSize = true, Margin = new Padding(0, 1, 0, 1) };
        _processHandleCheck = new CheckBox { Text = "Auto-focus ZZZ window", AutoSize = true, Margin = new Padding(0, 1, 0, 1) };
        _processHandleCheck.CheckedChanged += (_, _) => _windowTracker.Enabled = _processHandleCheck.Checked;
        _toolTip.SetToolTip(
            _processHandleCheck,
            "Checked: tracks and focuses the ZenlessZoneZero window automatically (works in windowed mode and multi-monitor setups). " +
            "Unchecked: falls back to capturing the primary screen manually.");
        _checkVersionUpdatesCheck = new CheckBox { Text = "Check for app updates on startup", AutoSize = true, Margin = new Padding(0, 1, 0, 1) };
        _checkDataUpdatesCheck = new CheckBox { Text = "Check for game data updates", AutoSize = true, Margin = new Padding(0, 1, 0, 1) };

        GroupBox optionsGroup = BuildOptionsGroup();

        _checkUpdatesButton = CreateCompactButton("Check for Updates", OnCheckUpdatesClick);
        _resetSettingsButton = CreateCompactButton("Reset Settings", OnResetSettingsClick);
        TableLayoutPanel maintenanceRow = CreateButtonPairRow(_checkUpdatesButton, _resetSettingsButton);
        maintenanceRow.Margin = new Padding(0, 4, 0, 0);

        leftPanel.Controls.Add(headerRow);
        leftPanel.Controls.Add(_autoStatusLabel);
        leftPanel.Controls.Add(_prepareAutoButton);
        leftPanel.Controls.Add(_startAutoButton);
        leftPanel.Controls.Add(autoControlRow);
        leftPanel.Controls.Add(CreateSectionDivider());
        leftPanel.Controls.Add(_addDiscButton);
        leftPanel.Controls.Add(_clearButton);
        leftPanel.Controls.Add(CreateSectionDivider());
        leftPanel.Controls.Add(_exportZodButton);
        leftPanel.Controls.Add(timingGroup);
        leftPanel.Controls.Add(optionsGroup);
        leftPanel.Controls.Add(maintenanceRow);

        var rightLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
        };
        rightLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 58));
        rightLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 42));

        _previewBox = new PictureBox
        {
            Dock = DockStyle.Fill,
            BorderStyle = BorderStyle.FixedSingle,
            SizeMode = PictureBoxSizeMode.Zoom,
            BackColor = Color.FromArgb(24, 24, 24),
        };

        _logTextBox = new TextBox
        {
            Dock = DockStyle.Fill,
            Multiline = true,
            ReadOnly = true,
            ScrollBars = ScrollBars.Vertical,
            Font = _monoFont,
        };

        rightLayout.Controls.Add(_previewBox, 0, 0);
        rightLayout.Controls.Add(_logTextBox, 0, 1);

        rootLayout.Controls.Add(leftPanel, 0, 0);
        rootLayout.Controls.Add(rightLayout, 1, 0);
        Controls.Add(rootLayout);

        ApplySettings(initialSettings.Settings);
        UpdateStoredCountAndButtons();

        _logger.MessageLogged += AppendLogLine;
        _logger.Info($"Ready. App V{_appVersion}, Data V{_catalog.DataVersion}, Admin={isAdmin}.");
        if (!string.IsNullOrWhiteSpace(initialSettings.WarningMessage))
        {
            _logger.Warn(initialSettings.WarningMessage);
        }

        Shown += OnFormShown;
        Activated += OnFormActivated;
        FormClosing += OnFormClosing;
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
            _toolTip.Dispose();
            _appIcon?.Dispose();
            _boldFont.Dispose();
            _monoFont.Dispose();
            Image? preview = _previewBox.Image;
            _previewBox.Image = null;
            preview?.Dispose();
        }

        base.Dispose(disposing);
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

    private static Button CreateActionButton(string text, EventHandler onClick)
    {
        var button = new Button
        {
            Text = text,
            Width = SidebarContentWidth,
            Height = 28,
            Margin = new Padding(0, 2, 0, 2),
        };
        button.Click += onClick;
        return button;
    }

    private static Button CreateCompactButton(string text, EventHandler onClick)
    {
        var button = new Button
        {
            Text = text,
            Dock = DockStyle.Fill,
            Height = 28,
            Margin = new Padding(0),
        };
        button.Click += onClick;
        return button;
    }

    private static Panel CreateSectionDivider() => new()
    {
        Width = SidebarContentWidth,
        Height = 1,
        BackColor = SystemColors.ControlDark,
        Margin = new Padding(0, 8, 0, 8),
    };

    private static TableLayoutPanel CreateButtonPairRow(Button leftButton, Button rightButton)
    {
        var row = new TableLayoutPanel
        {
            Width = SidebarContentWidth,
            Height = 30,
            ColumnCount = 3,
            RowCount = 1,
            Margin = new Padding(0, 2, 0, 2),
            Padding = new Padding(0),
        };
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 6));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        row.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        row.Controls.Add(leftButton, 0, 0);
        row.Controls.Add(rightButton, 2, 0);
        return row;
    }

    private GroupBox BuildTimingGroup()
    {
        var group = new GroupBox
        {
            Text = "Auto-Scan Delays (ms)",
            Width = SidebarContentWidth,
            MinimumSize = new Size(SidebarContentWidth, 0),
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Margin = new Padding(0, 6, 0, 4),
        };

        var table = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 2,
            RowCount = 3,
            Padding = new Padding(6, 2, 6, 4),
        };
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 92));

        table.Controls.Add(new Label { Text = "Click wait:", AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(0, 3, 8, 3) }, 0, 0);
        table.Controls.Add(_clickWaitInput, 1, 0);
        table.Controls.Add(new Label { Text = "Scroll wait:", AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(0, 3, 8, 3) }, 0, 1);
        table.Controls.Add(_scrollWaitInput, 1, 1);
        table.Controls.Add(new Label { Text = "Fade recheck wait:", AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(0, 3, 8, 3) }, 0, 2);
        table.Controls.Add(_recheckWaitInput, 1, 2);

        group.Controls.Add(table);
        return group;
    }

    private GroupBox BuildOptionsGroup()
    {
        var group = new GroupBox
        {
            Text = "Options",
            Width = SidebarContentWidth,
            MinimumSize = new Size(SidebarContentWidth, 0),
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Margin = new Padding(0, 4, 0, 2),
        };

        var stack = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Padding = new Padding(6, 2, 6, 4),
        };
        stack.Controls.Add(_saveDebugImagesCheck);
        stack.Controls.Add(_processHandleCheck);
        stack.Controls.Add(_checkVersionUpdatesCheck);
        stack.Controls.Add(_checkDataUpdatesCheck);

        group.Controls.Add(stack);
        return group;
    }

    private async void OnFormShown(object? sender, EventArgs e)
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

            if (IsDisposed || Disposing || _isClosingAfterDrain)
            {
                return;
            }

            if (_checkVersionUpdatesCheck.Checked || _checkDataUpdatesCheck.Checked)
            {
                await RunUpdateCheckAsync(isManual: false);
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
            await RunUpdateCheckAsync(isManual: true);
        }
        catch (Exception ex)
        {
            _logger.Error($"Manual update check error: {ex.Message}");
        }
    }

    private async Task RunUpdateCheckAsync(bool isManual)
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
                CurrentDataVersion: _catalog.DataVersion,
                CheckProgramUpdates: _checkVersionUpdatesCheck.Checked,
                CheckDataUpdates: _checkDataUpdatesCheck.Checked,
                IsManual: isManual,
                IgnoredProgramVersion: _ignoredProgramVersion,
                IgnoredDataVersion: _ignoredDataVersion,
                LastUpdateCheckDate: _lastUpdateCheckDate);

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

            if (result.SkippedByDailyThrottle)
            {
                return;
            }

            _lastUpdateCheckDate = result.CheckedDateUtc;

            if (result.HasAnyUpdate)
            {
                if (!isManual && (_activeCoordinator is not null || _isManualCaptureInProgress))
                {
                    _logger.Info("Skipping startup update prompt because a scan is currently active.");
                    return;
                }

                using var prompt = new UpdatePromptDialog(result.ProgramUpdate, result.DataUpdate);
                prompt.ShowDialog(this);
                if (!IsDisposed && !Disposing && !_isClosingAfterDrain)
                {
                    HandleUpdatePromptOutcome(prompt.Outcome);
                }
            }
            else if (isManual)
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
            if (isManual && !IsDisposed && !Disposing && !_isClosingAfterDrain)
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
        if (!string.IsNullOrWhiteSpace(outcome.IgnoredProgramVersion))
        {
            _ignoredProgramVersion = outcome.IgnoredProgramVersion;
            _logger.Info($"Ignored app update version '{_ignoredProgramVersion}'.");
        }

        if (!string.IsNullOrWhiteSpace(outcome.IgnoredDataVersion))
        {
            _ignoredDataVersion = outcome.IgnoredDataVersion;
            _logger.Info($"Ignored game data version '{_ignoredDataVersion}'.");
        }

        if (outcome.OpenReleasePage && outcome.ReleasePageUri is not null)
        {
            if (!GitHubUpdateChecker.IsTrustedReleasePageUri(outcome.ReleasePageUri))
            {
                _logger.Warn($"Blocked untrusted release URL: {outcome.ReleasePageUri}");
            }
            else
            {
                TrySaveSettings();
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
                    SetAutoStatus("Auto-Scan: Ready", Color.DarkGreen, bold: true);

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
                        SetAutoStatus("Auto-Scan: Prepare failed", Color.Firebrick, bold: false);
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
        Rectangle captureBounds = Rectangle.Empty;
        bool hasDirectBounds = false;

        if (attached)
        {
            _windowTracker.BringGameToFront();
            if (cancellationToken.WaitHandle.WaitOne(ForegroundSettleDelayMs))
            {
                cancellationToken.ThrowIfCancellationRequested();
            }

            hasDirectBounds = _windowTracker.TryGetGameBounds(out captureBounds);
        }

        using Bitmap rawFrame = hasDirectBounds
            ? Win32ScreenCapture.CaptureRegion(captureBounds, screenDebugPath)
            : Win32ScreenCapture.CapturePrimaryScreen(screenDebugPath);

        if (attached)
        {
            GameWindowTracker.BringWindowToFront(formHandle);
        }

        var relativeGameRect = new Rectangle(0, 0, rawFrame.Width, rawFrame.Height);
        Rectangle relativeDiscRect = DiscRegionDetector.FindDiscArea(rawFrame, relativeGameRect);

        Bitmap? cardBitmap = null;
        try
        {
            cardBitmap = new Bitmap(relativeDiscRect.Width, relativeDiscRect.Height);
            using (var g = Graphics.FromImage(cardBitmap))
            {
                g.DrawImage(rawFrame, 0, 0, relativeDiscRect, GraphicsUnit.Pixel);
            }

            Rectangle screenGameBounds = hasDirectBounds
                ? captureBounds
                : Win32ScreenCapture.GetPrimaryScreenBounds();

            var screenDiscBounds = new Rectangle(
                screenGameBounds.X + relativeDiscRect.X,
                screenGameBounds.Y + relativeDiscRect.Y,
                relativeDiscRect.Width,
                relativeDiscRect.Height);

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
            SetAutoStatus("Auto-Scan: Prepare failed", Color.Firebrick, bold: false);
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

                SetAutoStatus(
                    $"Auto-Scan: {liveState} | Cap: {p.CapturedCount}, OK: {p.SucceededCount}, Fail: {p.FailedCount}",
                    SystemColors.ControlText,
                    bold: false);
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
                    SetAutoStatus("Auto-Scan: Ready", Color.DarkGreen, bold: true);
                }
                else
                {
                    SetAutoStatus("Auto-Scan: Not prepared", SystemColors.ControlText, bold: false);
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
            SetAutoStatus("Auto-Scan: Game not found", Color.Firebrick, bold: false);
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
            SetAutoStatus("Auto-Scan: Re-prepare required", Color.Firebrick, bold: false);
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
        _checkUpdatesButton.Enabled = !isBusy;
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
        _checkUpdatesButton.Enabled = !isActive;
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
        _processHandleCheck.Enabled = enabled;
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

    private void SetAutoStatus(string text, Color color, bool bold)
    {
        _autoStatusLabel.Text = text;
        _autoStatusLabel.ForeColor = color;
        _autoStatusLabel.Font = bold ? _boldFont : Font;
    }

    private void UpdatePreview(Bitmap cardBitmap)
    {
        Image? oldPreview = _previewBox.Image;
        _previewBox.Image = new Bitmap(cardBitmap);
        oldPreview?.Dispose();
    }

    private void ApplySettings(AppSettings settings)
    {
        AppSettings normalized = settings.Normalized();
        _clickWaitInput.Value = normalized.ClickSleepWaitMs;
        _scrollWaitInput.Value = normalized.ScrollSleepWaitMs;
        _recheckWaitInput.Value = normalized.RecheckWaitMs;
        _saveDebugImagesCheck.Checked = normalized.SaveDebugImages;
        _processHandleCheck.Checked = normalized.ProcessHandleInteractions;

        _checkDataUpdatesCheck.Checked = normalized.CheckDataUpdates;
        _checkVersionUpdatesCheck.Checked = normalized.CheckVersionUpdates;
        _ignoredDataVersion = normalized.IgnoredDataVersion;
        _ignoredProgramVersion = normalized.IgnoredProgramVersion;
        _lastUpdateCheckDate = normalized.LastUpdateCheckDate;
    }

    private AppSettings ReadCurrentSettings()
    {
        return new AppSettings(
            SaveDebugImages: _saveDebugImagesCheck.Checked,
            ProcessHandleInteractions: _processHandleCheck.Checked,
            ClickSleepWaitMs: (int)_clickWaitInput.Value,
            ScrollSleepWaitMs: (int)_scrollWaitInput.Value,
            RecheckWaitMs: (int)_recheckWaitInput.Value,
            CheckDataUpdates: _checkDataUpdatesCheck.Checked,
            CheckVersionUpdates: _checkVersionUpdatesCheck.Checked,
            IgnoredDataVersion: _ignoredDataVersion,
            IgnoredProgramVersion: _ignoredProgramVersion,
            LastUpdateCheckDate: _lastUpdateCheckDate).Normalized();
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
        _storedCountLabel.Text = $"| Stored Discs: {_scannedDiscs.Count}";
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
