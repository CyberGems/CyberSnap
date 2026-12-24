using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Windows.Forms;
using CyberSnap.Capture;
using CyberSnap.Helpers;
using CyberSnap.Services;
using CyberSnap.UI.Controls;

namespace CyberSnap.UI.Editor;

internal abstract class EditorButtonBase : Button
{
    protected bool _hover;
    protected bool _pressed;
    private bool _selected;
    private string _iconId = "";
    private bool _hoverOverride;
    private bool _pressedOverride;

    protected EditorButtonBase()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.UserPaint |
                 ControlStyles.StandardClick |
                 ControlStyles.StandardDoubleClick |
                 ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.ResizeRedraw, true);
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        BackColor = Color.Transparent;
        ForeColor = EditorColors.TextPrimary;
        Cursor = Cursors.Hand;
        EditorFonts.Bind(this, dpi => EditorFonts.Chrome(8.5f, FontStyle.Bold, dpi));
        TabStop = true;
    }

    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string IconId
    {
        get => _iconId;
        set
        {
            if (_iconId == value) return;
            _iconId = value;
            Invalidate();
        }
    }

    protected bool IsSelected
    {
        get => _selected;
        set
        {
            if (_selected == value) return;
            _selected = value;
            Invalidate();
        }
    }

    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool HoverOverride
    {
        get => _hoverOverride;
        set
        {
            if (_hoverOverride == value) return;
            _hoverOverride = value;
            Invalidate();
        }
    }

    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool PressedOverride
    {
        get => _pressedOverride;
        set
        {
            if (_pressedOverride == value) return;
            _pressedOverride = value;
            Invalidate();
        }
    }

    protected bool IsHoverActive => _hover || _hoverOverride;
    protected bool IsPressedActive => _pressed || _pressedOverride;

    protected virtual bool UsePrimaryFill => false;

    protected virtual Color DefaultTransparentBackColor => EditorColors.BgSecondary;

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var parentBackColor = Parent?.BackColor ?? EditorColors.BgSecondary;
        g.Clear(parentBackColor == Color.Transparent ? DefaultTransparentBackColor : parentBackColor);

        var rect = new Rectangle(0, 0, Width - 1, Height - 1);
        if (rect.Width <= 0 || rect.Height <= 0) return;

        bool active = Enabled && (IsSelected || UsePrimaryFill || IsHoverActive || IsPressedActive);
        var fill = ResolveFill(active);
        var border = ResolveBorder(active);
        var content = ResolveContent(active);

        using (var path = EditorPaint.RoundedRect(rect, 8))
        using (var brush = new SolidBrush(fill))
        using (var pen = new Pen(border, active ? 1.4f : 1f))
        {
            g.FillPath(brush, path);
            g.DrawPath(pen, path);
        }

        // No accent side-strip here: the button's own border + content tint already mark it active.
        // Drawing an extra bar snapped at x=5 made the chrome feel noisy for little signal.

        PaintContent(g, rect, content, active);
    }

    protected abstract void PaintContent(Graphics g, Rectangle rect, Color contentColor, bool active);

    protected override void OnMouseEnter(EventArgs e)
    {
        _hover = true;
        Invalidate();
        base.OnMouseEnter(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        _hover = false;
        _pressed = false;
        Invalidate();
        base.OnMouseLeave(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left)
        {
            _pressed = true;
            Invalidate();
        }
        base.OnMouseDown(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        _pressed = false;
        Invalidate();
        base.OnMouseUp(e);
    }

    protected override void OnEnabledChanged(EventArgs e)
    {
        base.OnEnabledChanged(e);
        Cursor = Enabled ? Cursors.Hand : Cursors.Default;
        Invalidate();
    }

    protected virtual Color ResolveFill(bool active)
    {
        if (!Enabled)
            return EditorColors.BgDisabled;
        if (UsePrimaryFill)
            return IsPressedActive ? EditorColors.AccentPressed : EditorColors.Accent;
        if (IsSelected)
            return IsPressedActive
                ? Color.FromArgb(42, EditorColors.Accent.R, EditorColors.Accent.G, EditorColors.Accent.B)
                : Color.FromArgb(30, EditorColors.Accent.R, EditorColors.Accent.G, EditorColors.Accent.B);
        if (IsPressedActive)
            return EditorColors.BgPressed;
        if (IsHoverActive)
            return EditorColors.BgHover;
        return IdleFill;
    }

    // Background fill in the resting state (enabled, not selected/hover/pressed).
    // Exposed as virtual so individual button kinds can override just their idle look.
    protected virtual Color IdleFill =>
        ResolveEffectiveParentBackColor() == EditorColors.TitleBar
            ? Color.FromArgb(18, EditorColors.Accent.R, EditorColors.Accent.G, EditorColors.Accent.B)
            : EditorColors.BgCard;

    private Color ResolveEffectiveParentBackColor()
    {
        var parentBackColor = Parent?.BackColor ?? EditorColors.BgSecondary;
        return parentBackColor == Color.Transparent ? DefaultTransparentBackColor : parentBackColor;
    }

    protected virtual Color ResolveBorder(bool active)
    {
        if (!Enabled)
            return EditorColors.BorderDisabled;
        if (active || IsHoverActive)
            return Color.FromArgb(150, EditorColors.Accent.R, EditorColors.Accent.G, EditorColors.Accent.B);
        return EditorColors.ButtonBorder;
    }

    protected virtual Color ResolveContent(bool active)
    {
        if (!Enabled)
            return EditorColors.TextDisabled;
        if (UsePrimaryFill)
            return EditorColors.AccentForeground;
        if (active || IsHoverActive)
            return EditorColors.Accent;
        return EditorColors.TextPrimary;
    }
}

internal sealed class EditorTitleButton : Button
{
    private bool _pointerFocus;
    private bool _handlingMouseUp;

    protected override bool ShowFocusCues => !_pointerFocus && base.ShowFocusCues;

    public override void NotifyDefault(bool value) => base.NotifyDefault(false);

    protected override void WndProc(ref Message m)
    {
        if (m.Msg is 0x0201 or 0x0203) // WM_LBUTTONDOWN / WM_LBUTTONDBLCLK
        {
            _pointerFocus = true;
            Invalidate();
        }
        if (m.Msg != 0x0202) // WM_LBUTTONUP
        {
            base.WndProc(ref m);
            return;
        }

        _handlingMouseUp = true;
        try { base.WndProc(ref m); }
        finally { _handlingMouseUp = false; }
    }

    protected override void OnClick(EventArgs e)
    {
        // The mouse has its own handler so keyboard and automation clicks remain immediate.
        if (!_handlingMouseUp)
            base.OnClick(e);
    }

    protected override void OnLostFocus(EventArgs e)
    {
        _pointerFocus = false;
        base.OnLostFocus(e);
    }
}

internal sealed class EditorToolButton : EditorButtonBase
{
    private int _lastClickTick;
    private Point _lastClickLocation;

    public EditorToolButton()
    {
        EditorFonts.Bind(this, dpi => EditorFonts.Chrome(7.5f, FontStyle.Bold, dpi));
    }

    /// <summary>Invoked on double-click (WinForms DoubleClick is unreliable on UserPaint buttons).</summary>
    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Action? DoubleClickAction { get; set; }

    // Slightly-elevated graphite resting fill so the tool buttons lift off the darker
    // panel instead of blending into it, and read well against their accent borders.
    protected override Color IdleFill => EditorColors.IsDark ? Color.Transparent : EditorColors.BgCard;

    protected override Color ResolveBorder(bool active)
        => Enabled && IsSelected ? base.ResolveBorder(active) : Color.Transparent;

    protected override Color ResolveFill(bool active)
        => Enabled && !IsSelected && (IsPressedActive || IsHoverActive)
            ? Color.FromArgb(IsPressedActive ? 36 : 20, EditorColors.Accent)
            : base.ResolveFill(active);

    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool Checked
    {
        get => IsSelected;
        set => IsSelected = value;
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left && DoubleClickAction is not null)
        {
            int now = Environment.TickCount;
            var slop = SystemInformation.DoubleClickSize;
            bool isDoubleClick = e.Clicks >= 2
                || (_lastClickTick != 0
                    && unchecked(now - _lastClickTick) <= SystemInformation.DoubleClickTime
                    && Math.Abs(e.Location.X - _lastClickLocation.X) <= slop.Width
                    && Math.Abs(e.Location.Y - _lastClickLocation.Y) <= slop.Height);

            _lastClickTick = now;
            _lastClickLocation = e.Location;

            if (isDoubleClick)
                DoubleClickAction();
        }

        base.OnMouseDown(e);
    }

    protected override void PaintContent(Graphics g, Rectangle rect, Color contentColor, bool active)
    {
        int textHeight = Font.Height;
        int textGap = EditorChromeMetrics.Pixels(1, DeviceDpi);
        int inset = EditorChromeMetrics.Pixels(2, DeviceDpi);
        int iconSize = Math.Clamp(rect.Height - textHeight - textGap - 2 * inset,
            1, EditorChromeMetrics.Pixels(32, DeviceDpi));
        int iconTop = Math.Max(inset, (rect.Height - iconSize - textGap - textHeight) / 2);

        var iconRect = new RectangleF(
            rect.Left + (rect.Width - iconSize) / 2f,
            rect.Top + iconTop,
            iconSize,
            iconSize);
        StreamlineIcons.DrawIcon(g, IconId, iconRect, contentColor, 0f, active: false);

        int textTop = rect.Top + iconTop + iconSize + textGap;
        var textRect = new Rectangle(rect.Left + 2, textTop, rect.Width - 4, textHeight);
        TextRenderer.DrawText(
            g,
            Text,
            Font,
            textRect,
            contentColor,
            TextFormatFlags.HorizontalCenter |
            TextFormatFlags.Top |
            TextFormatFlags.NoPadding |
            TextFormatFlags.EndEllipsis |
            TextFormatFlags.NoPrefix);
    }
}


internal sealed class EditorCommandButton : Button
{
    internal const int DesignHeight = 54;
    private bool _hover;
    private bool _pressed;
    private bool _primary;
    private string _iconId = "";

    private bool _hoverOverride;
    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool HoverOverride
    {
        get => _hoverOverride;
        set
        {
            if (_hoverOverride == value) return;
            _hoverOverride = value;
            Invalidate();
        }
    }

    private bool _pressedOverride;
    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool PressedOverride
    {
        get => _pressedOverride;
        set
        {
            if (_pressedOverride == value) return;
            _pressedOverride = value;
            Invalidate();
        }
    }

    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool RoundLeftOnly { get; set; }

    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool RoundRightOnly { get; set; }

    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool Primary
    {
        get => _primary;
        set
        {
            if (_primary == value) return;
            _primary = value;
            Invalidate();
        }
    }

    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string IconId
    {
        get => _iconId;
        set
        {
            if (_iconId == value) return;
            _iconId = value;
            Invalidate();
        }
    }

    public EditorCommandButton()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.UserPaint |
                 ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.ResizeRedraw |
                 ControlStyles.Selectable, true);
        // Rapid undo/redo clicks must not synthesize DoubleClick; when the last step
        // disables the button, a leftover DBLCLK on the parent bar would maximize the window.
        SetStyle(ControlStyles.StandardDoubleClick, false);
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        BackColor = Color.Transparent;
        Cursor = Cursors.Hand;
        EditorFonts.Bind(this, dpi => EditorFonts.Chrome(7.5f, FontStyle.Bold, dpi));
        TabStop = true;
    }

    public void RecalculateWidth()
    {
        if (string.IsNullOrEmpty(Text)) return;
        try
        {
            using var g = CreateGraphics();
            var size = TextRenderer.MeasureText(g, Text, Font);
            Width = Math.Max(EditorChromeMetrics.Pixels(64, DeviceDpi),
                size.Width + EditorChromeMetrics.Pixels(14, DeviceDpi));
            Height = Math.Max(EditorChromeMetrics.Pixels(DesignHeight, DeviceDpi),
                CaptionTop + size.Height + EditorChromeMetrics.Pixels(2, DeviceDpi) + 1);
        }
        catch { }
    }

    protected override void OnTextChanged(EventArgs e)
    {
        base.OnTextChanged(e);
        RecalculateWidth();
    }

    private int CaptionTop => EditorChromeMetrics.Pixels(32, DeviceDpi);

    internal Rectangle CaptionBounds => new(2, CaptionTop, Width - 5, Math.Max(1, Height - 1 - CaptionTop));

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

        var parentBackColor = Parent?.BackColor ?? EditorColors.TitleBar;
        if (parentBackColor == Color.Transparent)
        {
            Control? p = Parent;
            while (p != null && p.BackColor == Color.Transparent)
            {
                p = p.Parent;
            }
            if (p != null)
            {
                parentBackColor = p.BackColor;
            }
        }
        if (parentBackColor == Color.Transparent)
        {
            parentBackColor = EditorColors.TitleBar;
        }
        g.Clear(parentBackColor);

        var rect = new Rectangle(0, 0, Width - 1, Height - 1);
        if (rect.Width <= 0 || rect.Height <= 0) return;

        Color fill = Color.Transparent;
        Color contentColor = Enabled ? EditorColors.TextPrimary : EditorColors.TextDisabled;

        bool activeHover = _hover || _hoverOverride;
        bool activePressed = _pressed || _pressedOverride;

        if (Enabled)
        {
            if (activePressed)
            {
                fill = Color.FromArgb(36, EditorColors.Accent);
                contentColor = EditorColors.Accent;
            }
            else if (activeHover)
            {
                fill = Color.FromArgb(20, EditorColors.Accent);
                contentColor = EditorColors.Accent;
            }
            else if (Primary)
            {
                contentColor = EditorColors.Accent;
            }
        }

        if (fill != Color.Transparent)
        {
            bool roundLeft = !RoundRightOnly;
            bool roundRight = !RoundLeftOnly;
            using (var path = EditorPaint.RoundedRect(rect, 6, roundLeft, roundRight))
            using (var brush = new SolidBrush(fill))
            {
                g.FillPath(brush, path);
            }

            // Draw a subtle vertical separator line on the right edge of the left button
            if (RoundLeftOnly)
            {
                Color sepColor = EditorColors.IsDark ? Color.FromArgb(40, EditorColors.Accent) : Color.FromArgb(30, EditorColors.Accent);
                using (var pen = new Pen(sepColor, 1f))
                {
                    g.DrawLine(pen, rect.Right, rect.Top + 8, rect.Right, rect.Bottom - 8);
                }
            }
        }

        if (Enabled && activePressed)
        {
            using var underlineBrush = new SolidBrush(EditorColors.Accent);
            int startX = RoundLeftOnly ? 12 : 4;
            int endX = RoundRightOnly ? 12 : 4;
            int underlineWidth = rect.Width - startX - endX;
            if (underlineWidth > 0)
            {
                g.FillRectangle(underlineBrush, rect.Left + startX, rect.Bottom - 1, underlineWidth, 2);
            }
        }

        int iconSize = EditorChromeMetrics.Pixels(28, DeviceDpi);
        var iconRect = new RectangleF(
            rect.Left + (rect.Width - iconSize) / 2f,
            rect.Top + EditorChromeMetrics.Pixels(3, DeviceDpi),
            iconSize,
            iconSize);
        StreamlineIcons.DrawIcon(g, IconId, iconRect, contentColor, 0f, active: false);

        TextRenderer.DrawText(
            g,
            Text,
            Font,
            CaptionBounds,
            contentColor,
            TextFormatFlags.HorizontalCenter |
            TextFormatFlags.VerticalCenter |
            TextFormatFlags.EndEllipsis |
            TextFormatFlags.NoPrefix);
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        _hover = true;
        Invalidate();
        base.OnMouseEnter(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        _hover = false;
        _pressed = false;
        Invalidate();
        base.OnMouseLeave(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left)
        {
            _pressed = true;
            Invalidate();
        }
        base.OnMouseDown(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        _pressed = false;
        Invalidate();
        base.OnMouseUp(e);
    }

    protected override void OnEnabledChanged(EventArgs e)
    {
        base.OnEnabledChanged(e);
        Cursor = Enabled ? Cursors.Hand : Cursors.Default;
        Invalidate();
    }
}


internal sealed class EditorChromeButton : EditorButtonBase
{
    public EditorChromeButton()
    {
        // Title-bar chrome has no double-click action; suppress StandardDoubleClick so WinForms
        // does not synthesize extra click pairs on the maximize/restore control.
        SetStyle(ControlStyles.StandardDoubleClick, false);
    }

    private bool IsClose => string.Equals(IconId, "close", StringComparison.Ordinal);

    protected override Color DefaultTransparentBackColor => EditorColors.TitleBar;

    protected override Color IdleFill => Color.Transparent;

    protected override Color ResolveFill(bool active)
    {
        // Match WPF CyberSnapTitleBar close hover (Theme.DangerHover).
        if (Enabled && IsClose && (IsHoverActive || IsPressedActive))
        {
            var danger = Theme.DangerHover;
            var a = IsPressedActive ? (byte)Math.Min(255, danger.A + 30) : danger.A;
            return Color.FromArgb(a, danger.R, danger.G, danger.B);
        }

        return base.ResolveFill(active);
    }

    protected override Color ResolveBorder(bool active)
    {
        // Keep title-bar hover consistent with the WPF chrome: the fill and icon
        // provide the feedback, without an extra outline around the button.
        return Color.Transparent;
    }

    protected override Color ResolveContent(bool active)
    {
        // White X on the red wash — same contrast fix as the WPF title bar.
        if (Enabled && IsClose && (IsHoverActive || IsPressedActive))
            return EditorColors.TitleBarCloseInk;
        return base.ResolveContent(active);
    }

    protected override void PaintContent(Graphics g, Rectangle rect, Color contentColor, bool active)
    {
        int iconSize = Math.Min(EditorChromeMetrics.Pixels(24, DeviceDpi),
            Math.Max(EditorChromeMetrics.Pixels(20, DeviceDpi), rect.Height - EditorChromeMetrics.Pixels(18, DeviceDpi)));
        var iconRect = new RectangleF(
            rect.Left + (rect.Width - iconSize) / 2f,
            rect.Top + (rect.Height - iconSize) / 2f,
            iconSize,
            iconSize);
        StreamlineIcons.DrawIcon(g, IconId, iconRect, contentColor, 0f, active: false);
    }
}

internal sealed class EditorScaleMenuButton : Button
{
    private bool _hover;
    private bool _pressed;
    private bool _menuOpen;

    public EditorScaleMenuButton()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.UserPaint |
                 ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.ResizeRedraw |
                 ControlStyles.Selectable, true);
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        BackColor = Color.Transparent;
        Cursor = Cursors.Hand;
        EditorFonts.Bind(this, dpi => EditorFonts.Chrome(8.5f, FontStyle.Bold, dpi));
        TabStop = true;
        AccessibleName = "Scale";
        Height = EditorForm.StatusControlHeight;
        Width = 118;
    }

    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool MenuOpen
    {
        get => _menuOpen;
        set
        {
            if (_menuOpen == value) return;
            _menuOpen = value;
            Invalidate();
        }
    }

    public void SetCaption(string caption)
    {
        if (Text == caption && Width > 0) return;
        Text = caption;
        AccessibleName = caption;
        int textWidth = TextRenderer.MeasureText(caption, Font).Width;
        Width = textWidth + 34;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
        var parentBack = Parent?.BackColor ?? EditorColors.TitleBar;
        g.Clear(parentBack == Color.Transparent ? EditorColors.TitleBar : parentBack);

        var rect = new Rectangle(1, 4, Width - 3, Height - 9);
        if (rect.Width <= 0 || rect.Height <= 0) return;

        bool lit = _menuOpen || _hover || _pressed;
        Color content = lit ? EditorColors.Accent : EditorColors.TextPrimary;
        if (lit)
        {
            int alpha = _menuOpen || _pressed ? 32 : 16;
            using var path = EditorPaint.RoundedRect(rect, 6);
            using var brush = new SolidBrush(Color.FromArgb(alpha, EditorColors.Accent));
            g.FillPath(brush, path);
        }

        var textRect = new Rectangle(rect.Left + 8, rect.Top, rect.Width - 26, rect.Height);
        TextRenderer.DrawText(
            g,
            Text,
            Font,
            textRect,
            content,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);

        int cx = rect.Right - 12;
        int cy = rect.Top + rect.Height / 2;
        using var pen = new Pen(content, 1.6f)
        {
            StartCap = LineCap.Round,
            EndCap = LineCap.Round,
            LineJoin = LineJoin.Round,
        };
        g.DrawLines(pen, new[]
        {
            new Point(cx - 4, cy - 1),
            new Point(cx, cy + 3),
            new Point(cx + 4, cy - 1),
        });
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        _hover = true;
        Invalidate();
        base.OnMouseEnter(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        _hover = false;
        _pressed = false;
        Invalidate();
        base.OnMouseLeave(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left)
        {
            _pressed = true;
            Invalidate();
        }
        base.OnMouseDown(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        _pressed = false;
        Invalidate();
        base.OnMouseUp(e);
    }
}

internal sealed class EditorZoomBarButton : Button
{
    private bool _hover;
    private bool _pressed;
    private string _iconId = "";

    public EditorZoomBarButton()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.UserPaint |
                 ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.ResizeRedraw |
                 ControlStyles.Selectable, true);
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        BackColor = Color.Transparent;
        Cursor = Cursors.Hand;
        EditorFonts.Bind(this, dpi => EditorFonts.Fixed("Segoe UI", 9f, FontStyle.Bold, dpi));
        TabStop = true;
    }

    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string IconId
    {
        get => _iconId;
        set
        {
            if (_iconId == value) return;
            _iconId = value;
            Invalidate();
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
        var parentBackColor = Parent?.BackColor ?? EditorColors.TitleBar;
        g.Clear(parentBackColor == Color.Transparent ? EditorColors.TitleBar : parentBackColor);

        var rect = new Rectangle(0, 0, Width - 1, Height - 1);
        if (rect.Width <= 0 || rect.Height <= 0) return;

        // Ghost-button styling that mirrors the top-bar command buttons: no chrome at rest,
        // a soft accent wash and underline when hovered, pressed or keyboard focused.
        bool showLabel = !string.IsNullOrEmpty(Text);
        bool highlighted = _hover || (Focused && ShowFocusCues);
        Color fill = Color.Transparent;
        Color contentColor = Enabled
            ? (showLabel ? EditorColors.Accent : EditorColors.TextPrimary)
            : EditorColors.TextDisabled;

        if (Enabled)
        {
            if (_pressed)
            {
                fill = Color.FromArgb(36, EditorColors.Accent);
                contentColor = EditorColors.Accent;
            }
            else if (highlighted)
            {
                fill = Color.FromArgb(20, EditorColors.Accent);
                contentColor = EditorColors.Accent;
            }
        }

        if (fill != Color.Transparent)
        {
            using var path = EditorPaint.RoundedRect(rect, 6);
            using var brush = new SolidBrush(fill);
            g.FillPath(brush, path);
        }

        if (Enabled && (highlighted || _pressed))
        {
            using var underlineBrush = new SolidBrush(EditorColors.Accent);
            g.FillRectangle(underlineBrush, rect.Left + 8, rect.Bottom - 1, Math.Max(0, rect.Width - 16), 2);
        }

        if (showLabel)
        {
            TextRenderer.DrawText(
                g,
                Text,
                Font,
                ClientRectangle,
                contentColor,
                TextFormatFlags.HorizontalCenter |
                TextFormatFlags.VerticalCenter |
                TextFormatFlags.SingleLine |
                TextFormatFlags.NoPrefix);
        }
        else
        {
            const int iconSize = 24;
            var iconRect = new RectangleF((rect.Width - iconSize) / 2f, (rect.Height - iconSize) / 2f, iconSize, iconSize);
            StreamlineIcons.DrawIcon(g, IconId, iconRect, contentColor, 0f, active: false);
        }
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        _hover = true;
        Invalidate();
        base.OnMouseEnter(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        _hover = false;
        _pressed = false;
        Invalidate();
        base.OnMouseLeave(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left)
        {
            _pressed = true;
            Invalidate();
        }
        base.OnMouseDown(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        _pressed = false;
        Invalidate();
        base.OnMouseUp(e);
    }

    protected override void OnEnabledChanged(EventArgs e)
    {
        base.OnEnabledChanged(e);
        Cursor = Enabled ? Cursors.Hand : Cursors.Default;
        Invalidate();
    }
}

internal sealed class EditorToggleSwitch : Control
{
    private bool _checked;
    private float _animPercent = 0f;
    private System.Windows.Forms.Timer? _animTimer;

    public event EventHandler? CheckedChanged;

    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool Checked
    {
        get => _checked;
        set
        {
            if (_checked == value) return;
            _checked = value;
            StartAnimation();
            CheckedChanged?.Invoke(this, EventArgs.Empty);
            Invalidate();
        }
    }

    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string LabelText { get; set; } = string.Empty;

    // Pill geometry, shared by layout (GetPreferredSize) and painting.
    private const int PillWidth = 36;
    private const int PillHeight = 19;
    private const int LabelPillGap = 8;
    private const TextFormatFlags LabelFlags =
        TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding;

    public EditorToggleSwitch()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.UserPaint |
                 ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.ResizeRedraw |
                 ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent;
        Cursor = Cursors.Hand;
        AutoSize = true;
    }

    private Font LabelFont => Font ?? EditorFonts.Chrome(9f, FontStyle.Bold, DeviceDpi);

    public override Size GetPreferredSize(Size proposedSize)
    {
        int labelWidth = TextRenderer.MeasureText(LabelText, LabelFont, new Size(int.MaxValue, PillHeight), LabelFlags).Width;
        return new Size(labelWidth + LabelPillGap + PillWidth + 2,
            EditorChromeMetrics.Pixels(EditorForm.StatusControlHeight, DeviceDpi));
    }

    private void StartAnimation()
    {
        _animTimer?.Stop();
        _animTimer = new System.Windows.Forms.Timer { Interval = 15 };
        _animTimer.Tick += (s, e) =>
        {
            float target = _checked ? 1f : 0f;
            if (Math.Abs(_animPercent - target) < 0.1f)
            {
                _animPercent = target;
                _animTimer?.Stop();
                _animTimer?.Dispose();
                _animTimer = null;
            }
            else
            {
                _animPercent += (_checked ? 0.15f : -0.15f);
                _animPercent = Math.Clamp(_animPercent, 0f, 1f);
            }
            Invalidate();
        };
        _animTimer.Start();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        e.Graphics.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

        // Label on the left, pill switch immediately after it (the control auto-sizes to fit both).
        var font = LabelFont;
        int labelWidth = TextRenderer.MeasureText(e.Graphics, LabelText, font, new Size(int.MaxValue, Height), LabelFlags).Width;
        TextRenderer.DrawText(e.Graphics, LabelText, font, new Rectangle(0, 0, labelWidth + 2, Height), EditorColors.TextPrimary, LabelFlags);

        const int swWidth = PillWidth;
        const int swHeight = PillHeight;
        int swX = labelWidth + LabelPillGap;
        int swY = (Height - swHeight) / 2;
        var swRect = new Rectangle(swX, swY, swWidth, swHeight);
        // Pill track: solid grey (off) -> accent (on), no outline.
        // Mirrors the global pill toggle used in the Settings window.
        using var path = EditorPaint.RoundedRect(swRect, swHeight / 2);

        var accent = EditorColors.Accent;
        var offTrack = EditorColors.ToggleOff;
        using (var bgBrush = new SolidBrush(Lerp(offTrack, accent, _animPercent)))
        {
            e.Graphics.FillPath(bgBrush, path);
        }

        // Thumb: always white, sliding with margins like the config toggle.
        const int knobSize = swHeight - 6;
        const float knobMargin = 4f;
        float knobMinX = swX + knobMargin;
        float knobMaxX = swX + swWidth - knobSize - knobMargin;
        float knobX = knobMinX + _animPercent * (knobMaxX - knobMinX);
        float knobY = swY + (swHeight - knobSize) / 2f;

        var knobRect = new RectangleF(knobX, knobY, knobSize, knobSize);
        using (var knobBrush = new SolidBrush(EditorColors.ToggleKnob))
        {
            e.Graphics.FillEllipse(knobBrush, knobRect);
        }

        // Dark check glyph on the thumb, fading in with the animation.
        if (_animPercent > 0.02f)
        {
            using var checkPen = new Pen(
                Color.FromArgb((int)(_animPercent * 255), EditorColors.ToggleKnobInk),
                Math.Max(1.6f, knobSize * 0.15f))
            {
                StartCap = LineCap.Round,
                EndCap = LineCap.Round,
                LineJoin = LineJoin.Round,
            };
            float cx = knobRect.X, cy = knobRect.Y, s = knobRect.Width;
            e.Graphics.DrawLines(checkPen, new[]
            {
                new PointF(cx + s * 0.28f, cy + s * 0.54f),
                new PointF(cx + s * 0.45f, cy + s * 0.70f),
                new PointF(cx + s * 0.74f, cy + s * 0.32f),
            });
        }
    }

    protected override void OnClick(EventArgs e)
    {
        Checked = !Checked;
        base.OnClick(e);
    }

    private static Color Lerp(Color a, Color b, float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        return Color.FromArgb(
            (int)(a.A + t * (b.A - a.A)),
            (int)(a.R + t * (b.R - a.R)),
            (int)(a.G + t * (b.G - a.G)),
            (int)(a.B + t * (b.B - a.B)));
    }
}
