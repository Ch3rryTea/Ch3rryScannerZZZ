using System.Diagnostics;
using System.Globalization;
using ZzzScanner.Core;
using ZzzScanner.Platform.Windows;
using ZzzScanner.Vision;

namespace ZzzScanner.App;

public sealed class MainForm : Form
{
    private const int ReadHotkeyId = 1;

    private readonly DiscCatalog _catalog;
    private readonly DiscOcrPipeline _pipeline;
    private readonly GameWindowTracker _windowTracker;
    private readonly SettingsStore _settingsStore;
    private readonly FileLogger _logger;
    private readonly string _resultsDirectory;
    private readonly string _debugImagesDirectory;
    private readonly List<Disc> _scannedDiscs = [];

    private readonly Button _captureButton;
    private readonly Button _loadImageButton;
    private readonly Button _readStatsButton;
    private readonly Button _exportZodButton;
    private readonly Button _loadZodButton;
    private readonly Button _clearButton;
    private readonly NumericUpDown _minLevelInput;
    private readonly NumericUpDown _maxLevelInput;
    private readonly ComboBox _minRarityInput;
    private readonly ComboBox _maxRarityInput;
    private readonly CheckBox _captureOnReadCheck;
    private readonly CheckBox _saveDebugImagesCheck;
    private readonly CheckBox _processHandleCheck;
    private readonly Label _statusHeaderLabel;
    private readonly PictureBox _previewBox;
    private readonly TextBox _logTextBox;

    private GlobalHotkey? _readHotkey;
    private DateTime _nextAllowedHotkeyUtc = DateTime.MinValue;
    private Bitmap? _capturedCardImage;
    private Rectangle _savedScreenDiscArea = Rectangle.Empty;

    public MainForm(
        DiscCatalog catalog,
        DiscOcrPipeline pipeline,
        GameWindowTracker windowTracker,
        SettingsStore settingsStore,
        SettingsLoadResult initialSettings,
        FileLogger logger,
        string resultsDirectory,
        string debugImagesDirectory)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(pipeline);
        ArgumentNullException.ThrowIfNull(windowTracker);
        ArgumentNullException.ThrowIfNull(settingsStore);
        ArgumentNullException.ThrowIfNull(initialSettings);
        ArgumentNullException.ThrowIfNull(logger);
        ArgumentException.ThrowIfNullOrWhiteSpace(resultsDirectory);
        ArgumentException.ThrowIfNullOrWhiteSpace(debugImagesDirectory);

        _catalog = catalog;
        _pipeline = pipeline;
        _windowTracker = windowTracker;
        _settingsStore = settingsStore;
        _logger = logger;
        _resultsDirectory = resultsDirectory;
        _debugImagesDirectory = debugImagesDirectory;

        Text = $"Ch3rryScanner — Data V{_catalog.DataVersion}";
        Size = new Size(920, 640);
        MinimumSize = new Size(820, 560);
        StartPosition = FormStartPosition.CenterScreen;

        var rootLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            Padding = new Padding(10),
        };
        rootLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 310));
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
            Margin = new Padding(0, 0, 0, 8),
        };

        _captureButton = CreateActionButton("Capture Game Window", OnCaptureClick);
        _loadImageButton = CreateActionButton("Load Disc Image...", OnLoadImageClick);
        _readStatsButton = CreateActionButton("Read Stats (Hotkey: P)", OnReadStatsClick);
        _readStatsButton.Enabled = false;
        _exportZodButton = CreateActionButton("Export ZOD JSON", OnExportZodClick);
        _loadZodButton = CreateActionButton("Load ZOD JSON...", OnLoadZodClick);
        _clearButton = CreateActionButton("Clear Scanned Discs", OnClearClick);

        var filterGroup = new GroupBox
        {
            Text = "Export Filters",
            Width = 280,
            Height = 140,
            Margin = new Padding(0, 10, 0, 6),
        };

        _minLevelInput = new NumericUpDown { Minimum = 0, Maximum = 15, Left = 110, Top = 22, Width = 60 };
        _maxLevelInput = new NumericUpDown { Minimum = 0, Maximum = 15, Left = 205, Top = 22, Width = 60 };
        _minRarityInput = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Left = 110, Top = 60, Width = 60 };
        _maxRarityInput = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Left = 205, Top = 60, Width = 60 };

        foreach (DiscRarity rarity in Enum.GetValues<DiscRarity>())
        {
            _minRarityInput.Items.Add(rarity);
            _maxRarityInput.Items.Add(rarity);
        }

        filterGroup.Controls.Add(new Label { Text = "Level (min/max):", Left = 10, Top = 25, AutoSize = true });
        filterGroup.Controls.Add(_minLevelInput);
        filterGroup.Controls.Add(_maxLevelInput);
        filterGroup.Controls.Add(new Label { Text = "Rarity (min/max):", Left = 10, Top = 63, AutoSize = true });
        filterGroup.Controls.Add(_minRarityInput);
        filterGroup.Controls.Add(_maxRarityInput);

        var optionsGroup = new GroupBox
        {
            Text = "Capture Options",
            Width = 280,
            Height = 115,
            Margin = new Padding(0, 6, 0, 6),
        };

        _captureOnReadCheck = new CheckBox { Text = "Re-capture disc area on Read Stats", Left = 10, Top = 22, AutoSize = true };
        _saveDebugImagesCheck = new CheckBox { Text = "Save debug images", Left = 10, Top = 50, AutoSize = true };
        _processHandleCheck = new CheckBox { Text = "Use ZZZ process handle (Admin)", Left = 10, Top = 78, AutoSize = true };
        _processHandleCheck.CheckedChanged += (_, _) => _windowTracker.Enabled = _processHandleCheck.Checked;

        optionsGroup.Controls.Add(_captureOnReadCheck);
        optionsGroup.Controls.Add(_saveDebugImagesCheck);
        optionsGroup.Controls.Add(_processHandleCheck);

        leftPanel.Controls.Add(_statusHeaderLabel);
        leftPanel.Controls.Add(_captureButton);
        leftPanel.Controls.Add(_loadImageButton);
        leftPanel.Controls.Add(_readStatsButton);
        leftPanel.Controls.Add(_exportZodButton);
        leftPanel.Controls.Add(_loadZodButton);
        leftPanel.Controls.Add(_clearButton);
        leftPanel.Controls.Add(filterGroup);
        leftPanel.Controls.Add(optionsGroup);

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
        _logger.Info($"Ready. Admin={GameWindowTracker.IsAdministrator()}, DataVersion={_catalog.DataVersion}.");
        if (!string.IsNullOrWhiteSpace(initialSettings.WarningMessage))
        {
            _logger.Warn(initialSettings.WarningMessage);
        }

        Shown += OnFormShown;
        FormClosing += OnFormClosing;
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == GlobalHotkey.HotkeyMessageId &&
            _readHotkey is not null &&
            m.WParam == (IntPtr)_readHotkey.Id &&
            DateTime.UtcNow >= _nextAllowedHotkeyUtc)
        {
            _nextAllowedHotkeyUtc = DateTime.UtcNow.AddMilliseconds(200);
            if (_readStatsButton.Enabled)
            {
                OnReadStatsClick(this, EventArgs.Empty);
            }
        }

        base.WndProc(ref m);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _logger.MessageLogged -= AppendLogLine;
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
            Height = 32,
            Margin = new Padding(0, 3, 0, 3),
        };
        button.Click += onClick;
        return button;
    }

    private void OnFormShown(object? sender, EventArgs e)
    {
        _readHotkey = new GlobalHotkey(Handle, ReadHotkeyId, Keys.P);
        if (!_readHotkey.Register())
        {
            _logger.Warn("Could not register global hotkey 'P' (may be in use by another app).");
        }
    }

    private void OnFormClosing(object? sender, FormClosingEventArgs e)
    {
        _readHotkey?.Unregister();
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

            Point originOffset = hasDirectBounds ? captureBounds.Location : Point.Empty;
            _savedScreenDiscArea = new Rectangle(
                originOffset.X + relativeDiscRect.X,
                originOffset.Y + relativeDiscRect.Y,
                relativeDiscRect.Width,
                relativeDiscRect.Height);

            SetCapturedCard(cardBitmap);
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
            _savedScreenDiscArea = Rectangle.Empty;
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

            MessageBox.Show(
                $"Export complete!{Environment.NewLine}{Environment.NewLine}" +
                $"Discs exported: {exported.ExportedCount}{Environment.NewLine}" +
                $"Discs filtered out: {exported.SkippedCount}",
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
        if (_scannedDiscs.Count == 0)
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
            UpdateStatusHeader();
            _logger.Info($"Cleared {count} disc(s).");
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
        _captureOnReadCheck.Checked = normalized.CaptureOnRead;
        _saveDebugImagesCheck.Checked = normalized.SaveDebugImages;
        _processHandleCheck.Checked = normalized.ProcessHandleInteractions;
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
            ProcessHandleInteractions: _processHandleCheck.Checked).Normalized();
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
