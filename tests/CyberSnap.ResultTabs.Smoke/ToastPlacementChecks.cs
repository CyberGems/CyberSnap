using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using CyberSnap.Helpers;
using CyberSnap.Models;
using CyberSnap.Services;
using CyberSnap.UI;
using Drawing = System.Drawing;
using Forms = System.Windows.Forms;

internal static partial class Program
{
    private static void CheckToastPlacement(SettingsService settings)
    {
        var screens = Forms.Screen.AllScreens.OrderByDescending(screen => screen.Primary)
            .ThenBy(screen => screen.Bounds.X).ThenBy(screen => screen.Bounds.Y).ToArray();
        var specType = typeof(ToastWindow).Assembly.GetType("CyberSnap.UI.ToastSpec")!;
        var show = typeof(ToastWindow).GetMethod("Show", BindingFlags.Static | BindingFlags.NonPublic)!;
        var primary = new Window { Left = 20, Top = 20, Width = 40, Height = 40,
            ShowInTaskbar = false, ShowActivated = false, Opacity = 0 };

        try
        {
            primary.Show();
            Pump();
            // Start with the secondary monitor so its first toast has to leave the primary DPI context.
            for (int index = screens.Length - 1; index >= 0; index--)
            {
                var screen = screens[index];
                var center = new Drawing.Point(screen.Bounds.Left + screen.Bounds.Width / 2,
                    screen.Bounds.Top + screen.Bounds.Height / 2);
                var monitor = MonitorFromPoint(center, 2);
                var info = new TrayMonitorInfo { Size = Marshal.SizeOf<TrayMonitorInfo>() };
                Assert(GetMonitorInfo(monitor, ref info), "toast target has a native monitor work area");
                ToastWindow.SetMonitorIndex(index);

                var first = ShowToast(ToastPosition.TopCenter, "Top center");
                AssertPlacement(first, ToastPosition.TopCenter, "first");
                foreach (var position in Enum.GetValues<ToastPosition>())
                {
                    var reused = ShowToast(position, "This longer message changes the window size.");
                    Assert(ReferenceEquals(first, reused), "the active toast is reused after a new notification");
                    AssertPlacement(reused, position, "reused");
                }

                first.Close();
                Pump();

                void AssertPlacement(ToastWindow toast, ToastPosition position, string state)
                {
                    var hwnd = new WindowInteropHelper(toast).Handle;
                    Assert(GetWindowRect(hwnd, out var bounds), "toast has a native window rectangle");
                    var work = info.Work.Rectangle;
                    var rect = bounds.Rectangle;
                    var dpi = GetDpiForWindow(hwnd);
                    double edge = 8 * dpi / 96.0;
                    double x = position switch
                    {
                        ToastPosition.TopLeft or ToastPosition.BottomLeft or ToastPosition.Left => work.Left + edge,
                        ToastPosition.TopRight or ToastPosition.BottomRight or ToastPosition.Right => work.Right - rect.Width - edge,
                        _ => work.Left + (work.Width - rect.Width) / 2.0,
                    };
                    double y = position switch
                    {
                        ToastPosition.TopLeft or ToastPosition.TopCenter or ToastPosition.TopRight => work.Top + edge,
                        ToastPosition.BottomLeft or ToastPosition.BottomCenter or ToastPosition.BottomRight => work.Bottom - rect.Height - edge,
                        _ => work.Top + (work.Height - rect.Height) / 2.0,
                    };
                    Assert(Forms.Screen.FromHandle(hwnd).DeviceName == screen.DeviceName
                        && Math.Abs(rect.Left - x) <= 1 && Math.Abs(rect.Top - y) <= 1,
                        $"{state} {position} toast anchors to {screen.DeviceName} at {dpi} DPI, "
                        + $"actual={rect}, expected origin=({x}, {y}), work={work}");
                }
            }
        }
        finally
        {
            foreach (var toast in Application.Current.Windows.OfType<ToastWindow>().ToArray())
                toast.Close();
            primary.Close();
            ToastWindow.SetMonitorIndex(settings.Settings.ToastMonitorIndex);
            ToastWindow.SetPosition(settings.Settings.ToastPosition);
            Pump();
        }

        ToastWindow ShowToast(ToastPosition position, string body)
        {
            var spec = Activator.CreateInstance(specType, nonPublic: true)!;
            specType.GetProperty("Title")!.SetValue(spec, "Toast placement");
            specType.GetProperty("Body")!.SetValue(spec, body);
            specType.GetProperty("SuppressSound")!.SetValue(spec, true);
            specType.GetProperty("BypassQuietHours")!.SetValue(spec, true);
            specType.GetProperty("DurationSeconds")!.SetValue(spec, 60d);
            ToastWindow.SetPosition(position);
            show.Invoke(null, [spec]);
            var toast = Application.Current.Windows.OfType<ToastWindow>().Single();
            AwaitCondition(() => toast.Opacity == 1, "toast has not completed its first placement", 3000);
            Pump();
            return toast;
        }
    }

    /// <summary>
    /// Every theme must clear WCAG contrast for the inks that the toast, the
    /// tray menu and the update notice paint on their own surfaces. A bright
    /// colour tuned only for the dark shell fails here instead of shipping.
    /// </summary>
    private static void CheckThemeInkContrast(SettingsService settings, string temp, string? renderDirectory)
    {
        try
        {
            foreach (var mode in new[] { AppThemeMode.Dark, AppThemeMode.Grayscale, AppThemeMode.Light })
            {
                Theme.SetMode(mode);

                // Toast shell.
                AssertContrast("reward ink on the reward surface", Theme.WarningInk, Theme.WarningSurface);
                AssertContrast("accent on the toast surface", Theme.Accent, Theme.BgCard);
                AssertContrast("error ink on the toast surface", Theme.Danger, Theme.BgCard);
                AssertContrast("success ink on the toast surface", Theme.Success, Theme.BgCard);

                // Tray menu and update notice both paint on the card surface.
                AssertContrast("primary text on the card surface", Theme.TextPrimary, Theme.BgCard);
                AssertContrast("secondary text on the card surface", Theme.TextSecondary, Theme.BgCard);
            }
        }
        finally
        {
            Theme.SetMode(AppThemeMode.Dark);
        }

        CheckToastBadgePixelContrast(renderDirectory);
        CheckDialogThemeContrast(settings, temp, renderDirectory);
        CheckSplashReferenceRenders(renderDirectory);
    }

    /// <summary>
    /// Rendered-pixel companion to the token check: composites the badge icon
    /// bitmap the toast actually displays over the badge surface it actually
    /// paints, and measures their contrast. The App layer picks the icon colour,
    /// which this harness cannot see, but the toast's own surface is measured
    /// for real, and that is where the light-theme regression lived.
    /// </summary>
    private static void CheckToastBadgePixelContrast(string? renderDirectory)
    {
        var specType = typeof(ToastWindow).Assembly.GetType("CyberSnap.UI.ToastSpec")!;
        var inlinePreview = specType.GetMethod("InlinePreview", BindingFlags.Public | BindingFlags.Static)!;
        var show = typeof(ToastWindow).GetMethod("Show", BindingFlags.Static | BindingFlags.NonPublic)!;
        const BindingFlags fields = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        var hostField = typeof(ToastWindow).GetField("InlinePreviewHost", fields)!;
        var imageField = typeof(ToastWindow).GetField("InlinePreviewImage", fields)!;
        var rootField = typeof(ToastWindow).GetField("Root", fields)!;

        try
        {
            foreach (var mode in new[] { AppThemeMode.Dark, AppThemeMode.Grayscale, AppThemeMode.Light })
            {
                Theme.SetMode(mode);
                Theme.ApplyTo(Application.Current.Resources);
                var ink = Theme.WarningInk;
                using var glyph = FluentIcons.RenderBitmap("trophy", Drawing.Color.FromArgb(ink.A, ink.R, ink.G, ink.B), 40);
                var spec = inlinePreview.Invoke(null, [glyph, "Achievement unlocked!", "First editor", null])!;
                specType.GetProperty("Celebrate")!.SetValue(spec, true);
                specType.GetProperty("SuppressSound")!.SetValue(spec, true);
                specType.GetProperty("BypassQuietHours")!.SetValue(spec, true);
                specType.GetProperty("DurationSeconds")!.SetValue(spec, 60d);
                show.Invoke(null, [spec]);
                var toast = Application.Current.Windows.OfType<ToastWindow>().Single();
                try
                {
                    AwaitCondition(() => toast.Opacity == 1, "toast has not completed its first placement", 3000);
                    Pump();

                    var host = (Border)hostField.GetValue(toast)!;
                    var image = (System.Windows.Controls.Image)imageField.GetValue(toast)!;
                    var root = (Border)rootField.GetValue(toast)!;
                    var shell = root.Background is SolidColorBrush solidShell
                        ? solidShell.Color
                        : Theme.BgCard;
                    var surface = Composite(((SolidColorBrush)host.Background).Color, shell);
                    var ratio = MinimumGlyphContrast((BitmapSource)image.Source, surface);
                    Assert(ratio >= 3.0, $"achievement badge glyph contrast is {ratio:F2}:1 in the {mode} theme");
                    AssertTextContrast(toast, $"achievement toast ({mode})");
                    Render(root, renderDirectory, $"toast-achievement-{mode}.png");
                }
                finally
                {
                    toast.Close();
                    Pump();
                }
            }
        }
        finally
        {
            Theme.SetMode(AppThemeMode.Dark);
        }
    }

    /// <summary>Lowest contrast of the fully opaque glyph pixels over a surface.</summary>
    private static double MinimumGlyphContrast(BitmapSource source, System.Windows.Media.Color surface)
    {
        var converted = new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0);
        var stride = converted.PixelWidth * 4;
        var pixels = new byte[stride * converted.PixelHeight];
        converted.CopyPixels(pixels, stride, 0);

        double? minimum = null;
        for (var i = 0; i < pixels.Length; i += 4)
        {
            if (pixels[i + 3] < 250)
                continue; // antialiased edge
            var pixel = System.Windows.Media.Color.FromArgb(255, pixels[i + 2], pixels[i + 1], pixels[i]);
            var ratio = ContrastRatio(pixel, surface);
            minimum = minimum is null ? ratio : System.Math.Min(minimum.Value, ratio);
        }
        Assert(minimum is not null, "the badge glyph has opaque pixels to measure");
        return minimum!.Value;
    }

    /// <summary>Source colour composited over an opaque destination.</summary>
    private static System.Windows.Media.Color Composite(System.Windows.Media.Color source, System.Windows.Media.Color destination)
    {
        var alpha = source.A / 255.0;
        byte Blend(byte src, byte dest) => (byte)System.Math.Round(src * alpha + dest * (1 - alpha));
        return System.Windows.Media.Color.FromArgb(255,
            Blend(source.R, destination.R), Blend(source.G, destination.G), Blend(source.B, destination.B));
    }

    private static void AssertContrast(string name, System.Windows.Media.Color ink, System.Windows.Media.Color surface)
    {
        var ratio = ContrastRatio(ink, surface);
        Assert(ratio >= 4.5, $"{name} contrast is {ratio:F2}:1 (minimum 4.5:1)");
    }

    /// <summary>WCAG relative-luminance contrast for two sRGB colours.</summary>
    private static double ContrastRatio(System.Windows.Media.Color a, System.Windows.Media.Color b)
    {
        static double Luminance(System.Windows.Media.Color color)
        {
            static double Channel(byte value)
            {
                var channel = value / 255.0;
                return channel <= 0.03928 ? channel / 12.92 : System.Math.Pow((channel + 0.055) / 1.055, 2.4);
            }
            return 0.2126 * Channel(color.R) + 0.7152 * Channel(color.G) + 0.0722 * Channel(color.B);
        }

        var luminanceA = Luminance(a);
        var luminanceB = Luminance(b);
        var high = System.Math.Max(luminanceA, luminanceB);
        var low = System.Math.Min(luminanceA, luminanceB);
        return (high + 0.05) / (low + 0.05);
    }
}
