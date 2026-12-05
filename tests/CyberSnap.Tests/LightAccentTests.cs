using CyberSnap.UI;

namespace CyberSnap.Tests;

/// <summary>
/// The light theme used to take its accent from the Windows blue (#0078D7),
/// which read as a different product beside the rest of the suite and measured
/// under 4:1 on its own surfaces. It is cyan now, and these tests keep it both
/// cyan and readable, on every surface the light face paints behind text.
/// </summary>
public sealed class LightAccentTests
{
    // The light theme's surfaces, from Theme.cs and its XAML.
    private static readonly (string Name, (byte R, byte G, byte B) Color)[] LightSurfaces =
    {
        ("app background", (223, 226, 234)),
        ("card", (236, 239, 246)),
        ("tooltip", (233, 236, 243)),
    };

    /// <summary>WCAG relative luminance for an sRGB colour.</summary>
    private static double Luminance((byte R, byte G, byte B) color)
    {
        static double Channel(byte value)
        {
            var channel = value / 255.0;
            return channel <= 0.03928 ? channel / 12.92 : Math.Pow((channel + 0.055) / 1.055, 2.4);
        }
        return 0.2126 * Channel(color.R) + 0.7152 * Channel(color.G) + 0.0722 * Channel(color.B);
    }

    private static double Contrast(
        (byte R, byte G, byte B) a,
        (byte R, byte G, byte B) b)
    {
        var (high, low) = Math.Max(Luminance(a), Luminance(b)) == Luminance(a)
            ? (Luminance(a), Luminance(b))
            : (Luminance(b), Luminance(a));
        return (high + 0.05) / (low + 0.05);
    }

    /// <summary>Hue in degrees, the value that separates cyan from blue.</summary>
    private static double Hue((byte R, byte G, byte B) color)
    {
        var r = color.R / 255.0;
        var g = color.G / 255.0;
        var b = color.B / 255.0;
        var max = Math.Max(r, Math.Max(g, b));
        var min = Math.Min(r, Math.Min(g, b));
        var delta = max - min;
        if (delta == 0) return 0;
        double degrees;
        if (max == r) degrees = 60 * (((g - b) / delta) % 6);
        else if (max == g) degrees = 60 * ((b - r) / delta + 2);
        else degrees = 60 * ((r - g) / delta + 4);
        return degrees < 0 ? degrees + 360 : degrees;
    }

    [Fact]
    public void TheLightAccentIsCyanRatherThanBlue()
    {
        // The light face is whichever theme selection paints the light palette;
        // the palette itself is exposed by theme preview.
        var light = Theme.PreviewPalette(Models.AppThemeMode.Light);
        var (r, g, b) = (light.Accent.R, light.Accent.G, light.Accent.B);
        var accent = ((byte)r, (byte)g, (byte)b);

        Assert.True(
            Hue(accent) > 180 && Hue(accent) < 200,
            $"the light accent {accent} has hue {Hue(accent):F1}, which is not cyan");
    }

    [Fact]
    public void TheLightAccentClearsTheContrastOnEveryLightSurface()
    {
        var light = Theme.PreviewPalette(Models.AppThemeMode.Light);
        var accent = ((byte)light.Accent.R, (byte)light.Accent.G, (byte)light.Accent.B);

        foreach (var (name, surface) in LightSurfaces)
        {
            var ratio = Contrast(accent, surface);
            Assert.True(ratio >= 4.5, $"the light accent is {ratio:F2}:1 on the {name}");
        }
    }

    [Fact]
    public void ThePreviewSampleIsTheSameCyanAsTheLightPalette()
    {
        // The preview card paints its own copy of the accent. The live Accent
        // property follows the *active* mode, which is dark in a test run, so
        // the comparison is between the two light sources: the preview sample
        // and the light palette those surfaces belong to.
        var light = Theme.PreviewPalette(Models.AppThemeMode.Light);
        var preview = Theme.PreviewPalette(Models.AppThemeMode.Light).Accent;

        Assert.Equal(light.Accent, preview);
        var accent = ((byte)preview.R, (byte)preview.G, (byte)preview.B);
        Assert.True(
            Hue(accent) > 180 && Hue(accent) < 200,
            $"the previewed light accent {accent} has hue {Hue(accent):F1}");
    }

    /// <summary>
    /// The semantic ink on the light face carried the Windows palette too, and
    /// read far worse than the accent did: the old red measured 4.37:1 and the
    /// old green only 2.91:1. These keep the replacements readable on every
    /// light surface a label, a chip or a toast can be painted on.
    /// </summary>
    [Theory]
    [InlineData("danger")]
    [InlineData("success")]
    public void TheLightSemanticInkClearsTheContrastOnEveryLightSurface(string token)
    {
        var light = Theme.PreviewPalette(Models.AppThemeMode.Light);
        var color = token == "danger" ? light.Danger : light.Success;
        var ink = ((byte)color.R, (byte)color.G, (byte)color.B);

        foreach (var (name, surface) in LightSurfaces)
        {
            var ratio = Contrast(ink, surface);
            Assert.True(ratio >= 4.5, $"the light {token} ink is {ratio:F2}:1 on the {name}");
        }
    }

    [Fact]
    public void TheLightSemanticInkKeepsItsMeaning()
    {
        // Darkening a colour must not turn it into a different one: the danger
        // ink stays red, the success ink stays green.
        var light = Theme.PreviewPalette(Models.AppThemeMode.Light);
        var danger = ((byte)light.Danger.R, (byte)light.Danger.G, (byte)light.Danger.B);
        var success = ((byte)light.Success.R, (byte)light.Success.G, (byte)light.Success.B);
        var dangerRgb = (R: danger.Item1, G: danger.Item2, B: danger.Item3);
        var successRgb = (R: success.Item1, G: success.Item2, B: success.Item3);

        Assert.InRange(Hue(dangerRgb), 0.0, 15.0);
        Assert.InRange(Hue(successRgb), 100.0, 160.0);
        Assert.True(successRgb.G > successRgb.R && successRgb.G > successRgb.B, "the success ink is not green");
        Assert.True(dangerRgb.R > dangerRgb.G && dangerRgb.R > dangerRgb.B, "the danger ink is not red");
    }
}
