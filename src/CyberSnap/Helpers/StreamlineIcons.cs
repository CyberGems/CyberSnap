using System.Collections.Concurrent;
using System.Drawing;
using System.Drawing.Imaging;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows;
using DrawingColor = System.Drawing.Color;
using DrawingGraphics = System.Drawing.Graphics;
using DrawingPixelFormat = System.Drawing.Imaging.PixelFormat;
using DrawingRectangle = System.Drawing.Rectangle;
using MediaColor = System.Windows.Media.Color;
using MediaBrushes = System.Windows.Media.Brushes;
using MediaRect = System.Windows.Rect;

namespace CyberSnap.Helpers;

/// <summary>
/// Shared icon facade backed by Microsoft Fluent UI System Icons SVG path data.
/// Normal state uses Regular; active/hover/selected uses Filled.
/// </summary>
public static class StreamlineIcons
{
    private const int ViewBoxSize = 20;
    private const double RenderInsetRatio = 0.06;
    private const int GdiBitmapCacheLimit = 256;
    private static readonly ConcurrentDictionary<string, BitmapSource?> WpfCache = new();
    private static readonly ConcurrentDictionary<string, ImageSource?> VectorImageCache = new();
    private static readonly ConcurrentDictionary<string, Geometry?> GeometryCache = new();
    private static readonly ConcurrentDictionary<string, Bitmap> GdiBitmapCache = new();

    public static void Preload()
    {
        _ = FluentIconData.Icons.Count;
    }

    public static Bitmap? GetIcon(string id, bool active = false)
        => RenderBitmap(id, UiChrome.OverlayWhite, 32, active);

    public static Bitmap? RenderBitmap(string id, DrawingColor color, int size, bool active = false)
    {
        var source = RenderWpf(id, color, size, active);
        if (source is null)
            return null;

        return CreateGdiBitmap(source);
    }

    private static Bitmap CreateGdiBitmap(BitmapSource source)
    {
        var bitmap = new Bitmap(source.PixelWidth, source.PixelHeight, DrawingPixelFormat.Format32bppPArgb);
        var rect = new DrawingRectangle(0, 0, bitmap.Width, bitmap.Height);
        var data = bitmap.LockBits(rect, ImageLockMode.WriteOnly, DrawingPixelFormat.Format32bppPArgb);
        try
        {
            source.CopyPixels(Int32Rect.Empty, data.Scan0, data.Stride * data.Height, data.Stride);
        }
        finally
        {
            bitmap.UnlockBits(data);
        }

        return bitmap;
    }

    private static Bitmap? GetCachedGdiBitmap(string id, DrawingColor color, int size, bool active)
    {
        var key = $"{id}|{active}|{color.ToArgb()}|{size}";
        if (GdiBitmapCache.TryGetValue(key, out var cached))
            return cached;

        var source = RenderWpf(id, color, size, active);
        if (source is null)
            return null;

        var fresh = CreateGdiBitmap(source);
        if (GdiBitmapCache.Count >= GdiBitmapCacheLimit)
        {
            // Bounded cache: drop everything when full. Icons re-render lazily.
            foreach (var entry in GdiBitmapCache)
            {
                if (GdiBitmapCache.TryRemove(entry.Key, out var removed))
                    removed.Dispose();
            }
        }

        if (GdiBitmapCache.TryAdd(key, fresh))
            return fresh;

        // Lost the add race: dispose ours and return whatever the cache holds.
        fresh.Dispose();
        return GdiBitmapCache.TryGetValue(key, out var winner) ? winner : null;
    }

    public static bool HasIcon(string id) => FluentIconData.Icons.ContainsKey(id);

    internal static void DrawIconUnscaled(DrawingGraphics graphics, string id, DrawingColor color,
        int size, int x, int y, bool active)
    {
        var bitmap = GetCachedGdiBitmap(id, color, size, active);
        if (bitmap is not null)
            graphics.DrawImageUnscaled(bitmap, x, y);
    }

    public static void DrawIcon(DrawingGraphics g, string id, RectangleF bounds, DrawingColor color, float iconInset = 7f, bool active = false, bool flipHorizontal = false)
    {
        int width = Math.Max(1, (int)Math.Ceiling(bounds.Width - iconInset * 2f));
        int height = Math.Max(1, (int)Math.Ceiling(bounds.Height - iconInset * 2f));
        int size = Math.Max(width, height);
        var bitmap = GetCachedGdiBitmap(id, color, size, active);
        if (bitmap is null)
            return;

        var dest = new RectangleF(
            bounds.X + iconInset,
            bounds.Y + iconInset,
            bounds.Width - iconInset * 2f,
            bounds.Height - iconInset * 2f);
        g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
        if (flipHorizontal)
        {
            var state = g.Save();
            g.TranslateTransform(dest.X + dest.Width / 2f, dest.Y + dest.Height / 2f);
            g.ScaleTransform(-1f, 1f);
            g.DrawImage(bitmap, new RectangleF(-dest.Width / 2f, -dest.Height / 2f, dest.Width, dest.Height));
            g.Restore(state);
        }
        else
        {
            g.DrawImage(bitmap, dest);
        }
    }

    public static BitmapSource? RenderWpf(string id, DrawingColor color, int size, bool active = false)
    {
        var key = $"{id}|{active}|{color.ToArgb()}|{size}";
        return WpfCache.GetOrAdd(key, _ => RenderWpfUncached(id, color, size, active));
    }

    /// <summary>Frozen 20×20 viewbox geometry. Bind to a Path with Stretch=Uniform for a sharp glyph.</summary>
    public static Geometry? GetGeometry(string id, bool active = false)
    {
        if (!FluentIconData.Icons.TryGetValue(id, out var icon))
            return null;

        var pathData = active ? icon.Filled : icon.Regular;
        if (string.IsNullOrWhiteSpace(pathData))
            return null;

        return GeometryCache.GetOrAdd($"{id}|{active}", _ => ParseGeometry(pathData));
    }

    /// <summary>
    /// Vector image source for WPF images: crisp at any DPI, unlike the fixed-size
    /// 96-DPI bitmaps from <see cref="RenderWpf"/>. Keeps the same 6% inset so the
    /// icon size does not change.
    /// </summary>
    public static ImageSource? CreateWpfImageSource(string id, DrawingColor color, bool active = false)
    {
        var key = $"{id}|{active}|{color.ToArgb()}";
        return VectorImageCache.GetOrAdd(key, _ => BuildWpfImageSource(id, color, active));
    }

    private static ImageSource? BuildWpfImageSource(string id, DrawingColor color, bool active)
    {
        var geometry = GetGeometry(id, active);
        if (geometry is null)
            return null;

        var brush = new SolidColorBrush(MediaColor.FromArgb(color.A, color.R, color.G, color.B));
        brush.Freeze();

        var scale = 1 - RenderInsetRatio * 2;
        var offset = ViewBoxSize * RenderInsetRatio;

        var group = new DrawingGroup();
        using (var context = group.Open())
        {
            // The transparent rectangle keeps every icon in the same 20-unit viewbox.
            context.DrawRectangle(MediaBrushes.Transparent, null, new MediaRect(0, 0, ViewBoxSize, ViewBoxSize));
            context.PushTransform(new MatrixTransform(scale, 0, 0, scale, offset, offset));
            context.DrawGeometry(brush, null, geometry);
            context.Pop();
        }
        group.Freeze();

        var image = new DrawingImage(group);
        image.Freeze();
        return image;
    }

    private static BitmapSource? RenderWpfUncached(string id, DrawingColor color, int size, bool active)
    {
        if (!FluentIconData.Icons.TryGetValue(id, out var icon))
            return null;

        var pathData = active ? icon.Filled : icon.Regular;
        if (string.IsNullOrWhiteSpace(pathData))
            return null;

        var geometryKey = $"{id}|{active}";
        var geometry = GeometryCache.GetOrAdd(geometryKey, _ => ParseGeometry(pathData));
        if (geometry is null)
            return null;

        var brush = new SolidColorBrush(MediaColor.FromArgb(color.A, color.R, color.G, color.B));
        brush.Freeze();

        var drawing = new GeometryDrawing(brush, null, geometry);
        var group = new DrawingGroup();
        group.Children.Add(drawing);

        double inset = Math.Max(1.0, size * 0.06);
        double scale = (size - inset * 2) / ViewBoxSize;
        group.Transform = new TransformGroup
        {
            Children =
            {
                new ScaleTransform(scale, scale),
                new TranslateTransform(inset, inset)
            }
        };
        group.Freeze();

        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.DrawRectangle(MediaBrushes.Transparent, null, new MediaRect(0, 0, size, size));
            dc.DrawDrawing(group);
        }

        var bitmap = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        bitmap.Freeze();
        return bitmap;
    }

    private static Geometry? ParseGeometry(string pathData)
    {
        try
        {
            var geometry = Geometry.Parse(pathData);
            geometry.Freeze();
            return geometry;
        }
        catch
        {
            return null;
        }
    }
}
