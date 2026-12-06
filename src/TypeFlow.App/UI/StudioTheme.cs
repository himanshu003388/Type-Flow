using System.Collections.Concurrent;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace TypeFlow.App.UI;

internal static partial class StudioTheme
{
    [LibraryImport("dwmapi.dll")]
    private static partial int DwmSetWindowAttribute(nint hwnd, int attr, ref int attrValue, int attrSize);

    [LibraryImport("uxtheme.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int SetWindowTheme(nint hwnd, string pszSubAppName, string? pszSubIdList);

    private static readonly string DisplayFamily = ResolveFont(["Segoe UI Variable Display", "Segoe UI Semibold", "Segoe UI"], FontFamily.GenericSansSerif.Name);
    private static readonly string UiFamily = ResolveFont(["Inter", "Segoe UI Variable Text", "Segoe UI"], FontFamily.GenericSansSerif.Name);
    private static readonly string MonoFamily = ResolveFont(["Cascadia Mono", "Consolas", "Courier New"], FontFamily.GenericMonospace.Name);
    private static readonly ConcurrentDictionary<(int Kind, float Size, FontStyle Style), Font> FontCache = new();
    private static readonly object BackdropLock = new();
    private static readonly Dictionary<(bool Sidebar, int Width, int Height, bool Dark), Bitmap> BackdropCache = [];

    private static void InvalidateBackdropCache()
    {
        lock (BackdropLock)
        {
            foreach (var bmp in BackdropCache.Values)
            {
                bmp.Dispose();
            }
            BackdropCache.Clear();
        }
    }

    public static void ApplyWindowChrome(Form form)
    {
        if (!form.IsHandleCreated) return;
        try
        {
            int dark = IsDark ? 1 : 0;
            _ = DwmSetWindowAttribute(form.Handle, 20, ref dark, sizeof(int)); // DWMWA_USE_IMMERSIVE_DARK_MODE
            int caption = ColorTranslator.ToWin32(SidebarBg);
            _ = DwmSetWindowAttribute(form.Handle, 35, ref caption, sizeof(int)); // DWMWA_CAPTION_COLOR
            int border = ColorTranslator.ToWin32(Line);
            _ = DwmSetWindowAttribute(form.Handle, 34, ref border, sizeof(int)); // DWMWA_BORDER_COLOR
        }
        catch
        {
        }
    }

    public static void ApplyScrollbars(Control control)
    {
        void Apply()
        {
            if (!control.IsHandleCreated) return;
            try
            {
                _ = SetWindowTheme(control.Handle, IsDark ? "DarkMode_Explorer" : "Explorer", null);
            }
            catch
            {
            }
        }

        if (control.IsHandleCreated)
        {
            Apply();
        }
        else
        {
            control.HandleCreated += (_, _) => Apply();
        }
    }

    private static string ResolveFont(string[] candidates, string fallback)
    {
        foreach (var candidate in candidates)
        {
            try
            {
                using var f = new FontFamily(candidate);
                if (f.Name.Equals(candidate, StringComparison.OrdinalIgnoreCase))
                {
                    return candidate;
                }
            }
            catch (ArgumentException)
            {
            }
        }

        return fallback;
    }

    public static Font Display(float size = 16.0f, FontStyle style = FontStyle.Bold)
        => FontCache.GetOrAdd((2, size, style), static k => new Font(DisplayFamily, k.Size, k.Style, GraphicsUnit.Point));

    public static Font Ui(float size = 9.5f, FontStyle style = FontStyle.Regular)
        => FontCache.GetOrAdd((0, size, style), static k => new Font(UiFamily, k.Size, k.Style, GraphicsUnit.Point));

    public static Font Symbol(float size)
        => FontCache.GetOrAdd((3, size, FontStyle.Regular), static k => new Font("Segoe MDL2 Assets", k.Size));

    public static Font Mono(float size = 9.0f, FontStyle style = FontStyle.Regular)
        => FontCache.GetOrAdd((1, size, style), static k => new Font(MonoFamily, k.Size, k.Style, GraphicsUnit.Point));

    public static GraphicsPath CreateRoundedRect(RectangleF bounds, float radius)
    {
        var path = new GraphicsPath();
        float d = Math.Min(radius * 2f, Math.Min(bounds.Width, bounds.Height));
        if (d <= 0.5f)
        {
            path.AddRectangle(bounds);
            return path;
        }

        var arc = new RectangleF(bounds.X, bounds.Y, d, d);
        path.AddArc(arc, 180, 90);
        arc.X = bounds.Right - d;
        path.AddArc(arc, 270, 90);
        arc.Y = bounds.Bottom - d;
        path.AddArc(arc, 0, 90);
        arc.X = bounds.Left;
        path.AddArc(arc, 90, 90);
        path.CloseFigure();
        return path;
    }

    public static void DrawRoundedCard(Graphics g, Rectangle bounds, float radius, Color fill, Color border, float borderWidth = 1f)
    {
        if (bounds.Width < 4 || bounds.Height < 4) return;
        var prev = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;

        var rectF = new RectangleF(bounds.X + 0.5f, bounds.Y + 0.5f, bounds.Width - 1.5f, bounds.Height - 1.5f);
        using var path = CreateRoundedRect(rectF, radius);
        using (var fillBrush = new SolidBrush(fill))
        {
            g.FillPath(fillBrush, path);
        }

        if (borderWidth > 0 && border.A > 0)
        {
            using var pen = new Pen(border, borderWidth);
            g.DrawPath(pen, path);
        }

        g.SmoothingMode = prev;
    }

    public static void DrawAmbientGlow(Graphics g, PointF center, float radiusX, float radiusY, Color coreColor)
    {
        if (radiusX < 4 || radiusY < 4 || coreColor.A == 0) return;
        var prev = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var path = new GraphicsPath();
        path.AddEllipse(center.X - radiusX, center.Y - radiusY, radiusX * 2f, radiusY * 2f);
        using var pgb = new PathGradientBrush(path)
        {
            CenterPoint = center,
            CenterColor = coreColor,
            SurroundColors = [Color.FromArgb(0, coreColor)]
        };
        g.FillPath(pgb, path);
        g.SmoothingMode = prev;
    }

    /// <summary>
    /// Renders the cached studio geometric pattern and electric-blue ambient glow for the
    /// workspace or sidebar, aligning child controls seamlessly to their viewport coordinates.
    /// </summary>
    public static void PaintBackdrop(Control target, Graphics g, bool isSidebar = false)
    {
        if (target.Width <= 0 || target.Height <= 0) return;

        Control? host = target;
        Point offset = Point.Empty;
        if (isSidebar)
        {
            while (host is not null && host.Parent is not null and not Form)
            {
                offset.Offset(host.Left, host.Top);
                host = host.Parent;
            }
            if (host is null || host.Parent is not Form)
            {
                host = target;
                offset = Point.Empty;
            }
        }
        else
        {
            while (host is not null && host is not StudioScrollPanel && host.Parent is not null)
            {
                offset.Offset(host.Left, host.Top);
                host = host.Parent;
            }
            if (host is not StudioScrollPanel)
            {
                host = target;
                offset = Point.Empty;
            }
        }

        int w = Math.Max(1, host.ClientSize.Width);
        int h = Math.Max(1, host.ClientSize.Height);
        Color baseColor = isSidebar ? SidebarBg : Bg;
        g.Clear(baseColor);

        lock (BackdropLock)
        {
            var bmp = GetOrCreateBackdrop(isSidebar, w, h, target.DeviceDpi / 96f);
            var dest = new Rectangle(0, 0, target.Width, target.Height);
            var src = new Rectangle(offset.X, offset.Y, target.Width, target.Height);
            var validSrc = Rectangle.Intersect(src, new Rectangle(0, 0, bmp.Width, bmp.Height));
            if (validSrc.Width <= 0 || validSrc.Height <= 0) return;

            var validDest = new Rectangle(
                dest.X + (validSrc.X - src.X),
                dest.Y + (validSrc.Y - src.Y),
                validSrc.Width,
                validSrc.Height);

            g.DrawImage(bmp, validDest, validSrc, GraphicsUnit.Pixel);
        }
    }

    private static Bitmap GetOrCreateBackdrop(bool isSidebar, int width, int height, float scale)
    {
        var key = (isSidebar, width, height, IsDark);
        lock (BackdropLock)
        {
            if (BackdropCache.TryGetValue(key, out var existing))
            {
                return existing;
            }

            // Cap cache entries so window resizing never accumulates bitmaps.
            foreach (var oldKey in BackdropCache.Keys.Where(k => k.Sidebar == isSidebar).ToList())
            {
                BackdropCache[oldKey].Dispose();
                BackdropCache.Remove(oldKey);
            }

            var bmp = new Bitmap(width, height, PixelFormat.Format32bppPArgb);
            using var g = Graphics.FromImage(bmp);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(isSidebar ? SidebarBg : Bg);

            if (isSidebar)
            {
                DrawSidebarGeometry(g, width, height, scale);
            }
            else
            {
                DrawWorkspaceGeometry(g, width, height, scale);
            }

            BackdropCache[key] = bmp;
            return bmp;
        }
    }

    private static void DrawSidebarGeometry(Graphics g, int width, int height, float scale)
    {
        float s = Math.Max(1f, scale);
        Color glowBlue = IsDark
            ? Color.FromArgb(46, 56, 189, 248)
            : Color.FromArgb(26, 29, 99, 240);
        Color glowDeep = IsDark
            ? Color.FromArgb(30, 59, 130, 246)
            : Color.FromArgb(16, 2, 132, 199);

        DrawAmbientGlow(g, new PointF(40f * s, 44f * s), 150f * s, 120f * s, glowBlue);
        DrawAmbientGlow(g, new PointF(width * 0.7f, height - 80f * s), 140f * s, 120f * s, glowDeep);

        // Subtle architectural arc & micro-dots in sidebar
        using var arcPen = new Pen(Color.FromArgb(IsDark ? 24 : 18, AccentCyan), 1f);
        g.DrawEllipse(arcPen, -90f * s, -70f * s, 210f * s, 210f * s);
        g.DrawEllipse(arcPen, -110f * s, -90f * s, 260f * s, 260f * s);
    }

    private static void DrawWorkspaceGeometry(Graphics g, int width, int height, float scale)
    {
        float s = Math.Max(1f, scale);

        // 1. Electric-blue ambient radial glows
        Color primaryGlow = IsDark
            ? Color.FromArgb(42, 56, 189, 248)
            : Color.FromArgb(24, 29, 99, 240);
        Color secondaryGlow = IsDark
            ? Color.FromArgb(30, 59, 130, 246)
            : Color.FromArgb(18, 2, 132, 199);
        Color lowerGlow = IsDark
            ? Color.FromArgb(24, 37, 99, 235)
            : Color.FromArgb(14, 59, 130, 246);

        DrawAmbientGlow(g, new PointF(width * 0.86f, height * 0.10f), 310f * s, 220f * s, primaryGlow);
        DrawAmbientGlow(g, new PointF(width * 0.62f, height * 0.22f), 220f * s, 160f * s, secondaryGlow);
        DrawAmbientGlow(g, new PointF(width * 0.14f, height * 0.86f), 260f * s, 200f * s, lowerGlow);

        // 2. Subtle precision dot-matrix grid
        int step = (int)Math.Round(24 * s);
        Color dotColor = IsDark
            ? Color.FromArgb(26, 120, 175, 255)
            : Color.FromArgb(26, 40, 95, 200);
        using var dotBrush = new SolidBrush(dotColor);
        float dotSize = 1.35f * s;
        for (int y = step / 2; y < height; y += step)
        {
            for (int x = step / 2; x < width; x += step)
            {
                g.FillEllipse(dotBrush, x, y, dotSize, dotSize);
            }
        }

        // 3. Delicate geometric vector accents (concentric corner rings + rotated diamonds + precision lines)
        Color geoLine = IsDark
            ? Color.FromArgb(26, 56, 189, 248)
            : Color.FromArgb(20, 29, 99, 240);
        Color geoFaint = IsDark
            ? Color.FromArgb(15, 148, 197, 255)
            : Color.FromArgb(12, 59, 130, 246);

        using var geoPen = new Pen(geoLine, 1f);
        using var faintPen = new Pen(geoFaint, 1f);

        float rx = width - 48f * s;
        float ry = 42f * s;
        g.DrawEllipse(geoPen, rx - 110f * s, ry - 110f * s, 220f * s, 220f * s);
        g.DrawEllipse(faintPen, rx - 165f * s, ry - 165f * s, 330f * s, 330f * s);
        g.DrawEllipse(faintPen, rx - 220f * s, ry - 220f * s, 440f * s, 440f * s);

        // Geometric rotated diamond + crosshair tick in top-right and lower-left
        DrawDiamond(g, geoPen, rx - 46f * s, ry + 34f * s, 14f * s);
        DrawDiamond(g, faintPen, rx - 122f * s, ry + 78f * s, 9f * s);
        DrawDiamond(g, faintPen, 54f * s, height - 76f * s, 16f * s);
        g.DrawLine(faintPen, width - 260f * s, 0, width, 260f * s);
        g.DrawLine(faintPen, 0, height - 180f * s, 180f * s, height);
    }

    private static void DrawDiamond(Graphics g, Pen pen, float cx, float cy, float r)
    {
        g.DrawPolygon(pen,
        [
            new PointF(cx, cy - r),
            new PointF(cx + r, cy),
            new PointF(cx, cy + r),
            new PointF(cx - r, cy)
        ]);
    }

    public static void ApplyTableStyle(ListView lv)
    {
        lv.BorderStyle = BorderStyle.None;
        lv.BackColor = InputBg;
        lv.ForeColor = Ink;
        lv.OwnerDraw = true;
        lv.HideSelection = false;
        lv.MultiSelect = false;
        lv.HeaderStyle = ColumnHeaderStyle.Nonclickable;
        ApplyScrollbars(lv);

        // Comfortable modern data-table row height. The ImageList is not owned by
        // ListView, so dispose it with the control to avoid leaking GDI resources.
        var rowHeightList = new ImageList { ImageSize = new Size(1, 38) };
        lv.SmallImageList = rowHeightList;
        lv.Disposed += (_, _) => rowHeightList.Dispose();

        Color ResolveRowBg(int itemIndex, bool selected)
        {
            if (selected) return CardSelectedBg;
            if (lv is StudioListView slv && slv.HoveredIndex == itemIndex) return CardTop;
            return itemIndex % 2 == 0 ? InputBg : CardBg;
        }

        lv.DrawColumnHeader += (_, e) =>
        {
            using var bg = new SolidBrush(CardTop);
            e.Graphics.FillRectangle(bg, e.Bounds);
            using var border = new Pen(Line, 1);
            e.Graphics.DrawLine(border, e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);
            TextRenderer.DrawText(
                e.Graphics,
                (e.Header?.Text ?? string.Empty).ToUpperInvariant(),
                Mono(7.8f, FontStyle.Bold),
                new Rectangle(e.Bounds.X + 12, e.Bounds.Y, Math.Max(10, e.Bounds.Width - 16), e.Bounds.Height),
                Ink3,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        };

        lv.DrawItem += (_, e) =>
        {
            e.DrawDefault = false;
            Color bg = ResolveRowBg(e.ItemIndex, e.Item.Selected);
            using var brush = new SolidBrush(bg);
            e.Graphics.FillRectangle(brush, e.Bounds);
            using var rowLine = new Pen(Color.FromArgb(90, Line), 1f);
            e.Graphics.DrawLine(rowLine, e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);
        };

        lv.DrawSubItem += (_, e) =>
        {
            e.DrawDefault = false;
            bool selected = e.Item?.Selected ?? false;
            Color bg = ResolveRowBg(e.ItemIndex, selected);
            using (var brush = new SolidBrush(bg))
            {
                e.Graphics.FillRectangle(brush, e.Bounds);
            }

            using (var rowLine = new Pen(Color.FromArgb(90, Line), 1f))
            {
                e.Graphics.DrawLine(rowLine, e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);
            }

            if (selected && e.ColumnIndex == 0)
            {
                var prev = e.Graphics.SmoothingMode;
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                using var bar = new SolidBrush(Accent);
                using var barPath = CreateRoundedRect(new RectangleF(e.Bounds.Left + 3, e.Bounds.Top + 7, 3, Math.Max(10, e.Bounds.Height - 15)), 1.5f);
                e.Graphics.FillPath(bar, barPath);
                e.Graphics.SmoothingMode = prev;
            }

            bool primaryCell = selected || e.ColumnIndex == lv.Columns.Count - 1;
            Color fg = primaryCell ? Ink : (e.ColumnIndex == 0 ? Ink : Ink2);
            var cellFont = e.ColumnIndex == lv.Columns.Count - 1 ? Ui(9.1f, FontStyle.Regular) : Ui(9.0f);
            int padLeft = e.ColumnIndex == 0 && selected ? 14 : 12;
            TextRenderer.DrawText(
                e.Graphics,
                e.SubItem?.Text ?? string.Empty,
                cellFont,
                new Rectangle(e.Bounds.X + padLeft, e.Bounds.Y, Math.Max(10, e.Bounds.Width - padLeft - 8), e.Bounds.Height),
                fg,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        };
    }

    public static StudioWrapLabel CreateLabel(
        string text,
        bool muted = false,
        float size = 9.2f,
        FontStyle style = FontStyle.Regular,
        bool mono = false,
        bool wrap = false,
        Color? backColor = null)
    {
        return new StudioWrapLabel(wrap)
        {
            Text = text,
            AutoSize = true,
            UseMnemonic = false,
            BackColor = backColor ?? CardBg,
            ForeColor = muted ? Ink2 : Ink,
            Font = mono ? Mono(size, style) : Ui(size, style)
        };
    }
}

/// <summary>
/// Auto-wrapping WinForms label that measures and caches true multi-line height within its parent column
/// so text never clips behind adjacent boxes or card edges and repeats O(1) on subsequent layout passes.
/// </summary>
internal sealed class StudioWrapLabel : Label
{
    private readonly bool _wrap;
    private string? _cachedText;
    private Font? _cachedFont;
    private readonly (int Width, Size Size)[] _cache = new (int, Size)[4];
    private int _cacheCount;
    private int _cacheNext;

    public StudioWrapLabel(bool wrap = true)
    {
        _wrap = wrap;
        UseMnemonic = false;
    }

    protected override void OnPaintBackground(PaintEventArgs pevent)
    {
        if (BackColor == StudioTheme.Bg)
        {
            StudioTheme.PaintBackdrop(this, pevent.Graphics);
            return;
        }
        if (BackColor == StudioTheme.SidebarBg)
        {
            StudioTheme.PaintBackdrop(this, pevent.Graphics, isSidebar: true);
            return;
        }
        base.OnPaintBackground(pevent);
    }

    protected override void OnTextChanged(EventArgs e)
    {
        _cacheCount = 0;
        base.OnTextChanged(e);
    }

    protected override void OnFontChanged(EventArgs e)
    {
        _cacheCount = 0;
        base.OnFontChanged(e);
    }

    public override Size GetPreferredSize(Size proposedSize)
    {
        if (!_wrap)
        {
            return base.GetPreferredSize(proposedSize);
        }

        int width = proposedSize.Width is > 40 and < 50_000
            ? proposedSize.Width
            : ResolveParentWidth();

        width = Math.Max(180, width);
        string text = Text ?? string.Empty;
        if (!ReferenceEquals(_cachedFont, Font) || !string.Equals(_cachedText, text, StringComparison.Ordinal))
        {
            _cachedFont = Font;
            _cachedText = text;
            _cacheCount = 0;
            _cacheNext = 0;
        }
        else
        {
            for (int i = 0; i < _cacheCount; i++)
            {
                if (_cache[i].Width == width)
                {
                    return _cache[i].Size;
                }
            }
        }

        var measured = TextRenderer.MeasureText(
            text,
            Font,
            new Size(width, int.MaxValue),
            TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl | TextFormatFlags.NoPrefix);

        var result = new Size(width, Math.Max(Font.Height + 2, measured.Height + 2));
        _cache[_cacheNext] = (width, result);
        _cacheNext = (_cacheNext + 1) & 3;
        if (_cacheCount < 4) _cacheCount++;
        return result;
    }

    private int ResolveParentWidth()
    {
        for (Control? p = Parent; p is not null; p = p.Parent)
        {
            if (p.ClientSize.Width > 160)
            {
                return p.ClientSize.Width - p.Padding.Horizontal - Margin.Horizontal;
            }
        }

        return 620;
    }
}
