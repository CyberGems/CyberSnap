using System.Drawing;
using CyberSnap.Models;
using CyberSnap.Models.Commands;

namespace CyberSnap.Tests;

/// <summary>
/// AnnotationTransforms.Scale must translate every annotation type, so resizing a
/// selection keeps magnifiers, wrapped text and emoji proportions instead of leaving
/// stale source rects or fixed widths behind.
/// </summary>
public class EditorTransformTests
{
    [Fact]
    public void ScaleTranslatesMagnifierPositionAndSourceRect()
    {
        var source = new MagnifierAnnotation(new Point(10, 20), new Rectangle(5, 5, 40, 30));
        var scaled = AnnotationTransforms.Scale(
            source, new Rectangle(0, 0, 100, 100), new Rectangle(200, 200, 200, 200));

        var result = Assert.IsType<MagnifierAnnotation>(scaled);
        Assert.Equal(new Point(220, 240), result.Pos);
        Assert.Equal(new Rectangle(210, 210, 80, 60), result.SrcRect);
    }

    [Fact]
    public void ScaleGrowsWrappedTextWidthAndKeepsAutoWidthAtZero()
    {
        var wrapped = new TextAnnotation(
            new Point(10, 10), "hello", 20f, Color.Black,
            false, false, false, false, false, "Segoe UI",
            TextHAlign.Left, 120f);
        var scaled = AnnotationTransforms.Scale(
            wrapped, new Rectangle(0, 0, 100, 100), new Rectangle(200, 200, 200, 200));

        var result = Assert.IsType<TextAnnotation>(scaled);
        Assert.Equal(new Point(220, 220), result.Pos);
        Assert.Equal(40f, result.FontSize);
        Assert.Equal(240f, result.MaxWidth);

        var auto = new TextAnnotation(
            new Point(0, 0), "hello", 20f, Color.Black,
            false, false, false, false, false, "Segoe UI");
        var scaledAuto = AnnotationTransforms.Scale(
            auto, new Rectangle(0, 0, 100, 100), new Rectangle(200, 200, 200, 200));

        Assert.Equal(0f, Assert.IsType<TextAnnotation>(scaledAuto).MaxWidth);
    }

    [Fact]
    public void EmojiBoundsMatchThePaintedGlyphRectangle()
    {
        // PaintEmoji draws at Pos with the renderer's (size * 1.4) + 4 tile, so the
        // selection/hover box must describe exactly that rectangle.
        var expected = new RectangleF(10f, 20f, (int)(30f * 1.4f) + 4, (int)(30f * 1.4f) + 4);
        var bounds = AnnotationTransforms.GetBounds(
            new EmojiAnnotation(new Point(10, 20), "\U0001F600", 30f));

        Assert.Equal(Rectangle.Round(expected), bounds);
    }
}