using System.Windows.Media.Imaging;
using CyberSnap.Helpers;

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
}
