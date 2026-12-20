using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using CyberSnap.Models;
using CyberSnap.UI;
using Color = System.Windows.Media.Color;

internal static partial class Program
{
    /// <summary>
    /// Toasts are painted from the active theme and accent tint. Their progress rail,
    /// glow, outer edge and overlay controls used fixed cyan/purple/blue colors, so a
    /// custom tint never reached them. This check exercises the real toast window
    /// across every tint and face, plus the celebration brush and live tint refresh.
    /// </summary>
    private static void CheckToastTint()
    {
        const BindingFlags fields = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        var applyOverlay = typeof(ToastWindow).GetMethod("ApplyToastOverlayButtonVisual",
            BindingFlags.Static | BindingFlags.NonPublic)!;
        try
        {
            foreach (var mode in new[] { AppThemeMode.Dark, AppThemeMode.Grayscale, AppThemeMode.Light })
            {
                Theme.SetMode(mode);
                foreach (var tint in Tints.All)
                {
                    Theme.SetTint(tint.Id);
                    Theme.ApplyTo(Application.Current.Resources);
                    var expectedAccent = mode == AppThemeMode.Light ? tint.Light : tint.Dark;
                    AssertColor($"{tint.Id}/{mode} toast border token", Theme.ToastBorder,
                        Theme.ToastBorderFor(expectedAccent, Theme.ToastBg, Theme.IsGray, Theme.IsDark), false);

                    var toast = ShowTintToast(new ToastSpec
                    {
                        Title = "Toast tint",
                        Body = "Checking the active accent",
                        IsSystemMessage = true,
                        SuppressSound = true,
                        BypassQuietHours = true,
                        DurationSeconds = 60
                    });
                    try
                    {
                        AssertToastTint(toast, expectedAccent, $"{tint.Id}/{mode}", fields, applyOverlay);
                    }
                    finally
                    {
                        toast.Close();
                        Pump();
                    }
                }

                Theme.SetTint("coral");
                Theme.ApplyTo(Application.Current.Resources);
                var celebration = ShowTintToast(new ToastSpec
                {
                    Title = "Celebration tint",
                    Body = "Checking the celebration sheen",
                    Celebrate = true,
                    SuppressSound = true,
                    BypassQuietHours = true,
                    DurationSeconds = 60
                });
                try
                {
                    var progress = (Border)typeof(ToastWindow).GetField("ProgressBar", fields)!.GetValue(celebration)!;
                    AssertProgressUsesAccent(progress.Background, Theme.Accent, $"{mode} celebration progress");
                }
                finally
                {
                    celebration.Close();
                    Pump();
                }
            }

            // A tint changed while a toast is still visible has to repaint it too.
            Theme.SetMode(AppThemeMode.Dark);
            Theme.SetTint("violet");
            Theme.ApplyTo(Application.Current.Resources);
            var live = ShowTintToast(new ToastSpec
            {
                Title = "Live tint",
                Body = "Checking in-place refresh",
                IsSystemMessage = true,
                SuppressSound = true,
                BypassQuietHours = true,
                DurationSeconds = 60
            });
            try
            {
                var violet = Tints.Resolve("violet").Dark;
                var amber = Tints.Resolve("amber").Dark;
                var progress = (Border)typeof(ToastWindow).GetField("ProgressBar", fields)!.GetValue(live)!;
                AssertProgressUsesAccent(progress.Background, violet, "live toast starts on violet");
                Theme.SetTint("amber");
                Theme.ApplyTo(Application.Current.Resources);
                Pump();
                AssertProgressUsesAccent(progress.Background, amber, "live toast progress follows a tint change");
                var edge = (Border)typeof(ToastWindow).GetField("EdgeRing", fields)!.GetValue(live)!;
                AssertBrushColor(edge.Background, "live toast edge follows a tint change",
                    Theme.ToastBorderFor(amber, Theme.ToastBg, Theme.IsGray, Theme.IsDark), false);
            }
            finally
            {
                live.Close();
                Pump();
            }
        }
        finally
        {
            foreach (var toast in Application.Current.Windows.OfType<ToastWindow>().ToArray())
                toast.Close();
            Pump();
            Theme.SetMode(AppThemeMode.Dark);
            Theme.SetTint(Tints.DefaultId);
            Theme.ApplyTo(Application.Current.Resources);
        }
    }

    private static ToastWindow ShowTintToast(ToastSpec spec)
    {
        ToastWindow.Show(spec);
        var toast = Application.Current.Windows.OfType<ToastWindow>().Single();
        AwaitCondition(() => toast.Opacity == 1, "toast did not finish showing", 4000);
        Pump();
        return toast;
    }

    private static void AssertToastTint(ToastWindow toast, Color expectedAccent, string context,
        BindingFlags fields, MethodInfo applyOverlay)
    {
        Assert(Theme.Accent == expectedAccent,
            $"{context} theme accent matches the tint", false);
        var progress = (Border)typeof(ToastWindow).GetField("ProgressBar", fields)!.GetValue(toast)!;
        AssertProgressUsesAccent(progress.Background, expectedAccent, $"{context} toast progress");

        var expectedBorder = Theme.ToastBorderFor(expectedAccent, Theme.ToastBg, Theme.IsGray, Theme.IsDark);
        if (Theme.IsDark && !Theme.IsGray)
        {
            var edge = (Border)typeof(ToastWindow).GetField("EdgeRing", fields)!.GetValue(toast)!;
            AssertBrushColor(edge.Background, $"{context} toast edge", expectedBorder, false);
        }
        else
        {
            var outer = (Border)typeof(ToastWindow).GetField("OuterShell", fields)!.GetValue(toast)!;
            AssertBrushColor(outer.BorderBrush, $"{context} toast shell border", expectedBorder, false);
        }

        var glow = (DropShadowEffect)typeof(ToastWindow).GetField("ProgressGlow", fields)!.GetValue(toast)!;
        Assert(glow.Color == expectedAccent, $"{context} toast progress glow uses the accent", false);

        var pin = (Border)typeof(ToastWindow).GetField("PinBtn", fields)!.GetValue(toast)!;
        var pinIcon = (Image)typeof(ToastWindow).GetField("PinIcon", fields)!.GetValue(toast)!;
        AssertBrushColor(pin.Background, $"{context} toast button resting fill", Theme.BgSecondary, false);
        AssertBrushColor(pin.BorderBrush, $"{context} toast button resting border", Theme.BorderSubtle, false);
        applyOverlay.Invoke(null, [pin, pinIcon, "pin", true]);
        AssertBrushColor(pin.Background, $"{context} toast button hover fill", Theme.BgHover, false);
        AssertBrushColor(pin.BorderBrush, $"{context} toast button hover border", Theme.Border, false);
    }

    private static void AssertProgressUsesAccent(Brush? brush, Color accent, string context)
    {
        Assert(brush is LinearGradientBrush, $"{context} uses an accent gradient", false);
        if (brush is not LinearGradientBrush stops)
            return;
        var colors = stops.GradientStops.Select(stop => stop.Color).ToArray();
        Assert(colors.Any(color => color.R == accent.R && color.G == accent.G && color.B == accent.B && color.A == accent.A),
            $"{context} contains the active accent", false);
        Assert(colors.All(color =>
                !(color.R == 0x7A && color.G == 0x00 && color.B == 0xFF) &&
                !(color.R == 0xFF && color.G == 0x00 && color.B == 0xD0) &&
                !(color.R == 0x00 && color.G == 0xF2 && color.B == 0xFF)),
            $"{context} drops the old fixed cyan/purple/magenta stops", false);
    }

    private static void AssertBrushColor(Brush? brush, string context, Color expected, bool announce)
    {
        Assert(brush is SolidColorBrush solid && solid.Color == expected,
            $"{context} uses the theme color (actual {(brush as SolidColorBrush)?.Color.ToString() ?? "null"}, expected {expected})",
            announce);
    }

    private static void AssertColor(string context, Color actual, Color expected, bool announce)
    {
        Assert(actual == expected,
            $"{context} matches the theme token (actual {actual}, expected {expected})", announce);
    }
}
