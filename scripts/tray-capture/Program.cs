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
using CyberSnap.Models;
using CyberSnap.Services;
using CyberSnap.UI;
using DrawingBitmap = System.Drawing.Bitmap;
using DrawingBrushes = System.Drawing.Brushes;
using DrawingColor = System.Drawing.Color;
using DrawingFont = System.Drawing.Font;
using DrawingFontStyle = System.Drawing.FontStyle;
using DrawingGraphics = System.Drawing.Graphics;
using DrawingPen = System.Drawing.Pen;
using DrawingRectangleF = System.Drawing.RectangleF;
using DrawingSolidBrush = System.Drawing.SolidBrush;
using DrawingStringFormat = System.Drawing.StringFormat;

// Capture host for the tray quick-panel gallery composite (SUITE-CAPTURES):
// stages the real TrayContextMenuWindow in three states (expanded, compact
// with capture modes collapsed, and minimal with every section hidden),
// ASSERTS each state really collapses what it should, renders all three and
// composites them side by side over the 1060x680 gallery backdrop. Settings
// are patched in memory only (language, dark theme); nothing on disk is
// modified and the firewall is never touched (this host only borrows the
// tray window).
//
// Usage: CyberSnapTrayCapture <en|es> <outPng>
internal static class Program
{
    private static readonly (string Title, string Subtitle) En = (
        "CyberSnap System Tray Quick Panel",
        "One-click capture modes, screen recording, tools, history gallery, and quick settings");
    private static readonly (string Title, string Subtitle) Es = (
        "Panel rápido en la bandeja de CyberSnap",
        "Modos de captura en un clic, grabación de video, herramientas, historial y ajustes rápidos");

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
        var saved = PatchCachedSettings(lang, compact: false, sections: true);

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

    private static AppSettings PatchCachedSettings(string lang, bool compact, bool sections)
    {
        var cached = (AppSettings)typeof(SettingsService)
            .GetField("s_cachedSettings", BindingFlags.NonPublic | BindingFlags.Static)!
            .GetValue(null)!;
        cached.InterfaceLanguage = lang;
        cached.ThemeMode = AppThemeMode.Dark;
        cached.QuickPanelCompact = compact;
        cached.QuickPanelShowRecording = sections;
        cached.QuickPanelShowTools = sections;
        cached.QuickPanelShowGallery = sections;
        LocalizationService.ApplyCurrentCulture(lang);
        return cached;
    }

    private static int CaptureAll(TrayIcon trayIcon, string lang, string outPng)
    {
        // Re-patch the settings cache before each window: the app startup that
        // pumps in this host reloads settings from disk, replacing the cache.
        void Patch(bool compact, bool sections) => PatchCachedSettings(lang, compact, sections);

        Patch(false, true);
        var expanded = CaptureWindow(trayIcon, expectModesVisible: true, expectSectionsVisible: true);
        Patch(true, true);
        var medium = CaptureWindow(trayIcon, expectModesVisible: false, expectSectionsVisible: true);
        Patch(true, false);
        var minimal = CaptureWindow(trayIcon, expectModesVisible: false, expectSectionsVisible: false);

        using var expandedTrim = Trim(expanded);
        using var mediumTrim = Trim(medium);
        using var minimalTrim = Trim(minimal);
        Console.WriteLine(
            $"expanded {expandedTrim.Width}x{expandedTrim.Height} medium {mediumTrim.Width}x{mediumTrim.Height} minimal {minimalTrim.Width}x{minimalTrim.Height}");
        var (title, subtitle) = lang == "es" ? Es : En;
        const int canvasW = 1060;
        const int canvasH = 680;
        using var canvas = new DrawingBitmap(canvasW, canvasH);
        using (var g = DrawingGraphics.FromImage(canvas))
        {
            g.Clear(DrawingColorTranslatorHtml("#070b13"));
            using (var pen = new DrawingPen(DrawingColor.FromArgb(13, 126, 166, 255), 1))
            {
                for (var x = 0; x <= canvasW; x += 26) g.DrawLine(pen, x, 0, x, canvasH);
                for (var y = 0; y <= canvasH; y += 26) g.DrawLine(pen, 0, y, canvasW, y);
            }
            for (var i = 48; i >= 1; i--)
            {
                var alpha = (int)(10 * (1.0 - i / 49.0));
                using var brush = new DrawingSolidBrush(DrawingColor.FromArgb(alpha, 38, 140, 165));
                var rx = 360 * i / 48f;
                var ry = 250 * i / 48f;
                g.FillEllipse(brush, 700 - rx, 295 - ry, rx * 2, ry * 2);
            }
            var sf = new DrawingStringFormat { Alignment = StringAlignment.Center };
            using (var titleFont = new DrawingFont("Segoe UI", 29, DrawingFontStyle.Bold, GraphicsUnit.Pixel))
            {
                g.DrawString(title, titleFont, DrawingBrushes.White, new DrawingRectangleF(0, 32, canvasW, 44), sf);
            }
            using (var subFont = new DrawingFont("Segoe UI", 14, DrawingFontStyle.Regular, GraphicsUnit.Pixel))
            using (var subBrush = new DrawingSolidBrush(DrawingColorTranslatorHtml("#8fa0b3")))
            {
                g.DrawString(subtitle, subFont, subBrush, new DrawingRectangleF(0, 72, canvasW, 26), sf);
            }
            sf.Dispose();

            var shots = new[] { expandedTrim, mediumTrim, minimalTrim };
            var gap = 24;
            var sizes = shots
                .Select(s =>
                {
                    var sc = Math.Min(545.0 / s.Height, 1.0);
                    return (w: (int)(s.Width * sc), h: (int)(s.Height * sc));
                })
                .ToArray();
            var totalW = sizes.Sum(s => s.w) + gap * (sizes.Length - 1);
            var groupScale = totalW > 1000 ? 1000.0 / totalW : 1.0;
            var cursorX = (canvasW - (int)(totalW * groupScale)) / 2;
            for (var i = 0; i < shots.Length; i++)
            {
                var w = (int)(sizes[i].w * groupScale);
                var h = (int)(sizes[i].h * groupScale);
                g.DrawImage(shots[i], cursorX, 108, w, h);
                cursorX += w + gap;
            }
        }
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outPng))!);
        canvas.Save(outPng, ImageFormat.Png);
        Console.WriteLine($"Captured {outPng}");
        return 0;
    }

    private static DrawingColor DrawingColorTranslatorHtml(string html) =>
        System.Drawing.ColorTranslator.FromHtml(html);

    private static DrawingBitmap CaptureWindow(TrayIcon trayIcon, bool expectModesVisible, bool expectSectionsVisible)
    {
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
        foreach (var blockName in new[] { "RecordingBlock", "ToolsBlock", "GalleryBlock" })
        {
            var block = tray.FindName(blockName) as FrameworkElement
                ?? throw new InvalidOperationException($"ASSERT FAIL: {blockName} not found");
            var expectedVis = expectSectionsVisible ? Visibility.Visible : Visibility.Collapsed;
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
                if (copy.GetPixel(x, y).A == 0) continue;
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
