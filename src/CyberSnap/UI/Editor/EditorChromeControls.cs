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

internal sealed class EditorWindowFrame : DoubleBufferedPanel
{
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);

        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        // Inset uniformly so the accent frame stays concentric with the radius-12 window clip
        // (inner radius = outer radius - inset), running parallel to the rounded edge.
        int inset = EditorPaint.WindowFrameInset;
        var rect = new Rectangle(inset, inset, Width - 2 * inset, Height - 2 * inset);
        if (rect.Width <= 0 || rect.Height <= 0)
            return;

        using var border = new Pen(EditorColors.WindowBorder, 1.0f);
        using var path = EditorPaint.RoundedRect(rect, EditorPaint.WindowCornerRadius - inset);
        e.Graphics.DrawPath(border, path);
    }

    private const int WM_NCHITTEST = 0x0084;
    private const int HTTRANSPARENT = -1;

    protected override void WndProc(ref Message m)
    {
        // This panel (Dock.Fill, Padding = ResizeHitSize) owns the outer resize ring, so no inner
        // child sits there. Hand any hit-test inside that ring back to the parent EditorForm by
        // returning HTTRANSPARENT; the form's WndProc then maps it to HTLEFT/HTTOP/... and Windows
        // shows the resize cursors and runs the native resize loop.
        if (m.Msg == WM_NCHITTEST)
        {
            var p = PointToClient(Cursor.Position);
            int edge = EditorPaint.ResizeHitSize;
            bool inResizeRing = p.X < edge || p.X >= Width - edge || p.Y < edge || p.Y >= Height - edge;
            if (inResizeRing)
            {
                m.Result = (IntPtr)HTTRANSPARENT;
                return;
            }
        }

        base.WndProc(ref m);
    }
}

internal sealed class EditorCanvasFrame : Panel
{
    public const int ContentPadding = 18;
    /// <summary>Y inset of the painted rounded chrome (padding minus the 8px overhang).</summary>
    public static int ChromeInset => Math.Max(6, ContentPadding - 8);

    public EditorCanvasFrame()
    {
        DoubleBuffered = true;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);

        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        var rect = new Rectangle(
            Math.Max(6, Padding.Left - 8),
            Math.Max(6, Padding.Top - 8),
            Math.Max(1, Width - Padding.Horizontal + 16),
            Math.Max(1, Height - Padding.Vertical + 16));

        using var glow = new Pen(Color.FromArgb(28, EditorColors.Accent), 1.15f);
        using var border = new Pen(EditorColors.Border);
        using var path = EditorPaint.RoundedRect(rect, 8);
        e.Graphics.DrawPath(glow, path);
        e.Graphics.DrawPath(border, path);
    }
}

internal class DoubleBufferedPanel : Panel
{
    public DoubleBufferedPanel()
    {
        DoubleBuffered = true;
        SetStyle(ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.ResizeRedraw, true);
    }
}

internal sealed class EditorToolViewport : DoubleBufferedPanel
{
    private readonly Control _content;
    private int _dragOffset;
    private bool _hoveringScroll;

    public EditorToolViewport(Control content)
    {
        _content = content;
        BackColor = Color.Transparent;
        Controls.Add(content);
    }

    public int ScrollGutter => EditorChromeMetrics.Pixels(14, DeviceDpi);
    private int MaxOffset => Math.Max(0, _content.Height - ClientSize.Height);
    private int Offset => -_content.Top;

    private Rectangle ScrollThumb
    {
        get
        {
            if (MaxOffset == 0 || ClientSize.Height <= 1) return Rectangle.Empty;
            int width = EditorChromeMetrics.Pixels(4, DeviceDpi);
            int height = Math.Clamp((int)((long)ClientSize.Height * ClientSize.Height / _content.Height),
                Math.Min(ClientSize.Height - 1, EditorChromeMetrics.Pixels(20, DeviceDpi)), ClientSize.Height - 1);
            int top = (int)((long)(ClientSize.Height - height) * Offset / MaxOffset);
            return new Rectangle(Width - (ScrollGutter + width) / 2, top, width, height);
        }
    }

    public void LayoutContent(int width, int height)
    {
        _content.Size = new Size(width, height);
        ScrollTo(Offset);
    }

    public void Reveal(Control tool)
    {
        if (MaxOffset == 0) return;
        var bounds = RectangleToClient(tool.RectangleToScreen(tool.ClientRectangle));
        if (bounds.Top < 0) ScrollTo(Offset + bounds.Top);
        else if (bounds.Bottom > Height) ScrollTo(Offset + bounds.Bottom - Height);
    }

    private void ScrollTo(int offset)
    {
        _content.Top = -Math.Clamp(offset, 0, MaxOffset);
        Invalidate();
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        if (MaxOffset == 0)
        {
            base.OnMouseWheel(e);
            return;
        }
        if (e is HandledMouseEventArgs args) args.Handled = true;
        ScrollTo(Offset - e.Delta * EditorChromeMetrics.Pixels(48, DeviceDpi) / SystemInformation.MouseWheelScrollDelta);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        var thumb = ScrollThumb;
        if (e.Button != MouseButtons.Left || thumb.IsEmpty || e.X < _content.Right) return;
        _dragOffset = e.Y >= thumb.Top && e.Y < thumb.Bottom ? e.Y - thumb.Top : thumb.Height / 2;
        Capture = true;
        DragThumb(e.Y, thumb.Height);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        _hoveringScroll = e.X >= _content.Right;
        if (Capture && !ScrollThumb.IsEmpty) DragThumb(e.Y, ScrollThumb.Height);
        Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        _hoveringScroll = false;
        Invalidate();
    }

    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        base.OnMouseCaptureChanged(e);
        Invalidate();
    }

    private void DragThumb(int y, int thumbHeight)
        => ScrollTo((int)((long)(y - _dragOffset) * MaxOffset / (Height - thumbHeight)));

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var thumb = ScrollThumb;
        if (thumb.IsEmpty) return;
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using var path = EditorPaint.RoundedRect(thumb, thumb.Width / 2);
        using var brush = new SolidBrush(Color.FromArgb(_hoveringScroll || Capture ? 255 : 72, EditorColors.TextSecondary));
        e.Graphics.FillPath(brush, path);
    }
}

internal sealed class DoubleBufferedLabel : Label
{
    public DoubleBufferedLabel()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.UserPaint |
                 ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.ResizeRedraw |
                 ControlStyles.SupportsTransparentBackColor, true);
    }

    /// <summary>
    /// When true, the text is laid out on a single line (ellipsized if it overflows) instead of
    /// word-wrapping. Lets a non-AutoSize label keep a stable one-line height in the status bar.
    /// </summary>
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool SingleLine { get; set; }

    public override Size GetPreferredSize(Size proposedSize)
    {
        var flags = TextFormatFlags.NoPrefix;
        if (AutoSize || SingleLine)
        {
            flags |= TextFormatFlags.SingleLine;
        }
        else
        {
            flags |= TextFormatFlags.WordBreak;
        }

        var size = TextRenderer.MeasureText(
            Text,
            Font,
            proposedSize,
            flags);

        size.Width += Padding.Horizontal;
        size.Height += Padding.Vertical;
        return size;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var backColor = BackColor;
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

        using (var brush = new SolidBrush(backColor))
        {
            e.Graphics.FillRectangle(brush, ClientRectangle);
        }

        e.Graphics.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

        TextFormatFlags flags = TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix;

        switch (TextAlign)
        {
            case ContentAlignment.TopLeft: flags |= TextFormatFlags.Top | TextFormatFlags.Left; break;
            case ContentAlignment.TopCenter: flags |= TextFormatFlags.Top | TextFormatFlags.HorizontalCenter; break;
            case ContentAlignment.TopRight: flags |= TextFormatFlags.Top | TextFormatFlags.Right; break;
            case ContentAlignment.MiddleLeft: flags |= TextFormatFlags.VerticalCenter | TextFormatFlags.Left; break;
            case ContentAlignment.MiddleCenter: flags |= TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter; break;
            case ContentAlignment.MiddleRight: flags |= TextFormatFlags.VerticalCenter | TextFormatFlags.Right; break;
            case ContentAlignment.BottomLeft: flags |= TextFormatFlags.Bottom | TextFormatFlags.Left; break;
            case ContentAlignment.BottomCenter: flags |= TextFormatFlags.Bottom | TextFormatFlags.HorizontalCenter; break;
            case ContentAlignment.BottomRight: flags |= TextFormatFlags.Bottom | TextFormatFlags.Right; break;
        }

        if (AutoSize || SingleLine)
        {
            flags |= TextFormatFlags.SingleLine;
        }
        else
        {
            flags |= TextFormatFlags.WordBreak;
        }

        TextRenderer.DrawText(
            e.Graphics,
            Text,
            Font,
            ClientRectangle,
            ForeColor,
            flags);
    }
}

internal sealed class EditorZoomHostPanel : TableLayoutPanel
{
    public EditorZoomHostPanel()
    {
        DoubleBuffered = true;
        SetStyle(ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.ResizeRedraw, true);
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        using var fill = new SolidBrush(EditorColors.TitleBar);
        e.Graphics.FillRectangle(fill, ClientRectangle);
    }
}
