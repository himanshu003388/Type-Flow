using System.Drawing.Drawing2D;
using TypeFlow.Core.Models;

namespace TypeFlow.App.UI;

internal sealed class DictationBanner : Panel
{
    private readonly StudioButton _testButton;
    private KeyboardShortcut _hold = new([]);
    private KeyboardShortcut _toggle = new([]);

    public DictationBanner(StudioButton testButton)
    {
        _testButton = testButton;
        DoubleBuffered = true;
        Dock = DockStyle.Top;
        Height = 186;
        Margin = new Padding(0, 0, 0, 14);
        BackColor = StudioTheme.PillBg;
        Controls.Add(testButton);
        PositionTestButton();
    }

    public void SetShortcuts(KeyboardShortcut hold, KeyboardShortcut toggle)
    {
        if (hold.SameAs(_hold) && toggle.SameAs(_toggle)) return;
        AccessibleName = hold.Enabled ? $"Hold {ShortcutEditor.Display(hold)} to dictate." :
            toggle.Enabled ? $"Press {ShortcutEditor.Display(toggle)} for hands-free dictation." :
            "Choose a dictation shortcut in Keys & mic.";
        _hold = hold;
        _toggle = toggle;
        Invalidate();
    }

    protected override void OnLayout(LayoutEventArgs levent)
    {
        base.OnLayout(levent);
        PositionTestButton();
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        PositionTestButton();
        Invalidate();
    }

    private void PositionTestButton()
    {
        int D(int n) => LogicalToDeviceUnits(n);
        _testButton.Location = new Point(D(28), Math.Max(D(118), Height - _testButton.Height - D(20)));
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        var g = e.Graphics;
        StudioTheme.PaintBackdrop(this, g);
        float scale = DeviceDpi / 96f;
        float width = Width / scale;
        float height = Height / scale;
        if (width < 4 || height < 4) return;
        var state = g.Save();
        g.ScaleTransform(scale, scale);
        g.SmoothingMode = SmoothingMode.AntiAlias;

        var rect = new RectangleF(0.5f, 0.5f, width - 1.5f, height - 1.5f);
        using var shape = StudioTheme.CreateRoundedRect(rect, 15f);
        Color topColor = StudioTheme.IsDark ? Color.FromArgb(14, 24, 44) : Color.FromArgb(15, 31, 64);
        Color botColor = StudioTheme.PillBg;
        using (var fill = new LinearGradientBrush(rect, topColor, botColor, LinearGradientMode.ForwardDiagonal))
        {
            g.FillPath(fill, shape);
        }

        g.SetClip(shape);
        StudioTheme.DrawAmbientGlow(g, new PointF(width * 0.78f, height * 0.45f), width * 0.44f, height * 0.90f,
            Color.FromArgb(StudioTheme.IsDark ? 64 : 82, 56, 189, 248));
        StudioTheme.DrawAmbientGlow(g, new PointF(width * 0.14f, height * 0.15f), 150f, 100f,
            Color.FromArgb(34, 59, 130, 246));

        using (var geoPen = new Pen(Color.FromArgb(38, 125, 211, 252), 1f))
        {
            float cx = width - 78f;
            float cy = 36f;
            g.DrawEllipse(geoPen, cx - 54f, cy - 54f, 108f, 108f);
            g.DrawEllipse(geoPen, cx - 92f, cy - 92f, 184f, 184f);
            g.DrawPolygon(geoPen,
            [
                new PointF(cx, cy - 11f),
                new PointF(cx + 11f, cy),
                new PointF(cx, cy + 11f),
                new PointF(cx - 11f, cy)
            ]);
        }

        DrawSignal(g, Math.Max(290f, width * 0.42f), width, height);
        g.ResetClip();

        using (var borderPen = new Pen(Color.FromArgb(95, StudioTheme.WaveAccent), 1f))
        {
            g.DrawPath(borderPen, shape);
        }
        g.Restore(state);
    }

    // A band of phase-shifted sine curves forms the studio's folded sound wave.
    private static void DrawSignal(Graphics g, float left, float right, float height)
    {
        float span = right - left;
        if (span <= 0) return;
        const int samples = 140;
        var points = new PointF[samples + 1];
        for (int strand = 0; strand < 55; strand++)
        {
            float offset = strand / 54f;
            for (int i = 0; i <= samples; i++)
            {
                float t = i / (float)samples;
                float amplitude = MathF.Pow(t, 0.72f) * height * 0.62f;
                float phase = t * 8.5f - offset * 2.6f;
                float y = height * (0.52f + 0.05f * t) + amplitude *
                    (MathF.Sin(phase) + 0.24f * MathF.Sin(phase * 1.8f + offset));
                points[i] = new PointF(left + span * t, y);
            }
            var strandColor = Color.FromArgb(48 + (int)(offset * 86), 107 + (int)(offset * 92), 255);
            using var pen = new Pen(Color.FromArgb(95 + (int)(offset * 106), strandColor), 0.9f);
            g.DrawLines(pen, points);
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        int D(int n) => LogicalToDeviceUnits(n);
        var g = e.Graphics;
        var flags = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.VerticalCenter;
        bool hold = _hold.Enabled;
        bool enabled = hold || _toggle.Enabled;
        string title = hold ? "Hold to dictate" : enabled ? "Hands-free dictation" : "Voice dictation";
        TextRenderer.DrawText(g, "GLOBAL SHORTCUT", StudioTheme.Mono(8.3f, FontStyle.Bold),
            new Rectangle(D(28), D(18), Math.Max(D(140), Width - D(56)), D(18)), StudioTheme.WaveAccent, flags);
        TextRenderer.DrawText(g, title, StudioTheme.Display(23f),
            new Rectangle(D(26), D(38), Math.Max(D(160), Width - D(52)), D(44)), Color.White, flags | TextFormatFlags.EndEllipsis);
        int x = D(28);
        int keyY = D(86);
        if (enabled)
        {
            string keys = ShortcutEditor.Display(hold ? _hold : _toggle);
            var font = StudioTheme.Mono(8.8f, FontStyle.Bold);
            int keyWidth = Math.Min(Math.Max(D(48), Width - D(240)), TextRenderer.MeasureText(g, keys, font).Width + D(16));
            var box = new Rectangle(x, keyY, Math.Max(D(28), keyWidth), D(28));
            StudioTheme.DrawRoundedCard(g, box, D(6), StudioTheme.KeycapFill, StudioTheme.KeycapBorder);
            TextRenderer.DrawText(g, keys, font, box, Color.White, flags | TextFormatFlags.HorizontalCenter |
                TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
            x += box.Width + D(6);
        }
        int hintX = x + (enabled ? D(6) : 0);
        string hint = hold ? "Release to insert text." : enabled ? "Press again to finish." : "Choose a shortcut in Keys & mic.";
        TextRenderer.DrawText(g, hint, StudioTheme.Ui(9.3f),
            new Rectangle(hintX, keyY, Math.Max(D(80), Width - hintX - D(24)), D(28)), StudioTheme.BannerHint, flags | TextFormatFlags.EndEllipsis);
    }
}
