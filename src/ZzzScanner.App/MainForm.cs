using System.Diagnostics;
using System.Globalization;
using ZzzScanner.Core;
using ZzzScanner.Platform.Windows;
using ZzzScanner.Vision;

namespace ZzzScanner.App;

public sealed class MainForm : Form
{
    private const int ReadHotkeyId = 1;
    private const int PauseAutoHotkeyId = 2;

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

    private readonly Button _captureButton;
    private readonly Button _loadImageButton;
    private readonly Button _readStatsButton;
    private readonly Button _startAutoButton;
    private readonly Button _pauseResumeButton;
    private readonly Button _stopSoftButton;
    private readonly Button _stopHardButton;
    private readonly Button _exportZodButton;
    private readonly Button _loadZodButton;
    private readonly Button _clearButton;
    private readonly Button _checkUpdatesButton;
    private readonly Button _resetSettingsButton;
    private readonly NumericUpDown _minLevelInput;
    private readonly NumericUpDown _maxLevelInput;
    private readonly ComboBox _minRarityInput;
    private readonly ComboBox _maxRarityInput;
    private readonly NumericUpDown _clickWaitInput;
    private readonly NumericUpDown _scrollWaitInput;
    private readonly NumericUpDown _recheckWaitInput;
    private readonly CheckBox _captureOnReadCheck;
    private readonly CheckBox _saveDebugImagesCheck;
    private readonly CheckBox _processHandleCheck;
    private readonly CheckBox _checkVersionUpdatesCheck;
    private readonly CheckBox _checkDataUpdatesCheck;
    private readonly Label _statusHeaderLabel;
    private readonly Label _autoStatusLabel;
    private readonly PictureBox _previewBox;
    private readonly TextBox _logTextBox;

    private GlobalHotkey? _readHotkey;
    private GlobalHotkey? _pauseAutoHotkey;
    private AutoScanCoordinator? _activeCoordinator;
    private DateTime _nextAllowedHotkeyUtc = DateTime.MinValue;
    private Bitmap? _capturedCardImage;
    private Rectangle _savedScreenGameArea = Rectangle.Empty;
    private Rectangle _savedScreenDiscArea = Rectangle.Empty;
    private int _lastFailedScanCount;
    private bool _rememberSettings = true;
    private bool _needsFirstStartPrompt;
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
        Size = new Size(980, 780);
        MinimumSize = new Size(880, 660);
        StartPosition = FormStartPosition.CenterScreen;

        var rootLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            Padding = new Padding(10),
        };
        rootLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 315));
        rootLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        var leftPanel = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            AutoScroll = true,
        };

        _statusHeaderLabel = new Label
        {
            AutoSize = true,
            Font = new Font(Font, FontStyle.Bold),
            Margin = new Padding(0, 0, 0, 4),
        };

        _autoStatusLabel = new Label
        {
            AutoSize = true,
            Text = "Auto-Scan: Idle",
            Margin = new Padding(0, 0, 0, 8),
        };

        _captureButton = CreateActionButton("Capture Game Window", OnCaptureClick);
        _loadImageButton = CreateActionButton("Load Disc Image...", OnLoadImageClick);
        _readStatsButton = CreateActionButton("Read Stats (Hotkey: P)", OnReadStatsClick);
        _readStatsButton.Enabled = false;

        _startAutoButton = CreateActionButton("Start Auto Scan", OnStartAutoClick);
        _startAutoButton.Enabled = false;
        _pauseResumeButton = CreateActionButton("Pause Auto Scan (Esc)", OnPauseResumeClick);
        _pauseResumeButton.Enabled = false;
        _stopSoftButton = CreateActionButton("Stop After Processing", OnStopSoftClick);
        _stopSoftButton.Enabled = false;
        _stopHardButton = CreateActionButton("Stop Now", OnStopHardClick);
        _stopHardButton.Enabled = false;

        _exportZodButton = CreateActionButton("Export ZOD JSON", OnExportZodClick);
        _loadZodButton = CreateActionButton("Load ZOD JSON...", OnLoadZodClick);
        _clearButton = CreateActionButton("Clear Scanned Discs", OnClearClick);

        var filterGroup = new GroupBox
        {
            Text = "Export Filters",
            Width = 280,
            Height = 96,
            Margin = new Padding(0, 8, 0, 6),
        };

        _minLevelInput = new NumericUpDown { Minimum = 0, Maximum = 15, Left = 110, Top = 22, Width = 60 };
        _maxLevelInput = new NumericUpDown { Minimum = 0, Maximum = 15, Left = 205, Top = 22, Width = 60 };
        _minRarityInput = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Left = 110, Top = 56, Width = 60 };
        _maxRarityInput = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Left = 205, Top = 56, Width = 60 };

        foreach (DiscRarity rarity in Enum.GetValues<DiscRarity>())
        {
            _minRarityInput.Items.Add(rarity);
            _maxRarityInput.Items.Add(rarity);
        }

        filterGroup.Controls.Add(new Label { Text = "Level (min/max):", Left = 10, Top = 25, AutoSize = true });
        filterGroup.Controls.Add(_minLevelInput);
        filterGroup.Controls.Add(_maxLevelInput);
        filterGroup.Controls.Add(new Label { Text = "Rarity (min/max):", Left = 10, Top = 59, AutoSize = true });
        filterGroup.Controls.Add(_minRarityInput);
        filterGroup.Controls.Add(_maxRarityInput);

        var timingGroup = new GroupBox
        {
            Text = "Auto-Scan Delays (ms)",
            Width = 280,
            Height = 115,
            Margin = new Padding(0, 6, 0, 6),
        };

        _clickWaitInput = new NumericUpDown { Minimum = 20, Maximum = 5000, Increment = 25, Left = 180, Top = 22, Width = 85 };
        _scrollWaitInput = new NumericUpDown { Minimum = 50, Maximum = 10000, Increment = 50, Left = 180, Top = 52, Width = 85 };
        _recheckWaitInput = new NumericUpDown { Minimum = 50, Maximum = 5000, Increment = 25, Left = 180, Top = 82, Width = 85 };

        timingGroup.Controls.Add(new Label { Text = "Click wait:", Left = 10, Top = 25, AutoSize = true });
        timingGroup.Controls.Add(_clickWaitInput);
        timingGroup.Controls.Add(new Label { Text = "Scroll wait:", Left = 10, Top = 55, AutoSize = true });
        timingGroup.Controls.Add(_scrollWaitInput);
        timingGroup.Controls.Add(new Label { Text = "Fade recheck wait:", Left = 10, Top = 85, AutoSize = true });
        timingGroup.Controls.Add(_recheckWaitInput);

        var optionsGroup = new GroupBox
        {
            Text = "Capture & Update Options",
            Width = 280,
            Height = 160,
            Margin = new Padding(0, 6, 0, 6),
        };

        _captureOnReadCheck = new CheckBox { Text = "Re-capture disc area on Read Stats", Left = 10, Top = 22, AutoSize = true };
        _saveDebugImagesCheck = new CheckBox { Text = "Save debug images", Left = 10, Top = 48, AutoSize = true };
        _processHandleCheck = new CheckBox { Text = "Use ZZZ process handle (Admin)", Left = 10, Top = 74, AutoSize = true };
        _processHandleCheck.CheckedChanged += (_, _) => _windowTracker.Enabled = _processHandleCheck.Checked;
        _checkVersionUpdatesCheck = new CheckBox { Text = "Check for app updates on startup", Left = 10, Top = 100, AutoSize = true };
        _checkDataUpdatesCheck = new CheckBox { Text = "Check for game data updates", Left = 10, Top = 126, AutoSize = true };

        optionsGroup.Controls.Add(_captureOnReadCheck);
        optionsGroup.Controls.Add(_saveDebugImagesCheck);
        optionsGroup.Controls.Add(_processHandleCheck);
        optionsGroup.Controls.Add(_checkVersionUpdatesCheck);
        optionsGroup.Controls.Add(_checkDataUpdatesCheck);

        _checkUpdatesButton = CreateActionButton("Check for Updates", OnCheckUpdatesClick);
        _resetSettingsButton = CreateActionButton("Reset Saved Settings", OnResetSettingsClick);

        leftPanel.Controls.Add(_statusHeaderLabel);
        leftPanel.Controls.Add(_autoStatusLabel);
        leftPanel.Controls.Add(_captureButton);
        leftPanel.Controls.Add(_loadImageButton);
        leftPanel.Controls.Add(_readStatsButton);
        leftPanel.Controls.Add(_startAutoButton);
        leftPanel.Controls.Add(_pauseResumeButton);
        leftPanel.Controls.Add(_stopSoftButton);
        leftPanel.Controls.Add(_stopHardButton);
        leftPanel.Controls.Add(_exportZodButton);
        leftPanel.Controls.Add(_loadZodButton);
        leftPanel.Controls.Add(_clearButton);
        leftPanel.Controls.Add(filterGroup);
        leftPanel.Controls.Add(timingGroup);
        leftPanel.Controls.Add(optionsGroup);
        leftPanel.Controls.Add(_checkUpdatesButton);
        leftPanel.Controls.Add(_resetSettingsButton);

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
        UpdateStatusHeader();

        _logger.MessageLogged += AppendLogLine;
        _logger.Info($"Ready. App V{_appVersion}, Data V{_catalog.DataVersion}, Admin={GameWindowTracker.IsAdministrator()}.");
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
        if (m.Msg == GlobalHotkey.HotkeyMessageId && DateTime.UtcNow >= _nextAllowedHotkeyUtc)
        {
            if (_readHotkey is not null && m.WParam == (IntPtr)_readHotkey.Id)
            {
                _nextAllowedHotkeyUtc = DateTime.UtcNow.AddMilliseconds(200);
                if (_readStatsButton.Enabled)
                {
                    OnReadStatsClick(this, EventArgs.Empty);
                }
            }
            else if (_pauseAutoHotkey is not null && m.WParam == (IntPtr)_pauseAutoHotkey.Id)
            {
                _nextAllowedHotkeyUtc = DateTime.UtcNow.AddMilliseconds(200);
                if (_activeCoordinator is not null && _activeCoordinator.State == AutoScanState.Running)
                {
                    _activeCoordinator.Pause();
                    UpdateAutoButtonsForState(AutoScanState.Paused);
                    _logger.Info("Auto-scan paused via Esc hotkey.");
                }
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
            _readHotkey?.Dispose();
            _capturedCardImage?.Dispose();
            _previewBox.Image?.Dispose();
        }

        base.Dispose(disposing);
    }

    private static Button CreateActionButton(string text, EventHandler onClick)
    {
        var button = new Button
        {
            Text = text,
            Width = 280,
            Height = 30,
            Margin = new Padding(0, 2, 0, 2),
        };
        button.Click += onClick;
        return button;
    }

    private async void OnFormShown(object? sender, EventArgs e)
    {
        _readHotkey = new GlobalHotkey(Handle, ReadHotkeyId, Keys.P);
        if (!_readHotkey.Register())
        {
            _logger.Warn("Could not register global hotkey 'P' (may be in use by another app).");
        }

        if (_needsFirstStartPrompt)
        {
            using var dialog = new FirstStartDialog();
            if (dialog.ShowDialog(this) == DialogResult.OK)
            {
                _checkDataUpdatesCheck.Checked = dialog.CheckDataUpdates;
                _checkVersionUpdatesCheck.Checked = dialog.CheckVersionUpdates;
                _needsFirstStartPrompt = false;
                TrySaveSettings();
                _logger.Info(
                    $"Saved update preferences: app={dialog.CheckVersionUpdates}, data={dialog.CheckDataUpdates}.");
            }
            else
            {
                return;
            }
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
        _readHotkey?.Unregister();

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
            MessageBox.Show($"Downloaded data failed validation: {ex.Message}", "Update Failed", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        catch (IOException ex)
        {
            _logger.Error($"Failed writing ArtifactInfo.json update: {ex.Message}");
            MessageBox.Show($"Could not write updated ArtifactInfo.json: {ex.Message}", "Update Failed", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        catch (UnauthorizedAccessException ex)
        {
            _logger.Error($"Access denied writing ArtifactInfo.json update: {ex.Message}");
            MessageBox.Show($"Access denied writing ArtifactInfo.json: {ex.Message}", "Update Failed", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private void OnResetSettingsClick(object? sender, EventArgs e)
    {
        DialogResult confirm = MessageBox.Show(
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

    private void OnCaptureClick(object? sender, EventArgs e)
    {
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

            var cardBitmap = new Bitmap(relativeDiscRect.Width, relativeDiscRect.Height);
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

            SetCapturedCard(cardBitmap);
            _startAutoButton.Enabled = true;
            _logger.Info($"Captured disc area ({relativeDiscRect.Width}x{relativeDiscRect.Height}px).");
        }
        catch (InvalidOperationException ex)
        {
            _logger.Error($"Capture failed: {ex.Message}");
            MessageBox.Show(ex.Message, "Capture Failed", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        catch (IOException ex)
        {
            _logger.Error($"Capture I/O error: {ex.Message}");
        }
    }

    private void OnLoadImageClick(object? sender, EventArgs e)
    {
        using var dialog = new OpenFileDialog
        {
            Title = "Load Disc Card Screenshot",
            Filter = "Image Files (*.png;*.jpg;*.bmp)|*.png;*.jpg;*.bmp|All Files (*.*)|*.*",
            RestoreDirectory = true,
        };

        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        try
        {
            using var loaded = new Bitmap(dialog.FileName);
            var copy = new Bitmap(loaded);
            _savedScreenGameArea = Rectangle.Empty;
            _savedScreenDiscArea = Rectangle.Empty;
            _startAutoButton.Enabled = false;
            SetCapturedCard(copy);
            _logger.Info($"Loaded image '{Path.GetFileName(dialog.FileName)}' ({copy.Width}x{copy.Height}px).");
        }
        catch (ArgumentException ex)
        {
            _logger.Error($"Failed to load image '{dialog.FileName}': {ex.Message}");
            MessageBox.Show($"Could not load image: {ex.Message}", "Load Image Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        catch (IOException ex)
        {
            _logger.Error($"I/O error loading image '{dialog.FileName}': {ex.Message}");
            MessageBox.Show($"Could not read image: {ex.Message}", "Load Image Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void OnReadStatsClick(object? sender, EventArgs e)
    {
        if (_captureOnReadCheck.Checked && _savedScreenDiscArea != Rectangle.Empty)
        {
            bool? wasFocused = _windowTracker.IsGameFocused();
            _windowTracker.BringGameToFront();

            string? cardDebugPath = _saveDebugImagesCheck.Checked
                ? BuildDebugImagePath("disc_card")
                : null;

            Bitmap refreshed = Win32ScreenCapture.CaptureRegion(_savedScreenDiscArea, cardDebugPath);
            if (wasFocused == false)
            {
                GameWindowTracker.BringWindowToFront(Handle);
            }

            SetCapturedCard(refreshed);
        }

        if (_capturedCardImage is null)
        {
            _logger.Warn("No disc card captured or loaded yet.");
            return;
        }

        DiscScanResult result = _pipeline.ScanDiscCard(_capturedCardImage);
        if (result.IsSuccess && result.Disc is not null)
        {
            _scannedDiscs.Add(result.Disc);
            UpdateStatusHeader();
            _logger.Info(
                $"Scanned {result.Disc.SetAndSlot?.PlainText} ({result.Disc.LevelAndRarity?.PlainText}) " +
                $"via '{result.UsedPass}'. Total stored: {_scannedDiscs.Count}.");
        }
        else
        {
            _logger.Warn($"OCR failed: {result.Validation.Message}");
            foreach (string diag in result.Diagnostics)
            {
                _logger.Warn($"  {diag}");
            }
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
                "Auto-scan requires running Ch3rryScanner as Administrator so input can reach Zenless Zone Zero.",
                "Administrator Required",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
            return;
        }

        if (_savedScreenGameArea == Rectangle.Empty || _savedScreenDiscArea == Rectangle.Empty)
        {
            MessageBox.Show(
                "Run 'Capture Game Window' first so the scanner knows the game and disc card bounds.",
                "Capture Required",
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
            _autoStatusLabel.Text =
                $"Auto-Scan: {p.State} | Captured: {p.CapturedCount}, OK: {p.SucceededCount}, Failed: {p.FailedCount}";
            UpdateAutoButtonsForState(p.State);
        });

        try
        {
            _logger.Info($"Starting auto-scan with {workerCount} OCR worker(s)...");
            AutoScanResult result = await coordinator.RunAsync(options, progress);

            _scannedDiscs.AddRange(result.Discs);
            _lastFailedScanCount += result.FailedCount;
            UpdateStatusHeader();

            _logger.Info(
                $"Auto-scan finished. Added {result.Discs.Count} disc(s), {result.FailedCount} failed, " +
                $"hardCancel={result.WasHardCancelled}, softCancel={result.WasSoftCancelled}.");
        }
        catch (InvalidOperationException ex)
        {
            _logger.Error($"Auto-scan error: {ex.Message}");
            MessageBox.Show(ex.Message, "Auto-Scan Error", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        finally
        {
            _pauseAutoHotkey?.Dispose();
            _pauseAutoHotkey = null;
            _activeCoordinator = null;
            SetControlsForAutoScan(isActive: false);
            _autoStatusLabel.Text = "Auto-Scan: Idle";
        }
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

    private void OnStopSoftClick(object? sender, EventArgs e)
    {
        if (_activeCoordinator is null)
        {
            return;
        }

        _activeCoordinator.RequestSoftStop();
        UpdateAutoButtonsForState(AutoScanState.Draining);
        _logger.Info("Stop After Processing requested; draining OCR queue...");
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
        AppSettings settings = ReadCurrentSettings();
        ZodExportResult exported = ZodSerializer.Serialize(_scannedDiscs, settings.ToExportFilter());

        string timestamp = DateTime.UtcNow.ToString("yyyy-MM-dd HH-mm-ssff", CultureInfo.InvariantCulture);
        string outputPath = Path.Combine(_resultsDirectory, $"export{timestamp}.ZOD.json");

        try
        {
            Directory.CreateDirectory(_resultsDirectory);
            File.WriteAllText(outputPath, exported.Json);
            _logger.Info($"Exported {exported.ExportedCount} disc(s) ({exported.SkippedCount} filtered out) to '{outputPath}'.");

            string failedNote = _lastFailedScanCount > 0
                ? $"{Environment.NewLine}Failed OCR scans (saved in DebugImages): {_lastFailedScanCount}"
                : string.Empty;

            MessageBox.Show(
                $"Export complete!{Environment.NewLine}{Environment.NewLine}" +
                $"Discs exported: {exported.ExportedCount}{Environment.NewLine}" +
                $"Discs filtered out: {exported.SkippedCount}{failedNote}",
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
            MessageBox.Show($"Failed to write export file: {ex.Message}", "Export Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void OnLoadZodClick(object? sender, EventArgs e)
    {
        using var dialog = new OpenFileDialog
        {
            Title = "Load ZOD JSON File",
            Filter = "ZOD JSON (*.json)|*.json|All Files (*.*)|*.*",
            InitialDirectory = _resultsDirectory,
            RestoreDirectory = true,
        };

        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        try
        {
            string json = File.ReadAllText(dialog.FileName);
            ZodImportResult imported = ZodSerializer.Deserialize(json, _catalog);
            _scannedDiscs.AddRange(imported.Discs);
            UpdateStatusHeader();

            _logger.Info(
                $"Imported {imported.Discs.Count} disc(s) from '{Path.GetFileName(dialog.FileName)}' " +
                $"({imported.Warnings.Count} warning(s)). Total stored: {_scannedDiscs.Count}.");

            foreach (string warning in imported.Warnings)
            {
                _logger.Warn($"  Import warning: {warning}");
            }
        }
        catch (InvalidDataException ex)
        {
            _logger.Error($"Invalid ZOD file: {ex.Message}");
            MessageBox.Show(ex.Message, "Load ZOD Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        catch (IOException ex)
        {
            _logger.Error($"Failed to read ZOD file: {ex.Message}");
            MessageBox.Show(ex.Message, "Load ZOD Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void OnClearClick(object? sender, EventArgs e)
    {
        if (_scannedDiscs.Count == 0 && _lastFailedScanCount == 0)
        {
            return;
        }

        DialogResult confirm = MessageBox.Show(
            $"Clear {_scannedDiscs.Count} scanned disc(s)?",
            "Clear Results",
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Question);

        if (confirm == DialogResult.Yes)
        {
            int count = _scannedDiscs.Count;
            _scannedDiscs.Clear();
            _lastFailedScanCount = 0;
            UpdateStatusHeader();
            _logger.Info($"Cleared {count} disc(s).");
        }
    }

    private void SetControlsForAutoScan(bool isActive)
    {
        _captureButton.Enabled = !isActive;
        _loadImageButton.Enabled = !isActive;
        _readStatsButton.Enabled = !isActive && _capturedCardImage is not null;
        _startAutoButton.Enabled = !isActive && _savedScreenDiscArea != Rectangle.Empty;
        _exportZodButton.Enabled = !isActive;
        _loadZodButton.Enabled = !isActive;
        _clearButton.Enabled = !isActive;
        _checkUpdatesButton.Enabled = !isActive;
        _resetSettingsButton.Enabled = !isActive;

        _pauseResumeButton.Enabled = isActive;
        _stopSoftButton.Enabled = isActive;
        _stopHardButton.Enabled = isActive;
    }

    private void UpdateAutoButtonsForState(AutoScanState state)
    {
        switch (state)
        {
            case AutoScanState.Running:
                _pauseResumeButton.Text = "Pause Auto Scan (Esc)";
                _pauseResumeButton.Enabled = true;
                _stopSoftButton.Enabled = true;
                _stopHardButton.Enabled = true;
                break;
            case AutoScanState.Paused:
                _pauseResumeButton.Text = "Resume Auto Scan";
                _pauseResumeButton.Enabled = true;
                _stopSoftButton.Enabled = true;
                _stopHardButton.Enabled = true;
                break;
            case AutoScanState.Draining:
                _pauseResumeButton.Enabled = false;
                _stopSoftButton.Enabled = false;
                _stopHardButton.Enabled = true;
                break;
            default:
                _pauseResumeButton.Text = "Pause Auto Scan (Esc)";
                _pauseResumeButton.Enabled = false;
                _stopSoftButton.Enabled = false;
                _stopHardButton.Enabled = false;
                break;
        }
    }

    private void SetCapturedCard(Bitmap newCard)
    {
        _capturedCardImage?.Dispose();
        _capturedCardImage = newCard;

        Image? oldPreview = _previewBox.Image;
        _previewBox.Image = new Bitmap(newCard);
        oldPreview?.Dispose();

        _readStatsButton.Enabled = true;
    }

    private void ApplySettings(AppSettings settings)
    {
        AppSettings normalized = settings.Normalized();
        _minLevelInput.Value = normalized.FilterMinLevel;
        _maxLevelInput.Value = normalized.FilterMaxLevel;
        _minRarityInput.SelectedItem = normalized.FilterMinRarity;
        _maxRarityInput.SelectedItem = normalized.FilterMaxRarity;
        _clickWaitInput.Value = normalized.ClickSleepWaitMs;
        _scrollWaitInput.Value = normalized.ScrollSleepWaitMs;
        _recheckWaitInput.Value = normalized.RecheckWaitMs;
        _captureOnReadCheck.Checked = normalized.CaptureOnRead;
        _saveDebugImagesCheck.Checked = normalized.SaveDebugImages;
        _processHandleCheck.Checked = normalized.ProcessHandleInteractions;

        _needsFirstStartPrompt = !normalized.CheckDataUpdates.HasValue || !normalized.CheckVersionUpdates.HasValue;
        _checkDataUpdatesCheck.Checked = normalized.CheckDataUpdates ?? false;
        _checkVersionUpdatesCheck.Checked = normalized.CheckVersionUpdates ?? false;
        _ignoredDataVersion = normalized.IgnoredDataVersion;
        _ignoredProgramVersion = normalized.IgnoredProgramVersion;
        _lastUpdateCheckDate = normalized.LastUpdateCheckDate;
    }

    private AppSettings ReadCurrentSettings()
    {
        DiscRarity minRarity = _minRarityInput.SelectedItem is DiscRarity minR ? minR : DiscRarity.B;
        DiscRarity maxRarity = _maxRarityInput.SelectedItem is DiscRarity maxR ? maxR : DiscRarity.S;

        return new AppSettings(
            FilterMinLevel: (int)_minLevelInput.Value,
            FilterMaxLevel: (int)_maxLevelInput.Value,
            FilterMinRarity: minRarity,
            FilterMaxRarity: maxRarity,
            CaptureOnRead: _captureOnReadCheck.Checked,
            SaveDebugImages: _saveDebugImagesCheck.Checked,
            ProcessHandleInteractions: _processHandleCheck.Checked,
            ClickSleepWaitMs: (int)_clickWaitInput.Value,
            ScrollSleepWaitMs: (int)_scrollWaitInput.Value,
            RecheckWaitMs: (int)_recheckWaitInput.Value,
            CheckDataUpdates: _needsFirstStartPrompt ? null : _checkDataUpdatesCheck.Checked,
            CheckVersionUpdates: _needsFirstStartPrompt ? null : _checkVersionUpdatesCheck.Checked,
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

    private void UpdateStatusHeader()
    {
        _statusHeaderLabel.Text = $"Admin: {GameWindowTracker.IsAdministrator()} | Stored Discs: {_scannedDiscs.Count}";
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
