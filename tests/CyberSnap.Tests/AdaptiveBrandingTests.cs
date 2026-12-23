using System.Drawing;
using System.IO;
using System.Text.Json;
using CyberSnap.Helpers;
using CyberSnap.UI;
using MediaColor = System.Windows.Media.Color;

namespace CyberSnap.Tests;

public sealed class AdaptiveBrandingTests
{
    private static readonly string[] Themes = ["default", "gray", "light"];
    private static readonly string[] Tints =
    [
        "cyan", "blue", "violet", "pink", "rose", "red", "coral", "amber", "green", "silver"
    ];

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "CyberSnap.sln"))
                || Directory.Exists(Path.Combine(dir.FullName, "src", "CyberSnap")))
                return dir.FullName;
            dir = dir.Parent;
        }
        throw new DirectoryNotFoundException("Could not locate CyberSnap repository root.");
    }

    private static double Luminance(MediaColor c)
    {
        static double Channel(byte value)
        {
            double v = value / 255.0;
            return v <= 0.03928 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4);
        }
        return 0.2126 * Channel(c.R) + 0.7152 * Channel(c.G) + 0.0722 * Channel(c.B);
    }

    private static double Contrast(MediaColor a, MediaColor b)
    {
        double la = Luminance(a);
        double lb = Luminance(b);
        return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
    }

    private static MediaColor ParseHex(string hex)
    {
        var h = hex.TrimStart('#');
        return MediaColor.FromRgb(
            Convert.ToByte(h.Substring(0, 2), 16),
            Convert.ToByte(h.Substring(2, 2), 16),
            Convert.ToByte(h.Substring(4, 2), 16));
    }

    private static (bool IsDark, bool IsGray) ThemeFlags(string theme) => theme switch
    {
        "default" => (true, false),
        "gray" => (true, true),
        "light" => (false, false),
        _ => throw new ArgumentOutOfRangeException(nameof(theme), theme, null),
    };

    [Fact]
    public void AllThirtyPalettesMatchMasterPaletteJsonWhenAvailable()
    {
        var repoRoot = FindRepoRoot();
        var palettePath = Path.GetFullPath(Path.Combine(repoRoot, "..", "_Branding", "palette.json"));
        if (!File.Exists(palettePath))
            return;

        using var doc = JsonDocument.Parse(File.ReadAllText(palettePath));
        var global = doc.RootElement.GetProperty("global");

        foreach (var theme in Themes)
        {
            var (isDark, isGray) = ThemeFlags(theme);
            var themeNode = global.GetProperty(theme);
            foreach (var tint in Tints)
            {
                var node = themeNode.GetProperty(tint);
                var actual = BrandPalettes.Resolve(isDark, isGray, tint);
                Assert.Equal(ParseHex(node.GetProperty("base").GetString()!), actual.Base);
                Assert.Equal(ParseHex(node.GetProperty("mid").GetString()!), actual.Mid);
                Assert.Equal(ParseHex(node.GetProperty("bright").GetString()!), actual.Bright);
                Assert.Equal(ParseHex(node.GetProperty("line").GetString()!), actual.Line);
                Assert.Equal(ParseHex(node.GetProperty("tab").GetString()!), actual.Tab);
            }
        }
    }

    [Fact]
    public void GraySilverIsStrictlyMonochromeAndUnknownTintFallsBackToCyan()
    {
        var silver = BrandPalettes.Resolve(isDark: true, isGray: true, "silver");
        foreach (var c in new[] { silver.Base, silver.Mid, silver.Bright, silver.Line, silver.Tab })
        {
            Assert.Equal(c.R, c.G);
            Assert.Equal(c.G, c.B);
        }

        foreach (var theme in Themes)
        {
            var (isDark, isGray) = ThemeFlags(theme);
            var expected = BrandPalettes.Resolve(isDark, isGray, "cyan");
            Assert.Equal(expected, BrandPalettes.Resolve(isDark, isGray, null));
            Assert.Equal(expected, BrandPalettes.Resolve(isDark, isGray, ""));
            Assert.Equal(expected, BrandPalettes.Resolve(isDark, isGray, "nonexistent"));
        }
    }

    [Fact]
    public void IconAccentAndLineClearSixToOneContrastAcrossAllThirtyPairs()
    {
        foreach (var theme in Themes)
        {
            var (isDark, isGray) = ThemeFlags(theme);
            foreach (var tint in Tints)
            {
                var palette = BrandPalettes.Resolve(isDark, isGray, tint);
                var iconAccent = BrandPalettes.ResolveIconAccent(isDark, isGray, palette);

                double accentContrast = Contrast(iconAccent, palette.Base);
                double lineContrast = Contrast(palette.Line, palette.Base);

                Assert.True(accentContrast >= 6.0,
                    $"{theme}/{tint} IconAccent vs Base contrast is {accentContrast:F2}:1 (< 6.0:1)");
                Assert.True(lineContrast >= 6.0,
                    $"{theme}/{tint} Line vs Base contrast is {lineContrast:F2}:1 (< 6.0:1)");
            }
        }
    }

    [Fact]
    public void WordmarkSuffixUsesFiftyFivePercentBrightBlend()
    {
        var bright = MediaColor.FromRgb(100, 200, 250);
        var textPrimary = MediaColor.FromRgb(200, 100, 50);
        var blended = BrandPalettes.ResolveWordmarkSuffix(bright, textPrimary);

        Assert.Equal(145, blended.R);
        Assert.Equal(155, blended.G);
        Assert.Equal(160, blended.B);
    }

    [Fact]
    public void AllTenArtworkKindsAndWindowIconMappingsExist()
    {
        foreach (var kind in Enum.GetValues<BrandIconKind>())
        {
            var shapes = BrandIconArtwork.GetShapes(kind);
            Assert.NotEmpty(shapes);
            Assert.Contains(shapes, s => s.Role == BrandColorRole.Base);
            Assert.Contains(shapes, s => s.Role == BrandColorRole.IconAccent);
            Assert.Contains(shapes, s => s.Role == BrandColorRole.Line);
        }

        Assert.Equal(BrandIconKind.Main, BrandIconArtwork.FromWindowIconKind(WindowIconKind.Main));
        Assert.Equal(BrandIconKind.Main, BrandIconArtwork.FromWindowIconKind(WindowIconKind.About));
        Assert.Equal(BrandIconKind.Settings, BrandIconArtwork.FromWindowIconKind(WindowIconKind.Settings));
        Assert.Equal(BrandIconKind.History, BrandIconArtwork.FromWindowIconKind(WindowIconKind.History));
        Assert.Equal(BrandIconKind.Ocr, BrandIconArtwork.FromWindowIconKind(WindowIconKind.Ocr));
        Assert.Equal(BrandIconKind.Qr, BrandIconArtwork.FromWindowIconKind(WindowIconKind.Qr));
        Assert.Equal(BrandIconKind.Trimmer, BrandIconArtwork.FromWindowIconKind(WindowIconKind.Trimmer));
        Assert.Equal(BrandIconKind.Editor, BrandIconArtwork.FromWindowIconKind(WindowIconKind.Editor));
        Assert.Equal(BrandIconKind.Preview, BrandIconArtwork.FromWindowIconKind(WindowIconKind.Preview));
        Assert.Equal(BrandIconKind.Achievements, BrandIconArtwork.FromWindowIconKind(WindowIconKind.Achievements));
    }

    [Fact]
    public void PainterRendersAllIconsWithoutEdgeClippingAndRecolorsByTint()
    {
        foreach (var kind in Enum.GetValues<BrandIconKind>())
        {
            foreach (var size in new[] { 16, 24, 44, 64 })
            {
                using var bmp = BrandIconPainter.Render(kind, size, isDark: true, isGray: false, "cyan");
                Assert.Equal(size, bmp.Width);
                Assert.Equal(size, bmp.Height);

                bool hasOpaque = false;
                for (int i = 0; i < size; i++)
                {
                    var top = bmp.GetPixel(i, 0);
                    var bottom = bmp.GetPixel(i, size - 1);
                    var left = bmp.GetPixel(0, i);
                    var right = bmp.GetPixel(size - 1, i);
                    if (size >= 44)
                    {
                        Assert.True(top.A == 0 && bottom.A == 0 && left.A == 0 && right.A == 0,
                            $"{kind} at {size}px clipped outer border at index {i}");
                    }
                    else
                    {
                        Assert.True(top.A < 255 && bottom.A < 255 && left.A < 255 && right.A < 255,
                            $"{kind} at {size}px has opaque outer border at index {i}");
                    }
                }

                for (int y = 0; y < size && !hasOpaque; y++)
                    for (int x = 0; x < size; x++)
                        if (bmp.GetPixel(x, y).A > 200) { hasOpaque = true; break; }

                Assert.True(hasOpaque, $"{kind} at {size}px rendered empty.");
            }
        }

        using var cyan = BrandIconPainter.Render(BrandIconKind.Main, 44, isDark: true, isGray: false, "cyan");
        using var amber = BrandIconPainter.Render(BrandIconKind.Main, 44, isDark: true, isGray: false, "amber");
        int diffPixels = 0;
        for (int y = 0; y < 44; y++)
            for (int x = 0; x < 44; x++)
                if (cyan.GetPixel(x, y) != amber.GetPixel(x, y))
                    diffPixels++;
        Assert.True(diffPixels > 50, $"Expected tint change to recolor icon, got only {diffPixels} differing pixels.");
    }

    [Fact]
    public void SourceGuardsPreserveFixedOsAndTutorialIcons()
    {
        var root = FindRepoRoot();
        var aboutXaml = File.ReadAllText(Path.Combine(root, "src", "CyberSnap", "UI", "AboutWindow.xaml"));
        Assert.DoesNotContain("#6ACBDC", aboutXaml, StringComparison.OrdinalIgnoreCase);

        var pinTipCs = File.ReadAllText(Path.Combine(root, "src", "CyberSnap", "UI", "TrayPinTipWindow.xaml.cs"));
        Assert.Contains("PinAnim.AppIconSource = ThemedLogo.Square(24);", pinTipCs);

        var trayIconCs = File.ReadAllText(Path.Combine(root, "src", "CyberSnap", "UI", "TrayIcon.cs"));
        Assert.Contains("WindowIcons.WinForms(WindowIconKind.Main", trayIconCs);
        Assert.DoesNotContain("BrandIconPainter", trayIconCs);
    }
}
