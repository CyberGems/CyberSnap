using System.Drawing;
using System.Drawing.Text;
using CyberSnap.Helpers;
using CyberSnap.Models;

namespace CyberSnap.Tests;

public class TextLayoutWrapTests
{
    private const string FontFamilyName = "Segoe UI";
    private const float FontSize = 16f;

    private static Font NewFont() => new(FontFamilyName, FontSize, FontStyle.Regular, GraphicsUnit.Pixel);

    private static float LineWidth(Graphics g, string line, Font font) =>
        g.MeasureString(line.Length > 0 ? line : " ", font).Width;

    [Fact]
    public void AutoWidthKeepsHardLinesAndExactSpans()
    {
        using var font = NewFont();
        string text = "first line\nsecond long line\n\nfourth";

        var lines = TextAnnotationPainter.LayoutLines(text, font, 0f);
        Assert.Equal(new[] { "first line", "second long line", "", "fourth" }, lines);

        var ranges = TextAnnotationPainter.LayoutLineRanges(text, font, 0f);
        Assert.Equal(lines, ranges.ConvertAll(r => r.Text));
        foreach (var r in ranges)
            Assert.Equal(r.Text, text.Substring(r.Start, r.End - r.Start));
        for (int i = 0; i + 1 < ranges.Count; i++)
            Assert.Equal(ranges[i].End + 1, ranges[i + 1].Start);
    }

    [Fact]
    public void LongUrlWrapsWithinMaxWidthWithoutDroppingCharacters()
    {
        using var font = NewFont();
        string text = "https://example.com/docs?" + new string('a', 180) + "=1";
        float maxWidth = 140f;

        var ranges = TextAnnotationPainter.LayoutLineRanges(text, font, maxWidth);
        Assert.True(ranges.Count > 2);

        using var bmp = new Bitmap(1, 1);
        using var g = Graphics.FromImage(bmp);
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

        foreach (var r in ranges)
        {
            Assert.True(r.Text.Length > 0);
            Assert.True(LineWidth(g, r.Text, font) <= maxWidth,
                $"wrapped line '{r.Text}' exceeds maxWidth");
            Assert.Equal(r.Text, text.Substring(r.Start, r.End - r.Start));
        }
        for (int i = 0; i + 1 < ranges.Count; i++)
            Assert.Equal(ranges[i].End, ranges[i + 1].Start);
        Assert.Equal(text, string.Concat(ranges.Select(r => r.Text)));
    }

    [Fact]
    public void CjkWithoutSpacesWrapsBetweenClustersIncludingSurrogatePairs()
    {
        using var font = NewFont();
        string text = "这是一段没有空格的中文文本\U00020000\U00020001用来验证自动换行功能是否正常";
        float maxWidth = 96f;

        var ranges = TextAnnotationPainter.LayoutLineRanges(text, font, maxWidth);
        Assert.True(ranges.Count > 2);

        using var bmp = new Bitmap(1, 1);
        using var g = Graphics.FromImage(bmp);
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

        foreach (var r in ranges)
        {
            Assert.False(char.IsLowSurrogate(r.Text[0]), "line starts with a low surrogate half");
            Assert.False(char.IsHighSurrogate(r.Text[^1]), "line ends with a high surrogate half");
            Assert.True(LineWidth(g, r.Text, font) <= maxWidth);
        }
        Assert.Equal(text, string.Concat(ranges.Select(r => r.Text)));
    }

    [Fact]
    public void CaretAndHitTestingRoundTripAcrossSoftWrappedLines()
    {
        using var font = NewFont();
        var font2 = TextAnnotationPainter.GetFont(FontFamilyName, FontSize, false, false);
        string text = "Intro word https://example.com/" + new string('z', 90)
            + " tail 中文没有空格字符自动换行结尾";
        float maxWidth = 170f;
        Assert.Equal(font.Size, font2.Size);
        Assert.Equal(font.Unit, font2.Unit);
        Assert.Equal(font.Height, font2.Height);
        Assert.Equal(TextAnnotationPainter.LayoutLineRanges(text, font, maxWidth),
            TextAnnotationPainter.LayoutLineRanges(text, font2, maxWidth));
        var pos = new Point(15, 20);

        foreach (TextHAlign align in new[] { TextHAlign.Left, TextHAlign.Center, TextHAlign.Right })
        {
            var ranges = TextAnnotationPainter.LayoutLineRanges(text, font, maxWidth);
            Assert.True(ranges.Count > 3);

            for (int lineIdx = 0; lineIdx < ranges.Count; lineIdx++)
            {
                var r = ranges[lineIdx];
                int from = lineIdx == 0 ? r.Start : Math.Max(r.Start, ranges[lineIdx - 1].End + 1);
                for (int idx = from; idx <= r.End; idx++)
                {
                    var left = TextAnnotationPainter.GetCaretPoint(
                        pos, text, idx, FontSize, FontFamilyName, false, false, maxWidth, align);
                    float targetX;
                    if (idx < r.End)
                    {
                        var right = TextAnnotationPainter.GetCaretPoint(
                            pos, text, idx + 1, FontSize, FontFamilyName, false, false, maxWidth, align);
                        Assert.True(Math.Abs(left.Y - right.Y) < 0.2f,
                            $"idx={idx} align={align} r=({r.Start},{r.End},'{r.Text}') left={left} right={right}");
                        targetX = (left.X + right.X) / 2f;
                    }
                    else
                    {
                        targetX = left.X;
                    }
                    var hitPoint = new Point((int)MathF.Floor(targetX), (int)MathF.Floor(left.Y) + 2);
                    int hit = TextAnnotationPainter.GetCharIndexAt(
                        pos, hitPoint, text, FontSize, FontFamilyName, false, false, maxWidth, align);
                    Assert.True(hit == idx,
                        $"expected {idx}, got {hit} (align={align}, lineIdx={lineIdx}, r=({r.Start},{r.End}), left={left}, targetX={targetX})");
                }
            }
        }
    }

    [Fact]
    public void MeasureHeightGrowsWhenLongWordWraps()
    {
        string text = new string('x', 120);
        float fontSize = 18f;
        var autoRect = TextAnnotationPainter.Measure(new Point(0, 0), text, fontSize,
            FontFamilyName, true, false, false, 0f, TextHAlign.Left);
        var wrappedRect = TextAnnotationPainter.Measure(new Point(0, 0), text, fontSize,
            FontFamilyName, true, false, false, 160f, TextHAlign.Left);

        Assert.True(wrappedRect.Width < autoRect.Width, "wrapping bounds the text width");
        Assert.True(wrappedRect.Height > autoRect.Height, "wrapping adds lines and height");
    }
}
