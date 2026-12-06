using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using TypeFlow.App.Platform;
using TypeFlow.Core.Models;
using TypeFlow.Core.Services;

namespace TypeFlow.App.UI;

/// <summary>
/// Non-activating recording indicator. The animation runs while the indicator is visible.
/// </summary>
internal sealed class FloatingPillForm : Form
{
    private readonly System.Windows.Forms.Timer _animTimer;
    private readonly float[] _bars = new float[4];
    private float _targetLevel;
    private float _timeSeconds;
    private DictationState _state = DictationState.Idle;
    private string _statusText = string.Empty;
    private bool _handsFree;
    private OverlayPosition _position = OverlayPosition.BottomCenter;

    public FloatingPillForm()
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        DoubleBuffered = false;

        _animTimer = new System.Windows.Forms.Timer { Interval = 33 };
        _animTimer.Tick += (_, _) =>
        {
            _timeSeconds += 0.033f;
            for (int i = 0; i < _bars.Length; i++)
            {
                float wave = 0.5f + 0.5f * MathF.Sin(_timeSeconds * 8.2f + i * 0.9f);
                float desired = _state == DictationState.Listening
                    ? Math.Clamp(0.20f + _targetLevel * (0.72f + wave * 0.42f), 0.20f, 1.0f)
                    : 0.24f + 0.48f * wave;
                _bars[i] = _bars[i] * 0.48f + desired * 0.52f;
            }

            _targetLevel *= 0.82f;
            RenderLayered();
        };
    }

    public event Action? WindowsAppearanceChanged;

    protected override void WndProc(ref Message m)
    {
        base.WndProc(ref m);
        // This top-level window receives broadcasts even when the dashboard is closed.
        const int WM_SETTINGCHANGE = 0x001A;
        if (m.Msg == WM_SETTINGCHANGE) WindowsAppearanceChanged?.Invoke();
    }

    protected override bool ShowWithoutActivation => true;

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= Win32Native.WS_EX_LAYERED
                        | Win32Native.WS_EX_TRANSPARENT
                        | Win32Native.WS_EX_TOOLWINDOW
                        | Win32Native.WS_EX_NOACTIVATE
                        | Win32Native.WS_EX_TOPMOST;
            return cp;
        }
    }

    public void SetOverlayPosition(OverlayPosition position)
    {
        _position = position;
        if (Visible)
        {
            PositionOverlay();
            RenderLayered();
        }
    }

    public void UpdateAudioLevel(float dbLevel)
    {
        float clamped = Math.Clamp(dbLevel, 0f, 1f);
        if (clamped > _targetLevel)
        {
            _targetLevel = clamped;
        }
    }

    public void ApplyState(DictationStatusChanged status, bool handsFree)
    {
        _state = status.State;
        _handsFree = handsFree;
        _statusText = status.Message;

        if (_state == DictationState.Idle)
        {
            _animTimer.Stop();
            if (Visible)
            {
                Hide();
            }

            Array.Clear(_bars);
            _targetLevel = 0;
            return;
        }

        PositionOverlay();

        if (!Visible)
        {
            Show();
        }

        if (!_animTimer.Enabled)
        {
            _animTimer.Start();
        }

        RenderLayered();
    }

    private void PositionOverlay()
    {
        float scale = DeviceDpi / 96f;
        int width = (int)Math.Round(164 * scale);
        int height = (int)Math.Round(40 * scale);

        if (_state == DictationState.Error && _statusText.Length > 14)
        {
            width = (int)Math.Round(236 * scale);
        }

        var activeScreen = Screen.FromPoint(Cursor.Position);
        var workArea = activeScreen?.WorkingArea ?? Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1920, 1080);

        int x = workArea.Left + (workArea.Width - width) / 2;
        int y = _position == OverlayPosition.TopNotch
            ? workArea.Top + (int)Math.Round(6 * scale)
            : workArea.Bottom - height - (int)Math.Round(10 * scale);

        Bounds = new Rectangle(x, y, width, height);
    }

    private void RenderLayered()
    {
        if (!IsHandleCreated || Width <= 0 || Height <= 0)
        {
            return;
        }

        float scale = DeviceDpi / 96f;
        using var bmp = new Bitmap(Width, Height, PixelFormat.Format32bppPArgb);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            g.Clear(Color.Transparent);

            float pad = 3f * scale;
            var rect = new RectangleF(pad, pad, Width - pad * 2f - 1f, Height - pad * 2f - 1f);
            float radius = rect.Height / 2f;

            Color accent = _state switch
            {
                DictationState.Listening => StudioTheme.WaveAccent,
                DictationState.Error => Color.FromArgb(255, 182, 179),
                _ => StudioTheme.BannerHint
            };

            using var pillPath = StudioTheme.CreateRoundedRect(rect, radius);
            using (var outerGlow = new Pen(Color.FromArgb(28, accent), Math.Max(2f, 5f * scale)) { LineJoin = LineJoin.Round })
            using (var innerGlow = new Pen(Color.FromArgb(52, accent), Math.Max(1.5f, 2.5f * scale)) { LineJoin = LineJoin.Round })
            {
                g.DrawPath(outerGlow, pillPath);
                g.DrawPath(innerGlow, pillPath);
            }

            using (var bgBrush = new LinearGradientBrush(rect,
                Color.FromArgb(245, StudioTheme.PillBg),
                Color.FromArgb(252, 8, 13, 24),
                LinearGradientMode.Vertical))
            {
                g.FillPath(bgBrush, pillPath);
            }

            using (var borderPen = new Pen(Color.FromArgb(145, accent), Math.Max(1f, 1.15f * scale)))
            {
                g.DrawPath(borderPen, pillPath);
            }

            float dotSize = 5.5f * scale;
            float dotX = rect.Left + 10f * scale;
            float dotY = rect.Top + (rect.Height - dotSize) / 2f;
            using (var dotGlow = new SolidBrush(Color.FromArgb(80, accent)))
            {
                g.FillEllipse(dotGlow, dotX - 2f * scale, dotY - 2f * scale, dotSize + 4f * scale, dotSize + 4f * scale);
            }
            using (var dotBrush = new SolidBrush(accent))
            {
                g.FillEllipse(dotBrush, dotX, dotY, dotSize, dotSize);
            }

            float barStartX = dotX + 10f * scale;
            float barW = 2.2f * scale;
            float barGap = 2.4f * scale;
            float maxBarH = 12.5f * scale;

            using (var barBrush = new SolidBrush(accent))
            {
                for (int i = 0; i < _bars.Length; i++)
                {
                    float h = _state == DictationState.Error
                        ? 3f * scale
                        : Math.Max(3f * scale, _bars[i] * maxBarH);
                    float bx = barStartX + i * (barW + barGap);
                    float by = Height / 2f - h / 2f;
                    using var barPath = StudioTheme.CreateRoundedRect(new RectangleF(bx, by, barW, h), barW / 2f);
                    g.FillPath(barBrush, barPath);
                }
            }

            string label = _state == DictationState.Listening
                ? (_handsFree ? "Hands-free" : "Listening")
                : _statusText;

            float textX = barStartX + _bars.Length * (barW + barGap) + 7f * scale;
            var font = StudioTheme.Ui(9f, FontStyle.Bold);
            using var textBrush = new SolidBrush(_state == DictationState.Error ? accent : StudioTheme.PillText);
            var textRect = new RectangleF(textX, 0, Math.Max(36, rect.Right - textX - 8f * scale), Height);
            using var sf = new StringFormat
            {
                LineAlignment = StringAlignment.Center,
                Alignment = StringAlignment.Near,
                Trimming = StringTrimming.EllipsisCharacter,
                FormatFlags = StringFormatFlags.NoWrap
            };
            g.DrawString(label, font, textBrush, textRect, sf);
        }

        CommitBitmap(bmp);
    }

    private void CommitBitmap(Bitmap bmp)
    {
        nint screenDc = Win32Native.GetDC(0);
        nint memDc = Win32Native.CreateCompatibleDC(screenDc);
        nint hBitmap = 0;
        nint oldBitmap = 0;

        try
        {
            hBitmap = bmp.GetHbitmap(Color.FromArgb(0));
            oldBitmap = Win32Native.SelectObject(memDc, hBitmap);

            var size = new Win32Native.SIZE { cx = bmp.Width, cy = bmp.Height };
            var pointSource = new Win32Native.POINT { x = 0, y = 0 };
            var topPos = new Win32Native.POINT { x = Left, y = Top };
            var blend = new Win32Native.BLENDFUNCTION
            {
                BlendOp = Win32Native.AC_SRC_OVER,
                BlendFlags = 0,
                SourceConstantAlpha = 255,
                AlphaFormat = Win32Native.AC_SRC_ALPHA
            };

            Win32Native.UpdateLayeredWindow(
                Handle,
                screenDc,
                ref topPos,
                ref size,
                memDc,
                ref pointSource,
                0,
                ref blend,
                Win32Native.ULW_ALPHA);
        }
        finally
        {
            _ = Win32Native.ReleaseDC(0, screenDc);
            if (hBitmap != 0)
            {
                _ = Win32Native.SelectObject(memDc, oldBitmap);
                _ = Win32Native.DeleteObject(hBitmap);
            }

            _ = Win32Native.DeleteDC(memDc);
        }
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (e.CloseReason == CloseReason.UserClosing)
        {
            e.Cancel = true;
            Hide();
            return;
        }

        base.OnFormClosing(e);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _animTimer.Stop();
            _animTimer.Dispose();
        }

        base.Dispose(disposing);
    }
}
