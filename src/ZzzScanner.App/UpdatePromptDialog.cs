using ZzzScanner.Core;

namespace ZzzScanner.App;

public sealed record UpdatePromptOutcome(
    bool OpenReleasePage,
    Uri? ReleasePageUri,
    bool ApplyDataUpdate,
    string? NewDataJson);

public sealed class UpdatePromptDialog : Form
{
    private static readonly Color CanvasPrimary = Color.FromArgb(255, 255, 255);
    private static readonly Color LogSurface = Color.FromArgb(248, 249, 250);
    private static readonly Color InkPrimary = Color.FromArgb(17, 19, 21);
    private static readonly Color InkBody = Color.FromArgb(44, 48, 53);
    private static readonly Color StructuralHairline = Color.FromArgb(216, 220, 224);
    private static readonly Color ActiveBorder = Color.FromArgb(184, 191, 199);
    private static readonly Color PrimaryCobalt = Color.FromArgb(0, 80, 179);
    private static readonly Color PrimaryCobaltHover = Color.FromArgb(0, 61, 138);
    private static readonly Color PrimaryCobaltDown = Color.FromArgb(0, 46, 107);
    private static readonly Color TerminalCharcoal = Color.FromArgb(24, 26, 28);
    private static readonly Color TerminalCharcoalHover = Color.FromArgb(46, 50, 54);
    private static readonly Color TerminalCharcoalDown = Color.FromArgb(11, 12, 13);
    private static readonly Color SecondaryHover = Color.FromArgb(238, 241, 245);
    private static readonly Color SecondaryDown = Color.FromArgb(226, 230, 236);

    private readonly ProgramUpdateInfo? _programUpdate;
    private readonly DataUpdateInfo? _dataUpdate;
    private readonly Control? _programSection;
    private readonly Control? _sectionDivider;
    private readonly Control? _dataSection;

    private readonly Font _bodyFont;
    private readonly Font _sectionHeaderFont;
    private readonly Font _buttonBoldFont;
    private readonly Font _buttonRegularFont;
    private readonly Font _monoFont;

    private bool _programHandled;
    private bool _dataHandled;
    private bool _openReleasePage;
    private bool _applyDataUpdate;
    private bool _isDisposed;

    public UpdatePromptDialog(ProgramUpdateInfo? programUpdate, DataUpdateInfo? dataUpdate)
    {
        _programUpdate = programUpdate;
        _dataUpdate = dataUpdate;
        _programHandled = programUpdate is null;
        _dataHandled = dataUpdate is null;

        _bodyFont = new Font("Segoe UI", 9f, FontStyle.Regular);
        _sectionHeaderFont = new Font("Segoe UI Semibold", 8f, FontStyle.Bold);
        _buttonBoldFont = new Font("Segoe UI Semibold", 9.5f, FontStyle.Bold);
        _buttonRegularFont = new Font("Segoe UI", 9f, FontStyle.Regular);
        _monoFont = new Font("Consolas", 9f, FontStyle.Regular);

        AutoScaleDimensions = new SizeF(96f, 96f);
        AutoScaleMode = AutoScaleMode.Dpi;
        Font = _bodyFont;
        Text = "Ch3rryScanner — Updates Available";
        BackColor = CanvasPrimary;
        ForeColor = InkPrimary;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterParent;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;

        var rootLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 1,
            Padding = new Padding(20, 16, 20, 20),
            Margin = Padding.Empty,
            BackColor = CanvasPrimary,
        };
        rootLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, LogicalToDeviceUnits(548)));

        if (_programUpdate is not null)
        {
            _programSection = BuildProgramSection(_programUpdate);
            rootLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            rootLayout.Controls.Add(_programSection, 0, rootLayout.RowCount++);
        }

        if (_programUpdate is not null && _dataUpdate is not null)
        {
            _sectionDivider = new Panel
            {
                Dock = DockStyle.Top,
                Height = 1,
                BackColor = StructuralHairline,
                Margin = new Padding(0, 16, 0, 16),
            };
            rootLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            rootLayout.Controls.Add(_sectionDivider, 0, rootLayout.RowCount++);
        }

        if (_dataUpdate is not null)
        {
            _dataSection = BuildDataSection(_dataUpdate);
            rootLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            rootLayout.Controls.Add(_dataSection, 0, rootLayout.RowCount++);
        }

        Controls.Add(rootLayout);
    }

    public UpdatePromptOutcome Outcome => new(
        OpenReleasePage: _openReleasePage,
        ReleasePageUri: _programUpdate?.ReleasePageUri,
        ApplyDataUpdate: _applyDataUpdate,
        NewDataJson: _applyDataUpdate ? _dataUpdate?.RawJson : null);

    protected override void Dispose(bool disposing)
    {
        if (disposing && !_isDisposed)
        {
            _isDisposed = true;
            _bodyFont.Dispose();
            _sectionHeaderFont.Dispose();
            _buttonBoldFont.Dispose();
            _buttonRegularFont.Dispose();
            _monoFont.Dispose();
        }

        base.Dispose(disposing);
    }

    private TableLayoutPanel BuildProgramSection(ProgramUpdateInfo info)
    {
        var section = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 1,
            RowCount = 3,
            Margin = Padding.Empty,
            Padding = Padding.Empty,
            BackColor = CanvasPrimary,
        };
        section.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        section.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        section.RowStyles.Add(new RowStyle(SizeType.Absolute, LogicalToDeviceUnits(112)));
        section.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var header = new Label
        {
            Text = $"SCANNER UPDATE · {info.TagName.ToUpperInvariant()}",
            Font = _sectionHeaderFont,
            ForeColor = PrimaryCobaltHover,
            AutoSize = true,
            Margin = new Padding(0, 0, 0, 8),
        };

        var notesBorder = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = StructuralHairline,
            Padding = new Padding(1),
            Margin = new Padding(0, 0, 0, 12),
        };

        var notesInner = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = LogSurface,
            Padding = new Padding(10, 8, 6, 8),
        };

        var notesBox = new TextBox
        {
            Dock = DockStyle.Fill,
            Multiline = true,
            ReadOnly = true,
            BorderStyle = BorderStyle.None,
            ScrollBars = ScrollBars.Vertical,
            BackColor = LogSurface,
            ForeColor = InkPrimary,
            Font = _monoFont,
            Text = string.IsNullOrWhiteSpace(info.ReleaseNotes)
                ? "No release notes provided."
                : info.ReleaseNotes.Replace("\r\n", "\n", StringComparison.Ordinal)
                    .Replace("\n", Environment.NewLine, StringComparison.Ordinal),
        };

        notesInner.Controls.Add(notesBox);
        notesBorder.Controls.Add(notesInner);

        var openBtn = CreatePrimaryButton("Open Release Page", PrimaryCobalt, PrimaryCobaltHover, PrimaryCobaltDown, 168);
        openBtn.Click += (_, _) =>
        {
            _openReleasePage = true;
            CompleteProgramSection();
        };

        var skipBtn = CreateSecondaryButton("Skip", 110);
        skipBtn.Click += (_, _) => CompleteProgramSection();

        FlowLayoutPanel actionRow = CreateActionRow(openBtn, skipBtn);

        section.Controls.Add(header, 0, 0);
        section.Controls.Add(notesBorder, 0, 1);
        section.Controls.Add(actionRow, 0, 2);
        return section;
    }

    private TableLayoutPanel BuildDataSection(DataUpdateInfo info)
    {
        var section = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 1,
            RowCount = 3,
            Margin = Padding.Empty,
            Padding = Padding.Empty,
            BackColor = CanvasPrimary,
        };
        section.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        section.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        section.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        section.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var header = new Label
        {
            Text = $"GAME DATA UPDATE · V{info.DataVersion}",
            Font = _sectionHeaderFont,
            ForeColor = PrimaryCobaltHover,
            AutoSize = true,
            Margin = new Padding(0, 0, 0, 8),
        };

        var descLabel = new Label
        {
            Text = "Updated Drive Disc set and stat definitions are available (restarts app).",
            Font = _bodyFont,
            ForeColor = InkBody,
            AutoSize = true,
            Margin = new Padding(0, 0, 0, 12),
        };

        var updateBtn = CreatePrimaryButton("Update Game Data", TerminalCharcoal, TerminalCharcoalHover, TerminalCharcoalDown, 168);
        updateBtn.Click += (_, _) =>
        {
            _applyDataUpdate = true;
            CompleteDataSection();
        };

        var skipBtn = CreateSecondaryButton("Skip", 110);
        skipBtn.Click += (_, _) => CompleteDataSection();

        FlowLayoutPanel actionRow = CreateActionRow(updateBtn, skipBtn);

        section.Controls.Add(header, 0, 0);
        section.Controls.Add(descLabel, 0, 1);
        section.Controls.Add(actionRow, 0, 2);
        return section;
    }

    private static FlowLayoutPanel CreateActionRow(Button primaryButton, Button skipButton)
    {
        var row = new FlowLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            Margin = Padding.Empty,
            Padding = Padding.Empty,
            BackColor = CanvasPrimary,
        };
        primaryButton.Margin = new Padding(0, 0, 8, 0);
        skipButton.Margin = Padding.Empty;
        row.Controls.Add(primaryButton);
        row.Controls.Add(skipButton);
        return row;
    }

    private Button CreatePrimaryButton(string text, Color fill, Color hover, Color down, int width)
    {
        var button = new Button
        {
            Text = text,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            MinimumSize = new Size(LogicalToDeviceUnits(width), LogicalToDeviceUnits(32)),
            Padding = new Padding(LogicalToDeviceUnits(12), 0, LogicalToDeviceUnits(12), 0),
            FlatStyle = FlatStyle.Flat,
            BackColor = fill,
            ForeColor = CanvasPrimary,
            Font = _buttonBoldFont,
            UseVisualStyleBackColor = false,
            Cursor = Cursors.Hand,
        };
        button.FlatAppearance.BorderSize = 0;
        button.FlatAppearance.MouseOverBackColor = hover;
        button.FlatAppearance.MouseDownBackColor = down;
        return button;
    }

    private Button CreateSecondaryButton(string text, int width)
    {
        var button = new Button
        {
            Text = text,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            MinimumSize = new Size(LogicalToDeviceUnits(width), LogicalToDeviceUnits(32)),
            Padding = new Padding(LogicalToDeviceUnits(12), 0, LogicalToDeviceUnits(12), 0),
            FlatStyle = FlatStyle.Flat,
            BackColor = CanvasPrimary,
            ForeColor = InkBody,
            Font = _buttonRegularFont,
            UseVisualStyleBackColor = false,
            Cursor = Cursors.Hand,
        };
        button.FlatAppearance.BorderSize = 1;
        button.FlatAppearance.BorderColor = ActiveBorder;
        button.FlatAppearance.MouseOverBackColor = SecondaryHover;
        button.FlatAppearance.MouseDownBackColor = SecondaryDown;
        return button;
    }

    private void CompleteProgramSection()
    {
        _programHandled = true;
        if (_programSection is not null)
        {
            _programSection.Visible = false;
        }

        if (_sectionDivider is not null)
        {
            _sectionDivider.Visible = false;
        }

        if (_dataHandled)
        {
            DialogResult = DialogResult.OK;
            Close();
        }
    }

    private void CompleteDataSection()
    {
        _dataHandled = true;
        if (_dataSection is not null)
        {
            _dataSection.Visible = false;
        }

        if (_sectionDivider is not null)
        {
            _sectionDivider.Visible = false;
        }

        if (_programHandled)
        {
            DialogResult = DialogResult.OK;
            Close();
        }
    }
}
