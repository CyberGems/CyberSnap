using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using System.Linq;
using CyberSnap.Helpers;
using CyberSnap.Models;
using Theme = CyberSnap.UI.Theme;

namespace CyberSnap.Capture;

public sealed partial class RegionOverlayForm
{
    // This method only renders live previews for the in-progress tool state.
    private void PaintAnnotations(Graphics g)
    {
        var cursorPoint = GetLiveAnnotationCursorPoint();

        // Active stroke previews: clip to the locked frame in confirm mode so round caps
        // and soft shadows can't paint over the dim veil into the annotation-dock gap.
        // (Arrow hides most of that overflow via shaft inset; Line does not.)
        var strokeState = g.Save();
        try
        {
            if (_isConfirmingSelection && _confirmRect.Width > 2 && _confirmRect.Height > 2)
                g.SetClip(_confirmRect, CombineMode.Intersect);

            if (_mode == CaptureMode.Blur && _isBlurring)
            {
                var pr = NormRect(_blurStart, cursorPoint);
                if (pr.Width > 2 && pr.Height > 2)
                    PaintBlurRect(g, pr);
            }
            if (_mode == CaptureMode.Highlight && _isHighlighting)
            {
                var pr = NormRect(_highlightStart, cursorPoint);
                if (pr.Width > 1 && pr.Height > 1)
                    SketchRenderer.DrawHighlightRect(g, pr, DefaultHighlightColor);
            }
            if (_mode == CaptureMode.RectShape && _isRectShapeDragging)
            {
                var pr = GetShapeRect(cursorPoint);
                if (pr.Width > 1 && pr.Height > 1)
                    SketchRenderer.DrawRectShape(g, pr, _toolColor, AnnotationStrokeShadow, _strokeWidth);
            }
            if (_mode == CaptureMode.CircleShape && _isCircleShapeDragging)
            {
                var pr = GetShapeRect(cursorPoint);
                if (pr.Width > 1 && pr.Height > 1)
                    SketchRenderer.DrawCircleShape(g, pr, _toolColor, AnnotationStrokeShadow, _strokeWidth);
            }
            if (_mode == CaptureMode.Line && _isLineDragging)
            {
                var lineEnd = GetConstrainedLineEnd(_lineStart, cursorPoint);
                SketchRenderer.DrawLine(g, _lineStart, lineEnd, _toolColor, _lineStart.GetHashCode(), AnnotationStrokeShadow, _strokeWidth);
            }
            if (_mode == CaptureMode.Ruler && _isRulerDragging)
            {
                var cur = GetRulerEnd(cursorPoint);
                PaintRuler(g, _rulerStart, cur);
            }
            if (_mode == CaptureMode.Arrow && _isArrowDragging)
            {
                var arrowEnd = GetConstrainedLineEnd(_arrowStart, cursorPoint);
                SketchRenderer.DrawArrow(g, _arrowStart, arrowEnd, _toolColor, _arrowStart.GetHashCode(), strokeShadow: AnnotationStrokeShadow, strokeWidth: _strokeWidth);
            }
            if (_mode == CaptureMode.CurvedArrow && _isCurvedArrowDragging && _currentCurvedArrow is { Count: >= 2 })
                SketchRenderer.DrawCurvedArrow(g, _currentCurvedArrow, _toolColor, 42, AnnotationStrokeShadow, _strokeWidth);
            if (_mode == CaptureMode.Draw && _isSelecting && _currentStroke is { Count: >= 1 })
            {
                if ((ModifierKeys & Keys.Shift) != 0)
                {
                    var start = _currentStroke[0];
                    var end = GetConstrainedDrawPoint(cursorPoint);
                    if (start != end)
                        SketchRenderer.DrawLine(g, start, end, _toolColor, start.GetHashCode(), AnnotationStrokeShadow, _strokeWidth);
                }
                else if (_currentStroke.Count >= 2)
                {
                    SketchRenderer.DrawFreehandStroke(g, _currentStroke, _toolColor, 6f, AnnotationStrokeShadow);
                }
            }
        }
        finally
        {
            g.Restore(strokeState);
        }

        // Active text input (TextBox is off-screen for input, we paint visually here)
        if (_isTyping)
        {
            int selectionStart = _textBox?.SelectionStart ?? 0;
            int selectionLength = _textBox?.SelectionLength ?? 0;

            // Dashed selection border — use cached rect so handles match hit areas
            var textRect = GetActiveTextRect();
            g.DrawRectangle(GetThemeDashPen(), textRect.X, textRect.Y, textRect.Width, textRect.Height);

            foreach (var h in _activeTextHandleCache)
                WindowsHandleRenderer.Paint(g, h);

            // Sync buffer for measure when the off-screen TextBox is the source of truth
            string liveText = _textBox?.Text ?? _textBuffer;
            if (!string.Equals(liveText, _textBuffer, StringComparison.Ordinal))
            {
                _textBuffer = liveText;
                InvalidateActiveTextLayout();
            }

            // Selection highlight UNDER glyphs (bright accent so it reads over dark/light captures)
            if (liveText.Length > 0 && selectionLength > 0)
            {
                PaintTextSelectionHighlight(g, _textPos, liveText, selectionStart, selectionLength,
                    _textFontSize, _textFontFamily, _textBold, _textItalic, _textMaxWidth, _textAlign, textRect);
            }

            // Render text with stroke/shadow (shared painter)
            if (liveText.Length > 0)
            {
                TextAnnotationPainter.Paint(g, _textPos, liveText, _textFontSize, _toolColor,
                    _textBold, _textItalic, _textStroke, _textShadow, _textBackground, _textFontFamily,
                    _textMaxWidth, _textAlign);
            }
            else
            {
                TextAnnotationPainter.Paint(g, _textPos, "", _textFontSize, _toolColor,
                    _textBold, _textItalic, _textStroke, _textShadow, _textBackground, _textFontFamily,
                    _textMaxWidth, _textAlign, isPlaceholder: true);
            }

            // Blinking caret (hidden while a range is selected)
            if (selectionLength == 0)
            {
                int caretIndex = _textBox?.SelectionStart ?? liveText.Length;
                var caret = TextAnnotationPainter.GetCaretPoint(
                    _textPos, liveText, caretIndex, _textFontSize, _textFontFamily,
                    _textBold, _textItalic, _textMaxWidth, _textAlign);
                float lineH = TextAnnotationPainter.GetFont(_textFontFamily, _textFontSize, _textBold, _textItalic).GetHeight(g);
                float blinkAlpha = (float)(Math.Sin(Environment.TickCount64 / 400.0 * Math.PI) * 0.5 + 0.5);
                int alpha = (int)(blinkAlpha * 220);
                var caretColor = Color.FromArgb(alpha, UiChrome.SurfaceTextPrimary.R, UiChrome.SurfaceTextPrimary.G, UiChrome.SurfaceTextPrimary.B);
                _caretPen.Color = caretColor;
                g.DrawLine(_caretPen, caret.X, caret.Y + 1, caret.X, caret.Y + lineH - 1);
            }

            // Inline text formatting toolbar above text
            PaintTextToolbar(g, textRect);
        }

        // Emoji placing preview (follow cursor)
        if (_mode == CaptureMode.Emoji && _isPlacingEmoji && _selectedEmoji != null)
        {
            PaintEmojiAnnotation(g, new Point(cursorPoint.X - (int)(_emojiPlaceSize / 2), cursorPoint.Y - (int)(_emojiPlaceSize / 2)),
                _selectedEmoji, _emojiPlaceSize, 0.6f);
        }

        // Magnifier placing preview (follow cursor). Suppressed over toolbar / confirm chrome
        // so the ghost lens never paints over pills and leaves trails when moving away.
        if (_mode == CaptureMode.Magnifier && _isPlacingMagnifier && !IsPointInOverlayUi(cursorPoint))
        {
            int srcSz = 50;
            int sx2 = Math.Clamp(cursorPoint.X - srcSz / 2, 0, _bmpW - srcSz);
            int sy2 = Math.Clamp(cursorPoint.Y - srcSz / 2, 0, _bmpH - srcSz);
            PaintMagnifierAt(g, cursorPoint, new Rectangle(sx2, sy2, srcSz, srcSz), 0.65f);
        }

        // Step number placing preview (follow cursor): shows the next badge and number
        // exactly where a click will drop it. Suppressed over the overlay toolbar/UI.
        if (_mode == CaptureMode.StepNumber && !IsPointInOverlayUi(cursorPoint))
        {
            PaintStepNumber(g, cursorPoint, _nextStepNumber, _toolColor, 0.6f);
        }

        PaintGlobalSnapGuides(g);

        if (_selectPreviewAnnotation is not null)
            RenderAnnotationTo(g, _selectPreviewAnnotation);

        PaintRulerPillChrome(g);

        // Color/emoji/font picker popups are painted on the separate ToolbarForm

        // Snapshot the bounds we just (potentially) drew onto so the next
        // InvalidateLivePreview can guarantee those pixels get cleared.
        _lastLivePreviewPaintExtent = ComputeCurrentLivePreviewExtent();
    }

    internal static Rectangle GetRulerPaintBounds(Point from, Point to)
        => RulerRenderer.GetSelectionBounds(from, to);

    /// <summary>Returns conservative bounds for whatever live preview is currently being painted.
    /// Used as a smear-prevention fallback so the next invalidate always clears the previous paint.</summary>
    private Rectangle ComputeCurrentLivePreviewExtent()
    {
        var cursorPoint = GetLiveAnnotationCursorPoint();
        Rectangle r = Rectangle.Empty;

        static Rectangle U(Rectangle a, Rectangle b)
        {
            if (b.Width <= 0 || b.Height <= 0) return a;
            if (a.Width <= 0 || a.Height <= 0) return b;
            return Rectangle.Union(a, b);
        }

        if (_mode == CaptureMode.Blur && _isBlurring)
            r = U(r, NormRect(_blurStart, cursorPoint));
        if (_mode == CaptureMode.Highlight && _isHighlighting)
            r = U(r, NormRect(_highlightStart, cursorPoint));
        if (_mode == CaptureMode.RectShape && _isRectShapeDragging)
            r = U(r, GetShapeRect(cursorPoint));
        if (_mode == CaptureMode.CircleShape && _isCircleShapeDragging)
            r = U(r, GetShapeRect(cursorPoint));
        if (_mode == CaptureMode.Line && _isLineDragging)
            r = U(r, RectFromPoints(_lineStart, GetConstrainedLineEnd(_lineStart, cursorPoint), 8));
        if (_mode == CaptureMode.Ruler && _isRulerDragging)
            r = U(r, RulerRenderer.GetLivePreviewBounds(_rulerStart, GetRulerEnd(cursorPoint), ClientRectangle));
        if (_mode == CaptureMode.Arrow && _isArrowDragging)
            r = U(r, RectFromPoints(_arrowStart, GetConstrainedLineEnd(_arrowStart, cursorPoint), 28));
        if (_mode == CaptureMode.CurvedArrow && _isCurvedArrowDragging && _currentCurvedArrow is { Count: >= 2 })
            r = U(r, BoundsOfPoints(_currentCurvedArrow, 18));
        if (_mode == CaptureMode.Draw && _isSelecting)
            r = U(r, GetDrawPreviewBounds());
        if (_mode == CaptureMode.Emoji && _isPlacingEmoji)
            r = U(r, GetEmojiPreviewRect(cursorPoint));
        if (_mode == CaptureMode.Magnifier && _isPlacingMagnifier)
            r = U(r, GetMagnifierPreviewRect(cursorPoint));
        if (_mode == CaptureMode.StepNumber)
            r = U(r, GetStepPreviewRect(cursorPoint));
        if (_isTyping)
            r = U(r, InflateForRepaint(Rectangle.Round(GetActiveTextRect()), 16));
        if (_selectPreviewAnnotation is not null)
            r = U(r, GetAnnotationBounds(_selectPreviewAnnotation));
        if (ShouldPaintCursorToolChip(_chipGateCursor))
            r = U(r, GetCursorChipRect(_lastCursorPos));
        r = U(r, GetRulerPillChromeBounds());

        return r.Width > 0 && r.Height > 0 ? InflateForRepaint(r, 8) : Rectangle.Empty;
    }

    // Cursor used only to DECIDE chip visibility: raw so "outside region" can hide the chip,
    // never the clamped _lastCursorPos that would pin it to the border.
    private Point _chipGateCursor => _isConfirmingSelection && _lastRawCursorPos != Point.Empty
        ? _lastRawCursorPos
        : _lastCursorPos;

    private Point GetLiveAnnotationCursorPoint()
        => _lastCursorPos != Point.Empty
            ? _lastCursorPos
            : PointToClient(System.Windows.Forms.Cursor.Position);

    private static readonly Pen SnapGuideShadowPen = new(Color.FromArgb(28, UiChrome.OverlayBlack), 3f);
    private static readonly Pen TextBackgroundStrokePen = new(Color.FromArgb(60, UiChrome.OverlayBlack), 1f);
    private static Pen? _snapGuideDashPen;
    private static Pen? _themeDashPen;
    private static SolidBrush? _textSelectionBrush;
    private static SolidBrush? _placeholderBrush;
    private static int _themeChromeKey;

    private static int GetThemeChromeKey()
        => HashCode.Combine(UiChrome.SurfaceTextPrimary.ToArgb(), UiChrome.SurfaceTextMuted.ToArgb());

    private static void EnsureThemeChrome()
    {
        int key = GetThemeChromeKey();
        if (_snapGuideDashPen != null && _themeChromeKey == key) return;

        _snapGuideDashPen?.Dispose();
        _themeDashPen?.Dispose();
        _textSelectionBrush?.Dispose();
        _placeholderBrush?.Dispose();

        var c = UiChrome.SurfaceTextPrimary;
        _snapGuideDashPen = new Pen(Color.FromArgb(150, c.R, c.G, c.B), 1f)
        {
            DashStyle = DashStyle.Dash,
            DashPattern = new[] { 6f, 4f }
        };
        _themeDashPen = new Pen(c, 1f) { DashStyle = DashStyle.Dash };
        // Strong accent fill so selection is obvious under cyan/white text + stroke
        var accent = UiChrome.AccentColor;
        _textSelectionBrush = new SolidBrush(Color.FromArgb(150, accent.R, accent.G, accent.B));
        _placeholderBrush = new SolidBrush(UiChrome.SurfaceTextMuted);
        _themeChromeKey = key;
    }

    /// <summary>Paints the text selection range (single- or multi-line) under the glyphs.</summary>
    private static void PaintTextSelectionHighlight(
        Graphics g, Point pos, string text, int start, int length,
        float fontSize, string fontFamily, bool bold, bool italic,
        float maxWidth, TextHAlign align, RectangleF textRect)
    {
        if (length <= 0 || string.IsNullOrEmpty(text)) return;
        start = Math.Clamp(start, 0, text.Length);
        int end = Math.Clamp(start + length, 0, text.Length);
        if (end <= start) return;

        var a = TextAnnotationPainter.GetCaretPoint(pos, text, start, fontSize, fontFamily, bold, italic, maxWidth, align);
        var b = TextAnnotationPainter.GetCaretPoint(pos, text, end, fontSize, fontFamily, bold, italic, maxWidth, align);
        float lineH = TextAnnotationPainter.GetFont(fontFamily, fontSize, bold, italic).GetHeight(g);
        lineH = Math.Max(lineH, 14f);

        var brush = GetTextSelectionBrush();
        if (Math.Abs(a.Y - b.Y) < 1.5f)
        {
            // Same line
            float x0 = Math.Min(a.X, b.X);
            float x1 = Math.Max(a.X, b.X);
            g.FillRectangle(brush, x0 - 1, a.Y, Math.Max(3f, x1 - x0 + 2), lineH);
        }
        else
        {
            // Multi-line: first partial, middle full rows, last partial
            float topY = Math.Min(a.Y, b.Y);
            float botY = Math.Max(a.Y, b.Y);
            PointF topPt = a.Y <= b.Y ? a : b;
            PointF botPt = a.Y <= b.Y ? b : a;

            float contentLeft = textRect.X + 2;
            float contentRight = textRect.Right - 2;
            float contentW = Math.Max(4f, contentRight - contentLeft);

            // First line: from start caret to right edge
            g.FillRectangle(brush, topPt.X - 1, topY, Math.Max(3f, contentRight - topPt.X + 1), lineH);
            // Middle full lines
            for (float y = topY + lineH; y < botY - 0.5f; y += lineH)
                g.FillRectangle(brush, contentLeft, y, contentW, lineH);
            // Last line: from left edge to end caret
            g.FillRectangle(brush, contentLeft, botY, Math.Max(3f, botPt.X - contentLeft + 2), lineH);
        }
    }

    private static Pen GetSnapGuideDashPen()
    {
        EnsureThemeChrome();
        return _snapGuideDashPen!;
    }

    private static Pen GetThemeDashPen()
    {
        EnsureThemeChrome();
        return _themeDashPen!;
    }

    private static SolidBrush GetTextSelectionBrush()
    {
        EnsureThemeChrome();
        return _textSelectionBrush!;
    }

    private static SolidBrush GetPlaceholderBrush()
    {
        EnsureThemeChrome();
        return _placeholderBrush!;
    }

    private void PaintGlobalSnapGuides(Graphics g)
    {
        if (!_snapGuideXVisible && !_snapGuideYVisible)
            return;

        g.SmoothingMode = SmoothingMode.None;
        int centerX = ClientSize.Width / 2;
        int centerY = ClientSize.Height / 2;
        var shadowPen = SnapGuideShadowPen;
        var guidePen = GetSnapGuideDashPen();

        if (_snapGuideXVisible)
        {
            g.DrawLine(shadowPen, centerX + 1, 0, centerX + 1, ClientSize.Height);
            g.DrawLine(guidePen, centerX, 0, centerX, ClientSize.Height);
        }

        if (_snapGuideYVisible)
        {
            g.DrawLine(shadowPen, 0, centerY + 1, ClientSize.Width, centerY + 1);
            g.DrawLine(guidePen, 0, centerY, ClientSize.Width, centerY);
        }

        g.SmoothingMode = SmoothingMode.AntiAlias;
    }

    /// <summary>Text annotation: uses DrawString for correct kerning. Shadow and stroke via offset draws.</summary>
    private static void PaintExcalidrawText(Graphics g, Point pos, string text, float fontSize, Color color,
        bool bold = true, bool italic = false, bool stroke = true, bool shadow = true, bool background = false, string fontFamily = UiChrome.DefaultFontFamily)
    {
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

        var style = FontStyle.Regular;
        if (bold) style |= FontStyle.Bold;
        if (italic) style |= FontStyle.Italic;
        var font = GetAnnotationFont(fontFamily, fontSize, style);
        {
            if (background)
            {
                var bgRect = MeasureTextRect(pos, text, fontSize, fontFamily, bold, italic, background: true);
                using var bgPath = SketchRenderer.RoundedRect(bgRect, 8f);
                if (shadow)
                {
                    using var shadowPath = SketchRenderer.RoundedRect(new RectangleF(bgRect.X + 2, bgRect.Y + 2, bgRect.Width, bgRect.Height), 8f);
                    g.FillPath(TextBackgroundShadowBrush, shadowPath);
                }
                g.FillPath(SketchRenderer.GetToolColorBrush(color), bgPath);
                if (stroke)
                    g.DrawPath(TextBackgroundStrokeThickPen, bgPath);
                color = UiChrome.OverlayWhite;
            }

            // Shadow: draw text offset in dark color at multiple offsets for soft effect
            if (shadow)
            {
                g.DrawString(text, font, TextShadowBrush1, pos.X + 2, pos.Y + 2);
                g.DrawString(text, font, TextShadowBrush2, pos.X + 3, pos.Y + 3);
            }

            // Stroke: draw text at small offsets in dark color to simulate outline
            if (stroke)
            {
                for (int ox = -1; ox <= 1; ox++)
                    for (int oy = -1; oy <= 1; oy++)
                        if (ox != 0 || oy != 0)
                            g.DrawString(text, font, TextStrokeBrush, pos.X + ox, pos.Y + oy);
            }

            // Main text
            g.DrawString(text, font, SketchRenderer.GetToolColorBrush(color), pos.X, pos.Y);
        }

        g.TextRenderingHint = TextRenderingHint.SystemDefault;
    }

    private static Font? _stepNumberFont;
    private static readonly SolidBrush StepNumberShadowBrush = new(Color.FromArgb(50, UiChrome.OverlayBlack));
    private static readonly Pen StepNumberInnerEdgePen = new(Color.FromArgb(40, UiChrome.OverlayWhite), 1f);
    private static readonly SolidBrush StepNumberDarkText = new(UiChrome.ToDrawingColor(Theme.AnnotationDarkInk));
    private static readonly SolidBrush StepNumberLightText = new(UiChrome.OverlayWhite);

    private static void PaintStepNumber(Graphics g, Point pos, int num, Color color, float opacity = 1f)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

        var font = _stepNumberFont ??= UiChrome.ChromeFont(11f, FontStyle.Bold);
        string text = num.ToString();
        var sz = g.MeasureString(text, font);

        // Size the badge to fit the number with padding
        float padX = 8f, padY = 4f;
        float w = Math.Max(sz.Width + padX * 2, sz.Height + padY * 2); // at least circular
        float h = sz.Height + padY * 2;
        float r = h / 2f; // fully rounded ends
        var rect = new RectangleF(pos.X - w / 2f, pos.Y - h / 2f, w, h);

        using var shadowPath = SketchRenderer.RoundedRect(
            new RectangleF(rect.X + 1, rect.Y + 2, rect.Width, rect.Height), r);
        using var bgPath = SketchRenderer.RoundedRect(rect, r);
        int luma = (color.R * 299 + color.G * 587 + color.B * 114) / 1000;

        if (opacity >= 1f)
        {
            g.FillPath(StepNumberShadowBrush, shadowPath);
            g.FillPath(SketchRenderer.GetToolColorBrush(color), bgPath);
            g.DrawPath(StepNumberInnerEdgePen, bgPath);
            var textBrush = luma > 140 ? StepNumberDarkText : StepNumberLightText;
            g.DrawString(text, font, textBrush, rect.X + (rect.Width - sz.Width) / 2f, rect.Y + (rect.Height - sz.Height) / 2f);
        }
        else
        {
            // Translucent ghost preview that follows the cursor before the click commits it.
            int a = (int)Math.Clamp(255 * opacity, 0, 255);
            using var shadow = new SolidBrush(Color.FromArgb((int)(50 * opacity), UiChrome.OverlayBlack));
            using var bg = new SolidBrush(Color.FromArgb(a, color.R, color.G, color.B));
            using var edge = new Pen(Color.FromArgb((int)(40 * opacity), UiChrome.OverlayWhite), 1f);
            g.FillPath(shadow, shadowPath);
            g.FillPath(bg, bgPath);
            g.DrawPath(edge, bgPath);
            var tc = luma > 140 ? Color.FromArgb(a, UiChrome.ToDrawingColor(Theme.AnnotationDarkInk)) : Color.FromArgb(a, UiChrome.OverlayWhite);
            using var textBrush = new SolidBrush(tc);
            g.DrawString(text, font, textBrush, rect.X + (rect.Width - sz.Width) / 2f, rect.Y + (rect.Height - sz.Height) / 2f);
        }

        g.TextRenderingHint = TextRenderingHint.SystemDefault;
        g.SmoothingMode = SmoothingMode.Default;
    }

    private void PaintPlacedMagnifier(Graphics g, Point pos, Rectangle srcRect)
    {
        PaintMagnifierAt(g, pos, srcRect, 1f);
    }

    private Rectangle GetMagnifierVisualBounds(MagnifierAnnotation mg)
    {
        int zoom = 3;
        int dstSize = mg.SrcRect.Width * zoom;
        int px = mg.Pos.X + 20;
        int py = mg.Pos.Y + 20;
        if (px + dstSize + 6 > ClientSize.Width) px = mg.Pos.X - 20 - dstSize;
        if (py + dstSize + 6 > ClientSize.Height) py = mg.Pos.Y - 20 - dstSize;
        return new Rectangle(px - 2, py - 2, dstSize + 4, dstSize + 4);
    }

    private static Rectangle GetMagnifierPaintBounds(Point pos, Rectangle srcRect, Size clientSize)
    {
        int zoom = 3;
        int dstSize = srcRect.Width * zoom;

        int px = pos.X + 20;
        int py = pos.Y + 20;
        if (!clientSize.IsEmpty)
        {
            if (px + dstSize + 6 > clientSize.Width) px = pos.X - 20 - dstSize;
            if (py + dstSize + 6 > clientSize.Height) py = pos.Y - 20 - dstSize;
        }
        else
        {
            int spread = dstSize + 34;
            return new Rectangle(pos.X - spread, pos.Y - spread, spread * 2, spread * 2);
        }

        var bounds = new Rectangle(px - 4, py - 4, dstSize + 8, dstSize + 8);
        bounds.Inflate(6, 6);
        return bounds;
    }

    private void PaintMagnifierAt(Graphics g, Point pos, Rectangle srcRect, float opacity)
    {
        int zoom = 3;
        int dstSize = srcRect.Width * zoom;

        int px = pos.X + 20;
        int py = pos.Y + 20;
        if (px + dstSize + 6 > ClientSize.Width) px = pos.X - 20 - dstSize;
        if (py + dstSize + 6 > ClientSize.Height) py = pos.Y - 20 - dstSize;

        var dstRect = new Rectangle(px, py, dstSize, dstSize);

        var state = g.Save();
        try
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var bgPath = new GraphicsPath())
            {
                bgPath.AddEllipse(new RectangleF(px - 2, py - 2, dstSize + 4, dstSize + 4));
                var bg = SketchRenderer.GetToolColorBrush(Color.FromArgb((int)(200 * opacity), UiChrome.SurfaceElevated.R, UiChrome.SurfaceElevated.G, UiChrome.SurfaceElevated.B));
                g.FillPath(bg, bgPath);
            }

            using var clipPath = new GraphicsPath();
            clipPath.AddEllipse(dstRect);
            g.SetClip(clipPath);
            g.InterpolationMode = InterpolationMode.NearestNeighbor;
            g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.Half;
            using (var sample = BuildMagnifierAnnotationSample(srcRect))
                g.DrawImage(sample, dstRect, new Rectangle(Point.Empty, sample.Size), GraphicsUnit.Pixel);

            int ccx = px + dstSize / 2, ccy = py + dstSize / 2;
            var crossPen = SketchRenderer.GetRoundCapPen(Color.FromArgb((int)(180 * opacity), UiChrome.SurfaceTextPrimary.R, UiChrome.SurfaceTextPrimary.G, UiChrome.SurfaceTextPrimary.B), 1f);
            g.DrawLine(crossPen, ccx - 8, ccy, ccx + 8, ccy);
            g.DrawLine(crossPen, ccx, ccy - 8, ccx, ccy + 8);

            g.SmoothingMode = SmoothingMode.AntiAlias;
            var borderPen = SketchRenderer.GetRoundCapPen(Color.FromArgb((int)(70 * opacity), UiChrome.SurfaceBorderStrong.R, UiChrome.SurfaceBorderStrong.G, UiChrome.SurfaceBorderStrong.B), 1f);
            g.DrawPath(borderPen, clipPath);
        }
        finally
        {
            g.Restore(state);
        }
    }

    /// <summary>Builds the small source tile seen through an annotation magnifier,
    /// including existing shapes while excluding other magnifiers to avoid recursion.</summary>
    private Bitmap BuildMagnifierAnnotationSample(Rectangle srcRect)
    {
        var sample = new Bitmap(srcRect.Width, srcRect.Height, PixelFormat.Format32bppPArgb);
        using var sg = Graphics.FromImage(sample);
        sg.CompositingMode = CompositingMode.SourceCopy;
        sg.DrawImage(_screenshot, new Rectangle(Point.Empty, sample.Size), srcRect, GraphicsUnit.Pixel);
        sg.CompositingMode = CompositingMode.SourceOver;
        sg.TranslateTransform(-srcRect.X, -srcRect.Y);

        for (int i = 0; i < _undoStack.Count; i++)
        {
            var annotation = _undoStack[i];
            if (i == _renderSkipIndex || annotation is MagnifierAnnotation
                || !GetAnnotationBounds(annotation).IntersectsWith(srcRect))
                continue;
            RenderAnnotationTo(sg, annotation);
        }

        return sample;
    }

    [ThreadStatic] private static System.Drawing.Imaging.ImageAttributes? _emojiOpacityAttr;
    [ThreadStatic] private static System.Drawing.Imaging.ColorMatrix? _emojiOpacityMatrix;

    private void PaintEmojiAnnotation(Graphics g, Point pos, string emoji, float size, float opacity = 1f)
    {
        var emojiBmp = _emojiRenderer.GetEmoji(emoji, size);

        if (opacity < 1f)
        {
            // Reuse a thread-static ImageAttributes + ColorMatrix to avoid 5 jagged-array allocs per frame.
            _emojiOpacityAttr ??= new System.Drawing.Imaging.ImageAttributes();
            _emojiOpacityMatrix ??= new System.Drawing.Imaging.ColorMatrix();
            _emojiOpacityMatrix.Matrix00 = 1f;
            _emojiOpacityMatrix.Matrix11 = 1f;
            _emojiOpacityMatrix.Matrix22 = 1f;
            _emojiOpacityMatrix.Matrix33 = opacity;
            _emojiOpacityMatrix.Matrix44 = 1f;
            _emojiOpacityAttr.SetColorMatrix(_emojiOpacityMatrix);
            g.DrawImage(emojiBmp, new Rectangle(pos.X, pos.Y, emojiBmp.Width, emojiBmp.Height),
                0, 0, emojiBmp.Width, emojiBmp.Height, GraphicsUnit.Pixel, _emojiOpacityAttr);
        }
        else
        {
            g.DrawImage(emojiBmp, pos.X, pos.Y);
        }
    }

    // Pre-cached annotation fonts (allocated once, reused every frame)
    private static readonly Dictionary<(string, float, FontStyle), Font> _annotationFontCache = new();
    private static Font GetAnnotationFont(string family, float size, FontStyle style)
    {
        var key = (family, size, style);
        if (_annotationFontCache.TryGetValue(key, out var cached))
            return cached;
        Font font;
        try { font = new Font(family, size, style); }
        catch { font = UiChrome.ChromeFont(size, style); }
        _annotationFontCache[key] = font;
        return font;
    }

    private static readonly SolidBrush TextShadowBrush1 = new(Color.FromArgb(50, UiChrome.OverlayBlack));
    private static readonly SolidBrush TextShadowBrush2 = new(Color.FromArgb(25, UiChrome.OverlayBlack));
    private static readonly SolidBrush TextStrokeBrush = new(Color.FromArgb(60, UiChrome.OverlayBlack));
    private static readonly SolidBrush TextBackgroundShadowBrush = new(Color.FromArgb(55, UiChrome.OverlayBlack));
    private static readonly Pen TextBackgroundStrokeThickPen = new(Color.FromArgb(60, UiChrome.OverlayBlack), 1.25f);
    private static readonly Pen _caretPen = new(UiChrome.OverlayBlack, 1.6f);
}
