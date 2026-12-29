using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using CyberSnap;
using CyberSnap.Helpers;
using CyberSnap.Models;
using CyberSnap.Services;
using CyberSnap.UI;
using DrawingBitmap = System.Drawing.Bitmap;
using DrawingColor = System.Drawing.Color;
using DrawingGraphics = System.Drawing.Graphics;

// Capture host for the tray quick-panel gallery composite (SUITE-CAPTURES):
// stages the real TrayContextMenuWindow in three states (expanded, compact
// with capture modes collapsed, and minimal with every section hidden),
// ASSERTS each state really collapses what it should, trims transparent outer
// margins, and composites all three side by side at native pixels with
// symmetric padding on a clean dark slate matte (no baked titles, no grid,
// no synthetic glow). Settings are patched in memory only; nothing on disk is
// modified.
//
// Usage: CyberSnapTrayCapture <en|es> <outPng>
internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        var lang = args.Length > 0 ? args[0] : "en";
        var outPng = args.Length > 1 ? args[1] : "tray-menu-en.png";

        var culture = lang == "es" ? new CultureInfo("es") : new CultureInfo("en");
        Thread.CurrentThread.CurrentCulture = culture;
        Thread.CurrentThread.CurrentUICulture = culture;
        CultureInfo.DefaultThreadCurrentCulture = culture;
        CultureInfo.DefaultThreadCurrentUICulture = culture;

        // Prime the settings cache, then patch the cached instance itself
        // (LoadStatic hands out clones; the tray window reads the cache).
        _ = SettingsService.LoadStatic()
            ?? throw new InvalidOperationException("settings failed to load");
        var saved = PatchCachedSettings(lang, compact: false, showRecording: true, showTools: true, showGallery: true);

        var app = new App();
        app.InitializeComponent();
        app.ShutdownMode = ShutdownMode.OnExplicitShutdown;

        var exitCode = 0;
        var frame = new DispatcherFrame();
        var trayIcon = new TrayIcon(saved);
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(900) };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            try
            {
                exitCode = CaptureAll(trayIcon, lang, outPng);
            }
            catch (InvalidOperationException ex)
            {
                Console.Error.WriteLine(ex.Message);
                exitCode = 2;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine(ex);
                exitCode = 4;
            }
            finally
            {
                trayIcon.Dispose();
                frame.Continue = false;
            }
        };
        timer.Start();

        Dispatcher.PushFrame(frame);
        return exitCode;
    }

    private static AppSettings PatchCachedSettings(string lang, bool compact, bool showRecording, bool showTools, bool showGallery)
    {
        var cached = (AppSettings)typeof(SettingsService)
            .GetField("s_cachedSettings", BindingFlags.NonPublic | BindingFlags.Static)!
            .GetValue(null)!;
        cached.InterfaceLanguage = lang;
        cached.ThemeMode = AppThemeMode.Dark;
        cached.AccentTint = Tints.DefaultId;
        cached.UiScale = 1.0;
        cached.QuickPanelCompact = compact;
        cached.QuickPanelShowRecording = showRecording;
        cached.QuickPanelShowTools = showTools;
        cached.QuickPanelShowGallery = showGallery;
        LocalizationService.ApplyCurrentCulture(lang);
        UiScale.Set(1.0);
        Theme.SetMode(AppThemeMode.Dark);
        Theme.SetTint(Tints.DefaultId);
        Theme.Refresh();
        return cached;
    }

    private static int CaptureAll(TrayIcon trayIcon, string lang, string outPng)
    {
        // Re-patch the settings cache before each window: the app startup that
        // pumps in this host reloads settings from disk, replacing the cache.
        void Patch(bool compact, bool showRecording, bool showTools, bool showGallery)
            => PatchCachedSettings(lang, compact, showRecording, showTools, showGallery);

        // Three visibly distinct height tiers (tallest -> mid -> compact):
        // 1. Expanded: modes + Recording + Tools + Gallery
        // 2. Medium: modes collapsed + Recording + Gallery (Tools hidden)
        // 3. Minimal: modes collapsed + all optional sections hidden
        Patch(false, true, true, true);
        var expanded = CaptureWindow(trayIcon, expectModesVisible: true, expectRecording: true, expectTools: true, expectGallery: true);
        Patch(true, true, false, true);
        var medium = CaptureWindow(trayIcon, expectModesVisible: false, expectRecording: true, expectTools: false, expectGallery: true);
        Patch(true, false, false, false);
        var minimal = CaptureWindow(trayIcon, expectModesVisible: false, expectRecording: false, expectTools: false, expectGallery: false);

        using var expandedTrim = Trim(expanded);
        using var mediumTrim = Trim(medium);
        using var minimalTrim = Trim(minimal);
        Console.WriteLine(
            $"expanded {expandedTrim.Width}x{expandedTrim.Height} medium {mediumTrim.Width}x{mediumTrim.Height} minimal {minimalTrim.Width}x{minimalTrim.Height}");

        if (!(expandedTrim.Height > mediumTrim.Height + 40 && mediumTrim.Height > minimalTrim.Height + 40))
        {
            throw new InvalidOperationException(
                $"ASSERT FAIL: tray panels must show 3 distinct heights (got {expandedTrim.Height}, {mediumTrim.Height}, {minimalTrim.Height})");
        }

        var shots = new[] { expandedTrim, mediumTrim, minimalTrim };
        const int pad = 0;
        const int gap = 28;
        var totalW = shots.Sum(s => s.Width) + gap * (shots.Length - 1);
        var maxH = shots.Max(s => s.Height);
        var canvasW = totalW + pad * 2;
        var canvasH = maxH + pad * 2;

        using var canvas = new DrawingBitmap(canvasW, canvasH, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using (var g = DrawingGraphics.FromImage(canvas))
        {
            g.Clear(DrawingColor.Transparent);
            g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.HighQuality;
            g.CompositingQuality = System.Drawing.Drawing2D.CompositingQuality.HighQuality;

            var cursorX = pad;
            for (var i = 0; i < shots.Length; i++)
            {
                var w = shots[i].Width;
                var h = shots[i].Height;
                var y = maxH - h; // bottom-align all three panels above the taskbar
                if (cursorX < pad || cursorX + w > canvasW - pad || y < 0 || y + h > canvasH - pad)
                    throw new InvalidOperationException($"ASSERT FAIL: tray panel {i} exceeds canvas bounds");
                g.DrawImage(shots[i], cursorX, y, w, h);
                cursorX += w + gap;
            }
        }
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outPng))!);
        canvas.Save(outPng, ImageFormat.Png);
        Console.WriteLine($"Captured {outPng} ({canvasW}x{canvasH})");
        return 0;
    }

    private static DrawingColor DrawingColorTranslatorHtml(string html) =>
        System.Drawing.ColorTranslator.FromHtml(html);

    private static DrawingBitmap CaptureWindow(TrayIcon trayIcon, bool expectModesVisible, bool expectRecording, bool expectTools, bool expectGallery)
    {
        Theme.SetTint(Tints.DefaultId);
        Theme.Refresh();
        var tray = new TrayContextMenuWindow(trayIcon, new System.Drawing.Point(480, 450));
        // The window closes itself on deactivation; this host is not the
        // foreground app, so pre-set the closing guard to keep the staged
        // window alive for layout + render.
        typeof(TrayContextMenuWindow)
            .GetField("_isClosing", BindingFlags.NonPublic | BindingFlags.Instance)!
            .SetValue(tray, true);
        tray.Show();
        PumpFor(800);

        var modes = tray.FindName("CaptureModesPanel") as FrameworkElement
            ?? throw new InvalidOperationException("ASSERT FAIL: CaptureModesPanel not found");
        if (!expectModesVisible && modes.Visibility != Visibility.Collapsed)
        {
            throw new InvalidOperationException(
                $"ASSERT FAIL: CaptureModesPanel is {modes.Visibility}, expected Collapsed when capture modes are hidden");
        }
        if (expectModesVisible && modes.Visibility != Visibility.Visible)
        {
            throw new InvalidOperationException(
                $"ASSERT FAIL: CaptureModesPanel is {modes.Visibility}, expected Visible when capture modes are shown");
        }
        if (!expectModesVisible && modes.ActualWidth >= 10)
        {
            throw new InvalidOperationException(
                $"ASSERT FAIL: CaptureModesPanel width is {modes.ActualWidth}, expected collapsed when capture modes are hidden");
        }
        if (expectModesVisible && modes.ActualWidth < 100)
        {
            throw new InvalidOperationException(
                $"ASSERT FAIL: CaptureModesPanel width is {modes.ActualWidth}, expected visible when capture modes are shown");
        }
        foreach (var (blockName, expectVisible) in new[]
        {
            ("RecordingBlock", expectRecording),
            ("ToolsBlock", expectTools),
            ("GalleryBlock", expectGallery),
        })
        {
            var block = tray.FindName(blockName) as FrameworkElement
                ?? throw new InvalidOperationException($"ASSERT FAIL: {blockName} not found");
            var expectedVis = expectVisible ? Visibility.Visible : Visibility.Collapsed;
            if (block.Visibility != expectedVis)
            {
                throw new InvalidOperationException(
                    $"ASSERT FAIL: {blockName} is {block.Visibility}, expected {expectedVis}");
            }
        }

        var dpi = VisualTreeHelper.GetDpi(tray);
        var w = (int)Math.Ceiling(tray.ActualWidth * dpi.DpiScaleX);
        var h = (int)Math.Ceiling(tray.ActualHeight * dpi.DpiScaleY);
        if (w < 100 || h < 100)
        {
            throw new InvalidOperationException($"ASSERT FAIL: tray window too small ({w}x{h})");
        }
        var rtb = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(tray);
        tray.Close();

        using var stream = new MemoryStream();
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(rtb));
        encoder.Save(stream);
        stream.Position = 0;
        return new DrawingBitmap(stream);
    }

    private static DrawingBitmap Trim(DrawingBitmap source)
    {
        using var stream = new MemoryStream();
        source.Save(stream, ImageFormat.Png);
        stream.Position = 0;
        using var copy = new DrawingBitmap(stream);
        // Trim fully transparent margins by scanning alpha bounds.
        var minX = copy.Width;
        var minY = copy.Height;
        var maxX = -1;
        var maxY = -1;
        for (var y = 0; y < copy.Height; y++)
        {
            for (var x = 0; x < copy.Width; x++)
            {
                if (copy.GetPixel(x, y).A <= 4) continue;
                if (x < minX) minX = x;
                if (x > maxX) maxX = x;
                if (y < minY) minY = y;
                if (y > maxY) maxY = y;
            }
        }
        if (maxX < 0) throw new InvalidOperationException("ASSERT FAIL: captured window is fully transparent");
        return copy.Clone(
            new Rectangle(minX, minY, maxX - minX + 1, maxY - minY + 1),
            System.Drawing.Imaging.PixelFormat.Format32bppArgb);
    }

    private static void PumpFor(int milliseconds)
    {
        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(milliseconds) };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            frame.Continue = false;
        };
        timer.Start();
        Dispatcher.PushFrame(frame);
    }
}
