using System.Drawing;
using System.Reflection;
using System.Windows.Media.Imaging;
using CyberSnap.Helpers;
using CyberSnap.UI;

internal static partial class Program
{
    /// <summary>
    /// Sizes Windows asks for at 100 to 300% display scaling. The tray icon is
    /// the one that shows it most: it is drawn from SmallIconSize (16, 20, 24,
    /// 32), so a missing frame means a scaled, blurry icon.
    /// </summary>
    private static readonly int[] RequiredIconSizes = [16, 20, 24, 32, 40, 48];

    private static void CheckWindowIconSizes()
    {
        foreach (var kind in Enum.GetValues<WindowIconKind>())
        {
            using var stream = WindowIcons.OpenIconStream(kind);
            var decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
            var sizes = decoder.Frames.Select(frame => frame.PixelWidth).ToHashSet();
            foreach (var size in RequiredIconSizes)
                Assert(sizes.Contains(size), $"{kind} icon has a native {size}px frame");
        }
    }

    /// <summary>
    /// The dev badge belongs on the final idle tray icon, not only on the
    /// recording variant. Inspect the corner pixel of the icon TrayIcon builds
    /// so a bypass of DevTrayBadge.Apply cannot silently return.
    /// </summary>
    private static void CheckDevTrayBadge()
    {
        var method = typeof(TrayIcon).GetMethod("CreateDefaultIcon",
            BindingFlags.NonPublic | BindingFlags.Static);
        Assert(method is not null, "TrayIcon exposes CreateDefaultIcon");
        using var icon = (Icon)method!.Invoke(null, null)!;
        using var bitmap = icon.ToBitmap();
        var size = Math.Min(bitmap.Width, bitmap.Height);
        var x = (int)(size * 0.19f);
        var y = (int)(size * 0.19f);
        var pixel = bitmap.GetPixel(x, y);
        var amber = pixel.R > 180 && pixel.G > 120 && pixel.B < 140;
#if DEBUG
        Assert(amber, "Debug tray icon carries the amber dev dot in the top-left corner");
#else
        Assert(!amber, "Release tray icon has no amber dev dot");
#endif
    }
}
