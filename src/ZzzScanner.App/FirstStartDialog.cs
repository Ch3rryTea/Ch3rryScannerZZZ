namespace ZzzScanner.App;

public sealed class FirstStartDialog : Form
{
    public FirstStartDialog()
    {
        Text = "Ch3rryScanner — First Start";
        Size = new Size(460, 290);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterParent;

        var layout = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            Padding = new Padding(16),
        };

        var titleLabel = new Label
        {
            Text = "Do you want to check for updates automatically?",
            Font = new Font("Segoe UI", 12f, FontStyle.Bold),
            AutoSize = true,
            Margin = new Padding(0, 0, 0, 4),
        };

        var subtitleLabel = new Label
        {
            Text = "(You can change this anytime in the main window.)",
            AutoSize = true,
            Margin = new Padding(0, 0, 0, 14),
        };

        layout.Controls.Add(titleLabel);
        layout.Controls.Add(subtitleLabel);
        layout.Controls.Add(CreateChoiceButton("Yes, version and game data", checkData: true, checkVersion: true));
        layout.Controls.Add(CreateChoiceButton("Game data only", checkData: true, checkVersion: false));
        layout.Controls.Add(CreateChoiceButton("Scanner version only", checkData: false, checkVersion: true));
        layout.Controls.Add(CreateChoiceButton("No, do not check for updates", checkData: false, checkVersion: false));

        Controls.Add(layout);
    }

    public bool CheckDataUpdates { get; private set; }

    public bool CheckVersionUpdates { get; private set; }

    private Button CreateChoiceButton(string text, bool checkData, bool checkVersion)
    {
        var button = new Button
        {
            Text = text,
            Width = 408,
            Height = 32,
            Margin = new Padding(0, 3, 0, 3),
        };
        button.Click += (_, _) =>
        {
            CheckDataUpdates = checkData;
            CheckVersionUpdates = checkVersion;
            DialogResult = DialogResult.OK;
            Close();
        };
        return button;
    }
}
