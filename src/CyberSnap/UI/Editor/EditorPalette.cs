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
