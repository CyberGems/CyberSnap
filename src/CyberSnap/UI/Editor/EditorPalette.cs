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

/// <summary>
/// Fast accent-border fade for palette chips so the selection ring can ease out
/// when the current tool does not use color/stroke, then ease back in.
/// </summary>
internal sealed class PaletteAccentGlow : IDisposable
{
    private readonly Control _host;
    private System.Windows.Forms.Timer? _timer;
    private bool _armed;
    private bool _selected;
    private float _glow;

    public PaletteAccentGlow(Control host) => _host = host;

    public float Value => _glow;

    public void SetSelected(bool selected)
    {
        if (_selected == selected && _armed)
            return;
        _selected = selected;
        if (!_armed)
        {
            _armed = true;
            _glow = selected ? 1f : 0f;
            _host.Invalidate();
            return;
        }

        _timer ??= new System.Windows.Forms.Timer { Interval = 16 };
        _timer.Tick -= OnTick;
        _timer.Tick += OnTick;
        _timer.Start();
    }

    private void OnTick(object? sender, EventArgs e)
    {
        float target = _selected ? 1f : 0f;
        // ~4 frames (~65ms) — snappy enough to read as a fade, not a delay.
        _glow += (target - _glow) * 0.45f;
        if (Math.Abs(_glow - target) < 0.04f)
        {
            _glow = target;
            _timer?.Stop();
        }
        _host.Invalidate();
    }

    public static Color Lerp(Color from, Color to, float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        return Color.FromArgb(
            (int)(from.A + (to.A - from.A) * t),
            (int)(from.R + (to.R - from.R) * t),
            (int)(from.G + (to.G - from.G) * t),
            (int)(from.B + (to.B - from.B) * t));
    }

    public void Dispose()
    {
        if (_timer is null) return;
        _timer.Stop();
        _timer.Tick -= OnTick;
        _timer.Dispose();
        _timer = null;
    }
}

internal sealed class EditorColorButton : Button
{
    private bool _hover;
    private bool _checked;
    private readonly PaletteAccentGlow _glow;

    public EditorColorButton()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.UserPaint |
                 ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.ResizeRedraw, true);
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        Cursor = Cursors.Hand;
        TabStop = true;
        _glow = new PaletteAccentGlow(this);
    }

    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color SwatchColor { get; set; } = EditorColors.Accent;

    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool Checked
    {
        get => _checked;
        set
        {
            if (_checked == value) return;
            _checked = value;
            _glow.SetSelected(value);
        }
    }

    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool IsCustomButton { get; set; }

    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool HasCustomColor { get; set; }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var backColor = Parent?.BackColor ?? EditorColors.BgSecondary;
        if (backColor == Color.Transparent)
        {
            Control? p = Parent;
            while (p != null && p.BackColor == Color.Transparent)
            {
                p = p.Parent;
            }
            if (p != null)
            {
                backColor = p.BackColor;
            }
        }
        if (backColor == Color.Transparent)
        {
            backColor = EditorColors.BgSecondary;
        }
        g.Clear(backColor);

        var outer = new Rectangle(0, 0, Width - 1, Height - 1);
        float glow = _glow.Value;
        using (var outerPath = EditorPaint.RoundedRect(outer, 7))
        using (var outerFill = new SolidBrush(_hover || glow > 0.35f ? EditorColors.BgHover : EditorColors.BgCard))
        using (var outerPen = new Pen(PaletteAccentGlow.Lerp(EditorColors.BorderSubtle, EditorColors.Accent, glow), 1f + 0.6f * glow))
        {
            g.FillPath(outerFill, outerPath);
            g.DrawPath(outerPen, outerPath);
        }

        var inner = Rectangle.Inflate(outer, -6, -6);
        using var innerPath = EditorPaint.RoundedRect(inner, 5);
        using var swatchPen = new Pen(EditorColors.SwatchOutline);

        if (IsCustomButton && !HasCustomColor)
        {
            using (var brush = new LinearGradientBrush(
                inner,
                UiChrome.ToDrawingColor(Theme.SpectrumRed),
                UiChrome.ToDrawingColor(Theme.SpectrumBlue),
                0f))
            {
                Color[] colors =
                {
                    UiChrome.ToDrawingColor(Theme.SpectrumRed),
                    UiChrome.ToDrawingColor(Theme.SpectrumOrange),
                    UiChrome.ToDrawingColor(Theme.SpectrumYellow),
                    UiChrome.ToDrawingColor(Theme.SpectrumGreen),
                    UiChrome.ToDrawingColor(Theme.SpectrumCyan),
                    UiChrome.ToDrawingColor(Theme.SpectrumBlue),
                    UiChrome.ToDrawingColor(Theme.SpectrumPurple),
                    UiChrome.ToDrawingColor(Theme.SpectrumRed),
                };
                float[] positions = { 0.0f, 0.14f, 0.28f, 0.42f, 0.57f, 0.71f, 0.85f, 1.0f };
                var blend = new ColorBlend();
                blend.Colors = colors;
                blend.Positions = positions;
                brush.InterpolationColors = blend;
                g.FillPath(brush, innerPath);
            }
        }
        else
        {
            using var swatch = new SolidBrush(SwatchColor);
            g.FillPath(swatch, innerPath);
        }

        if (IsCustomButton)
            PaintCustomColorChevron(g, inner, innerPath);

        // Standard border for all swatches
        g.DrawPath(swatchPen, innerPath);
    }

    private static void PaintCustomColorChevron(Graphics g, Rectangle inner, GraphicsPath innerPath)
    {
        int triSize = 14;
        using var clipRegion = new Region(innerPath);
        g.Clip = clipRegion;
        var pts = new Point[]
        {
            new Point(inner.Right - triSize, inner.Bottom),
            new Point(inner.Right, inner.Bottom - triSize),
            new Point(inner.Right, inner.Bottom)
        };
        using (var path = new GraphicsPath())
        {
            path.AddPolygon(pts);
            using var brush = new LinearGradientBrush(
                new Rectangle(inner.Right - triSize, inner.Bottom - triSize, triSize, triSize),
                UiChrome.ToDrawingColor(Theme.SpectrumRed),
                UiChrome.ToDrawingColor(Theme.SpectrumBlue),
                45f);
            Color[] colors =
            {
                UiChrome.ToDrawingColor(Theme.SpectrumRed),
                UiChrome.ToDrawingColor(Theme.SpectrumYellow),
                UiChrome.ToDrawingColor(Theme.SpectrumGreen),
                UiChrome.ToDrawingColor(Theme.SpectrumBlue),
                UiChrome.ToDrawingColor(Theme.SpectrumPurple),
            };
            float[] positions = { 0.0f, 0.25f, 0.5f, 0.75f, 1.0f };
            brush.InterpolationColors = new ColorBlend { Colors = colors, Positions = positions };
            g.FillPath(brush, path);
        }
        using (var sepPen = new Pen(EditorColors.SwatchSeparator, 1f))
            g.DrawLine(sepPen, inner.Right - triSize, inner.Bottom, inner.Right, inner.Bottom - triSize);
        g.ResetClip();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            _glow.Dispose();
        base.Dispose(disposing);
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
        Invalidate();
        base.OnMouseLeave(e);
    }
}

internal sealed class EditorStrokeWidthButton : Button
{
    private bool _hover;
    private bool _checked;
    private readonly PaletteAccentGlow _glow;

    public EditorStrokeWidthButton()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.UserPaint |
                 ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.ResizeRedraw, true);
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        Cursor = Cursors.Hand;
        TabStop = true;
        _glow = new PaletteAccentGlow(this);
    }

    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public float StrokeWidth { get; set; } = 4f;

    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool Checked
    {
        get => _checked;
        set
        {
            if (_checked == value) return;
            _checked = value;
            _glow.SetSelected(value);
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var backColor = Parent?.BackColor ?? EditorColors.BgSecondary;
        if (backColor == Color.Transparent)
        {
            Control? p = Parent;
            while (p != null && p.BackColor == Color.Transparent)
            {
                p = p.Parent;
            }
            if (p != null)
            {
                backColor = p.BackColor;
            }
        }
        if (backColor == Color.Transparent)
        {
            backColor = EditorColors.BgSecondary;
        }
        g.Clear(backColor);

        var outer = new Rectangle(0, 0, Width - 1, Height - 1);
        float glow = _glow.Value;
        using (var outerPath = EditorPaint.RoundedRect(outer, 7))
        using (var outerFill = new SolidBrush(_hover || glow > 0.35f ? EditorColors.BgHover : EditorColors.BgCard))
        using (var outerPen = new Pen(PaletteAccentGlow.Lerp(EditorColors.BorderSubtle, EditorColors.Accent, glow), 1f + 0.6f * glow))
        {
            g.FillPath(outerFill, outerPath);
            g.DrawPath(outerPen, outerPath);
        }

        float lineY = outer.Y + outer.Height / 2f;
        float margin = 8f;
        float lineX1 = outer.X + margin;
        float lineX2 = outer.Right - margin;
        using (var pen = new Pen(EditorColors.TextPrimary, StrokeWidth))
        {
            pen.StartCap = LineCap.Round;
            pen.EndCap = LineCap.Round;
            g.DrawLine(pen, lineX1, lineY, lineX2, lineY);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            _glow.Dispose();
        base.Dispose(disposing);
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
        Invalidate();
        base.OnMouseLeave(e);
    }
}

internal sealed class EditorZoomSlider : Control
{
    private const int ThumbDiameter = 12;
    private const int ThumbHalo = 3;
    private bool _hover;
    private bool _dragging;
    private int _minimum = 10;
    private int _maximum = 800;
    private int _value = 100;

    public EditorZoomSlider()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.UserPaint |
                 ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.ResizeRedraw |
                 ControlStyles.SupportsTransparentBackColor |
                 ControlStyles.Selectable, true);
        Cursor = Cursors.Hand;
        TabStop = true;
        Height = 34;
    }

    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int Minimum
    {
        get => _minimum;
        set
        {
            _minimum = value;
            if (_maximum < _minimum) _maximum = _minimum;
            Value = Math.Clamp(_value, _minimum, _maximum);
            Invalidate();
        }
    }

    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int Maximum
    {
        get => _maximum;
        set
        {
            _maximum = value;
            if (_minimum > _maximum) _minimum = _maximum;
            Value = Math.Clamp(_value, _minimum, _maximum);
            Invalidate();
        }
    }

    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int Value
    {
        get => _value;
        set
        {
            var clamped = Math.Clamp(value, Minimum, Maximum);
            if (_value == clamped) return;
            _value = clamped;
            Invalidate();
            ValueChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public event EventHandler? ValueChanged;

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(EditorColors.TitleBar);

        var track = GetTrackRect();
        float centerY = track.Top + track.Height / 2f;
        int thumbX = track.Left + (int)Math.Round(track.Width * ValueToFraction(Value));
        using var rail = new Pen(Color.FromArgb(90, EditorColors.TextSecondary), track.Height)
            { StartCap = LineCap.Round, EndCap = LineCap.Round };
        using var progress = new Pen(Color.FromArgb(180, EditorColors.Accent), track.Height)
            { StartCap = LineCap.Round, EndCap = LineCap.Round };
        g.DrawLine(rail, track.Left, centerY, track.Right, centerY);
        if (thumbX > track.Left)
            g.DrawLine(progress, track.Left, centerY, thumbX, centerY);

        int diameter = EditorChromeMetrics.Pixels(ThumbDiameter, DeviceDpi);
        int halo = EditorChromeMetrics.Pixels(ThumbHalo, DeviceDpi);
        var thumb = new RectangleF(thumbX - diameter / 2f, centerY - diameter / 2f, diameter, diameter);
        if (_hover || _dragging || (Focused && ShowFocusCues))
        {
            using var glow = new SolidBrush(Color.FromArgb(64, EditorColors.Accent));
            g.FillEllipse(glow, RectangleF.Inflate(thumb, halo, halo));
        }
        using var thumbFill = new SolidBrush(EditorColors.Accent);
        g.FillEllipse(thumbFill, thumb);
    }

    protected override void OnGotFocus(EventArgs e)
    {
        base.OnGotFocus(e);
        Invalidate();
    }

    protected override void OnLostFocus(EventArgs e)
    {
        base.OnLostFocus(e);
        Invalidate();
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
        if (!_dragging)
            Invalidate();
        base.OnMouseLeave(e);
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        int step = (int)Math.Max(5, Math.Round(Value * 0.1));
        if (e.Delta > 0)
        {
            Value += step;
        }
        else if (e.Delta < 0)
        {
            Value -= step;
        }
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left)
        {
            Focus();
            _dragging = true;
            Capture = true;
            SetValueFromX(e.X);
        }
        base.OnMouseDown(e);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (_dragging)
            SetValueFromX(e.X);
        base.OnMouseMove(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left)
        {
            _dragging = false;
            Capture = false;
            SetValueFromX(e.X);
            Invalidate();
        }
        base.OnMouseUp(e);
    }

    protected override bool IsInputKey(Keys keyData)
        => (keyData & ~Keys.Shift) is Keys.Left or Keys.Right or Keys.Home or Keys.End || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        switch (e.KeyCode)
        {
            case Keys.Left:
                Value -= e.Shift ? 25 : 5;
                e.Handled = true;
                break;
            case Keys.Right:
                Value += e.Shift ? 25 : 5;
                e.Handled = true;
                break;
            case Keys.Home:
                Value = Minimum;
                e.Handled = true;
                break;
            case Keys.End:
                Value = Maximum;
                e.Handled = true;
                break;
        }
        base.OnKeyDown(e);
    }

    private Rectangle GetTrackRect()
    {
        int inset = EditorChromeMetrics.Pixels(ThumbDiameter / 2 + ThumbHalo, DeviceDpi);
        int thickness = EditorChromeMetrics.Pixels(3, DeviceDpi);
        return new Rectangle(inset, (Height - thickness) / 2, Math.Max(1, Width - 2 * inset), thickness);
    }

    // Zoom is perceived multiplicatively (the wheel steps by a constant factor), so the
    // thumb is positioned on a logarithmic scale. A linear mapping crammed the whole
    // fit-to-100% range into a sliver near the left edge for large images, making the
    // thumb appear stuck at the side while zooming. Log mapping spreads equal zoom
    // factors over equal track distance and centers 100% regardless of image size.
    private double ValueToFraction(int value)
    {
        double lmin = Math.Log(Math.Max(1, Minimum));
        double lmax = Math.Log(Math.Max(1, Maximum));
        if (lmax - lmin < 1e-9) return 0.0;
        double lval = Math.Log(Math.Clamp(value, Math.Max(1, Minimum), Math.Max(1, Maximum)));
        return (lval - lmin) / (lmax - lmin);
    }

    private void SetValueFromX(int x)
    {
        var track = GetTrackRect();
        var t = Math.Clamp((x - track.Left) / (double)Math.Max(1, track.Width), 0.0, 1.0);
        double lmin = Math.Log(Math.Max(1, Minimum));
        double lmax = Math.Log(Math.Max(1, Maximum));
        Value = (int)Math.Round(Math.Exp(lmin + (lmax - lmin) * t));
    }
}
