using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using CyberSnap.UI.Editor;

namespace CyberSnap.UI.Controls;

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
