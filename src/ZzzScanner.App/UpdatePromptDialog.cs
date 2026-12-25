using ZzzScanner.Core;

namespace ZzzScanner.App;

public sealed record UpdatePromptOutcome(
    bool OpenReleasePage,
    Uri? ReleasePageUri,
    bool ApplyDataUpdate,
    string? NewDataJson,
    string? IgnoredProgramVersion,
    string? IgnoredDataVersion);

public sealed class UpdatePromptDialog : Form
{
    private readonly ProgramUpdateInfo? _programUpdate;
    private readonly DataUpdateInfo? _dataUpdate;
    private readonly GroupBox? _programPanel;
    private readonly GroupBox? _dataPanel;

    private bool _programHandled;
    private bool _dataHandled;
    private bool _openReleasePage;
    private bool _applyDataUpdate;
    private string? _ignoredProgramVersion;
    private string? _ignoredDataVersion;

    public UpdatePromptDialog(ProgramUpdateInfo? programUpdate, DataUpdateInfo? dataUpdate)
    {
        _programUpdate = programUpdate;
        _dataUpdate = dataUpdate;
        _programHandled = programUpdate is null;
        _dataHandled = dataUpdate is null;

        Text = "Ch3rryScanner — Updates Available";
        Width = 520;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterParent;

        var layout = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            AutoScroll = true,
            Padding = new Padding(14),
        };

        int requiredHeight = 60;

        if (_programUpdate is not null)
        {
            _programPanel = BuildProgramPanel(_programUpdate);
            layout.Controls.Add(_programPanel);
            requiredHeight += _programPanel.Height + 12;
        }

        if (_dataUpdate is not null)
        {
            _dataPanel = BuildDataPanel(_dataUpdate);
            layout.Controls.Add(_dataPanel);
            requiredHeight += _dataPanel.Height + 12;
        }

        Height = Math.Clamp(requiredHeight, 200, 520);
        Controls.Add(layout);
    }

    public UpdatePromptOutcome Outcome => new(
        OpenReleasePage: _openReleasePage,
        ReleasePageUri: _programUpdate?.ReleasePageUri,
        ApplyDataUpdate: _applyDataUpdate,
        NewDataJson: _applyDataUpdate ? _dataUpdate?.RawJson : null,
        IgnoredProgramVersion: _ignoredProgramVersion,
        IgnoredDataVersion: _ignoredDataVersion);

    private GroupBox BuildProgramPanel(ProgramUpdateInfo info)
    {
        var panel = new GroupBox
        {
            Text = $"New Scanner Version Available: {info.TagName}",
            Width = 470,
            Height = 230,
            Padding = new Padding(10),
        };

        var notesBox = new TextBox
        {
            Multiline = true,
            ReadOnly = true,
            ScrollBars = ScrollBars.Vertical,
            Left = 10,
            Top = 24,
            Width = 448,
            Height = 148,
            Text = string.IsNullOrWhiteSpace(info.ReleaseNotes)
                ? "No release notes provided."
                : info.ReleaseNotes.Replace("\r\n", "\n", StringComparison.Ordinal)
                    .Replace("\n", Environment.NewLine, StringComparison.Ordinal),
        };

        var openBtn = new Button { Text = "Open Release Page", Left = 10, Top = 184, Width = 142, Height = 30 };
        openBtn.Click += (_, _) =>
        {
            _openReleasePage = true;
            CompleteProgramSection();
        };

        var skipBtn = new Button { Text = "Skip This Time", Left = 162, Top = 184, Width = 140, Height = 30 };
        skipBtn.Click += (_, _) => CompleteProgramSection();

        var ignoreBtn = new Button { Text = "Ignore Version", Left = 312, Top = 184, Width = 146, Height = 30 };
        ignoreBtn.Click += (_, _) =>
        {
            _ignoredProgramVersion = info.TagName;
            CompleteProgramSection();
        };

        panel.Controls.Add(notesBox);
        panel.Controls.Add(openBtn);
        panel.Controls.Add(skipBtn);
        panel.Controls.Add(ignoreBtn);
        return panel;
    }

    private GroupBox BuildDataPanel(DataUpdateInfo info)
    {
        var panel = new GroupBox
        {
            Text = $"New Game Data Available: V{info.DataVersion}",
            Width = 470,
            Height = 110,
            Padding = new Padding(10),
        };

        var descLabel = new Label
        {
            Text = "Updated Drive Disc set and stat definitions are available.",
            Left = 10,
            Top = 26,
            AutoSize = true,
        };

        var updateBtn = new Button { Text = "Update Game Data", Left = 10, Top = 62, Width = 142, Height = 30 };
        updateBtn.Click += (_, _) =>
        {
            _applyDataUpdate = true;
            CompleteDataSection();
        };

        var skipBtn = new Button { Text = "Skip This Time", Left = 162, Top = 62, Width = 140, Height = 30 };
        skipBtn.Click += (_, _) => CompleteDataSection();

        var ignoreBtn = new Button { Text = "Ignore Data Ver.", Left = 312, Top = 62, Width = 146, Height = 30 };
        ignoreBtn.Click += (_, _) =>
        {
            _ignoredDataVersion = info.DataVersion;
            CompleteDataSection();
        };

        panel.Controls.Add(descLabel);
        panel.Controls.Add(updateBtn);
        panel.Controls.Add(skipBtn);
        panel.Controls.Add(ignoreBtn);
        return panel;
    }

    private void CompleteProgramSection()
    {
        _programHandled = true;
        if (_programPanel is not null)
        {
            _programPanel.Visible = false;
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
        if (_dataPanel is not null)
        {
            _dataPanel.Visible = false;
        }

        if (_programHandled)
        {
            DialogResult = DialogResult.OK;
            Close();
        }
    }
}
