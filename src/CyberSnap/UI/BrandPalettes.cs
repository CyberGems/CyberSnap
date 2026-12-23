using DrawingColor = System.Drawing.Color;
using MediaColor = System.Windows.Media.Color;
using Color = System.Windows.Media.Color;

namespace CyberSnap.UI;

/// <summary>
/// Calibrated five-token adaptive branding palette from _Branding/palette.json.
/// </summary>
public readonly record struct BrandPalette(MediaColor Base, MediaColor Mid, MediaColor Bright, MediaColor Line, MediaColor Tab);

/// <summary>
/// Resolved GDI+ colors for WinForms surfaces (Editor title bar and startup splash).
/// </summary>
public readonly record struct DrawingBrandColors(
    DrawingColor Base,
    DrawingColor IconAccent,
    DrawingColor Line,
    DrawingColor Bright,
    DrawingColor WordmarkSuffix);

public static class BrandPalettes
{
    private const double WordmarkBrightWeight = 0.55;

    private static readonly Dictionary<string, BrandPalette> Default = new(StringComparer.OrdinalIgnoreCase)
    {
        ["cyan"] = new(Color.FromRgb(17, 22, 31), Color.FromRgb(36, 155, 179), Color.FromRgb(95, 212, 232), Color.FromRgb(230, 232, 236), Color.FromRgb(123, 198, 212)),
        ["blue"] = new(Color.FromRgb(17, 22, 31), Color.FromRgb(75, 131, 214), Color.FromRgb(124, 174, 245), Color.FromRgb(230, 232, 236), Color.FromRgb(159, 194, 245)),
        ["violet"] = new(Color.FromRgb(17, 22, 31), Color.FromRgb(140, 109, 199), Color.FromRgb(184, 156, 237), Color.FromRgb(230, 232, 236), Color.FromRgb(202, 181, 242)),
        ["pink"] = new(Color.FromRgb(17, 22, 31), Color.FromRgb(196, 91, 143), Color.FromRgb(232, 140, 184), Color.FromRgb(230, 232, 236), Color.FromRgb(240, 176, 206)),
        ["rose"] = new(Color.FromRgb(17, 22, 31), Color.FromRgb(194, 82, 107), Color.FromRgb(232, 130, 152), Color.FromRgb(230, 232, 236), Color.FromRgb(240, 168, 184)),
        ["red"] = new(Color.FromRgb(17, 22, 31), Color.FromRgb(196, 84, 84), Color.FromRgb(235, 131, 131), Color.FromRgb(230, 232, 236), Color.FromRgb(242, 168, 168)),
        ["coral"] = new(Color.FromRgb(17, 22, 31), Color.FromRgb(199, 109, 80), Color.FromRgb(235, 151, 122), Color.FromRgb(230, 232, 236), Color.FromRgb(242, 184, 162)),
        ["amber"] = new(Color.FromRgb(17, 22, 31), Color.FromRgb(191, 139, 56), Color.FromRgb(229, 184, 101), Color.FromRgb(230, 232, 236), Color.FromRgb(237, 208, 147)),
        ["green"] = new(Color.FromRgb(17, 22, 31), Color.FromRgb(67, 156, 104), Color.FromRgb(118, 204, 152), Color.FromRgb(230, 232, 236), Color.FromRgb(159, 217, 182)),
        ["silver"] = new(Color.FromRgb(17, 22, 31), Color.FromRgb(135, 145, 158), Color.FromRgb(188, 197, 209), Color.FromRgb(230, 232, 236), Color.FromRgb(210, 216, 224)),
    };

    private static readonly Dictionary<string, BrandPalette> Gray = new(StringComparer.OrdinalIgnoreCase)
    {
        ["cyan"] = new(Color.FromRgb(28, 28, 32), Color.FromRgb(36, 155, 179), Color.FromRgb(95, 212, 232), Color.FromRgb(226, 226, 230), Color.FromRgb(123, 198, 212)),
        ["blue"] = new(Color.FromRgb(28, 28, 32), Color.FromRgb(75, 131, 214), Color.FromRgb(124, 174, 245), Color.FromRgb(226, 226, 230), Color.FromRgb(159, 194, 245)),
        ["violet"] = new(Color.FromRgb(28, 28, 32), Color.FromRgb(140, 109, 199), Color.FromRgb(184, 156, 237), Color.FromRgb(226, 226, 230), Color.FromRgb(202, 181, 242)),
        ["pink"] = new(Color.FromRgb(28, 28, 32), Color.FromRgb(196, 91, 143), Color.FromRgb(232, 140, 184), Color.FromRgb(226, 226, 230), Color.FromRgb(240, 176, 206)),
        ["rose"] = new(Color.FromRgb(28, 28, 32), Color.FromRgb(194, 82, 107), Color.FromRgb(232, 130, 152), Color.FromRgb(226, 226, 230), Color.FromRgb(240, 168, 184)),
        ["red"] = new(Color.FromRgb(28, 28, 32), Color.FromRgb(196, 84, 84), Color.FromRgb(235, 131, 131), Color.FromRgb(226, 226, 230), Color.FromRgb(242, 168, 168)),
        ["coral"] = new(Color.FromRgb(28, 28, 32), Color.FromRgb(199, 109, 80), Color.FromRgb(235, 151, 122), Color.FromRgb(226, 226, 230), Color.FromRgb(242, 184, 162)),
        ["amber"] = new(Color.FromRgb(28, 28, 32), Color.FromRgb(191, 139, 56), Color.FromRgb(229, 184, 101), Color.FromRgb(226, 226, 230), Color.FromRgb(237, 208, 147)),
        ["green"] = new(Color.FromRgb(28, 28, 32), Color.FromRgb(67, 156, 104), Color.FromRgb(118, 204, 152), Color.FromRgb(226, 226, 230), Color.FromRgb(159, 217, 182)),
        ["silver"] = new(Color.FromRgb(28, 28, 28), Color.FromRgb(142, 142, 142), Color.FromRgb(194, 194, 194), Color.FromRgb(226, 226, 226), Color.FromRgb(214, 214, 214)),
    };

    private static readonly Dictionary<string, BrandPalette> Light = new(StringComparer.OrdinalIgnoreCase)
    {
        ["cyan"] = new(Color.FromRgb(26, 36, 48), Color.FromRgb(31, 132, 153), Color.FromRgb(25, 147, 173), Color.FromRgb(240, 243, 247), Color.FromRgb(92, 179, 196)),
        ["blue"] = new(Color.FromRgb(25, 32, 46), Color.FromRgb(59, 111, 194), Color.FromRgb(63, 120, 209), Color.FromRgb(240, 244, 250), Color.FromRgb(127, 166, 224)),
        ["violet"] = new(Color.FromRgb(30, 26, 43), Color.FromRgb(118, 88, 181), Color.FromRgb(126, 94, 194), Color.FromRgb(244, 241, 250), Color.FromRgb(168, 146, 214)),
        ["pink"] = new(Color.FromRgb(36, 24, 33), Color.FromRgb(176, 72, 124), Color.FromRgb(189, 77, 133), Color.FromRgb(248, 240, 245), Color.FromRgb(214, 137, 176)),
        ["rose"] = new(Color.FromRgb(36, 24, 30), Color.FromRgb(176, 64, 90), Color.FromRgb(189, 69, 96), Color.FromRgb(248, 240, 243), Color.FromRgb(214, 131, 150)),
        ["red"] = new(Color.FromRgb(36, 24, 24), Color.FromRgb(176, 69, 69), Color.FromRgb(189, 74, 74), Color.FromRgb(248, 241, 241), Color.FromRgb(214, 137, 137)),
        ["coral"] = new(Color.FromRgb(33, 28, 30), Color.FromRgb(181, 91, 62), Color.FromRgb(196, 98, 67), Color.FromRgb(245, 242, 240), Color.FromRgb(217, 152, 130)),
        ["amber"] = new(Color.FromRgb(36, 30, 22), Color.FromRgb(166, 115, 38), Color.FromRgb(184, 126, 40), Color.FromRgb(248, 245, 238), Color.FromRgb(207, 169, 107)),
        ["green"] = new(Color.FromRgb(24, 36, 30), Color.FromRgb(51, 133, 86), Color.FromRgb(55, 148, 94), Color.FromRgb(240, 247, 242), Color.FromRgb(118, 184, 145)),
        ["silver"] = new(Color.FromRgb(31, 36, 44), Color.FromRgb(122, 131, 145), Color.FromRgb(98, 108, 122), Color.FromRgb(241, 243, 246), Color.FromRgb(165, 173, 184)),
    };

    public static BrandPalette Resolve(bool isDark, bool isGray, string? tintId)
    {
        var table = !isDark ? Light : (isGray ? Gray : Default);
        if (!string.IsNullOrWhiteSpace(tintId) && table.TryGetValue(tintId, out var palette))
            return palette;
        return table[Tints.DefaultId];
    }

    /// <summary>
    /// Accent token used for the four corner viewfinder brackets over the dark Base body.
    /// Uses Bright on Default/Gray (6.53-10.42:1) and Tab on Light (6.16-7.50:1) so every
    /// theme/tint combination clears WCAG 6.0:1 contrast.
    /// </summary>
    public static MediaColor ResolveIconAccent(bool isDark, bool isGray, BrandPalette palette) =>
        isDark || isGray ? palette.Bright : palette.Tab;

    /// <summary>
    /// Blends 55% brand-bright with 45% primary text color for the "Snap" wordmark suffix.
    /// </summary>
    public static MediaColor ResolveWordmarkSuffix(MediaColor bright, MediaColor textPrimary)
    {
        static byte Blend(byte a, byte b, double weight) =>
            (byte)Math.Clamp(Math.Round(a * weight + b * (1.0 - weight)), 0, 255);

        return MediaColor.FromRgb(
            Blend(bright.R, textPrimary.R, WordmarkBrightWeight),
            Blend(bright.G, textPrimary.G, WordmarkBrightWeight),
            Blend(bright.B, textPrimary.B, WordmarkBrightWeight));
    }

    public static DrawingBrandColors ResolveDrawing(bool isDark, bool isGray, string? tintId)
    {
        var palette = Resolve(isDark, isGray, tintId);
        var iconAccent = ResolveIconAccent(isDark, isGray, palette);
        var textPrimary = isGray
            ? MediaColor.FromRgb(232, 234, 236)
            : (isDark ? MediaColor.FromRgb(230, 240, 255) : MediaColor.FromRgb(26, 26, 26));
        var suffix = ResolveWordmarkSuffix(palette.Bright, textPrimary);
        return new DrawingBrandColors(
            ToDrawing(palette.Base),
            ToDrawing(iconAccent),
            ToDrawing(palette.Line),
            ToDrawing(palette.Bright),
            ToDrawing(suffix));
    }

    public static DrawingColor ToDrawing(MediaColor color) =>
        DrawingColor.FromArgb(color.A, color.R, color.G, color.B);
}
