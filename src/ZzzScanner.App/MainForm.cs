using System.Diagnostics;
using System.Globalization;
using System.Media;
using System.Reflection;
using ZzzScanner.Core;
using ZzzScanner.Platform.Windows;
using ZzzScanner.Vision;

namespace ZzzScanner.App;

public sealed class MainForm : Form
{
    private const int PauseAutoHotkeyId = 2;
    private const int SidebarContentWidth = 296;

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

    private GlobalHotkey? _pauseAutoHotkey;
    private AutoScanCoordinator? _activeCoordinator;
    private DateTime _nextAllowedHotkeyUtc = DateTime.MinValue;
    private Rectangle _savedScreenGameArea = Rectangle.Empty;
    private Rectangle _savedScreenDiscArea = Rectangle.Empty;
    private bool _isAutoScanPrepared;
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
            Font = new Font(Font, FontStyle.Bold),
            ForeColor = isAdmin ? Color.DarkGreen : Color.Firebrick,
            Margin = new Padding(0, 0, 6, 0),
        };

        _storedCountLabel = new Label
        {
            AutoSize = true,
            Font = new Font(Font, FontStyle.Bold),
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
            Font = new Font("Consolas", 9.5f),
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
                _activeCoordinator.Pause();
                UpdateAutoButtonsForState(AutoScanState.Paused);
                _logger.Info("Auto-scan paused via Esc hotkey.");
            }
        }

        base.WndProc(ref m);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _logger.MessageLogged -= AppendLogLine;
            _activeCoordinator?.RequestHardStop();
            _pauseAutoHotkey?.Dispose();
            _toolTip.Dispose();
            _appIcon?.Dispose();
            _previewBox.Image?.Dispose();
        }

        base.Dispose(disposing);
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

        if (_checkVersionUpdatesCheck.Checked || _checkDataUpdatesCheck.Checked)
        {
            await RunUpdateCheckAsync(isManual: false);
        }
    }

    private void OnFormActivated(object? sender, EventArgs e)
    {
        if (_activeCoordinator is not null && _activeCoordinator.State == AutoScanState.Running)
        {
            _activeCoordinator.Pause();
            UpdateAutoButtonsForState(AutoScanState.Paused);
            _logger.Info("Auto-scan paused because scanner window regained focus.");
        }
    }

    private void OnFormClosing(object? sender, FormClosingEventArgs e)
    {
        _activeCoordinator?.RequestHardStop();
        _pauseAutoHotkey?.Unregister();

        if (_rememberSettings)
        {
            TrySaveSettings();
        }
    }

    private async void OnCheckUpdatesClick(object? sender, EventArgs e)
    {
        await RunUpdateCheckAsync(isManual: true);
    }

    private async Task RunUpdateCheckAsync(bool isManual)
    {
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

            UpdateCheckResult result = await _updateChecker.CheckForUpdatesAsync(options);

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
                using var prompt = new UpdatePromptDialog(result.ProgramUpdate, result.DataUpdate);
                prompt.ShowDialog(this);
                HandleUpdatePromptOutcome(prompt.Outcome);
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
        finally
        {
            if (!IsDisposed)
            {
                _checkUpdatesButton.Enabled = true;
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

        if (outcome.ApplyDataUpdate && !string.IsNullOrWhiteSpace(outcome.NewDataJson))
        {
            ApplyDataUpdateAndRestart(outcome.NewDataJson);
            return;
        }

        if (outcome.OpenReleasePage && outcome.ReleasePageUri is not null)
        {
            TrySaveSettings();
            using var browser = Process.Start(new ProcessStartInfo(outcome.ReleasePageUri.AbsoluteUri)
            {
                UseShellExecute = true,
            });
            Application.Exit();
        }
    }

    private void ApplyDataUpdateAndRestart(string newDataJson)
    {
        try
        {
            _ = DiscCatalog.LoadFromJson(newDataJson);

            string tempPath = _catalogPath + ".tmp";
            File.WriteAllText(tempPath, newDataJson);
            File.Move(tempPath, _catalogPath, overwrite: true);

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

    private void OnPrepareAutoClick(object? sender, EventArgs e)
    {
        CaptureAndScanCurrentDisc(addToStoredList: false);
    }

    private void OnAddDiscClick(object? sender, EventArgs e)
    {
        CaptureAndScanCurrentDisc(addToStoredList: true);
    }

    private void CaptureAndScanCurrentDisc(bool addToStoredList)
    {
        string actionName = addToStoredList ? "Add Disc" : "Prepare Auto Scan";

        try
        {
            bool attached = _windowTracker.TryAttachGameProcess();
            Rectangle captureBounds = Rectangle.Empty;
            bool hasDirectBounds = false;

            if (attached)
            {
                _windowTracker.BringGameToFront();
                hasDirectBounds = _windowTracker.TryGetGameBounds(out captureBounds);
            }

            string? screenDebugPath = _saveDebugImagesCheck.Checked
                ? BuildDebugImagePath("screen")
                : null;

            using Bitmap rawFrame = hasDirectBounds
                ? Win32ScreenCapture.CaptureRegion(captureBounds, screenDebugPath)
                : Win32ScreenCapture.CapturePrimaryScreen(screenDebugPath);

            if (attached)
            {
                GameWindowTracker.BringWindowToFront(Handle);
            }

            var relativeGameRect = new Rectangle(0, 0, rawFrame.Width, rawFrame.Height);
            Rectangle relativeDiscRect = DiscRegionDetector.FindDiscArea(rawFrame, relativeGameRect);

            using var cardBitmap = new Bitmap(relativeDiscRect.Width, relativeDiscRect.Height);
            using (var g = Graphics.FromImage(cardBitmap))
            {
                g.DrawImage(rawFrame, 0, 0, relativeDiscRect, GraphicsUnit.Pixel);
            }

            Rectangle screenGameBounds = hasDirectBounds
                ? captureBounds
                : Win32ScreenCapture.GetPrimaryScreenBounds();

            _savedScreenGameArea = screenGameBounds;
            _savedScreenDiscArea = new Rectangle(
                screenGameBounds.X + relativeDiscRect.X,
                screenGameBounds.Y + relativeDiscRect.Y,
                relativeDiscRect.Width,
                relativeDiscRect.Height);

            UpdatePreview(cardBitmap);
            _logger.Info($"Captured disc area ({relativeDiscRect.Width}x{relativeDiscRect.Height}px).");

            DiscScanResult result = _pipeline.ScanDiscCard(cardBitmap);
            if (result.IsSuccess && result.Disc is not null)
            {
                _isAutoScanPrepared = true;
                _startAutoButton.Enabled = true;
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
                    _startAutoButton.Enabled = false;
                    SetAutoStatus("Auto-Scan: Prepare failed", Color.Firebrick, bold: false);
                }

                _logger.Warn($"{actionName} OCR failed: {result.Validation.Message}");
                foreach (string diag in result.Diagnostics)
                {
                    _logger.Warn($"  {diag}");
                }
            }
        }
        catch (InvalidOperationException ex)
        {
            if (!addToStoredList)
            {
                _isAutoScanPrepared = false;
                _startAutoButton.Enabled = false;
                SetAutoStatus("Auto-Scan: Prepare failed", Color.Firebrick, bold: false);
            }

            _logger.Error($"{actionName} failed: {ex.Message}");
            MessageBox.Show(this, ex.Message, $"{actionName} Failed", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        catch (IOException ex)
        {
            _logger.Error($"{actionName} I/O error: {ex.Message}");
        }
    }

    private async void OnStartAutoClick(object? sender, EventArgs e)
    {
        if (_activeCoordinator is not null)
        {
            return;
        }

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

        var captureAdapter = new Win32AutoScanCaptureAdapter(_windowTracker, _debugImagesDirectory, _logger);
        var workerFactory = new TesseractOcrWorkerFactory(_tessdataDirectory, _catalog);
        var coordinator = new AutoScanCoordinator(captureAdapter, workerFactory);
        _activeCoordinator = coordinator;

        _pauseAutoHotkey = new GlobalHotkey(Handle, PauseAutoHotkeyId, Keys.Escape);
        if (!_pauseAutoHotkey.Register())
        {
            _logger.Warn("Could not register Esc hotkey for auto-scan pause.");
        }

        SetControlsForAutoScan(isActive: true);
        UpdateAutoButtonsForState(AutoScanState.Running);

        var progress = new Progress<AutoScanProgress>(p =>
        {
            SetAutoStatus(
                $"Auto-Scan: {p.State} | Cap: {p.CapturedCount}, OK: {p.SucceededCount}, Fail: {p.FailedCount}",
                SystemColors.ControlText,
                bold: false);
            UpdateAutoButtonsForState(p.State);
        });

        AutoScanResult? result = null;
        try
        {
            _logger.Info($"Starting auto-scan with {workerCount} OCR worker(s)...");
            result = await coordinator.RunAsync(options, progress);

            _scannedDiscs.AddRange(result.Discs);
            _lastFailedScanCount += result.FailedCount;
            UpdateStoredCountAndButtons();

            _logger.Info(
                $"Auto-scan finished. Added {result.Discs.Count} disc(s), {result.FailedCount} failed, " +
                $"hardCancel={result.WasHardCancelled}.");
        }
        catch (InvalidOperationException ex)
        {
            _logger.Error($"Auto-scan error: {ex.Message}");
            MessageBox.Show(this, ex.Message, "Auto-Scan Error", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        finally
        {
            _pauseAutoHotkey?.Dispose();
            _pauseAutoHotkey = null;
            _activeCoordinator = null;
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

        if (result is not null && !IsDisposed)
        {
            NotifyAutoScanCompleted(result);
        }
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
            _activeCoordinator.Pause();
            UpdateAutoButtonsForState(AutoScanState.Paused);
            _logger.Info("Auto-scan paused.");
        }
        else if (_activeCoordinator.State == AutoScanState.Paused)
        {
            _activeCoordinator.Resume();
            UpdateAutoButtonsForState(AutoScanState.Running);
            _logger.Info("Auto-scan resumed.");
        }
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

        try
        {
            Directory.CreateDirectory(_resultsDirectory);
            File.WriteAllText(outputPath, exported.Json);
            _logger.Info($"Exported {exported.ExportedCount} disc(s) to '{outputPath}'.");

            string failedNote = _lastFailedScanCount > 0
                ? $"{Environment.NewLine}Failed OCR scans (saved in DebugImages): {_lastFailedScanCount}"
                : string.Empty;

            MessageBox.Show(
                this,
                $"Export complete!{Environment.NewLine}{Environment.NewLine}" +
                $"Discs exported: {exported.ExportedCount}{failedNote}",
                "Ch3rryScanner — Export Summary",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);

            using var explorer = Process.Start(new ProcessStartInfo("explorer.exe", _resultsDirectory)
            {
                UseShellExecute = true,
            });
        }
        catch (IOException ex)
        {
            _logger.Error($"Export failed: {ex.Message}");
            MessageBox.Show(this, $"Failed to write export file: {ex.Message}", "Export Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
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
        FontStyle targetStyle = bold ? FontStyle.Bold : FontStyle.Regular;
        if (_autoStatusLabel.Font.Style != targetStyle)
        {
            Font oldFont = _autoStatusLabel.Font;
            _autoStatusLabel.Font = new Font(Font, targetStyle);
            if (!ReferenceEquals(oldFont, Font))
            {
                oldFont.Dispose();
            }
        }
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
            FilterMinLevel: 0,
            FilterMaxLevel: 15,
            FilterMinRarity: DiscRarity.B,
            FilterMaxRarity: DiscRarity.S,
            CaptureOnRead: true,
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
        bool hasStored = _activeCoordinator is null && _scannedDiscs.Count > 0;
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
        if (IsDisposed)
        {
            return;
        }

        if (InvokeRequired)
        {
            BeginInvoke(new Action<string>(AppendLogLine), line);
            return;
        }

        _logTextBox.AppendText(line + Environment.NewLine);
    }
}
