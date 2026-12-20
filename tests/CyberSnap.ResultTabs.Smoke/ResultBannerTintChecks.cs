using System.Collections;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using CyberSnap.Capture;
using CyberSnap.Helpers;
using CyberSnap.Models;
using CyberSnap.Services;
using CyberSnap.UI;
using Forms = System.Windows.Forms;
using Drawing = System.Drawing;
using DrawingColor = System.Drawing.Color;
using MediaColor = System.Windows.Media.Color;

internal static partial class Program
{
    /// <summary>
    /// Result windows, the capture preview dialog and capture instruction banners
    /// used to carry fixed cyan, blue and red literals even though the rest of the
    /// app follows the active tint. This check drives the real WPF result/preview
    /// windows across every tint and face, verifies the in-place refresh when the
    /// tint or theme changes, and renders real banner surfaces to confirm their
    /// accent, label and background colors come from the live theme tokens.
    /// </summary>
    private static void CheckResultBannerTint(string temp)
    {
        Forms.Application.SetUnhandledExceptionMode(Forms.UnhandledExceptionMode.ThrowException);
        using var previewSettings = CreateSurfaceTintSettings(temp, "preview-tint.json", preview: true);
        using var resultSettings = CreateSurfaceTintSettings(temp, "result-tint.json", preview: false);
        try
        {
            CheckPreviewDialogTint(previewSettings);
            CheckPreviewDialogLiveTint(previewSettings);
            CheckResultWindowsTint(resultSettings);
            CheckResultWindowsLiveTint(resultSettings);
            CheckBannerRendererTint();
            CheckBannerLiveTint();
        }
        finally
        {
            foreach (var preview in Application.Current.Windows.OfType<CapturePreviewDialog>().ToArray())
                preview.CloseFromReplace();
            foreach (var ocr in Application.Current.Windows.OfType<OcrResultWindow>().ToArray())
                ocr.Close();
            foreach (var qr in Application.Current.Windows.OfType<QrResultWindow>().ToArray())
                qr.Close();
            Forms.Application.DoEvents();
            Pump();
            Theme.SetMode(AppThemeMode.Dark);
            Theme.SetTint(Tints.DefaultId);
            Theme.ApplyTo(Application.Current.Resources);
        }
    }

    private static SettingsService CreateSurfaceTintSettings(string temp, string fileName, bool preview)
    {
        var settings = new SettingsService(Path.Combine(temp, fileName));
        settings.Settings.InterfaceLanguage = "en";
        settings.Settings.UiScale = 1;
        settings.Settings.DisableAnimations = true;
        settings.Settings.CapturePreviewTimeoutSeconds = 0;
        if (preview)
        {
            settings.Settings.OpenInSystemViewerAfterCapture = true;
            settings.Settings.SaveToFile = false;
        }
        settings.Save();
        settings.FlushPendingWrites();
        return settings;
    }

    private static MediaColor ExpectedTintFace(Tints.Tint tint, AppThemeMode mode) =>
        mode == AppThemeMode.Light ? tint.Light : tint.Dark;

    private static void AssertDrawingColor(string label, DrawingColor actual, MediaColor expected, bool announce)
    {
        Assert(actual.ToArgb() == DrawingColor.FromArgb(expected.A, expected.R, expected.G, expected.B).ToArgb(),
            $"{label} matches the theme token (actual {actual}, expected {expected})", announce);
    }

    private static void CheckPreviewDialogTint(SettingsService settings)
    {
        var pendingState = typeof(CapturePreviewDialog)
            .GetNestedType("PillVisualState", BindingFlags.NonPublic)!
            .GetEnumValues().Cast<object>().First(value => value.ToString() == "Pending");
        var getPending = typeof(CapturePreviewDialog)
            .GetMethod("GetPillPendingAccent", BindingFlags.Static | BindingFlags.NonPublic)!;
        var getDone = typeof(CapturePreviewDialog)
            .GetMethod("GetPillDoneAccent", BindingFlags.Static | BindingFlags.NonPublic)!;
        var getDelete = typeof(CapturePreviewDialog)
            .GetMethod("GetDeleteAccent", BindingFlags.Static | BindingFlags.NonPublic)!;

        foreach (var mode in new[] { AppThemeMode.Dark, AppThemeMode.Grayscale, AppThemeMode.Light })
        {
            Theme.SetMode(mode);
            Theme.SetTint(Tints.DefaultId);
            Theme.ApplyTo(Application.Current.Resources);
            using var bitmap = new Drawing.Bitmap(96, 64);
            var window = new CapturePreviewDialog(bitmap, settings);
            try
            {
                window.Show();
                Pump();
                window.UpdateLayout();
                var chips = ActivePills(window);
                Assert(chips.Count > 0, $"{mode} preview has active outcome pills", false);
                var chip = chips[0];
                var chipBorder = (Border)chip.GetType().GetProperty("ChipBorder")!.GetValue(chip)!;
                Call(window, "ApplyPillVisualState", chip, pendingState);

                foreach (var tint in Tints.All)
                {
                    Theme.SetTint(tint.Id);
                    Theme.ApplyTo(Application.Current.Resources);
                    Pump();
                    var expected = ExpectedTintFace(tint, mode);
                    var context = $"preview {tint.Id}/{mode}";

                    AssertPreviewTint(window, expected, context, getPending, mode, getDone, getDelete);
                    AssertBrushColor(chipBorder.Background, $"{context} pending pill fill follows the accent",
                        MediaColor.FromArgb(22, expected.R, expected.G, expected.B), false);
                }
            }
            finally
            {
                window.CloseFromReplace();
                Pump();
            }
        }
    }

    private static void AssertPreviewTint(CapturePreviewDialog window, MediaColor expected, string context,
        MethodInfo getPending, AppThemeMode mode, MethodInfo getDone, MethodInfo getDelete)
    {
        AssertColor($"{context} accent resource", ((SolidColorBrush)window.Resources["ThemeAccentBrush"]).Color,
            expected, false);
        AssertBrushColor(window.Resources["ThemeAccentSubtleBrush"] as Brush,
            $"{context} accent subtle resource", Theme.AccentSubtle, false);
        AssertBrushColor(window.Resources["ThemeAccentHoverBrush"] as Brush,
            $"{context} accent hover resource", Theme.AccentHover, false);
        AssertBrushColor(window.Resources["ThemePrimaryButtonForegroundBrush"] as Brush,
            $"{context} primary button ink uses the accent foreground token", Theme.AccentForeground, false);

        var root = Element<Border>(window, "RootBorder");
        AssertBrushColor(root.Background, $"{context} root background", Theme.BgPrimary, false);
        AssertBrushColor(root.BorderBrush, $"{context} window border", Theme.WindowBorder, false);

        var cancel = Element<Button>(window, "CancelBtn");
        Assert(cancel.BorderBrush is SolidColorBrush cta && cta.Color == expected,
            $"{context} primary CTA hairline follows the accent", false);

        var pending = (DrawingColor)getPending.Invoke(null, null)!;
        AssertDrawingColor($"{context} pending pill accent uses the tint", pending, expected, false);

        var doneExpected = mode == AppThemeMode.Grayscale ? Theme.TextPrimary : Theme.Success;
        var done = (DrawingColor)getDone.Invoke(null, null)!;
        AssertDrawingColor($"{context} done pill accent uses the success token", done, doneExpected, false);

        var deleteExpected = mode == AppThemeMode.Grayscale ? Theme.TextSecondary : Theme.Danger;
        var delete = (DrawingColor)getDelete.Invoke(null, null)!;
        AssertDrawingColor($"{context} delete accent uses the danger token", delete,
            deleteExpected, false);
    }

    private static List<object> ActivePills(CapturePreviewDialog window) =>
        ((IEnumerable)Field(window, "_activePillChips")!).Cast<object>().ToList();

    private static void CheckPreviewDialogLiveTint(SettingsService settings)
    {
        var pendingState = typeof(CapturePreviewDialog)
            .GetNestedType("PillVisualState", BindingFlags.NonPublic)!
            .GetEnumValues().Cast<object>().First(value => value.ToString() == "Pending");
        Theme.SetMode(AppThemeMode.Dark);
        Theme.SetTint("violet");
        Theme.ApplyTo(Application.Current.Resources);
        var violet = Tints.Resolve("violet").Dark;
        var amber = Tints.Resolve("amber");
        using var bitmap = new Drawing.Bitmap(96, 64);
        var window = new CapturePreviewDialog(bitmap, settings);
        try
        {
            window.Show();
            Pump();
            window.UpdateLayout();
            var chip = ActivePills(window).First();
            Call(window, "ApplyPillVisualState", chip, pendingState);
            var chipBorder = (Border)chip.GetType().GetProperty("ChipBorder")!.GetValue(chip)!;
            var chipLabel = (TextBlock)chip.GetType().GetProperty("Label")!.GetValue(chip)!;
            var cancel = Element<Button>(window, "CancelBtn");
            var root = Element<Border>(window, "RootBorder");

            AssertColor("open preview starts on the violet accent",
                ((SolidColorBrush)window.Resources["ThemeAccentBrush"]).Color, violet, false);
            Assert(cancel.BorderBrush is SolidColorBrush violetCta && violetCta.Color == violet,
                "open preview CTA hairline starts on violet", false);
            AssertBrushColor(chipBorder.Background, "open preview pending pill starts on violet",
                MediaColor.FromArgb(22, violet.R, violet.G, violet.B), false);
            AssertBrushColor(window.Resources["ThemePrimaryButtonForegroundBrush"] as Brush,
                "open preview button ink uses the violet dark ink", Theme.AccentForeground, false);

            Theme.SetTint("amber");
            Theme.ApplyTo(Application.Current.Resources);
            Pump();
            AssertColor("preview accent resource follows a live tint change",
                ((SolidColorBrush)window.Resources["ThemeAccentBrush"]).Color, amber.Dark, false);
            Assert(cancel.BorderBrush is SolidColorBrush amberCta && amberCta.Color == amber.Dark,
                "preview CTA hairline follows a live tint change", false);
            AssertBrushColor(chipBorder.Background, "preview pending pill follows a live tint change",
                MediaColor.FromArgb(22, amber.Dark.R, amber.Dark.G, amber.Dark.B), false);
            AssertColor("preview button ink follows the active tint's dark ink",
                ((SolidColorBrush)window.Resources["ThemePrimaryButtonForegroundBrush"]).Color,
                Theme.AccentForeground, false);

            Theme.SetMode(AppThemeMode.Light);
            Theme.ApplyTo(Application.Current.Resources);
            Pump();
            AssertColor("preview accent resource follows a live theme change",
                ((SolidColorBrush)window.Resources["ThemeAccentBrush"]).Color, amber.Light, false);
            AssertBrushColor(root.Background, "preview root background follows a live theme change",
                Theme.BgPrimary, false);
            Assert(cancel.BorderBrush is SolidColorBrush lightCta && lightCta.Color == amber.Light,
                "preview CTA hairline follows a live theme change", false);
            AssertBrushColor(chipBorder.Background, "preview pending pill follows a live theme change",
                MediaColor.FromArgb(22, amber.Light.R, amber.Light.G, amber.Light.B), false);
            AssertColor("preview pending pill label follows the light text token",
                ((SolidColorBrush)chipLabel.Foreground).Color, Theme.TextPrimary, false);
        }
        finally
        {
            window.CloseFromReplace();
            Pump();
        }
    }

    private static void CheckResultWindowsTint(SettingsService settings)
    {
        foreach (var mode in new[] { AppThemeMode.Dark, AppThemeMode.Grayscale, AppThemeMode.Light })
        {
            Theme.SetMode(mode);
            Theme.SetTint(Tints.DefaultId);
            Theme.ApplyTo(Application.Current.Resources);
            var ocr = OcrResultWindow.ShowResult("Tint check OCR", settings);
            var qr = QrResultWindow.ShowResult("https://tint.example", ZXing.BarcodeFormat.QR_CODE, settings);
            try
            {
                Pump();
                ocr.UpdateLayout();
                qr.UpdateLayout();
                foreach (var tint in Tints.All)
                {
                    Theme.SetTint(tint.Id);
                    Theme.ApplyTo(Application.Current.Resources);
                    Pump();
                    var expected = ExpectedTintFace(tint, mode);
                    var context = $"{tint.Id}/{mode}";
                    AssertOcrTint(ocr, expected, context);
                    AssertQrTint(qr, expected, context);
                }
            }
            finally
            {
                ocr.Close();
                qr.Close();
                Pump();
            }
        }
    }

    private static void AssertOcrTint(OcrResultWindow window, MediaColor expected, string context)
    {
        AssertColor($"{context} OCR accent resource",
            ((SolidColorBrush)window.Resources["ThemeAccentBrush"]).Color, expected, false);
        AssertBrushColor(window.Resources["ThemeAccentSubtleBrush"] as Brush,
            $"{context} OCR accent subtle resource", Theme.AccentSubtle, false);
        AssertBrushColor(window.Resources["ThemeAccentForegroundBrush"] as Brush,
            $"{context} OCR accent foreground resource", Theme.AccentForeground, false);
        AssertBrushColor(window.Resources["TranslationTintBrush"] as Brush,
            $"{context} OCR translation tint resource", Theme.AccentSubtle, false);
        AssertBrushColor(window.Resources["TranslationTintBorderBrush"] as Brush,
            $"{context} OCR translation border resource", Theme.AccentHover, false);
        var root = Element<Border>(window, "RootBorder");
        AssertBrushColor(root.Background, $"{context} OCR root background", Theme.BgPrimary, false);
        AssertBrushColor(root.BorderBrush, $"{context} OCR window border", Theme.WindowBorder, false);
        var badge = Element<Border>(window, "CopiedBadge");
        AssertBrushColor(badge.BorderBrush, $"{context} OCR copied badge border follows the accent",
            expected, false);
        AssertBrushColor(badge.Background, $"{context} OCR copied badge fill uses the accent subtle token",
            Theme.AccentSubtle, false);
        AssertBrushColor(Element<Border>(window, "OcrPreviewFrame").Background,
            $"{context} OCR preview frame background", Theme.BgSecondary, false);
    }

    private static void AssertQrTint(QrResultWindow window, MediaColor expected, string context)
    {
        AssertColor($"{context} QR accent resource",
            ((SolidColorBrush)window.Resources["ThemeAccentBrush"]).Color, expected, false);
        AssertBrushColor(window.Resources["ThemeAccentSubtleBrush"] as Brush,
            $"{context} QR accent subtle resource", Theme.AccentSubtle, false);
        AssertBrushColor(window.Resources["ThemeAccentForegroundBrush"] as Brush,
            $"{context} QR accent foreground resource", Theme.AccentForeground, false);
        AssertBrushColor(window.Resources["ThemeAccentHoverBrush"] as Brush,
            $"{context} QR accent hover resource", Theme.AccentHover, false);
        var root = Element<Border>(window, "RootBorder");
        AssertBrushColor(root.Background, $"{context} QR root background", Theme.BgPrimary, false);
        AssertBrushColor(root.BorderBrush, $"{context} QR window border", Theme.WindowBorder, false);
        var badge = Element<Border>(window, "CopyStatusText");
        AssertBrushColor(badge.BorderBrush, $"{context} QR copied badge border follows the accent",
            expected, false);
        AssertBrushColor(badge.Background, $"{context} QR copied badge fill uses the accent subtle token",
            Theme.AccentSubtle, false);
        AssertBrushColor(Element<Button>(window, "CopyOnlyButton").Background,
            $"{context} QR ghost button uses the tab hover token", Theme.TabHoverBg, false);
    }

    private static void CheckResultWindowsLiveTint(SettingsService settings)
    {
        Theme.SetMode(AppThemeMode.Dark);
        Theme.SetTint("violet");
        Theme.ApplyTo(Application.Current.Resources);
        var violet = Tints.Resolve("violet").Dark;
        var amber = Tints.Resolve("amber");
        var ocr = OcrResultWindow.ShowResult("Live tint OCR", settings);
        var qr = QrResultWindow.ShowResult("https://live-tint.example", ZXing.BarcodeFormat.QR_CODE, settings);
        try
        {
            Pump();
            ocr.UpdateLayout();
            qr.UpdateLayout();
            var ocrBadge = Element<Border>(ocr, "CopiedBadge");
            var qrBadge = Element<Border>(qr, "CopyStatusText");
            AssertBrushColor(ocrBadge.BorderBrush, "open OCR badge starts on violet", violet, false);
            AssertBrushColor(qrBadge.BorderBrush, "open QR badge starts on violet", violet, false);

            Theme.SetTint("amber");
            Theme.ApplyTo(Application.Current.Resources);
            Pump();
            AssertBrushColor(ocrBadge.BorderBrush, "OCR badge follows a live tint change", amber.Dark, false);
            AssertBrushColor(qrBadge.BorderBrush, "QR badge follows a live tint change", amber.Dark, false);
            AssertColor("OCR accent resource follows a live tint change",
                ((SolidColorBrush)ocr.Resources["ThemeAccentBrush"]).Color, amber.Dark, false);
            AssertColor("QR accent resource follows a live tint change",
                ((SolidColorBrush)qr.Resources["ThemeAccentBrush"]).Color, amber.Dark, false);

            Theme.SetMode(AppThemeMode.Light);
            Theme.ApplyTo(Application.Current.Resources);
            Pump();
            AssertBrushColor(ocrBadge.BorderBrush, "OCR badge follows a live theme change", amber.Light, false);
            AssertBrushColor(qrBadge.BorderBrush, "QR badge follows a live theme change", amber.Light, false);
            AssertBrushColor(Element<Border>(ocr, "RootBorder").Background,
                "OCR root background follows a live theme change", Theme.BgPrimary, false);
            AssertBrushColor(Element<Border>(qr, "RootBorder").Background,
                "QR root background follows a live theme change", Theme.BgPrimary, false);
        }
        finally
        {
            ocr.Close();
            qr.Close();
            Pump();
        }
    }

    private static void CheckBannerRendererTint()
    {
        foreach (var mode in new[] { AppThemeMode.Dark, AppThemeMode.Grayscale, AppThemeMode.Light })
        {
            Theme.SetMode(mode);
            foreach (var tint in Tints.All)
            {
                Theme.SetTint(tint.Id);
                Theme.ApplyTo(Application.Current.Resources);
                var expected = ExpectedTintFace(tint, mode);
                var context = $"banner {tint.Id}/{mode}";
                AssertDrawingColor($"{context} accent token", StandaloneToolBanner.AccentColor,
                    expected, false);
                AssertDrawingColor($"{context} label token", StandaloneToolBanner.LabelColor,
                    Theme.TextPrimary, false);
                var expectedBackground = Theme.IsDark ? Theme.BgPrimary : Theme.BgCard;
                AssertDrawingColor($"{context} background token", StandaloneToolBanner.BackgroundColor,
                    expectedBackground, false);

                using var canvas = new Drawing.Bitmap(420, 120);
                using (var graphics = Drawing.Graphics.FromImage(canvas))
                {
                    graphics.Clear(DrawingColor.Transparent);
                    BannerRenderer.Render(graphics, new Drawing.RectangleF(20, 20, 320, 60),
                        "Tint check", null, null, null, 1f);
                }
                Assert(HasExactPixel(canvas, expected),
                    $"{context} rendered banner paints the active accent", false);
                var background = canvas.GetPixel(30, 50);
                var bg = StandaloneToolBanner.BackgroundColor;
                var expectedAlpha = Theme.IsDark ? 255 : 235;
                Assert(background.A == expectedAlpha
                    && Math.Abs(background.R - bg.R) <= 1
                    && Math.Abs(background.G - bg.G) <= 1
                    && Math.Abs(background.B - bg.B) <= 1,
                    $"{context} rendered banner background uses the theme token "
                    + $"(actual {background}, expected alpha {expectedAlpha} rgb {bg.R},{bg.G},{bg.B})", false);
            }
        }
    }

    private static void CheckBannerLiveTint()
    {
        Theme.SetMode(AppThemeMode.Dark);
        Theme.SetTint("violet");
        Theme.ApplyTo(Application.Current.Resources);
        var violet = Tints.Resolve("violet").Dark;
        var amber = Tints.Resolve("amber");
        var workingArea = new Drawing.Rectangle(-4000, -3000, 500, 200);

        using var host = new Forms.Form
        {
            FormBorderStyle = Forms.FormBorderStyle.None,
            ShowInTaskbar = false,
            StartPosition = Forms.FormStartPosition.Manual,
            Location = new Drawing.Point(-4000, -4000),
            Size = new Drawing.Size(1, 1)
        };
        host.Show();
        var banner = new BannerLayeredForm(
            new[]
            {
                new BannerSegment("Hint: ", StandaloneToolBanner.LabelColor),
                new BannerSegment("Action", null)
            },
            workingArea,
            persistent: true);
        try
        {
            banner.ShowFor(host);
            AwaitBannerFullOpacity(banner);
            var surface = (Drawing.Bitmap?)Field(banner, "_surface");
            Assert(surface is not null && HasExactPixel(surface, violet),
                $"live layered banner paints the violet accent "
                + $"(surface={(surface is null ? "null" : $"{surface.Width}x{surface.Height}")}, "
                + $"opacity={Field(banner, "_opacity")})", false);

            Theme.SetTint("amber");
            Theme.ApplyTo(Application.Current.Resources);
            Pump();
            Forms.Application.DoEvents();
            Pump();
            surface = (Drawing.Bitmap)Field(banner, "_surface");
            Assert(HasExactPixel(surface, amber.Dark),
                "live layered banner repaints when the tint changes", false);
            Assert(!HasExactPixel(surface, violet),
                "live layered banner drops the previous accent after a tint change", false);

            Theme.SetMode(AppThemeMode.Light);
            Theme.ApplyTo(Application.Current.Resources);
            Pump();
            Forms.Application.DoEvents();
            Pump();
            surface = (Drawing.Bitmap)Field(banner, "_surface");
            Assert(HasExactPixel(surface, amber.Light),
                "live layered banner repaints its accent when the theme changes", false);
            var back = surface.GetPixel(20, surface.Height / 2);
            var bg = StandaloneToolBanner.BackgroundColor;
            Assert(back.A == 235 && Math.Abs(back.R - bg.R) <= 1
                && Math.Abs(back.G - bg.G) <= 1 && Math.Abs(back.B - bg.B) <= 1,
                $"live layered banner background follows the light theme token "
                + $"(actual {back}, expected alpha 235 rgb {bg.R},{bg.G},{bg.B})", false);

            int invalidations = 0;
            using (var standalone = new StandaloneToolBanner("Hint", workingArea, workingArea,
                onInvalidate: () => invalidations++, persistent: true))
            {
                invalidations = 0;
                Theme.SetTint("rose");
                Theme.ApplyTo(Application.Current.Resources);
                Pump();
                Assert(invalidations > 0,
                    "the in-host capture banner invalidates when the tint changes", false);
            }
        }
        finally
        {
            banner.DismissImmediate();
            banner.Close();
            host.Close();
            Forms.Application.DoEvents();
            Pump();
        }
    }

    private static void AwaitBannerFullOpacity(BannerLayeredForm banner)
    {
        for (int attempt = 0; attempt < 150 && (float)Field(banner, "_opacity") < 1f; attempt++)
        {
            Thread.Sleep(10);
            Forms.Application.DoEvents();
            Pump();
        }
        Assert((float)Field(banner, "_opacity") == 1f,
            $"live layered banner finishes its fade-in (opacity={Field(banner, "_opacity")})", false);
    }

    private static bool HasExactPixel(Drawing.Bitmap bitmap, MediaColor expected)
    {
        for (int y = 0; y < bitmap.Height; y++)
        for (int x = 0; x < bitmap.Width; x++)
        {
            var pixel = bitmap.GetPixel(x, y);
            if (pixel.A == 255 && pixel.R == expected.R && pixel.G == expected.G && pixel.B == expected.B)
                return true;
        }
        return false;
    }
}
