using TypeFlow.App.Platform;
using TypeFlow.Core.Models;

namespace TypeFlow.App.UI;

internal static class ShortcutEditor
{
    internal static string Display(KeyboardShortcut shortcut) =>
        shortcut.Enabled ? string.Join(" + ", shortcut.Keys.Select(KeyName)) : "Disabled";

    private static string KeyName(int key) => key switch
    {
        0x10 => "Shift", 0x11 => "Ctrl", 0x12 => "Alt", KeyboardShortcut.EitherWin => "Win",
        0xA0 => "Left Shift", 0xA1 => "Right Shift", 0xA2 => "Left Ctrl", 0xA3 => "Right Ctrl",
        0xA4 => "Left Alt", 0xA5 => "Right Alt", 0x5B => "Left Win", 0x5C => "Right Win",
        0x0D => "Enter", 0x08 => "Backspace", 0x1B => "Esc", 0x21 => "Page Up", 0x22 => "Page Down",
        >= 0x30 and <= 0x39 => ((char)key).ToString(),
        _ => new KeysConverter().ConvertToString((Keys)key) ?? $"Key {key:X2}"
    };

    internal static KeyboardShortcut? Record(Form owner, GlobalHotkeyManager manager, string title)
    {
        if (!manager.IsInstalled)
        {
            MessageBox.Show(owner, "Restart Type Flow to reconnect the keyboard shortcut listener.", title);
            return null;
        }

        using var dialog = new Form
        {
            Text = title, ClientSize = new Size(446, 178), AutoScaleDimensions = new SizeF(96, 96),
            AutoScaleMode = AutoScaleMode.Dpi, FormBorderStyle = FormBorderStyle.FixedDialog,
            StartPosition = FormStartPosition.CenterParent, MinimizeBox = false, MaximizeBox = false,
            ShowInTaskbar = false, BackColor = StudioTheme.CardBg, ForeColor = StudioTheme.Ink,
            Padding = new Padding(20), Font = StudioTheme.Ui(9.8f)
        };
        dialog.Paint += (_, e) => StudioTheme.DrawAmbientGlow(
            e.Graphics,
            new PointF(dialog.ClientSize.Width * 0.8f, 18f),
            180f,
            90f,
            Color.FromArgb(StudioTheme.IsDark ? 34 : 20, StudioTheme.Accent));
        var hint = new Label { Text = "Press the keys together, then release to use the shortcut.",
            Dock = DockStyle.Top, Height = 26, UseMnemonic = false, ForeColor = StudioTheme.Ink2 };
        var preview = new Label { Text = "Waiting for keys…", Dock = DockStyle.Fill, AutoEllipsis = true,
            TextAlign = ContentAlignment.MiddleCenter, Font = StudioTheme.Display(14.5f), ForeColor = StudioTheme.Accent };
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 40, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(0, 4, 0, 0) };
        var cancel = new StudioButton("Cancel") { Size = new Size(92, 34), Margin = new Padding(0) };
        var disable = new StudioButton("Disable shortcut") { Size = new Size(148, 34), Margin = new Padding(0, 0, 10, 0) };
        buttons.Controls.AddRange([cancel, disable]);
        dialog.Controls.AddRange([preview, buttons, hint]);

        KeyboardShortcut? selected = null;
        cancel.Click += (_, _) => dialog.Close();
        disable.Click += (_, _) => { selected = new KeyboardShortcut([]); dialog.Close(); };
        dialog.Shown += (_, _) =>
        {
            StudioTheme.ApplyWindowChrome(dialog);
            manager.BeginCapture(dialog.Handle, (shortcut, complete) =>
            {
                preview.Text = Display(shortcut);
                if (!complete) return;
                selected = shortcut;
                dialog.Close();
            });
        };
        dialog.Deactivate += (_, _) => dialog.Close();
        try { dialog.ShowDialog(owner); }
        finally { manager.EndCapture(); }
        return selected;
    }
}
