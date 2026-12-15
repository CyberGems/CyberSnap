using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows.Forms;
using CyberSnap.Helpers;
using CyberSnap.Models;
using CyberSnap.Models.Commands;

namespace CyberSnap.Capture;

public sealed partial class RegionOverlayForm
{

    /// <summary>
    /// Renders the screenshot with all annotations in creation order (Excalidraw style).
    /// </summary>
    public Bitmap RenderAnnotatedBitmap()
    {
        // Always include every annotation (the overlay display bitmap may skip the live
        // ruler-pill target so chrome can paint it once with action buttons).
        var bitmap = new Bitmap(_bmpW, _bmpH, PixelFormat.Format32bppPArgb);
        using (var g = Graphics.FromImage(bitmap))
        {
            g.CompositingMode = CompositingMode.SourceCopy;
            g.DrawImage(_screenshot, new Rectangle(0, 0, _bmpW, _bmpH), 0, 0, _bmpW, _bmpH, GraphicsUnit.Pixel);
            g.CompositingMode = CompositingMode.SourceOver;
            RenderAnnotationsTo(g);
        }
        return bitmap;
    }

    /// <summary>
    /// Shared annotation rendering: iterates the typed undo stack and draws each annotation.
    /// Used by both on-screen paint and final bitmap rendering.
    /// </summary>
    private void RenderAnnotationsTo(Graphics g, int additionalSkipIndex = -1)
    {
        using var paintedBlurRegion = new Region();
        paintedBlurRegion.MakeEmpty();
        var highlightRegions = BuildHighlightRegions();
        var paintedHighlightColors = new HashSet<int>();

        try
        {
            for (int i = 0; i < _undoStack.Count; i++)
            {
                if (i == _renderSkipIndex || i == additionalSkipIndex) continue;
                switch (_undoStack[i])
                {
                    case BlurRect blur:
                        PaintBlurRectOnce(g, blur, paintedBlurRegion);
                        break;
                    case HighlightAnnotation h:
                        int colorKey = h.Color.ToArgb();
                        if (paintedHighlightColors.Add(colorKey) && highlightRegions.TryGetValue(colorKey, out var region))
                            PaintHighlightRegion(g, region, h.Color);
                        break;
                    default:
                        RenderAnnotationTo(g, _undoStack[i]);
                        break;
                }
            }
        }
        finally
        {
            foreach (var region in highlightRegions.Values)
                region.Dispose();
        }
    }

    private void RenderAnnotationTo(Graphics g, Annotation entry)
    {
        switch (entry)
        {
            case EraserFill ef:
                using (var brush = new SolidBrush(ef.Color))
                    g.FillRectangle(brush, ef.Rect);
                break;
            case BlurRect br:
                PaintBlurRect(g, br.Rect);
                break;
            case DrawStroke ds:
                SketchRenderer.DrawFreehandStroke(g, ds.Points, ds.Color, ds.StrokeWidth, AnnotationStrokeShadow);
                break;
            case HighlightAnnotation h:
                using (var path = SketchRenderer.RoundedRect(h.Rect, 5))
                using (var region = new Region(path))
                    PaintHighlightRegion(g, region, h.Color);
                break;
            case RectShapeAnnotation rs:
                AnnotationTransforms.DrawWithRectRotation(g, rs.Rect, rs.Rotation,
                    () => SketchRenderer.DrawRectShape(g, rs.Rect, rs.Color, AnnotationStrokeShadow, rs.StrokeWidth));
                break;
            case CircleShapeAnnotation cs:
                AnnotationTransforms.DrawWithRectRotation(g, cs.Rect, cs.Rotation,
                    () => SketchRenderer.DrawCircleShape(g, cs.Rect, cs.Color, AnnotationStrokeShadow, cs.StrokeWidth));
                break;
            case LineAnnotation ln:
                SketchRenderer.DrawLine(g, ln.From, ln.To, ln.Color, ln.From.GetHashCode(), AnnotationStrokeShadow, ln.StrokeWidth);
                break;
            case RulerAnnotation ra:
                PaintRuler(g, ra.From, ra.To);
                break;
            case ArrowAnnotation a:
                SketchRenderer.DrawArrow(g, a.From, a.To, a.Color, a.From.GetHashCode(), strokeShadow: AnnotationStrokeShadow, strokeWidth: a.StrokeWidth);
                break;
            case CurvedArrowAnnotation ca:
                SketchRenderer.DrawCurvedArrow(g, ca.Points, ca.Color, ca.Points.Count * 7919, AnnotationStrokeShadow, ca.StrokeWidth);
                break;
            case StepNumberAnnotation sn:
                PaintStepNumber(g, sn.Pos, sn.Number, sn.Color);
                break;
            case TextAnnotation ta:
                TextAnnotationPainter.Paint(g, ta);
                break;
            case MagnifierAnnotation ma:
                PaintPlacedMagnifier(g, ma.Pos, ma.SrcRect);
                break;
            case EmojiAnnotation ea:
                PaintEmojiAnnotation(g, ea.Pos, ea.Emoji, ea.Size);
                break;
        }
    }

    private Dictionary<int, Region> BuildHighlightRegions()
    {
        var regions = new Dictionary<int, Region>();
        for (int i = 0; i < _undoStack.Count; i++)
        {
            if (i == _renderSkipIndex) continue;
            if (_undoStack[i] is not HighlightAnnotation highlight || highlight.Rect.Width <= 0 || highlight.Rect.Height <= 0)
                continue;

            int colorKey = highlight.Color.ToArgb();
            if (!regions.TryGetValue(colorKey, out var region))
            {
                region = new Region();
                region.MakeEmpty();
                regions[colorKey] = region;
            }

            using var path = SketchRenderer.RoundedRect(highlight.Rect, 5);
            region.Union(path);
        }
        return regions;
    }

    private static void PaintHighlightRegion(Graphics g, Region region, Color color)
    {
        var state = g.Save();
        try
        {
            g.SetClip(region, CombineMode.Replace);
            var brush = SketchRenderer.GetToolColorBrush(Color.FromArgb(92, color.R, color.G, color.B));
            g.FillRegion(brush, region);
        }
        finally
        {
            g.Restore(state);
        }
    }

    private void PaintBlurRectOnce(Graphics g, BlurRect blur, Region paintedBlurRegion)
    {
        if (blur.Rect.Width <= 0 || blur.Rect.Height <= 0)
            return;

        using var drawRegion = new Region(blur.Rect);
        drawRegion.Exclude(paintedBlurRegion);

        var state = g.Save();
        try
        {
            g.SetClip(drawRegion, CombineMode.Replace);
            PaintBlurRect(g, blur.Rect);
        }
        finally
        {
            g.Restore(state);
        }

        paintedBlurRegion.Union(blur.Rect);
    }
}
