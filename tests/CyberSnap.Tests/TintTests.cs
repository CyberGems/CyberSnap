using CyberSnap.UI;

namespace CyberSnap.Tests;

/// <summary>
/// Measures every accent tint on every face it can be painted on.
///
/// A tint is not one colour: the same hue needs a bright value to read on navy
/// and neutral charcoal, and a darkened one to read on off-white, and each fill
/// also has to carry the face's label ink. All roles are measured here, so a tint
/// can be added or nudged only if it spends that budget before it ships.
/// </summary>
public sealed class TintTests
{
    /// <summary>The surfaces each face paints behind text, from Theme.cs and its XAML.</summary>
    private static readonly (byte R, byte G, byte B)[] DarkSurfaces =
    {
        (13, 15, 23), (18, 20, 31), (23, 26, 40), (33, 38, 58),
    };

    private static readonly (byte R, byte G, byte B)[] GraySurfaces =
    {
        (22, 24, 27), (29, 32, 35), (36, 39, 43), (46, 50, 55),
    };

    private static readonly (byte R, byte G, byte B)[] LightSurfaces =
    {
        (223, 226, 234), (236, 239, 246), (233, 236, 243),
    };

    private static double Luminance((byte R, byte G, byte B) color)
    {
        static double Channel(byte value)
        {
            var channel = value / 255.0;
            return channel <= 0.03928 ? channel / 12.92 : Math.Pow((channel + 0.055) / 1.055, 2.4);
        }
        return 0.2126 * Channel(color.R) + 0.7152 * Channel(color.G) + 0.0722 * Channel(color.B);
    }

    private static double Contrast((byte R, byte G, byte B) a, (byte R, byte G, byte B) b)
    {
        var high = Math.Max(Luminance(a), Luminance(b));
        var low = Math.Min(Luminance(a), Luminance(b));
        return (high + 0.05) / (low + 0.05);
    }

    private static (byte R, byte G, byte B) Rgb(System.Windows.Media.Color color) =>
        (color.R, color.G, color.B);

    private static (double L, double A, double B) ToLab((byte R, byte G, byte B) color)
    {
        static double Linear(byte value)
        {
            var channel = value / 255.0;
            return channel <= 0.04045 ? channel / 12.92 : Math.Pow((channel + 0.055) / 1.055, 2.4);
        }
        static double F(double t) => t > 0.008856 ? Math.Cbrt(t) : 7.787 * t + 16.0 / 116.0;

        var r = Linear(color.R);
        var g = Linear(color.G);
        var b = Linear(color.B);
        var x = (r * 0.4124564 + g * 0.3575761 + b * 0.1804375) / 0.95047;
        var y = r * 0.2126729 + g * 0.7151522 + b * 0.0721750;
        var z = (r * 0.0193339 + g * 0.1191920 + b * 0.9503041) / 1.08883;
        var fx = F(x);
        var fy = F(y);
        var fz = F(z);
        return (116 * fy - 16, 500 * (fx - fy), 200 * (fy - fz));
    }

    private static double DeltaE76((byte R, byte G, byte B) a, (byte R, byte G, byte B) b)
    {
        var first = ToLab(a);
        var second = ToLab(b);
        var dl = first.L - second.L;
        var da = first.A - second.A;
        var db = first.B - second.B;
        return Math.Sqrt(dl * dl + da * da + db * db);
    }

    private static double Saturation((byte R, byte G, byte B) color)
    {
        var max = Math.Max(color.R, Math.Max(color.G, color.B)) / 255.0;
        var min = Math.Min(color.R, Math.Min(color.G, color.B)) / 255.0;
        if (max - min < 1e-9) return 0;
        var lightness = (max + min) / 2;
        return (max - min) / (1 - Math.Abs(2 * lightness - 1));
    }

    [Fact]
    public void EveryTintIdIsUniqueAndTheDefaultIsFirst()
    {
        Assert.Equal(Tints.DefaultId, Tints.All[0].Id);
        Assert.Contains(Tints.All, t => t.Id == "coral");
        Assert.DoesNotContain(Tints.All, t => t.Id == "teal");
        Assert.Equal(Tints.DefaultId, Tints.Resolve("teal").Id);
        Assert.Equal(Tints.All.Length, Tints.All.Select(t => t.Id).Distinct().Count());
    }

    [Fact]
    public void TheTintSetMatchesTheCanonicalOrder()
    {
        Assert.Equal(
            new[] { "cyan", "blue", "violet", "pink", "rose", "red", "coral", "amber", "green", "silver" },
            Tints.All.Select(t => t.Id));
    }

    [Fact]
    public void EveryPairOfTintsIsVisiblyDifferentOnBothFaces()
    {
        foreach (var first in Tints.All)
        {
            foreach (var second in Tints.All)
            {
                if (string.CompareOrdinal(first.Id, second.Id) >= 0) continue;
                var dark = DeltaE76(Rgb(first.Dark), Rgb(second.Dark));
                var light = DeltaE76(Rgb(first.Light), Rgb(second.Light));
                Assert.True(dark >= 20, $"{first.Id} and {second.Id} are only {dark:F1} apart on the dark face");
                Assert.True(light >= 20, $"{first.Id} and {second.Id} are only {light:F1} apart on the light face");
            }
        }
    }

    [Fact]
    public void ChromaticTintsStaySaturatedOnBothFaces()
    {
        foreach (var tint in Tints.All)
        {
            if (tint.Id == "silver") continue;
            var dark = Saturation(Rgb(tint.Dark));
            var light = Saturation(Rgb(tint.Light));
            Assert.True(dark >= 0.35, $"{tint.Id} dark saturation is {dark:P0}");
            Assert.True(light >= 0.35, $"{tint.Id} light saturation is {light:P0}");
        }
    }

    [Theory]
    [MemberData(nameof(TintIds))]
    public void TheDarkValueReadsOnEveryDarkSurface(string id)
    {
        var tint = Tints.Resolve(id);
        foreach (var surface in DarkSurfaces)
        {
            var ratio = Contrast(Rgb(tint.Dark), surface);
            Assert.True(ratio >= 4.5, $"{id} dark on {surface} is {ratio:F2}:1");
        }
    }

    [Theory]
    [MemberData(nameof(TintIds))]
    public void TheDarkValueReadsOnEveryGraySurface(string id)
    {
        var tint = Tints.Resolve(id);
        foreach (var surface in GraySurfaces)
        {
            var ratio = Contrast(Rgb(tint.Dark), surface);
            Assert.True(ratio >= 4.5, $"{id} dark on gray {surface} is {ratio:F2}:1");
        }
    }

    [Theory]
    [MemberData(nameof(TintIds))]
    public void TheDarkFillCarriesTheDarkFaceLabel(string id)
    {
        var tint = Tints.Resolve(id);
        var ratio = Contrast(Rgb(tint.DarkInk), Rgb(tint.Dark));
        Assert.True(ratio >= 4.5, $"{id}'s label on its dark fill is {ratio:F2}:1");
    }

    [Theory]
    [MemberData(nameof(TintIds))]
    public void TheLightValueReadsOnEveryLightSurface(string id)
    {
        var tint = Tints.Resolve(id);
        foreach (var surface in LightSurfaces)
        {
            var ratio = Contrast(Rgb(tint.Light), surface);
            Assert.True(ratio >= 4.5, $"{id} light on {surface} is {ratio:F2}:1");
        }
    }

    [Theory]
    [MemberData(nameof(TintIds))]
    public void TheLightFillCarriesTheLightFaceLabel(string id)
    {
        var tint = Tints.Resolve(id);
        var ratio = Contrast(Rgb(tint.LightInk), Rgb(tint.Light));
        Assert.True(ratio >= 4.5, $"{id}'s label on its light fill is {ratio:F2}:1");
    }

    [Theory]
    [MemberData(nameof(TintIds))]
    public void TheOpaquePrimaryInteractionFillsKeepTheirLabelReadable(string id)
    {
        var tint = Tints.Resolve(id);
        foreach (var (isDark, face, ink, faceName) in new[]
                 {
                     (true, tint.Dark, tint.DarkInk, "dark"),
                     (false, tint.Light, tint.LightInk, "light")
                 })
        {
            var hover = Theme.AccentPrimaryHoverFor(face, isDark);
            var pressed = Theme.AccentPrimaryPressedFor(face, isDark);
            Assert.Equal(255, hover.A);
            Assert.Equal(255, pressed.A);
            Assert.NotEqual(face, hover);
            Assert.NotEqual(hover, pressed);
            Assert.True(Contrast(Rgb(ink), Rgb(hover)) >= 4.5,
                $"{id}'s {faceName} hover fill does not carry its label");
            Assert.True(Contrast(Rgb(ink), Rgb(pressed)) >= 4.5,
                $"{id}'s {faceName} pressed fill does not carry its label");
        }
    }

    [Theory]
    [MemberData(nameof(TintIds))]
    public void BothFacesDiffer(string id)
    {
        // A tint that shipped the same value on both faces would fail one of the
        // two contrast theories above, but this states the reason plainly.
        var tint = Tints.Resolve(id);
        Assert.NotEqual(tint.Dark, tint.Light);
    }

    [Theory]
    [MemberData(nameof(TintIds))]
    public void TheWidgetEdgeFollowsTheTint(string id)
    {
        // The capture widget's border and peek grip used to hardcode the
        // signature cyan, so a custom tint never reached them while the tray
        // menu's WindowBorder did change. Both now come from the tint.
        var tint = Tints.Resolve(id);
        Assert.Equal(System.Windows.Media.Color.FromArgb(128, tint.Dark.R, tint.Dark.G, tint.Dark.B),
            Theme.AccentEdgeFor(tint.Dark, isGray: false, 128));
        Assert.Equal(System.Windows.Media.Color.FromArgb(80, tint.Light.R, tint.Light.G, tint.Light.B),
            Theme.AccentEdgeFor(tint.Light, isGray: false, 80));
        Assert.Equal(System.Windows.Media.Color.FromArgb(38, tint.Dark.R, tint.Dark.G, tint.Dark.B),
            Theme.AccentEdgeFor(tint.Dark, isGray: false, 38));
        Assert.Equal(System.Windows.Media.Color.FromArgb(128, 184, 190, 198),
            Theme.AccentEdgeFor(tint.Dark, isGray: true, 128));
    }

    [Fact]
    public void AnUnknownIdFallsBackToTheSignatureCyan()
    {
        // A settings file written by a newer build, or hand-edited, must not
        // leave the app with no accent.
        foreach (var value in new[] { null, "", "   ", "magenta", "CYAN" })
        {
            var tint = Tints.Resolve(value);
            Assert.Equal(Tints.DefaultId, tint.Id);
        }
    }

    [Fact]
    public void TheSignatureCyanIsUnchanged()
    {
        // The default tint is the identity of the app: #00FFFF on dark, and the
        // #0D6B7B the light face was moved to when it left the Windows blue.
        var tint = Tints.Resolve(Tints.DefaultId);
        Assert.Equal(System.Windows.Media.Color.FromRgb(0, 255, 255), tint.Dark);
        Assert.Equal(System.Windows.Media.Color.FromRgb(13, 107, 123), tint.Light);
    }

    [Fact]
    public void TheSilverTintExistsForMonochromeGray()
    {
        Assert.True(Tints.IsKnown("silver"));
        var tint = Tints.Resolve("silver");
        Assert.Equal("silver", tint.Id);
    }

    [Theory]
    [MemberData(nameof(TintIds))]
    public void TheToastBorderFollowsTheTint(string id)
    {
        var tint = Tints.Resolve(id);
        var darkToastBg = System.Windows.Media.Color.FromRgb(23, 26, 40);
        var darkBorder = Theme.ToastBorderFor(tint.Dark, darkToastBg, isGray: false, isDark: true);
        Assert.Equal(255, darkBorder.A);
        Assert.NotEqual(tint.Dark, darkBorder);

        var grayBorder = Theme.ToastBorderFor(tint.Dark, darkToastBg, isGray: true, isDark: true);
        Assert.Equal(System.Windows.Media.Color.FromArgb(160, tint.Dark.R, tint.Dark.G, tint.Dark.B), grayBorder);
        var lightBorder = Theme.ToastBorderFor(tint.Light, darkToastBg, isGray: false, isDark: false);
        Assert.Equal(System.Windows.Media.Color.FromArgb(160, tint.Light.R, tint.Light.G, tint.Light.B), lightBorder);
    }

    [Theory]
    [MemberData(nameof(TintIds))]
    public void TheSavedSeparatorPulseFollowsTheTint(string id)
    {
        var tint = Tints.Resolve(id);
        foreach (var color in new[] { tint.Dark, tint.Light })
        {
            var brush = Theme.SavedPulseBrushFor(color);
            Assert.True(brush.IsFrozen);
            Assert.Equal(3, brush.GradientStops.Count);
            Assert.Equal(0.0, brush.GradientStops[0].Offset);
            Assert.Equal(System.Windows.Media.Color.FromArgb(0, color.R, color.G, color.B), brush.GradientStops[0].Color);
            Assert.Equal(0.5, brush.GradientStops[1].Offset);
            Assert.Equal(System.Windows.Media.Color.FromArgb(217, color.R, color.G, color.B), brush.GradientStops[1].Color);
            Assert.Equal(1.0, brush.GradientStops[2].Offset);
            Assert.Equal(System.Windows.Media.Color.FromArgb(0, color.R, color.G, color.B), brush.GradientStops[2].Color);
        }
    }

    [Fact]
    public void TheChosenTintSurvivesASettingsRoundTrip()
    {
        // The tint is persisted as a plain string. A file written by this build
        // has to load back with the same value, and a file written before the
        // field existed has to load with the default rather than fail.
        var stored = Services.SettingsService.SerializeForTest(new Models.AppSettings { AccentTint = "violet" });
        Assert.True(Services.SettingsService.TryDeserialize(stored, out var loaded));
        Assert.Equal("violet", loaded.AccentTint);

        var legacy = "{\"ThemeMode\": 1}";
        Assert.True(Services.SettingsService.TryDeserialize(legacy, out var older));
        Assert.Equal("cyan", older.AccentTint);
    }

    public static TheoryData<string> TintIds()
    {
        var data = new TheoryData<string>();
        foreach (var tint in Tints.All) data.Add(tint.Id);
        return data;
    }
}
