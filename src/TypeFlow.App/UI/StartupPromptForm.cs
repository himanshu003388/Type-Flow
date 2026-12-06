using TypeFlow.Core.Models;

namespace TypeFlow.App.UI;

/// <summary>
/// First-run dialog asking whether Type Flow should start automatically
/// in the system tray when Windows boots.
/// </summary>
internal sealed class StartupPromptForm : Form
{
    public bool EnableStartupSelected { get; private set; }

    public StartupPromptForm(KeyboardShortcut holdHotkey)
    {
        Text = "Type Flow Setup";
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(492, 276);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = StudioTheme.Bg;
        ForeColor = StudioTheme.Ink;
        Icon = TrayIconFactory.CreateIcon(TrayIconFactory.TrayVisualState.Ready);
        Padding = new Padding(18);
        DoubleBuffered = true;
        Paint += (_, e) => StudioTheme.PaintBackdrop(this, e.Graphics);

        var card = new StudioCard
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(0),
            Padding = new Padding(24),
            CornerRadius = 16f
        };

        var stack = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            BackColor = StudioTheme.CardBg
        };
        stack.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        stack.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        stack.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        stack.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var title = StudioTheme.CreateLabel("Start with Windows?", false, 19f, FontStyle.Bold, wrap: true, backColor: StudioTheme.CardBg);
        title.Font = StudioTheme.Display(19f, FontStyle.Bold);
        title.ForeColor = StudioTheme.Ink;
        title.Dock = DockStyle.Top;
        title.Margin = new Padding(0, 0, 0, 10);

        string holdText = ShortcutEditor.Display(holdHotkey);
        string shortcutHint = !holdHotkey.Enabled ? "" : $" Your {holdText} shortcut will be ready to use.";
        var desc = StudioTheme.CreateLabel(
            $"Open Type Flow in the system tray when you sign in.{shortcutHint}\n\nYou can change this in Keys & mic.",
            true, 9.2f, wrap: true, backColor: StudioTheme.CardBg);
        desc.Dock = DockStyle.Fill;

        var btnRow = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            Margin = new Padding(0, 16, 0, 0),
            BackColor = StudioTheme.CardBg
        };

        var btnEnable = new StudioButton("Start with Windows", primary: true) { Size = new Size(164, 36), Margin = new Padding(0, 0, 12, 0), BackColor = StudioTheme.CardBg };
        btnEnable.Click += (_, _) =>
        {
            EnableStartupSelected = true;
            DialogResult = DialogResult.OK;
            Close();
        };

        var btnSkip = new StudioButton("Open manually") { Size = new Size(164, 36), BackColor = StudioTheme.CardBg };
        btnSkip.Click += (_, _) =>
        {
            EnableStartupSelected = false;
            DialogResult = DialogResult.Cancel;
            Close();
        };

        KeyPreview = true;
        KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter && !btnSkip.Focused)
            {
                EnableStartupSelected = true;
                DialogResult = DialogResult.OK;
                Close();
            }
            else if (e.KeyCode == Keys.Escape)
            {
                EnableStartupSelected = false;
                DialogResult = DialogResult.Cancel;
                Close();
            }
        };

        btnRow.Controls.Add(btnEnable);
        btnRow.Controls.Add(btnSkip);

        stack.Controls.Add(title, 0, 0);
        stack.Controls.Add(desc, 0, 1);
        stack.Controls.Add(btnRow, 0, 2);
        card.Controls.Add(stack);
        Controls.Add(card);
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        StudioTheme.ApplyWindowChrome(this);
    }
}
