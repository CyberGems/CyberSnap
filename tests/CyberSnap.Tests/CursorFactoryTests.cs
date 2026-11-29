using System.Drawing;
using CyberSnap.Helpers;

namespace CyberSnap.Tests;

public sealed class CursorFactoryTests
{
    [Theory]
    [InlineData(96, false)]
    [InlineData(96, true)]
    [InlineData(120, false)]
    [InlineData(120, true)]
    [InlineData(144, false)]
    [InlineData(144, true)]
    [InlineData(192, false)]
    [InlineData(192, true)]
    public void GrabCursors_HaveValidHotspotsAndContrastPixels(int dpi, bool closed)
    {
        using var bmp = CursorFactory.RenderGrabBitmap(closed, dpi, out var hotspot);

        Assert.Equal(bmp.Width, bmp.Height);
        Assert.True(bmp.Width >= 32);
        Assert.InRange(hotspot.X, 0, bmp.Width - 1);
        Assert.InRange(hotspot.Y, 0, bmp.Height - 1);

        bool hasWhiteInterior = false;
        bool hasBlackOutline = false;
        for (int y = 0; y < bmp.Height; y++)
        {
            for (int x = 0; x < bmp.Width; x++)
            {
                var p = bmp.GetPixel(x, y);
                if (p.A == 255 && p.R == 255 && p.G == 255 && p.B == 255)
                    hasWhiteInterior = true;
                else if (p.A == 255 && p.R == 0 && p.G == 0 && p.B == 0)
                    hasBlackOutline = true;
            }
        }

        Assert.True(hasWhiteInterior);
        Assert.True(hasBlackOutline);
        Assert.Equal(255, bmp.GetPixel(hotspot.X, hotspot.Y).A);

        var wfCursor = closed ? CursorFactory.GetGrabbingCursor(dpi) : CursorFactory.GetGrabCursor(dpi);
        Assert.NotNull(wfCursor);
        Assert.NotEqual(IntPtr.Zero, wfCursor.Handle);
        Assert.Equal(hotspot, wfCursor.HotSpot);

        System.Windows.Input.Cursor? wpfCursor = null;
        Exception? staException = null;
        var thread = new Thread(() =>
        {
            try
            {
                wpfCursor = closed ? CursorFactory.GetWpfGrabbingCursor(dpi) : CursorFactory.GetWpfGrabCursor(dpi);
            }
            catch (Exception ex)
            {
                staException = ex;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        Assert.Null(staException);
        Assert.NotNull(wpfCursor);
    }

    [Theory]
    [InlineData(96)]
    [InlineData(120)]
    public void OpenAndClosedSprites_AlignAtWristAndShareHotspot(int dpi)
    {
        using var openBmp = CursorFactory.RenderGrabBitmap(closed: false, dpi, out var openHotspot);
        using var closedBmp = CursorFactory.RenderGrabBitmap(closed: true, dpi, out var closedHotspot);

        Assert.Equal(openHotspot, closedHotspot);

        var (openMaxY, openMinX, openMaxX) = FindWristBottomBounds(openBmp);
        var (closedMaxY, closedMinX, closedMaxX) = FindWristBottomBounds(closedBmp);

        Assert.Equal(openMaxY, closedMaxY);
        Assert.Equal(openMinX, closedMinX);
        Assert.Equal(openMaxX, closedMaxX);
    }

    [Fact]
    public void GrabCursors_NormalizeInvalidDpiAndCacheInstances()
    {
        var base96 = CursorFactory.GetGrabCursor(96);
        Assert.Same(base96, CursorFactory.GetGrabCursor(0));
        Assert.Same(base96, CursorFactory.GetGrabCursor(-1));

        var open120 = CursorFactory.GetGrabCursor(120);
        Assert.Same(open120, CursorFactory.GetGrabCursor(120));
        Assert.NotSame(open120, CursorFactory.GetGrabbingCursor(120));

        var wpf120 = CursorFactory.GetWpfGrabCursor(120);
        Assert.Same(wpf120, CursorFactory.GetWpfGrabCursor(120));
        Assert.NotSame(wpf120, CursorFactory.GetWpfGrabbingCursor(120));
    }

    private static (int MaxY, int MinX, int MaxX) FindWristBottomBounds(Bitmap bmp)
    {
        int maxY = -1;
        for (int y = bmp.Height - 1; y >= 0; y--)
        {
            for (int x = 0; x < bmp.Width; x++)
            {
                if (bmp.GetPixel(x, y).A > 0)
                {
                    maxY = y;
                    break;
                }
            }
            if (maxY >= 0) break;
        }

        int minX = int.MaxValue;
        int maxX = -1;
        for (int x = 0; x < bmp.Width; x++)
        {
            if (bmp.GetPixel(x, maxY).A > 0)
            {
                if (x < minX) minX = x;
                if (x > maxX) maxX = x;
            }
        }
        return (maxY, minX, maxX);
    }
}
