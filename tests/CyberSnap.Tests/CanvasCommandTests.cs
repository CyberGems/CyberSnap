using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.ExceptionServices;
using CyberSnap.Models;
using CyberSnap.Models.Commands;
using CyberSnap.UI.Controls;

namespace CyberSnap.Tests;

/// <summary>
/// Canvas-wide commands: resizing keeps an auto-fitted view fitted but leaves a manual
/// zoom/pan alone, erasing saves and restores the exact pixels it clears, and rotating
/// keeps the image center while flipping leaves the view untouched.
/// </summary>
public class CanvasCommandTests
{
    private sealed class TestContext : IEditorContext, IDisposable
    {
        private Bitmap _bitmap;

        public TestContext(Bitmap bitmap) => _bitmap = bitmap;

        public Bitmap BaseBitmap
        {
            get => _bitmap;
            set
            {
                if (ReferenceEquals(_bitmap, value)) return;
                var old = _bitmap;
                _bitmap = value;
                old.Dispose();
            }
        }

        public List<Annotation> Annotations { get; } = new();

        public int Invalidations { get; private set; }

        public void Invalidate() => Invalidations++;

        public void Dispose() => _bitmap.Dispose();
    }

    [Fact]
    public void EraseCommandClearsAndRestoresTheSelectedRegion()
    {
        var eraseRect = new Rectangle(5, 4, 8, 6);
        using var ctx = new TestContext(CreatePatternBitmap(24, 16, PixelFormat.Format32bppArgb));
        var before = CapturePixels(ctx.BaseBitmap);
        using var command = new EraseCommand(eraseRect);

        command.Apply(ctx);

        AssertPixelsEqual(before, ctx.BaseBitmap, excluded: eraseRect);
        for (int y = eraseRect.Top; y < eraseRect.Bottom; y++)
        for (int x = eraseRect.Left; x < eraseRect.Right; x++)
            Assert.Equal(0, ctx.BaseBitmap.GetPixel(x, y).ToArgb());

        command.Revert(ctx);
        AssertPixelsEqual(before, ctx.BaseBitmap);

        // Redo reuses the saved pixels, so the second apply and revert match the first ones.
        command.Apply(ctx);
        for (int y = eraseRect.Top; y < eraseRect.Bottom; y++)
        for (int x = eraseRect.Left; x < eraseRect.Right; x++)
            Assert.Equal(0, ctx.BaseBitmap.GetPixel(x, y).ToArgb());

        command.Revert(ctx);
        AssertPixelsEqual(before, ctx.BaseBitmap);
        Assert.Equal(4, ctx.Invalidations);
    }

    [Fact]
    public void EraseCommandConvertsToAlphaFormatAndRestoresPixelsOnRevert()
    {
        var eraseRect = new Rectangle(3, 2, 7, 5);
        var original = CreatePatternBitmap(20, 12, PixelFormat.Format24bppRgb);
        var before = CapturePixels(original);
        using var ctx = new TestContext(original);
        using var command = new EraseCommand(eraseRect);

        command.Apply(ctx);

        Assert.NotSame(original, ctx.BaseBitmap);
        Assert.Equal(PixelFormat.Format32bppPArgb, ctx.BaseBitmap.PixelFormat);
        Assert.Equal(new Size(20, 12), ctx.BaseBitmap.Size);
        AssertPixelsEqual(before, ctx.BaseBitmap, excluded: eraseRect);
        for (int y = eraseRect.Top; y < eraseRect.Bottom; y++)
        for (int x = eraseRect.Left; x < eraseRect.Right; x++)
            Assert.Equal(0, ctx.BaseBitmap.GetPixel(x, y).ToArgb());

        var converted = ctx.BaseBitmap;
        command.Revert(ctx);

        Assert.Same(converted, ctx.BaseBitmap);
        AssertPixelsEqual(before, ctx.BaseBitmap);
    }

    [Fact]
    public void ResizeCanvasCommandRefitsFittedViewAndRevertRestoresIt()
    {
        RunSta(() =>
        {
            using var canvas = new AnnotationCanvas(new Bitmap(200, 100));
            canvas.Size = new Size(400, 300);
            canvas.ZoomFit();
            double fittedZoom = canvas.Zoom;

            Assert.True(canvas.ViewFitsWindow);
            Assert.Equal(1.9, fittedZoom, 3);

            using var command = new ResizeCanvasCommand(400, 100, false, AnchorPosition.TopLeft);
            command.Apply(canvas);

            Assert.Equal(new Size(400, 100), canvas.BaseBitmap.Size);
            Assert.True(canvas.ViewFitsWindow);
            Assert.Equal(0.95, canvas.Zoom, 3);

            command.Revert(canvas);

            Assert.Equal(new Size(200, 100), canvas.BaseBitmap.Size);
            Assert.True(canvas.ViewFitsWindow);
            Assert.Equal(fittedZoom, canvas.Zoom, 3);
        });
    }

    [Fact]
    public void ResizeCanvasCommandKeepsManualZoomAndPanOnApplyAndRevert()
    {
        RunSta(() =>
        {
            using var canvas = new AnnotationCanvas(new Bitmap(200, 100));
            canvas.Size = new Size(400, 300);
            canvas.ZoomTo(0.5, new Point(120, 80));
            double manualZoom = canvas.Zoom;
            var manualPan = canvas.Pan;

            Assert.False(canvas.ViewFitsWindow);

            using var command = new ResizeCanvasCommand(400, 100, true, AnchorPosition.TopLeft);
            command.Apply(canvas);

            Assert.False(canvas.ViewFitsWindow);
            Assert.Equal(manualZoom, canvas.Zoom, 3);
            Assert.Equal(manualPan, canvas.Pan);

            command.Revert(canvas);

            Assert.False(canvas.ViewFitsWindow);
            Assert.Equal(manualZoom, canvas.Zoom, 3);
            Assert.Equal(manualPan, canvas.Pan);
        });
    }

    [Fact]
    public void TransformCanvasCommandRotate90SwapsSizeAndPreservesImageCenter()
    {
        RunSta(() =>
        {
            using var canvas = new AnnotationCanvas(new Bitmap(200, 100));
            canvas.Size = new Size(400, 300);
            canvas.ZoomFit();
            double zoom = canvas.Zoom;
            var fittedPan = canvas.Pan;

            Assert.True(canvas.ViewFitsWindow);
            Assert.Equal(10f, fittedPan.X, 3);
            Assert.Equal(55f, fittedPan.Y, 3);

            using var command = new TransformCanvasCommand(CanvasTransformKind.Rotate90Clockwise);
            command.Apply(canvas);

            Assert.Equal(new Size(100, 200), canvas.BaseBitmap.Size);
            Assert.Equal(zoom, canvas.Zoom, 3);
            Assert.False(canvas.ViewFitsWindow);
            Assert.Equal(fittedPan.X + 95f, canvas.Pan.X, 3);
            Assert.Equal(fittedPan.Y - 95f, canvas.Pan.Y, 3);

            command.Revert(canvas);

            Assert.Equal(new Size(200, 100), canvas.BaseBitmap.Size);
            Assert.Equal(zoom, canvas.Zoom, 3);
            Assert.False(canvas.ViewFitsWindow);
            Assert.Equal(fittedPan.X, canvas.Pan.X, 3);
            Assert.Equal(fittedPan.Y, canvas.Pan.Y, 3);
        });
    }

    [Fact]
    public void TransformCanvasCommandFlipKeepsFittedViewAndMirrorsPixels()
    {
        RunSta(() =>
        {
            var source = CreatePatternBitmap(4, 2, PixelFormat.Format32bppArgb);
            var leftColor = source.GetPixel(0, 0);
            var rightColor = source.GetPixel(3, 0);
            using var canvas = new AnnotationCanvas(source);
            canvas.Size = new Size(400, 300);
            canvas.ZoomFit();
            double zoom = canvas.Zoom;
            var fittedPan = canvas.Pan;

            Assert.True(canvas.ViewFitsWindow);

            using var command = new TransformCanvasCommand(CanvasTransformKind.FlipHorizontal);
            command.Apply(canvas);

            Assert.Equal(new Size(4, 2), canvas.BaseBitmap.Size);
            Assert.Equal(zoom, canvas.Zoom, 3);
            Assert.Equal(fittedPan, canvas.Pan);
            Assert.True(canvas.ViewFitsWindow);
            Assert.Equal(rightColor.ToArgb(), canvas.BaseBitmap.GetPixel(0, 0).ToArgb());
            Assert.Equal(leftColor.ToArgb(), canvas.BaseBitmap.GetPixel(3, 0).ToArgb());

            command.Revert(canvas);

            Assert.Equal(new Size(4, 2), canvas.BaseBitmap.Size);
            Assert.Equal(zoom, canvas.Zoom, 3);
            Assert.Equal(fittedPan, canvas.Pan);
            Assert.True(canvas.ViewFitsWindow);
            Assert.Equal(leftColor.ToArgb(), canvas.BaseBitmap.GetPixel(0, 0).ToArgb());
        });
    }

    private static Bitmap CreatePatternBitmap(int width, int height, PixelFormat format)
    {
        var bitmap = new Bitmap(width, height, format);
        for (int y = 0; y < height; y++)
        for (int x = 0; x < width; x++)
            bitmap.SetPixel(x, y, Color.FromArgb(255, (x * 9) % 256, (y * 13) % 256, (x * 5 + y * 7) % 256));
        return bitmap;
    }

    private static Color[,] CapturePixels(Bitmap bitmap)
    {
        var pixels = new Color[bitmap.Width, bitmap.Height];
        for (int y = 0; y < bitmap.Height; y++)
        for (int x = 0; x < bitmap.Width; x++)
            pixels[x, y] = bitmap.GetPixel(x, y);
        return pixels;
    }

    private static void AssertPixelsEqual(Color[,] expected, Bitmap actual, Rectangle? excluded = null)
    {
        for (int y = 0; y < actual.Height; y++)
        for (int x = 0; x < actual.Width; x++)
        {
            if (excluded is Rectangle region && region.Contains(x, y))
                continue;
            Assert.Equal(expected[x, y].ToArgb(), actual.GetPixel(x, y).ToArgb());
        }
    }

    private static void RunSta(Action action)
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try { action(); }
            catch (Exception error) { failure = error; }
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(15)), "Canvas command checks must finish without a message loop.");
        if (failure is not null) ExceptionDispatchInfo.Capture(failure).Throw();
    }
}
