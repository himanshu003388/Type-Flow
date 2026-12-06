using System.ComponentModel;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using TypeFlow.App.Platform;

namespace TypeFlow.App.UI;

internal sealed class StudioScrollPanel : Panel
{
    public StudioScrollPanel()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        UpdateStyles();
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        StudioTheme.PaintBackdrop(this, e.Graphics);
    }

    protected override void OnScroll(ScrollEventArgs se)
    {
        base.OnScroll(se);
        Invalidate(true);
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        Invalidate(true);
    }
}

internal sealed class StudioGrid : TableLayoutPanel
{
    public StudioGrid()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        DoubleBuffered = true;
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        if (BackColor == StudioTheme.Bg)
        {
            StudioTheme.PaintBackdrop(this, e.Graphics);
            return;
        }

        base.OnPaintBackground(e);
    }
}

internal sealed class StudioFlowPanel : FlowLayoutPanel
{
    public StudioFlowPanel()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        DoubleBuffered = true;
    }
}

internal sealed class StudioListView : ListView
{
    private int _hoveredIndex = -1;
    internal int HoveredIndex => _hoveredIndex;

    public StudioListView()
    {
        DoubleBuffered = true;
        HideSelection = false;
        MultiSelect = false;
        HeaderStyle = ColumnHeaderStyle.Nonclickable;
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        const int exStyle = Win32Native.LVS_EX_DOUBLEBUFFER | Win32Native.LVS_EX_FULLROWSELECT;
        Win32Native.SendMessage(Handle, Win32Native.LVM_SETEXTENDEDLISTVIEWSTYLE, exStyle, exStyle);
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        if (Visible && IsHandleCreated)
        {
            Invalidate(true);
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var hit = HitTest(e.Location);
        int next = hit.Item?.Index ?? -1;
        if (next != _hoveredIndex)
        {
            int prev = _hoveredIndex;
            _hoveredIndex = next;
            InvalidateRow(prev);
            InvalidateRow(next);
        }
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        if (_hoveredIndex >= 0)
        {
            int prev = _hoveredIndex;
            _hoveredIndex = -1;
            InvalidateRow(prev);
        }
    }

    private void InvalidateRow(int index)
    {
        if (index < 0 || index >= Items.Count || !IsHandleCreated) return;
        try
        {
            Invalidate(Items[index].Bounds);
        }
        catch (ArgumentOutOfRangeException)
        {
        }
    }
}

internal sealed class StudioCard : Panel
{
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color BorderColor { get; set; } = StudioTheme.Line;
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color FillColor { get; set; } = StudioTheme.CardBg;
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public float CornerRadius { get; set; } = 14f;
    public StudioCard()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Dock = DockStyle.Top;
        BackColor = StudioTheme.CardBg;
        Padding = new Padding(20, 18, 20, 18);
        Margin = new Padding(0, 0, 0, 14);
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        if (Parent?.BackColor == StudioTheme.Bg)
        {
            StudioTheme.PaintBackdrop(this, e.Graphics);
        }
        else
        {
            e.Graphics.Clear(Parent?.BackColor ?? StudioTheme.Bg);
        }

        float radius = LogicalToDeviceUnits((int)CornerRadius);
        StudioTheme.DrawRoundedCard(e.Graphics, ClientRectangle, radius, FillColor, BorderColor);

        if (FillColor == StudioTheme.CardTop && Width > 10 && Height > 10)
        {
            var prevMode = e.Graphics.SmoothingMode;
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using var clip = StudioTheme.CreateRoundedRect(
                new RectangleF(1f, 1f, Width - 2f, Height - 2f), Math.Max(2f, radius - 1f));
            var prevClip = e.Graphics.Clip;
            e.Graphics.SetClip(clip);
            StudioTheme.DrawAmbientGlow(
                e.Graphics,
                new PointF(Width * 0.85f, Height * 0.25f),
                Math.Max(90f, Width * 0.35f),
                Math.Max(60f, Height * 0.75f),
                Color.FromArgb(StudioTheme.IsDark ? 24 : 18, StudioTheme.Accent));
            e.Graphics.Clip = prevClip;
            e.Graphics.SmoothingMode = prevMode;
        }
    }
}

internal sealed class StudioTextBox : Panel
{
    private readonly TextBox _inner;
    private readonly Label? _placeholderLabel;
    private bool _focused;

    private readonly bool _multiline;

    public StudioTextBox(bool password = false, string placeholder = "", bool multiline = false, bool readOnly = false)
    {
        _multiline = multiline;
        DoubleBuffered = true;
        BackColor = StudioTheme.CardBg;
        Margin = Padding.Empty;
        Padding = multiline ? new Padding(14, 12, 12, 12) : new Padding(12, 9, 12, 8);
        Height = multiline ? 96 : 36;
        SetStyle(ControlStyles.Selectable, !readOnly);
        TabStop = !readOnly;

        _inner = new TextBox
        {
            Dock = DockStyle.Fill,
            BorderStyle = BorderStyle.None,
            BackColor = StudioTheme.InputBg,
            ForeColor = StudioTheme.Ink,
            Font = StudioTheme.Ui(9.3f),
            UseSystemPasswordChar = password,
            PlaceholderText = placeholder,
            Multiline = multiline,
            ReadOnly = readOnly,
            TabStop = false,
            ScrollBars = multiline ? ScrollBars.Vertical : ScrollBars.None
        };
        StudioTheme.ApplyScrollbars(_inner);

        if (!string.IsNullOrEmpty(placeholder))
        {
            _placeholderLabel = new Label
            {
                Text = placeholder,
                ForeColor = StudioTheme.Ink3,
                BackColor = StudioTheme.InputBg,
                Font = StudioTheme.Ui(9.0f),
                AutoSize = false,
                Dock = DockStyle.Fill,
                TextAlign = multiline ? ContentAlignment.TopLeft : ContentAlignment.MiddleLeft,
                Cursor = readOnly ? Cursors.Default : Cursors.IBeam,
                Visible = true
            };
        }

        void SyncState()
        {
            bool showPlaceholder = _placeholderLabel != null && _inner.TextLength == 0 && !_focused;
            if (_placeholderLabel != null)
            {
                _placeholderLabel.Visible = showPlaceholder;
            }
            _inner.Visible = !showPlaceholder;
        }

        void FocusInner()
        {
            if (readOnly) return;
            _focused = true;
            SyncState();
            if (!_inner.Focused)
            {
                _inner.Focus();
            }
            Invalidate();
        }

        _inner.GotFocus += (_, _) => { _focused = true; SyncState(); Invalidate(); };
        _inner.LostFocus += (_, _) => { _focused = false; SyncState(); Invalidate(); };
        _inner.TextChanged += (s, e) => { SyncState(); OnTextChanged(e); };

        Click += (_, _) => FocusInner();
        Enter += (_, _) => FocusInner();
        if (_placeholderLabel != null)
        {
            _placeholderLabel.Click += (_, _) => FocusInner();
            Controls.Add(_placeholderLabel);
        }
        Controls.Add(_inner);
        SyncState();
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    [System.Diagnostics.CodeAnalysis.AllowNull]
    public override string Text
    {
        get => _inner.Text;
        set => _inner.Text = value ?? string.Empty;
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool UseSystemPasswordChar
    {
        get => _inner.UseSystemPasswordChar;
        set => _inner.UseSystemPasswordChar = value;
    }

    public void Clear() => _inner.Clear();

    public override Size GetPreferredSize(Size proposedSize)
    {
        int h = LogicalToDeviceUnits(_multiline ? 96 : 36);
        int w = proposedSize.Width is > 0 and < 50_000 ? proposedSize.Width : Width;
        return new Size(Math.Max(LogicalToDeviceUnits(80), w), _multiline ? Math.Max(Height, h) : h);
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        e.Graphics.Clear(Parent?.BackColor ?? StudioTheme.CardBg);
        float radius = LogicalToDeviceUnits(9);
        if (_focused)
        {
            using var haloPen = new Pen(Color.FromArgb(44, StudioTheme.Accent), 2.5f);
            using var haloPath = StudioTheme.CreateRoundedRect(new RectangleF(1f, 1f, Width - 3f, Height - 3f), radius);
            var prev = e.Graphics.SmoothingMode;
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            e.Graphics.DrawPath(haloPen, haloPath);
            e.Graphics.SmoothingMode = prev;
        }
        Color border = _focused ? StudioTheme.Accent : StudioTheme.Line;
        StudioTheme.DrawRoundedCard(e.Graphics, ClientRectangle, radius, StudioTheme.InputBg, border, _focused ? 1.35f : 1f);
    }
}

internal sealed class StudioDropdown : Control
{
    public sealed class ObjectList : List<object>
    {
        private readonly StudioDropdown _owner;
        internal ObjectList(StudioDropdown owner) => _owner = owner;
        public new void Add(object item) { base.Add(item); _owner.SyncItemAdded(); }
        public new void AddRange(IEnumerable<object> items) { base.AddRange(items); _owner.SyncItemAdded(); }
        public new void Clear() { base.Clear(); _owner._selectedIndex = -1; _owner.Invalidate(); }
    }

    private int _selectedIndex = -1;
    private bool _hovered;
    private bool _menuOpen;
    private readonly ContextMenuStrip _menu;

    public ObjectList Items { get; }
    public event EventHandler? SelectedIndexChanged;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool ThemeIconOnly { get; set; }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int SelectedIndex
    {
        get => _selectedIndex;
        set
        {
            int next = Items.Count == 0 ? -1 : Math.Clamp(value, 0, Items.Count - 1);
            if (_selectedIndex == next) return;
            _selectedIndex = next;
            if (_label is not null) AccessibleName = $"{_label}, {SelectedItem}";
            Invalidate();
            SelectedIndexChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public object? SelectedItem => (_selectedIndex >= 0 && _selectedIndex < Items.Count) ? Items[_selectedIndex] : null;

    private readonly string? _label;

    public StudioDropdown(string? label = null)
    {
        _label = label;
        AccessibleRole = AccessibleRole.ComboBox;
        AccessibleName = label;
        Items = new ObjectList(this);
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.Selectable, true);
        Cursor = Cursors.Hand;
        Margin = Padding.Empty;
        Size = new Size(240, 36);
        Font = StudioTheme.Ui(9.1f);

        _menu = new ContextMenuStrip
        {
            Renderer = new StudioMenuRenderer(),
            ShowImageMargin = false,
            ShowCheckMargin = label is not null,
            Font = StudioTheme.Ui(9.1f),
            BackColor = StudioTheme.CardBg,
            ForeColor = StudioTheme.Ink
        };
        _menu.Closed += (_, _) => { _menuOpen = false; Invalidate(); };
    }

    private void SyncItemAdded()
    {
        if (_selectedIndex < 0 && Items.Count > 0)
        {
            _selectedIndex = 0;
        }
        Invalidate();
    }

    protected override void OnMouseEnter(EventArgs e) { _hovered = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hovered = false; Invalidate(); base.OnMouseLeave(e); }

    protected override void OnClick(EventArgs e)
    {
        base.OnClick(e);
        OpenMenu();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode is Keys.Space or Keys.Enter or Keys.F4)
        {
            OpenMenu();
            e.Handled = true;
        }
        else if (e.KeyCode == Keys.Down && _selectedIndex + 1 < Items.Count)
        {
            SelectedIndex++;
            e.Handled = true;
        }
        else if (e.KeyCode == Keys.Up && _selectedIndex > 0)
        {
            SelectedIndex--;
            e.Handled = true;
        }

        base.OnKeyDown(e);
    }

    internal void RefreshMenuColors()
    {
        _menu.BackColor = StudioTheme.CardBg;
        _menu.ForeColor = StudioTheme.Ink;
        foreach (ToolStripItem item in _menu.Items)
        {
            item.BackColor = StudioTheme.CardBg;
            item.ForeColor = StudioTheme.Ink;
        }
        _menu.Invalidate(true);
    }

    public override Size GetPreferredSize(Size proposedSize)
    {
        if (ThemeIconOnly)
        {
            int sq = LogicalToDeviceUnits(34);
            return new Size(sq, sq);
        }
        int h = LogicalToDeviceUnits(36);
        int w = proposedSize.Width is > 0 and < 50_000 ? proposedSize.Width : Width;
        return new Size(Math.Max(LogicalToDeviceUnits(60), w), h);
    }

    private void OpenMenu()
    {
        if (Items.Count == 0) return;
        int D(int n) => LogicalToDeviceUnits(n);
        int pad = D(4);
        int rowH = D(34);
        int maxTextW = 0;
        var itemFont = StudioTheme.Ui(9.2f);
        foreach (object entry in Items)
        {
            string label = entry?.ToString() ?? string.Empty;
            int tw = TextRenderer.MeasureText(label, itemFont, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPrefix).Width;
            if (tw > maxTextW) maxTextW = tw;
        }

        int menuW = Math.Max(ThemeIconOnly ? D(184) : Math.Max(D(190), Width), maxTextW + D(48));
        int innerW = menuW - pad * 2;

        _menu.AutoSize = false;
        _menu.ShowImageMargin = false;
        _menu.ShowCheckMargin = false;
        _menu.Padding = new Padding(pad);
        _menu.Font = itemFont;
        _menu.BackColor = StudioTheme.CardBg;
        _menu.ForeColor = StudioTheme.Ink;
        _menu.Items.Clear();

        for (int i = 0; i < Items.Count; i++)
        {
            int idx = i;
            string label = Items[i]?.ToString() ?? string.Empty;
            var mi = new ToolStripMenuItem(label)
            {
                AutoSize = false,
                Size = new Size(innerW, rowH),
                Margin = Padding.Empty,
                Padding = Padding.Empty,
                Checked = i == _selectedIndex,
                BackColor = StudioTheme.CardBg,
                ForeColor = i == _selectedIndex ? StudioTheme.Accent : StudioTheme.Ink
            };
            mi.Click += (_, _) => SelectedIndex = idx;
            _menu.Items.Add(mi);
        }

        _menu.Size = new Size(menuW, Items.Count * rowH + pad * 2);
        _menuOpen = true;
        Invalidate();
        _menu.Show(this, new Point(ThemeIconOnly ? Width - menuW : 0, Height + D(3)));
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        int D(int n) => LogicalToDeviceUnits(n);
        e.Graphics.Clear(Parent?.BackColor ?? StudioTheme.CardBg);
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        e.Graphics.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

        float radius = D(9);
        if (_menuOpen || Focused)
        {
            using var haloPen = new Pen(Color.FromArgb(44, StudioTheme.Accent), 2.4f);
            using var haloPath = StudioTheme.CreateRoundedRect(new RectangleF(1f, 1f, Width - 3f, Height - 3f), radius);
            e.Graphics.DrawPath(haloPen, haloPath);
        }

        Color border = (_menuOpen || Focused) ? StudioTheme.Accent : (_hovered ? StudioTheme.LineHover : StudioTheme.Line);
        Color fill = _hovered && !_menuOpen ? StudioTheme.CardTop : StudioTheme.InputBg;
        StudioTheme.DrawRoundedCard(e.Graphics, ClientRectangle, radius, fill, border, _menuOpen ? 1.35f : 1f);

        if (ThemeIconOnly)
        {
            DrawThemeIcon(e.Graphics, ClientRectangle, SelectedIndex, _hovered || _menuOpen ? StudioTheme.AccentHover : StudioTheme.Accent, DeviceDpi / 96f);
            return;
        }

        string display = _label is null ? SelectedItem?.ToString() ?? string.Empty : $"{_label} · {SelectedItem}";
        TextRenderer.DrawText(
            e.Graphics,
            display,
            Font,
            new Rectangle(D(12), 0, Math.Max(20, Width - D(36)), Height),
            StudioTheme.Ink,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

        // Crisp vector chevron down
        int cx = Width - D(18);
        int cy = Height / 2 - D(2);
        int arm = Math.Max(3, D(4));
        using var pen = new Pen(_hovered || _menuOpen ? StudioTheme.Accent : StudioTheme.Ink3, 1.6f)
        {
            StartCap = LineCap.Round,
            EndCap = LineCap.Round
        };
        e.Graphics.DrawLine(pen, cx - arm, cy, cx, cy + arm);
        e.Graphics.DrawLine(pen, cx, cy + arm, cx + arm, cy);
    }

    private static void DrawThemeIcon(Graphics g, Rectangle bounds, int modeIndex, Color color, float scale)
    {
        float s = Math.Max(1f, scale);
        float cx = bounds.Width / 2f;
        float cy = bounds.Height / 2f;
        using var pen = new Pen(color, 1.6f * s) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };

        if (modeIndex == 1)
        {
            // Light mode: geometric sun with 8 evenly spaced rays (~15px span inside 34px tile)
            float coreR = 3.2f * s;
            g.DrawEllipse(pen, cx - coreR, cy - coreR, coreR * 2f, coreR * 2f);
            float innerR = 5.4f * s;
            float outerR = 7.4f * s;
            for (int i = 0; i < 8; i++)
            {
                float angle = i * (MathF.PI / 4f);
                float cos = MathF.Cos(angle);
                float sin = MathF.Sin(angle);
                g.DrawLine(pen, cx + cos * innerR, cy + sin * innerR, cx + cos * outerR, cy + sin * outerR);
            }
            return;
        }

        if (modeIndex == 2)
        {
            // Dark mode: smooth geometric crescent moon (~14px span inside 34px tile)
            float outerR = 6.8f * s;
            using var moonPath = new GraphicsPath();
            moonPath.AddEllipse(cx - outerR, cy - outerR, outerR * 2f, outerR * 2f);
            using var cutPath = new GraphicsPath();
            cutPath.AddEllipse(cx - outerR + 4.4f * s, cy - outerR - 2.6f * s, outerR * 1.85f, outerR * 1.85f);
            using var region = new Region(moonPath);
            region.Exclude(cutPath);
            using var brush = new SolidBrush(color);
            g.FillRegion(brush, region);
            return;
        }

        // System default: contrast half-lit theme circle (~14px diameter inside 34px tile)
        float r = 6.6f * s;
        using (var halfClip = new GraphicsPath())
        {
            halfClip.AddRectangle(new RectangleF(cx - r - 1f, cy - r - 1f, r + 1f, r * 2f + 2f));
            var prev = g.Clip;
            g.SetClip(halfClip, CombineMode.Intersect);
            using var fillBrush = new SolidBrush(color);
            g.FillEllipse(fillBrush, cx - r, cy - r, r * 2f, r * 2f);
            g.Clip = prev;
        }
        g.DrawEllipse(pen, cx - r, cy - r, r * 2f, r * 2f);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _menu.Dispose();
        base.Dispose(disposing);
    }

    internal sealed class StudioMenuRenderer : ToolStripProfessionalRenderer
    {
        public StudioMenuRenderer() : base(new StudioMenuColors()) { }

        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            using (var canvas = new SolidBrush(StudioTheme.CardBg))
            {
                e.Graphics.FillRectangle(canvas, new Rectangle(Point.Empty, e.Item.Size));
            }

            if (e.Item is not ToolStripMenuItem mi) return;

            var prev = e.Graphics.SmoothingMode;
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            var barRect = new RectangleF(1.5f, 1f, Math.Max(4f, e.Item.Width - 4f), Math.Max(4f, e.Item.Height - 3f));

            if (mi.Selected)
            {
                using var path = StudioTheme.CreateRoundedRect(barRect, 6f);
                using var fill = new SolidBrush(StudioTheme.CardSelectedBg);
                using var border = new Pen(StudioTheme.Accent, 1f);
                e.Graphics.FillPath(fill, path);
                e.Graphics.DrawPath(border, path);

                using var accentBar = StudioTheme.CreateRoundedRect(
                    new RectangleF(barRect.Left + 3f, barRect.Top + 6f, 3f, Math.Max(6f, barRect.Height - 12f)), 1.5f);
                using var accentBrush = new SolidBrush(StudioTheme.Accent);
                e.Graphics.FillPath(accentBrush, accentBar);
            }
            else if (mi.Checked)
            {
                using var path = StudioTheme.CreateRoundedRect(barRect, 6f);
                using var fill = new SolidBrush(StudioTheme.AccentSoft);
                using var border = new Pen(Color.FromArgb(72, StudioTheme.Accent), 1f);
                e.Graphics.FillPath(fill, path);
                e.Graphics.DrawPath(border, path);
            }

            e.Graphics.SmoothingMode = prev;
        }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            bool active = e.Item is ToolStripMenuItem { Checked: true };
            Color fg = e.Item.Selected ? StudioTheme.Ink : (active ? StudioTheme.Accent : StudioTheme.Ink);
            var textRect = new Rectangle(14, 0, Math.Max(20, e.Item.Width - 36), e.Item.Height);
            TextRenderer.DrawText(
                e.Graphics,
                e.Text ?? string.Empty,
                active && !e.Item.Selected ? StudioTheme.Ui(9.2f, FontStyle.Bold) : StudioTheme.Ui(9.2f),
                textRect,
                fg,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

            if (active)
            {
                var prev = e.Graphics.SmoothingMode;
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                int rx = e.Item.Width - 20;
                int ry = e.Item.Height / 2;
                using var pen = new Pen(StudioTheme.Accent, 1.8f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
                e.Graphics.DrawLines(pen, [new PointF(rx, ry), new PointF(rx + 3.2f, ry + 3.2f), new PointF(rx + 8.5f, ry - 3f)]);
                e.Graphics.SmoothingMode = prev;
            }
        }

        protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
        {
            // Checkmark is rendered right-aligned inside OnRenderItemText across the full-width bar.
        }

        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
        {
            using var pen = new Pen(StudioTheme.LineHover, 1);
            e.Graphics.DrawRectangle(pen, 0, 0, e.AffectedBounds.Width - 1, e.AffectedBounds.Height - 1);
        }
    }

    private sealed class StudioMenuColors : ProfessionalColorTable
    {
        public override Color ToolStripDropDownBackground => StudioTheme.CardBg;
        public override Color MenuBorder => StudioTheme.LineHover;
        public override Color MenuItemBorder => Color.Transparent;
        public override Color MenuItemSelected => StudioTheme.CardSelectedBg;
        public override Color ImageMarginGradientBegin => StudioTheme.CardBg;
        public override Color ImageMarginGradientMiddle => StudioTheme.CardBg;
        public override Color ImageMarginGradientEnd => StudioTheme.CardBg;
        public override Color CheckBackground => StudioTheme.AccentSoft;
        public override Color CheckSelectedBackground => StudioTheme.AccentSoft;
    }
}

internal abstract class StudioAction : Control
{
    protected StudioAction()
    {
        TabStop = true;
        AccessibleRole = AccessibleRole.PushButton;
    }

    protected override bool ProcessDialogKey(Keys keyData)
    {
        if (keyData == Keys.Enter)
        {
            OnClick(EventArgs.Empty);
            return true;
        }
        return base.ProcessDialogKey(keyData);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Space)
        {
            OnClick(EventArgs.Empty);
            e.SuppressKeyPress = true;
        }
        base.OnKeyDown(e);
    }

    protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); Invalidate(); }
    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

    protected void DrawKeyboardFocus(Graphics g)
    {
        if (Focused && ShowFocusCues)
            ControlPaint.DrawFocusRectangle(g, Rectangle.Inflate(ClientRectangle, -4, -4));
    }
}

internal sealed class StudioLink : StudioAction
{
    private bool _hovered;

    public string Url { get; }

    public StudioLink(string text, string url)
    {
        Text = text;
        Url = url;
        AccessibleRole = AccessibleRole.Link;
        AccessibleName = $"{text} ({url})";
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.Selectable, true);
        Cursor = Cursors.Hand;
        BackColor = StudioTheme.CardBg;
        Font = StudioTheme.Ui(8.5f, FontStyle.Bold);
        Margin = new Padding(0, 0, 8, 4);
        Size = GetPreferredSize(Size.Empty);
    }

    protected override void OnPaintBackground(PaintEventArgs e) { }
    protected override void OnMouseEnter(EventArgs e) { _hovered = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hovered = false; Invalidate(); base.OnMouseLeave(e); }

    public override Size GetPreferredSize(Size proposedSize)
    {
        int D(int n) => LogicalToDeviceUnits(n);
        var flags = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;
        var measured = TextRenderer.MeasureText(Text ?? string.Empty, Font, new Size(int.MaxValue, int.MaxValue), flags);
        return new Size(measured.Width + D(40), D(28));
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        int D(int n) => LogicalToDeviceUnits(n);
        var g = e.Graphics;
        g.Clear(Parent?.BackColor ?? StudioTheme.CardBg);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

        Color fill = _hovered ? StudioTheme.CardSelectedBg : StudioTheme.AccentSoft;
        Color border = _hovered ? StudioTheme.Accent : Color.FromArgb(StudioTheme.IsDark ? 88 : 72, StudioTheme.Accent);
        Color fg = _hovered ? StudioTheme.Ink : StudioTheme.Accent;
        StudioTheme.DrawRoundedCard(g, ClientRectangle, D(7), fill, border, 1f);

        int padL = D(11);
        int iconSize = D(10);
        int textW = Math.Max(16, Width - padL - iconSize - D(14));
        var textFont = _hovered ? StudioTheme.Ui(8.5f, FontStyle.Bold | FontStyle.Underline) : Font;
        TextRenderer.DrawText(
            g,
            Text,
            textFont,
            new Rectangle(padL, 0, textW, Height),
            fg,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);

        // Crisp diagonal external-link arrow
        float ax = Width - D(10) - iconSize * 0.5f;
        float ay = Height / 2f;
        float r = iconSize * 0.36f;
        using var pen = new Pen(fg, Math.Max(1.3f, D(1) * 1.4f)) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        g.DrawLine(pen, ax - r, ay + r, ax + r, ay - r);
        g.DrawLine(pen, ax, ay - r, ax + r, ay - r);
        g.DrawLine(pen, ax + r, ay - r, ax + r, ay);
        DrawKeyboardFocus(g);
    }
}

internal sealed class StudioButton : StudioAction
{
    private bool _hovered;
    private bool _pressed;
    private bool _armed;
    private System.Windows.Forms.Timer? _armTimer;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool Primary { get; set; }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool Danger { get; set; }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool ArmedConfirmation { get; set; }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string ArmedText { get; set; } = "Confirm?";

    public event EventHandler? ConfirmedClick;

    public StudioButton(string text = "", bool primary = false, bool danger = false)
    {
        Text = text;
        Primary = primary;
        Danger = danger;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.Selectable, true);
        BackColor = StudioTheme.CardBg;
        Cursor = Cursors.Hand;
        Margin = Padding.Empty;
        Font = StudioTheme.Ui(9.0f, FontStyle.Bold);
        Size = new Size(126, 36);
    }

    protected override void OnPaintBackground(PaintEventArgs e) { }

    protected override void OnMouseEnter(EventArgs e) { _hovered = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hovered = false; _pressed = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) { _pressed = true; Invalidate(); } base.OnMouseDown(e); }
    protected override void OnMouseUp(MouseEventArgs e) { _pressed = false; Invalidate(); base.OnMouseUp(e); }

    protected override void OnClick(EventArgs e)
    {
        if (!Enabled) return;

        if (ArmedConfirmation)
        {
            if (_armed)
            {
                Disarm();
                ConfirmedClick?.Invoke(this, EventArgs.Empty);
                base.OnClick(e);
                return;
            }

            _armed = true;
            Invalidate();
            _armTimer ??= new System.Windows.Forms.Timer { Interval = 3600 };
            _armTimer.Tick -= OnArmExpired;
            _armTimer.Tick += OnArmExpired;
            _armTimer.Stop();
            _armTimer.Start();
            return;
        }

        base.OnClick(e);
    }

    private void OnArmExpired(object? sender, EventArgs e) => Disarm();

    public void Disarm()
    {
        _armTimer?.Stop();
        if (_armed)
        {
            _armed = false;
            Invalidate();
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (Parent?.BackColor == StudioTheme.SidebarBg)
        {
            StudioTheme.PaintBackdrop(this, e.Graphics, isSidebar: true);
        }
        else if (Parent?.BackColor == StudioTheme.Bg)
        {
            StudioTheme.PaintBackdrop(this, e.Graphics);
        }
        else
        {
            e.Graphics.Clear(Parent?.BackColor ?? StudioTheme.CardBg);
        }

        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        e.Graphics.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

        bool onBanner = Parent is DictationBanner;
        float radius = LogicalToDeviceUnits(8);
        Color fill = !Enabled ? StudioTheme.SubtleSurface : _armed ? StudioTheme.Danger :
            onBanner ? (_hovered ? Color.White : StudioTheme.WaveAccent) :
            Primary ? (_pressed ? StudioTheme.AccentDeep : _hovered ? StudioTheme.AccentHover : StudioTheme.Accent) :
            _hovered ? (Danger ? StudioTheme.DangerSoft : StudioTheme.CardTop) : StudioTheme.CardBg;
        Color ink = !Enabled ? StudioTheme.Ink3 : _armed ? StudioTheme.OnAccent : onBanner ? StudioTheme.PillBg :
            Primary ? StudioTheme.OnAccent : Danger ? StudioTheme.Danger : StudioTheme.Ink;
        Color border = _armed ? StudioTheme.Danger : onBanner ? fill :
            Primary ? (Enabled ? StudioTheme.AccentHover : StudioTheme.Line) :
            _hovered ? (Danger ? StudioTheme.Danger : StudioTheme.LineHover) : StudioTheme.Line;

        if (Primary && Enabled && !_armed && !onBanner && Width > 6 && Height > 6)
        {
            Color topGrad = _pressed ? StudioTheme.AccentDeep : _hovered ? StudioTheme.AccentHover : StudioTheme.AccentHover;
            Color botGrad = _pressed ? StudioTheme.AccentDeep : StudioTheme.AccentDeep;
            var outer = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            using var path = StudioTheme.CreateRoundedRect(outer, radius);
            using var grad = new LinearGradientBrush(outer, topGrad, botGrad, LinearGradientMode.Vertical);
            e.Graphics.FillPath(grad, path);
            using var edgePen = new Pen(border, 1f);
            e.Graphics.DrawPath(edgePen, path);
            using var sheenPen = new Pen(Color.FromArgb(StudioTheme.IsDark ? 65 : 75, 255, 255, 255), 1f);
            e.Graphics.DrawLine(sheenPen, radius, 1.5f, Width - radius - 1f, 1.5f);
        }
        else
        {
            StudioTheme.DrawRoundedCard(e.Graphics, ClientRectangle, radius, fill, border);
        }

        Rectangle caption = ClientRectangle;
        if (onBanner)
        {
            int inset = LogicalToDeviceUnits(12);
            var iconBox = new Rectangle(inset, 0, LogicalToDeviceUnits(20), Height);
            TextRenderer.DrawText(e.Graphics, "\uE720", StudioTheme.Symbol(12), iconBox, ink,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            caption.X += iconBox.Width;
            caption.Width -= iconBox.Width;
        }
        TextRenderer.DrawText(e.Graphics, _armed ? ArmedText : Text, Font, caption, ink,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        DrawKeyboardFocus(e.Graphics);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _armTimer?.Stop();
            _armTimer?.Dispose();
        }

        base.Dispose(disposing);
    }
}

internal sealed class StudioSwitchRow : Control
{
    private bool _checked;
    private bool _hovered;
    private string? _measuredTitle;
    private string? _measuredSub;
    private readonly (int TextW, Size TitleSize, Size SubSize)[] _measureCache = new (int, Size, Size)[4];
    private int _measureCount;
    private int _measureNext;
    private Size _titleSize;
    private Size _subSize;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool Checked
    {
        get => _checked;
        set
        {
            if (_checked == value) return;
            _checked = value;
            Invalidate();
            CheckedChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string Subtitle { get; set; } = string.Empty;
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool ShowTopDivider { get; set; }
    public event EventHandler? CheckedChanged;

    public StudioSwitchRow(string title, string subtitle = "")
    {
        Text = title;
        Subtitle = subtitle;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.Selectable, true);
        AutoSize = true;
        Cursor = Cursors.Hand;
        Dock = DockStyle.Fill;
        Padding = new Padding(0, 9, 0, 9);
        Margin = new Padding(0, 1, 0, 1);
    }

    private void EnsureMeasured(int textW, Font titleFont, Font subFont)
    {
        string title = Text ?? string.Empty;
        string sub = Subtitle ?? string.Empty;
        if (!string.Equals(_measuredTitle, title, StringComparison.Ordinal) || !string.Equals(_measuredSub, sub, StringComparison.Ordinal))
        {
            _measuredTitle = title;
            _measuredSub = sub;
            _measureCount = 0;
            _measureNext = 0;
        }
        else
        {
            for (int i = 0; i < _measureCount; i++)
            {
                if (_measureCache[i].TextW == textW)
                {
                    _titleSize = _measureCache[i].TitleSize;
                    _subSize = _measureCache[i].SubSize;
                    return;
                }
            }
        }

        _titleSize = TextRenderer.MeasureText(title, titleFont, new Size(textW, int.MaxValue), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
        _subSize = string.IsNullOrEmpty(sub)
            ? Size.Empty
            : TextRenderer.MeasureText(sub, subFont, new Size(textW, int.MaxValue), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
        _measureCache[_measureNext] = (textW, _titleSize, _subSize);
        _measureNext = (_measureNext + 1) & 3;
        if (_measureCount < 4) _measureCount++;
    }

    public override Size GetPreferredSize(Size proposedSize)
    {
        int D(int n) => LogicalToDeviceUnits(n);
        int width = proposedSize.Width is > 120 and < 50_000
            ? proposedSize.Width
            : (Parent?.ClientSize.Width is > 120 ? Parent.ClientSize.Width - Parent.Padding.Horizontal : D(580));

        int textW = Math.Max(D(200), width - D(68));
        var titleFont = StudioTheme.Ui(9.2f, FontStyle.Bold);
        var subFont = StudioTheme.Ui(8.4f);
        EnsureMeasured(textW, titleFont, subFont);

        int totalH = _titleSize.Height + Padding.Vertical + D(4) + (ShowTopDivider ? D(2) : 0);
        if (!string.IsNullOrEmpty(Subtitle))
        {
            totalH += _subSize.Height + D(4);
        }

        return new Size(width, Math.Max(D(40), totalH));
    }

    protected override void OnMouseEnter(EventArgs e) { _hovered = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hovered = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnClick(EventArgs e) { Checked = !Checked; base.OnClick(e); }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode is Keys.Space or Keys.Enter)
        {
            Checked = !Checked;
            e.Handled = true;
        }

        base.OnKeyDown(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        int D(int n) => LogicalToDeviceUnits(n);
        e.Graphics.Clear(Parent?.BackColor ?? StudioTheme.CardBg);
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        e.Graphics.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

        if (ShowTopDivider)
        {
            using var divPen = new Pen(Color.FromArgb(145, StudioTheme.Line), 1f);
            e.Graphics.DrawLine(divPen, 0, 0, Width, 0);
        }

        int swW = D(42);
        int swH = D(22);
        int swX = Width - swW - D(2);
        int topOffset = ShowTopDivider ? D(2) : 0;
        int swY = topOffset + (Height - topOffset - swH) / 2;
        int textW = Math.Max(D(100), swX - D(18));

        var titleFont = StudioTheme.Ui(9.2f, FontStyle.Bold);
        var subFont = StudioTheme.Ui(8.4f);
        EnsureMeasured(textW, titleFont, subFont);

        if (string.IsNullOrEmpty(Subtitle))
        {
            TextRenderer.DrawText(
                e.Graphics,
                Text,
                titleFont,
                new Rectangle(0, topOffset, textW, Height - topOffset),
                StudioTheme.Ink,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
        }
        else
        {
            int contentH = _titleSize.Height + D(2) + _subSize.Height;
            int y0 = topOffset + Math.Max(D(2), (Height - topOffset - contentH) / 2);

            TextRenderer.DrawText(
                e.Graphics,
                Text,
                titleFont,
                new Rectangle(0, y0, textW, _titleSize.Height + D(2)),
                StudioTheme.Ink,
                TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);

            TextRenderer.DrawText(
                e.Graphics,
                Subtitle,
                subFont,
                new Rectangle(0, y0 + _titleSize.Height + D(2), textW, _subSize.Height + D(2)),
                StudioTheme.Ink3,
                TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
        }

        if (Checked)
        {
            using var halo = new Pen(Color.FromArgb(46, StudioTheme.Accent), 2.5f);
            using var haloPath = StudioTheme.CreateRoundedRect(new RectangleF(swX - 1f, swY - 1f, swW + 2f, swH + 2f), swH / 2f + 1f);
            e.Graphics.DrawPath(halo, haloPath);
        }

        Color fill = Checked ? StudioTheme.Accent : StudioTheme.TrackOff;
        Color border = Checked ? StudioTheme.AccentHover : (_hovered ? StudioTheme.LineHover : StudioTheme.Line);
        StudioTheme.DrawRoundedCard(e.Graphics, new Rectangle(swX, swY, swW, swH), swH / 2f, fill, border, 1f);

        int knobSize = D(15);
        int inset = D(3);
        int knobX = Checked ? swX + swW - knobSize - inset - 1 : swX + inset;
        int knobY = swY + (swH - knobSize) / 2;
        if (Checked)
        {
            using var glow = new SolidBrush(Color.FromArgb(48, 255, 255, 255));
            e.Graphics.FillEllipse(glow, knobX - D(2), knobY - D(2), knobSize + D(4), knobSize + D(4));
        }
        using var knobBrush = new SolidBrush(Checked ? StudioTheme.OnAccent : StudioTheme.Ink2);
        e.Graphics.FillEllipse(knobBrush, knobX, knobY, knobSize, knobSize);
    }
}

internal enum NavIconKind { Home, Voice, Style, Keys, Dictionary, History }

internal sealed class StudioNavItem : StudioAction
{
    private readonly NavIconKind _icon;
    private bool _active;
    private bool _hovered;
    private bool _alertDot;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool Active
    {
        get => _active;
        set { if (_active != value) { _active = value; Invalidate(); } }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool AlertDot
    {
        get => _alertDot;
        set { if (_alertDot != value) { _alertDot = value; Invalidate(); } }
    }

    public StudioNavItem(string text, NavIconKind icon)
    {
        Text = text;
        _icon = icon;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
        Cursor = Cursors.Hand;
        Size = new Size(184, 38);
    }

    protected override void OnMouseEnter(EventArgs e) { _hovered = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hovered = false; Invalidate(); base.OnMouseLeave(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        int D(int n) => LogicalToDeviceUnits(n);
        StudioTheme.PaintBackdrop(this, e.Graphics, isSidebar: true);
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        e.Graphics.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

        float radius = D(9);
        if (_active)
        {
            StudioTheme.DrawRoundedCard(e.Graphics, ClientRectangle, radius, StudioTheme.AccentSoft, Color.FromArgb(95, StudioTheme.Accent), 1f);
            int barW = Math.Max(3, D(3));
            int barH = Math.Max(14, Height - D(16));
            using var barPath = StudioTheme.CreateRoundedRect(new RectangleF(D(5), (Height - barH) / 2f, barW, barH), barW / 2f);
            using var barBrush = new SolidBrush(StudioTheme.Accent);
            e.Graphics.FillPath(barBrush, barPath);
        }
        else if (_hovered)
        {
            StudioTheme.DrawRoundedCard(
                e.Graphics,
                ClientRectangle,
                radius,
                Color.FromArgb(StudioTheme.IsDark ? 175 : 210, StudioTheme.SubtleSurface),
                StudioTheme.Line,
                1f);
        }

        Color fg = _active ? StudioTheme.Ink : (_hovered ? StudioTheme.Ink : StudioTheme.Ink2);
        Color iconColor = _active ? StudioTheme.Accent : (_hovered ? StudioTheme.Ink : StudioTheme.Ink2);
        int iconSize = D(15);
        DrawVectorIcon(e.Graphics, _icon, new Rectangle(D(15), (Height - iconSize) / 2, iconSize, iconSize), iconColor);

        var font = StudioTheme.Ui(9.3f, _active ? FontStyle.Bold : FontStyle.Regular);
        int textLeft = D(38);
        TextRenderer.DrawText(
            e.Graphics,
            Text,
            font,
            new Rectangle(textLeft, 0, Math.Max(20, Width - textLeft - D(18)), Height),
            fg,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

        DrawKeyboardFocus(e.Graphics);
        if (_alertDot)
        {
            int dot = D(7);
            using var glowBrush = new SolidBrush(Color.FromArgb(65, StudioTheme.Accent));
            e.Graphics.FillEllipse(glowBrush, Width - D(18), (Height - dot) / 2 - D(2), dot + D(4), dot + D(4));
            using var dotBrush = new SolidBrush(StudioTheme.Accent);
            e.Graphics.FillEllipse(dotBrush, Width - D(16), (Height - dot) / 2, dot, dot);
        }
    }

    private static void DrawVectorIcon(Graphics g, NavIconKind kind, Rectangle r, Color color)
    {
        using var pen = new Pen(color, 1.5f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        float x = r.X;
        float y = r.Y;
        float w = r.Width;
        float h = r.Height;

        switch (kind)
        {
            case NavIconKind.Home:
                g.DrawLines(pen, [new PointF(x + 1, y + h * 0.48f), new PointF(x + w * 0.5f, y + 1), new PointF(x + w - 1, y + h * 0.48f)]);
                g.DrawLines(pen, [new PointF(x + 3, y + h * 0.45f), new PointF(x + 3, y + h - 1), new PointF(x + w - 3, y + h - 1), new PointF(x + w - 3, y + h * 0.45f)]);
                break;
            case NavIconKind.Voice:
                g.DrawLine(pen, x + 2, y + h * 0.40f, x + 2, y + h * 0.65f);
                g.DrawLine(pen, x + w * 0.36f, y + 2, x + w * 0.36f, y + h - 2);
                g.DrawLine(pen, x + w * 0.68f, y + h * 0.25f, x + w * 0.68f, y + h * 0.78f);
                g.DrawLine(pen, x + w - 1, y + h * 0.42f, x + w - 1, y + h * 0.62f);
                break;
            case NavIconKind.Style:
                g.DrawLine(pen, x + 2, y + h - 2, x + w - 2, y + 2);
                g.DrawLine(pen, x + w * 0.65f, y + 2, x + w - 2, y + 2);
                g.DrawLine(pen, x + w - 2, y + 2, x + w - 2, y + h * 0.35f);
                break;
            case NavIconKind.Keys:
                g.DrawRectangle(pen, x + 1, y + 3, w - 2, h - 6);
                g.DrawLine(pen, x + 4, y + h * 0.68f, x + w - 4, y + h * 0.68f);
                break;
            case NavIconKind.Dictionary:
                g.DrawRectangle(pen, x + 2, y + 1, w - 4, h - 2);
                g.DrawLine(pen, x + 5, y + 5, x + w - 4, y + 5);
                g.DrawLine(pen, x + 5, y + 9, x + w - 5, y + 9);
                break;
            case NavIconKind.History:
                g.DrawEllipse(pen, x + 1, y + 1, w - 2, h - 2);
                g.DrawLines(pen, [new PointF(x + w * 0.5f, y + 4), new PointF(x + w * 0.5f, y + h * 0.54f), new PointF(x + w * 0.72f, y + h * 0.68f)]);
                break;
        }
    }
}

internal sealed class StudioModeCard : StudioAction
{
    private bool _selected;
    private bool _hovered;
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool Selected
    {
        get => _selected;
        set { if (_selected != value) { _selected = value; Invalidate(); } }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string Subtitle { get; set; } = string.Empty;
    private readonly bool _cloud;

    public StudioModeCard(string title, string subtitle, bool cloud)
    {
        Text = title;
        Subtitle = subtitle;
        _cloud = cloud;
        DoubleBuffered = true;
        Cursor = Cursors.Hand;
        Dock = DockStyle.Fill;
        Height = 92;
        AccessibleDescription = subtitle;
    }

    protected override void OnMouseEnter(EventArgs e) { _hovered = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hovered = false; Invalidate(); base.OnMouseLeave(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        int D(int n) => LogicalToDeviceUnits(n);
        var g = e.Graphics;
        StudioTheme.PaintBackdrop(this, g);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

        float radius = D(13);
        Color edge = _selected ? StudioTheme.Accent : _hovered ? StudioTheme.LineHover : StudioTheme.Line;
        Color fill = _selected ? StudioTheme.CardSelectedBg : _hovered ? StudioTheme.CardTop : StudioTheme.CardBg;
        StudioTheme.DrawRoundedCard(g, ClientRectangle, radius, fill, edge, _selected ? 1.4f : 1f);

        if (_selected && Width > 10 && Height > 10)
        {
            using var clip = StudioTheme.CreateRoundedRect(new RectangleF(1f, 1f, Width - 2f, Height - 2f), Math.Max(2f, radius - 1f));
            var prevClip = g.Clip;
            g.SetClip(clip);
            StudioTheme.DrawAmbientGlow(
                g,
                new PointF(Width * 0.85f, Height * 0.22f),
                Math.Max(70f, Width * 0.42f),
                Math.Max(50f, Height * 0.65f),
                Color.FromArgb(StudioTheme.IsDark ? 36 : 24, StudioTheme.Accent));
            g.Clip = prevClip;
        }

        var iconBox = new Rectangle(D(16), D(15), D(32), D(32));
        StudioTheme.DrawRoundedCard(g, iconBox, D(8), _selected ? StudioTheme.AccentSoft : StudioTheme.SubtleSurface,
            _selected ? Color.FromArgb(80, StudioTheme.Accent) : Color.Transparent);
        TextRenderer.DrawText(g, _cloud ? "\uE753" : "\uE7F4", StudioTheme.Symbol(13), iconBox,
            _selected ? StudioTheme.Accent : StudioTheme.AccentDeep, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);

        var flag = TextFormatFlags.Left | TextFormatFlags.NoPrefix | TextFormatFlags.VerticalCenter;
        TextRenderer.DrawText(g, Text, StudioTheme.Display(11.6f), new Rectangle(D(56), D(15), Math.Max(40, Width - D(96)), D(32)),
            StudioTheme.Ink, flag | TextFormatFlags.EndEllipsis);
        TextRenderer.DrawText(g, Subtitle, StudioTheme.Ui(8.9f), new Rectangle(D(16), D(52), Math.Max(40, Width - D(32)), Math.Max(D(24), Height - D(60))),
            StudioTheme.Ink2, TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);

        var radio = new Rectangle(Width - D(30), D(24), D(15), D(15));
        using var pen = new Pen(_selected ? StudioTheme.Accent : edge, 1.5f);
        g.DrawEllipse(pen, radio);
        if (_selected)
        {
            using var brush = new SolidBrush(StudioTheme.Accent);
            radio.Inflate(-D(3), -D(3));
            g.FillEllipse(brush, radio);
        }
        DrawKeyboardFocus(g);
    }
}

internal sealed class StudioMeterBar : Control
{
    private float _value;
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool ShowPercent { get; set; }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public float Value
    {
        get => _value;
        set
        {
            float clamped = Math.Clamp(value, 0f, 1f);
            if (Math.Abs(_value - clamped) > 0.005f)
            {
                _value = clamped;
                Invalidate();
            }
        }
    }

    public StudioMeterBar()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
        Size = new Size(190, 18);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        int D(int n) => LogicalToDeviceUnits(n);
        e.Graphics.Clear(Parent?.BackColor ?? StudioTheme.CardBg);
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;

        int labelW = ShowPercent ? D(44) : 0;
        int barW = Math.Max(D(40), Width - labelW);
        int barH = D(8);
        int y = (Height - barH) / 2;

        using (var track = StudioTheme.CreateRoundedRect(new RectangleF(0, y, barW, barH), barH / 2f))
        using (var trackBrush = new SolidBrush(StudioTheme.MeterTrack))
        {
            e.Graphics.FillPath(trackBrush, track);
        }

        float fillW = Math.Max(0f, barW * _value);
        if (fillW >= 3f)
        {
            using var fill = StudioTheme.CreateRoundedRect(new RectangleF(0, y, fillW, barH), barH / 2f);
            using var brush = new LinearGradientBrush(
                new RectangleF(0, y, Math.Max(4f, fillW), barH),
                StudioTheme.AccentDeep,
                StudioTheme.AccentCyan,
                LinearGradientMode.Horizontal);
            e.Graphics.FillPath(brush, fill);
        }

        if (ShowPercent)
        {
            TextRenderer.DrawText(
                e.Graphics,
                $"{(int)Math.Round(_value * 100)}%",
                StudioTheme.Mono(8.2f, FontStyle.Bold),
                new Rectangle(barW + D(6), 0, Math.Max(10, labelW - D(6)), Height),
                StudioTheme.AccentCyan,
                TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        }
    }
}

internal sealed class StudioBrandMark : Control
{
    private readonly System.Windows.Forms.Timer _animTimer;
    private float _angle;
    private float _voice;
    private MarkMode _mode = MarkMode.Ready;

    public enum MarkMode { Ready, Listening, Processing, Alert }

    public StudioBrandMark()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
        Size = new Size(46, 46);
        _animTimer = new System.Windows.Forms.Timer { Interval = 36 };
        _animTimer.Tick += (_, _) =>
        {
            _angle = (_angle + (_mode == MarkMode.Processing ? 6.5f : 3.2f)) % 360f;
            _voice *= 0.84f;
            Invalidate();
        };
    }

    public void SetState(MarkMode mode, float voice = 0f)
    {
        bool active = mode is MarkMode.Listening or MarkMode.Processing;
        if (_mode == mode && (!active || voice <= _voice))
        {
            return;
        }

        _mode = mode;
        if (voice > _voice) _voice = voice;

        if (active && !_animTimer.Enabled)
        {
            _animTimer.Start();
        }
        else if (!active && _animTimer.Enabled)
        {
            _animTimer.Stop();
            _voice = 0;
        }

        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (Parent?.BackColor == StudioTheme.SidebarBg)
        {
            StudioTheme.PaintBackdrop(this, e.Graphics, isSidebar: true);
        }
        else
        {
            e.Graphics.Clear(Parent?.BackColor ?? StudioTheme.SidebarBg);
        }
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;

        var g = e.Graphics;
        int size = Math.Min(Width, Height);
        var tile = new Rectangle(0, 0, size, size);
        StudioTheme.DrawRoundedCard(g, tile, size * 0.27f, StudioTheme.PillBg, Color.FromArgb(115, StudioTheme.WaveAccent), 1f);
        using (var clip = StudioTheme.CreateRoundedRect(new RectangleF(1f, 1f, size - 2f, size - 2f), Math.Max(2f, size * 0.27f - 1f)))
        {
            var prevClip = g.Clip;
            g.SetClip(clip);
            StudioTheme.DrawAmbientGlow(g, new PointF(size * 0.5f, size * 0.25f), size * 0.55f, size * 0.55f,
                Color.FromArgb(60, StudioTheme.WaveAccent));
            g.Clip = prevClip;
        }
        bool live = _mode is MarkMode.Listening or MarkMode.Processing;
        float[] bars = [0.20f, 0.42f, 0.65f, 0.36f, 0.22f];
        for (int i = 0; i < bars.Length; i++)
        {
            float h = size * bars[i] * (live ? 0.8f + 0.2f * MathF.Sin(_angle * 0.08f + i) + _voice * 0.3f : 1);
            DrawWaveBar(g, size * (0.17f + i * 0.143f), (size - h) / 2, size * 0.09f, h, StudioTheme.WaveAccent);
        }
    }

    private static void DrawWaveBar(Graphics g, float x, float y, float w, float h, Color color)
    {
        using var path = StudioTheme.CreateRoundedRect(new RectangleF(x, y, w, h), w / 2f);
        using var brush = new SolidBrush(color);
        g.FillPath(brush, path);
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
