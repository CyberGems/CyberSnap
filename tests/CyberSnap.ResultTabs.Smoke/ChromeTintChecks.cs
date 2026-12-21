using System.Collections;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using CyberSnap.Capture;
using CyberSnap.Helpers;
using CyberSnap.Models;
using CyberSnap.Services;
using CyberSnap.UI;
using Forms = System.Windows.Forms;
using Drawing = System.Drawing;
using DrawingColor = System.Drawing.Color;
using MediaBrush = System.Windows.Media.Brush;
using MediaColor = System.Windows.Media.Color;
using WpfImage = System.Windows.Controls.Image;

internal static partial class Program
{
    /// <summary>
    /// The quick panel widget, the Gallery window and the floating recording
    /// controls all paint from the active theme and accent tint. The widget and
    /// Gallery also missed live tint changes, and Gallery's placeholder artwork
    /// kept a fixed cyan accent after the theme changed. This check drives the
    /// real windows across every tint and face and validates their live refresh.
    /// </summary>
    private static void CheckChromeTint(string temp)
    {
        Forms.Application.SetUnhandledExceptionMode(Forms.UnhandledExceptionMode.ThrowException);
        using var widgetSettings = CreateSurfaceTintSettings(temp, "widget-chrome-tint.json", preview: false);
        using var historySettings = CreateSurfaceTintSettings(temp, "history-chrome-tint.json", preview: false);
        try
        {
            CheckWidgetTint(widgetSettings);
            CheckWidgetLiveTint(widgetSettings);
            CheckHistoryTint(historySettings);
            CheckHistoryLiveTint(historySettings);
            CheckHistoryPlaceholderTint();
            CheckRecordingBarTint(temp);
            CheckRecordingBarLiveTint(temp);
        }
        finally
        {
            foreach (var widget in Application.Current.Windows.OfType<CaptureWidgetWindow>().ToArray())
                widget.Close();
            foreach (var history in Application.Current.Windows.OfType<HistoryWindow>().ToArray())
                history.Close();
            foreach (var bar in Application.Current.Windows.OfType<RecordingControlBarWindow>().ToArray())
                bar.CloseSafely();
            Forms.Application.DoEvents();
            Pump();
            Theme.SetMode(AppThemeMode.Dark);
            Theme.SetTint(Tints.DefaultId);
            Theme.ApplyTo(Application.Current.Resources);
        }
    }

    private static void CheckWidgetTint(SettingsService settings)
    {
        foreach (var mode in new[] { AppThemeMode.Dark, AppThemeMode.Grayscale, AppThemeMode.Light })
        {
            Theme.SetMode(mode);
            Theme.SetTint(Tints.DefaultId);
            Theme.ApplyTo(Application.Current.Resources);
            var widget = new CaptureWidgetWindow(settings) { IsHitTestVisible = false };
            try
            {
                widget.Show();
                Pump();
                widget.UpdateLayout();
                var captureButton = Element<Button>(widget, "CaptureButton");
                captureButton.ApplyTemplate();
                foreach (var tint in Tints.All)
                {
                    Theme.SetTint(tint.Id);
                    Theme.ApplyTo(Application.Current.Resources);
                    Pump();
                    widget.UpdateLayout();
                    AssertWidgetTint(widget, captureButton, ExpectedTintFace(tint, mode), $"{tint.Id}/{mode}");
                }
            }
            finally
            {
                widget.Close();
                Pump();
            }
        }
    }

    private static void AssertWidgetTint(CaptureWidgetWindow window, Button captureButton,
        MediaColor expected, string context)
    {
        AssertColor($"{context} widget accent resource",
            ((SolidColorBrush)window.Resources["WidgetAccent"]).Color, expected, false);
        AssertColor($"{context} widget accent color resource",
            (MediaColor)window.Resources["WidgetAccentColor"], expected, false);
        var expectedBorder = Theme.IsDark ? Theme.AccentEdgeAt(32) : MediaColor.FromArgb(22, 0, 0, 0);
        AssertBrushColor(window.Resources["WidgetBorder"] as MediaBrush,
            $"{context} widget border resource", expectedBorder, false);
        var expectedActive = Theme.AccentEdgeAt(Theme.IsDark ? (byte)128 : (byte)80);
        AssertBrushColor(window.Resources["WidgetBorderActive"] as MediaBrush,
            $"{context} widget active border resource", expectedActive, false);
        var peekGripBg = Theme.AccentEdgeAt(38);
        AssertBrushColor(window.Resources["WidgetPeekGripBg"] as MediaBrush,
            $"{context} widget peek grip resource", peekGripBg, false);
        AssertBrushColor(window.Resources["WidgetSeparator"] as MediaBrush,
            $"{context} widget separator resource", Theme.Separator, false);

        var panel = Element<Border>(window, "MainPanelBorder");
        var expectedBg = Theme.IsGray ? Theme.BgSecondary
            : Theme.IsDark ? MediaColor.FromRgb(13, 15, 26) : MediaColor.FromRgb(223, 226, 234);
        AssertBrushColor(panel.Background, $"{context} widget panel background", expectedBg, false);
        AssertBrushColor(panel.BorderBrush, $"{context} widget panel active border", expectedActive, false);

        var peek = Element<Border>(window, "PeekGrip");
        AssertBrushColor(peek.Background, $"{context} widget peek grip fill", peekGripBg, false);
        AssertBrushColor(peek.BorderBrush, $"{context} widget peek grip border", expected, false);

        var outerRing = (System.Windows.Shapes.Path?)captureButton.Template.FindName("OuterRing", captureButton);
        Assert(outerRing?.Fill is SolidColorBrush ringBrush && ringBrush.Color == expected,
            $"{context} widget capture ring follows the active tint", false);
        var captureIcon = Element<WpfImage>(window, "BigCaptureIcon");
        Assert(SourceContainsColor(captureIcon.Source, expected),
            $"{context} widget capture icon follows the active tint", false);
    }

    private static void CheckWidgetLiveTint(SettingsService settings)
    {
        Theme.SetMode(AppThemeMode.Dark);
        Theme.SetTint("violet");
        Theme.ApplyTo(Application.Current.Resources);
        var violet = Tints.Resolve("violet").Dark;
        var amber = Tints.Resolve("amber");
        var widget = new CaptureWidgetWindow(settings) { IsHitTestVisible = false };
        try
        {
            widget.Show();
            Pump();
            widget.UpdateLayout();
            var captureButton = Element<Button>(widget, "CaptureButton");
            captureButton.ApplyTemplate();
            var captureIcon = Element<WpfImage>(widget, "BigCaptureIcon");
            AssertWidgetTint(widget, captureButton, violet, "open widget starts violet");
            var violetIcon = captureIcon.Source;

            Theme.SetTint("amber");
            Theme.ApplyTo(Application.Current.Resources);
            Pump();
            widget.UpdateLayout();
            AssertWidgetTint(widget, captureButton, amber.Dark, "widget follows a live tint change");
            Assert(!ReferenceEquals(captureIcon.Source, violetIcon)
                && SourceContainsColor(captureIcon.Source, amber.Dark),
                "the open widget re-rasterizes its tinted icon after a live tint change", false);

            Theme.SetMode(AppThemeMode.Light);
            Theme.ApplyTo(Application.Current.Resources);
            Pump();
            widget.UpdateLayout();
            AssertWidgetTint(widget, captureButton, amber.Light, "widget follows a live theme change");
        }
        finally
        {
            widget.Close();
            Pump();
        }
    }

    private static void CheckHistoryTint(SettingsService settings)
    {
        using var history = new HistoryService();
        using var search = new ImageSearchIndexService();
        foreach (var mode in new[] { AppThemeMode.Dark, AppThemeMode.Grayscale, AppThemeMode.Light })
        {
            Theme.SetMode(mode);
            Theme.SetTint(Tints.DefaultId);
            Theme.ApplyTo(Application.Current.Resources);
            var window = new HistoryWindow(settings, history, search);
            try
            {
                window.Show();
                AwaitCondition(() => window.IsVisible && window.Opacity == 1,
                    "The Gallery did not finish opening", 5000);
                window.UpdateLayout();
                foreach (var tint in Tints.All)
                {
                    Theme.SetTint(tint.Id);
                    Theme.ApplyTo(Application.Current.Resources);
                    Pump();
                    window.UpdateLayout();
                    AssertHistoryTint(window, ExpectedTintFace(tint, mode), $"{tint.Id}/{mode}");
                }
            }
            finally
            {
                window.Close();
                Pump();
            }
        }
    }

    /// <summary>Color of a vector icon's glyph brush (skipping the transparent viewbox rectangle).</summary>
    private static MediaColor VectorIconColor(WpfImage image)
    {
        if (image.Source is DrawingImage { Drawing: { } drawing } &&
            FindGlyphColor(drawing) is { } color)
            return color;

        throw new InvalidOperationException("The icon is not a vector geometry drawing.");
    }

    private static MediaColor? FindGlyphColor(System.Windows.Media.Drawing drawing) => drawing switch
    {
        DrawingGroup group => group.Children.Select(FindGlyphColor).FirstOrDefault(c => c.HasValue),
        GeometryDrawing { Brush: SolidColorBrush brush } geometry when geometry.Geometry is not RectangleGeometry => brush.Color,
        _ => null
    };

    private static void AssertHistoryTint(HistoryWindow window, MediaColor expected, string context)
    {
        AssertColor($"{context} Gallery accent resource",
            ((SolidColorBrush)window.Resources["ThemeAccentBrush"]).Color, expected, false);
        AssertBrushColor(window.Resources["ThemeAccentSubtleBrush"] as MediaBrush,
            $"{context} Gallery accent subtle resource", Theme.AccentSubtle, false);
        AssertBrushColor(window.Resources["ThemeAccentHoverBrush"] as MediaBrush,
            $"{context} Gallery accent hover resource", Theme.AccentHover, false);
        AssertBrushColor(window.Resources["ThemeAccentForegroundBrush"] as MediaBrush,
            $"{context} Gallery accent foreground resource", Theme.AccentForeground, false);
        AssertBrushColor(window.Resources["ThemeHoverBorderBrush"] as MediaBrush,
            $"{context} Gallery hover border resource", Theme.HoverBorder, false);
        AssertBrushColor(window.Resources["ThemeCardBrush"] as MediaBrush,
            $"{context} Gallery card resource", Theme.CardBg, false);
        AssertBrushColor(window.Resources["ThemeWindowBorderBrush"] as MediaBrush,
            $"{context} Gallery window border resource", Theme.WindowBorder, false);
        AssertBrushColor(window.Resources["ThemeInputBackgroundBrush"] as MediaBrush,
            $"{context} Gallery input background resource", Theme.BgSecondary, false);
        AssertBrushColor(window.Resources["ThemeInputBorderBrush"] as MediaBrush,
            $"{context} Gallery input border resource", Theme.BorderSubtle, false);
        AssertBrushColor(window.Resources["ThemeDangerBrush"] as MediaBrush,
            $"{context} Gallery danger resource", Theme.Danger, false);

        var outer = Element<Border>(window, "OuterBorder");
        AssertBrushColor(outer.Background, $"{context} Gallery outer background", Theme.BgPrimary, false);
        AssertBrushColor(outer.BorderBrush, $"{context} Gallery outer border", Theme.WindowBorder, false);

        var tabStrip = Element<StackPanel>(window, "GalleryTabStrip");
        var activeTab = (Button)tabStrip.Children[0];
        AssertBrushColor(activeTab.Background, $"{context} active Gallery tab fill", Theme.AccentSubtle, false);
        var tabRow = (StackPanel)activeTab.Content;
        Assert(VectorIconColor((WpfImage)tabRow.Children[0]) == expected,
            $"{context} active Gallery tab icon follows the accent", false);
        AssertBrushColor(((TextBlock)tabRow.Children[1]).Foreground,
            $"{context} active Gallery tab label follows the accent", expected, false);

        var badge = Element<Border>(window, "DeleteSelectedCountBadge");
        AssertBrushColor(badge.Background, $"{context} Gallery delete count badge uses the danger token",
            Theme.Danger, false);
        var badgeText = Element<TextBlock>(window, "DeleteSelectedCountText");
        AssertBrushColor(badgeText.Foreground, $"{context} Gallery delete count badge ink uses the accent foreground",
            Theme.AccentForeground, false);

        var createMenuItem = typeof(HistoryWindow).GetMethod("CreateCardActionMenuItem",
            BindingFlags.Instance | BindingFlags.NonPublic)!;
        var dangerItem = (MenuItem)createMenuItem.Invoke(window,
            new object?[] { "Delete", new Action(() => { }), null, "trash", true })!;
        AssertBrushColor(dangerItem.Foreground, $"{context} Gallery danger menu item uses the danger token",
            Theme.Danger, false);
        var danger = Theme.Danger;
        Assert(VectorIconColor((WpfImage)dangerItem.Icon) == MediaColor.FromArgb(210, danger.R, danger.G, danger.B),
            $"{context} Gallery danger menu icon uses the danger token", false);
    }

    private static void CheckHistoryLiveTint(SettingsService settings)
    {
        Theme.SetMode(AppThemeMode.Dark);
        Theme.SetTint("violet");
        Theme.ApplyTo(Application.Current.Resources);
        var violet = Tints.Resolve("violet").Dark;
        var amber = Tints.Resolve("amber");
        using var history = new HistoryService();
        using var search = new ImageSearchIndexService();
        var window = new HistoryWindow(settings, history, search);
        try
        {
            window.Show();
            AwaitCondition(() => window.IsVisible && window.Opacity == 1,
                "The Gallery did not finish opening", 5000);
            window.UpdateLayout();
            var outer = Element<Border>(window, "OuterBorder");
            AssertHistoryAccent(window, violet, "open Gallery starts violet");

            Theme.SetTint("amber");
            Theme.ApplyTo(Application.Current.Resources);
            Pump();
            window.UpdateLayout();
            AssertHistoryAccent(window, amber.Dark, "Gallery follows a live tint change");
            AssertBrushColor(outer.Background, "Gallery background stays on the dark surface token",
                Theme.BgPrimary, false);

            Theme.SetMode(AppThemeMode.Light);
            Theme.ApplyTo(Application.Current.Resources);
            Pump();
            window.UpdateLayout();
            AssertHistoryAccent(window, amber.Light, "Gallery follows a live theme change");
            AssertBrushColor(outer.Background, "Gallery background follows the light theme token",
                Theme.BgPrimary, false);
        }
        finally
        {
            window.Close();
            Pump();
        }
    }

    private static void AssertHistoryAccent(HistoryWindow window, MediaColor expected, string context)
    {
        AssertColor($"{context} accent resource",
            ((SolidColorBrush)window.Resources["ThemeAccentBrush"]).Color, expected, false);
        var outer = Element<Border>(window, "OuterBorder");
        AssertBrushColor(outer.BorderBrush, $"{context} window border", Theme.WindowBorder, false);
        var tabStrip = Element<StackPanel>(window, "GalleryTabStrip");
        var activeTab = (Button)tabStrip.Children[0];
        AssertBrushColor(activeTab.Background, $"{context} active tab fill", Theme.AccentSubtle, false);
        var tabRow = (StackPanel)activeTab.Content;
        Assert(VectorIconColor((WpfImage)tabRow.Children[0]) == expected,
            $"{context} active tab icon", false);
        AssertBrushColor(((TextBlock)tabRow.Children[1]).Foreground,
            $"{context} active tab label", expected, false);
    }

    private static void CheckHistoryPlaceholderTint()
    {
        var getPlaceholder = typeof(HistoryWindow).GetMethod("GetHistoryPlaceholder",
            BindingFlags.Static | BindingFlags.NonPublic)!;
        var isStale = typeof(HistoryWindow).GetMethod("IsStaleHistoryPlaceholder",
            BindingFlags.Static | BindingFlags.NonPublic)!;
        foreach (var mode in new[] { AppThemeMode.Dark, AppThemeMode.Grayscale, AppThemeMode.Light })
        {
            Theme.SetMode(mode);
            Theme.SetTint(Tints.DefaultId);
            Theme.ApplyTo(Application.Current.Resources);
            var firstImage = (BitmapSource)getPlaceholder.Invoke(null, new object[] { HistoryKind.Image })!;
            var firstVideo = (BitmapSource)getPlaceholder.Invoke(null, new object[] { HistoryKind.Video })!;
            foreach (var tint in Tints.All)
            {
                Theme.SetTint(tint.Id);
                Theme.ApplyTo(Application.Current.Resources);
                var expected = ExpectedTintFace(tint, mode);
                var context = $"{tint.Id}/{mode}";
                var imageSource = (BitmapSource)getPlaceholder.Invoke(null, new object[] { HistoryKind.Image })!;
                var videoSource = (BitmapSource)getPlaceholder.Invoke(null, new object[] { HistoryKind.Video })!;

                using (var image = ToDrawingBitmap(imageSource))
                {
                    var backgroundAtSun = image.GetPixel(20, 82);
                    var sun = image.GetPixel(171, 82);
                    var expectedSun = CompositeOver(expected, 80, backgroundAtSun);
                    AssertNear($"{context} Gallery image placeholder sun follows the accent",
                        sun, expectedSun, 2, false);
                    var top = image.GetPixel(20, 20);
                    var expectedTop = Blend(Theme.BgSecondary, Theme.BgCard, 20.0 / 179.0);
                    AssertNear($"{context} Gallery image placeholder background uses the surface tokens",
                        top, expectedTop, 5, false);
                }
                using (var video = ToDrawingBitmap(videoSource))
                {
                    var corner = video.GetPixel(4, 4);
                    AssertNear($"{context} Gallery video placeholder background uses the surface token",
                        corner, Theme.BgSecondary, 0, false);
                }

                Assert((bool)isStale.Invoke(null, new object?[] { imageSource, HistoryKind.Image })!,
                    $"{context} Gallery recognizes its image placeholder as placeholder artwork", false);
                Assert((bool)isStale.Invoke(null, new object?[] { videoSource, HistoryKind.Video })!,
                    $"{context} Gallery recognizes its video placeholder as placeholder artwork", false);
            }

            var finalImage = (BitmapSource)getPlaceholder.Invoke(null, new object[] { HistoryKind.Image })!;
            Assert(!ReferenceEquals(firstImage, finalImage),
                $"{mode} Gallery regenerates placeholder artwork after a tint change", false);
            Assert((bool)isStale.Invoke(null, new object?[] { firstImage, HistoryKind.Image })!,
                $"{mode} Gallery treats artwork from an earlier tint as stale", false);
            Assert((bool)isStale.Invoke(null, new object?[] { firstVideo, HistoryKind.Video })!,
                $"{mode} Gallery treats video artwork from an earlier tint as stale", false);
        }
    }

    private static void CheckRecordingBarTint(string temp)
    {
        foreach (var mode in new[] { AppThemeMode.Dark, AppThemeMode.Grayscale, AppThemeMode.Light })
        {
            Theme.SetMode(mode);
            Theme.SetTint(Tints.DefaultId);
            Theme.ApplyTo(Application.Current.Resources);

            var mp4 = CreateRecordingBar(temp, RecordingFormat.MP4);
            try
            {
                AwaitCondition(() => mp4.IsLoaded, "The MP4 recording bar did not load", 3000);
                foreach (var tint in Tints.All)
                {
                    Theme.SetTint(tint.Id);
                    Theme.ApplyTo(Application.Current.Resources);
                    Pump();
                    AssertRecordingBarTint(mp4, RecordingFormat.MP4, $"{tint.Id}/{mode} full", mini: false);
                }

                Call(mp4, "SetMiniMode", true);
                Pump();
                foreach (var tint in Tints.All)
                {
                    Theme.SetTint(tint.Id);
                    Theme.ApplyTo(Application.Current.Resources);
                    Pump();
                    AssertRecordingBarTint(mp4, RecordingFormat.MP4, $"{tint.Id}/{mode} mini", mini: true);
                }
            }
            finally
            {
                mp4.Close();
                Pump();
            }

            var gif = CreateRecordingBar(temp, RecordingFormat.GIF);
            try
            {
                AwaitCondition(() => gif.IsLoaded, "The GIF recording bar did not load", 3000);
                foreach (var tint in Tints.All)
                {
                    Theme.SetTint(tint.Id);
                    Theme.ApplyTo(Application.Current.Resources);
                    Pump();
                    AssertRecordingBarTint(gif, RecordingFormat.GIF, $"{tint.Id}/{mode} GIF", mini: false);
                }
            }
            finally
            {
                gif.Close();
                Pump();
            }
        }
    }

    private static RecordingControlBarWindow CreateRecordingBar(string temp, RecordingFormat format)
    {
        var constructor = typeof(RecordingControlBarWindow).GetConstructor(
            BindingFlags.Instance | BindingFlags.NonPublic, binder: null,
            [
                typeof(Drawing.Rectangle), typeof(RecordingFormat), typeof(int), typeof(bool), typeof(string)
            ], modifiers: null)!;
        var extension = format == RecordingFormat.MP4 ? "mp4" : "gif";
        var bar = (RecordingControlBarWindow)constructor.Invoke(
        [
            new Drawing.Rectangle(120, 120, 400, 300), format, 30, false,
            System.IO.Path.Combine(temp, $"recording-tint-{format}.{extension}")
        ]);
        bar.Show();
        Pump();
        return bar;
    }

    private static MediaColor ExpectedRecordingAccent(RecordingFormat format) =>
        format == RecordingFormat.GIF ? ToMediaColor(UiChrome.GifAccentColor) : Theme.Accent;

    private static void AssertRecordingBarTint(RecordingControlBarWindow bar, RecordingFormat format,
        string context, bool mini)
    {
        var accent = ExpectedRecordingAccent(format);
        AssertColor($"{context} recording accent field",
            (MediaColor)Field(bar, "_accent"), accent, false);
        var root = Element<Border>(bar, "Root");
        AssertBrushColor(root.Background, $"{context} recording root surface",
            ToMediaColor(UiChrome.SurfaceTier1), false);
        var outer = Element<Border>(bar, "OuterShell");
        var edge = Element<Border>(bar, "EdgeRing");

        if (mini)
        {
            AssertBrushColor(outer.Background, $"{context} mini recording shell wash",
                MediaColor.FromArgb((byte)(Theme.IsDark ? 48 : 36), accent.R, accent.G, accent.B), false);
            AssertBrushColor(edge.Background, $"{context} mini recording edge ring",
                MediaColor.FromArgb(160, accent.R, accent.G, accent.B), false);
            var shine = Element<System.Windows.Shapes.Rectangle>(bar, "MiniShineRing");
            AssertBrushColor(shine.Stroke, $"{context} mini recording shine stroke",
                MediaColor.FromArgb(150, accent.R, accent.G, accent.B), false);
            return;
        }

        AssertBrushColor(outer.Background, $"{context} recording shell halo",
            MediaColor.FromArgb((byte)(Theme.IsDark ? 18 : 12), accent.R, accent.G, accent.B), false);
        AssertBrushColor(edge.Background, $"{context} recording edge border",
            ToMediaColor(UiChrome.SurfaceBorder), false);

        var badge = Element<Border>(bar, "FormatBadge");
        AssertBrushColor(Element<TextBlock>(bar, "FormatBadgeText").Foreground,
            $"{context} recording format badge label", accent, false);
        AssertBrushColor(badge.Background, $"{context} recording format badge fill",
            MediaColor.FromArgb(40, accent.R, accent.G, accent.B), false);
        AssertBrushColor(badge.BorderBrush, $"{context} recording format badge border",
            MediaColor.FromArgb(90, accent.R, accent.G, accent.B), false);
        var fpsChevron = Element<System.Windows.Shapes.Path>(bar, "FpsChevron");
        AssertBrushColor(fpsChevron.Fill, $"{context} recording FPS chevron", accent, false);

        var previousSendToTrimmer = (bool)Field(bar, "_sendToTrimmer");
        SetField(bar, "_sendToTrimmer", true);
        Call(bar, "UpdateTrimmerButtonIcon");
        var trimmer = Element<Border>(bar, "TrimmerBtn");
        AssertBrushColor(trimmer.BorderBrush, $"{context} active trimmer border", accent, false);
        AssertBrushColor(trimmer.Background, $"{context} active trimmer wash",
            MediaColor.FromArgb(38, accent.R, accent.G, accent.B), false);
        Assert(SourceContainsColor(Element<WpfImage>(bar, "TrimmerIcon").Source, accent),
            $"{context} active trimmer icon follows the accent", false);
        SetField(bar, "_sendToTrimmer", previousSendToTrimmer);
        Call(bar, "UpdateTrimmerButtonIcon");
    }

    private static void CheckRecordingBarLiveTint(string temp)
    {
        Theme.SetMode(AppThemeMode.Dark);
        Theme.SetTint("violet");
        Theme.ApplyTo(Application.Current.Resources);
        var violet = Tints.Resolve("violet").Dark;
        var amber = Tints.Resolve("amber");
        var bar = CreateRecordingBar(temp, RecordingFormat.MP4);
        try
        {
            AwaitCondition(() => bar.IsLoaded, "The live MP4 recording bar did not load", 3000);
            AssertRecordingBarTint(bar, RecordingFormat.MP4, "live recording bar starts violet", mini: false);

            Theme.SetTint("amber");
            Theme.ApplyTo(Application.Current.Resources);
            Pump();
            AssertRecordingBarTint(bar, RecordingFormat.MP4, "recording bar follows a live tint change", mini: false);

            Theme.SetMode(AppThemeMode.Light);
            Theme.ApplyTo(Application.Current.Resources);
            Pump();
            AssertRecordingBarTint(bar, RecordingFormat.MP4, "recording bar follows a live theme change", mini: false);
            Assert(Element<Border>(bar, "ShadowPlate").Effect is System.Windows.Media.Effects.DropShadowEffect
                { Opacity: <= 0.17 }, "recording bar shadow follows the light theme", false);

            Call(bar, "SetMiniMode", true);
            Pump();
            AssertRecordingBarTint(bar, RecordingFormat.MP4, "mini recording bar starts amber on light", mini: true);
            Theme.SetTint("violet");
            Theme.ApplyTo(Application.Current.Resources);
            Pump();
            AssertRecordingBarTint(bar, RecordingFormat.MP4, "mini recording bar follows a live tint change", mini: true);
        }
        finally
        {
            bar.Close();
            Pump();
        }
    }

    private static MediaColor ToMediaColor(DrawingColor color) =>
        MediaColor.FromArgb(color.A, color.R, color.G, color.B);

    private static DrawingColor ToDrawingColor(MediaColor color) =>
        DrawingColor.FromArgb(color.A, color.R, color.G, color.B);

    private static DrawingColor CompositeOver(MediaColor foreground, byte alpha, DrawingColor background)
    {
        double a = alpha / 255.0;
        return DrawingColor.FromArgb(255,
            (int)Math.Round(foreground.R * a + background.R * (1 - a)),
            (int)Math.Round(foreground.G * a + background.G * (1 - a)),
            (int)Math.Round(foreground.B * a + background.B * (1 - a)));
    }

    private static MediaColor Blend(MediaColor from, MediaColor to, double amount) =>
        MediaColor.FromArgb(255,
            (byte)Math.Round(from.R + (to.R - from.R) * amount),
            (byte)Math.Round(from.G + (to.G - from.G) * amount),
            (byte)Math.Round(from.B + (to.B - from.B) * amount));

    private static void AssertNear(string label, DrawingColor actual, DrawingColor expected, int tolerance, bool announce)
    {
        Assert(Math.Abs(actual.A - expected.A) <= tolerance
            && Math.Abs(actual.R - expected.R) <= tolerance
            && Math.Abs(actual.G - expected.G) <= tolerance
            && Math.Abs(actual.B - expected.B) <= tolerance,
            $"{label} (actual {actual}, expected {expected}, tolerance {tolerance})", announce);
    }

    private static void AssertNear(string label, DrawingColor actual, MediaColor expected, int tolerance, bool announce) =>
        AssertNear(label, actual, ToDrawingColor(expected), tolerance, announce);

    private static bool SourceContainsColor(ImageSource? source, MediaColor expected)
    {
        if (source is not BitmapSource bitmap)
            return false;
        BitmapSource converted = bitmap.Format == PixelFormats.Bgra32 || bitmap.Format == PixelFormats.Pbgra32
            ? bitmap
            : new FormatConvertedBitmap(bitmap, PixelFormats.Bgra32, null, 0);
        int stride = converted.PixelWidth * 4;
        var pixels = new byte[stride * converted.PixelHeight];
        converted.CopyPixels(pixels, stride, 0);
        for (int offset = 0; offset < pixels.Length; offset += 4)
        {
            if (pixels[offset + 3] == 255
                && pixels[offset] == expected.B
                && pixels[offset + 1] == expected.G
                && pixels[offset + 2] == expected.R)
                return true;
        }
        return false;
    }

    private static Drawing.Bitmap ToDrawingBitmap(BitmapSource source)
    {
        var converted = source.Format == PixelFormats.Bgra32
            ? source
            : new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0);
        var bitmap = new Drawing.Bitmap(converted.PixelWidth, converted.PixelHeight,
            Drawing.Imaging.PixelFormat.Format32bppArgb);
        var data = bitmap.LockBits(
            new Drawing.Rectangle(0, 0, bitmap.Width, bitmap.Height),
            Drawing.Imaging.ImageLockMode.WriteOnly,
            Drawing.Imaging.PixelFormat.Format32bppArgb);
        try
        {
            converted.CopyPixels(new Int32Rect(0, 0, converted.PixelWidth, converted.PixelHeight),
                data.Scan0, data.Stride * bitmap.Height, data.Stride);
        }
        finally
        {
            bitmap.UnlockBits(data);
        }
        return bitmap;
    }
}
