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
using DrawingBrushes = System.Drawing.Brushes;
using DrawingColor = System.Drawing.Color;
using DrawingFont = System.Drawing.Font;
using DrawingFontStyle = System.Drawing.FontStyle;
using DrawingGraphics = System.Drawing.Graphics;
using DrawingPen = System.Drawing.Pen;
using DrawingRectangleF = System.Drawing.RectangleF;
using DrawingSolidBrush = System.Drawing.SolidBrush;
using DrawingStringFormat = System.Drawing.StringFormat;

// Capture host for the floating capture widget gallery shot (SUITE-CAPTURES):
// stages the real CaptureWidgetWindow expanded with every section visible,
// ASSERTS the expanded layout really shows every section, then composites
// the panel over the 1060x680 gallery backdrop. Settings are patched on an
// in-memory service over a temp copy of the settings file, so nothing on
// disk is modified.
//
// Usage: CyberSnapWidgetCapture <en|es> <outPng>
internal static class Program
{
    private static readonly (string Title, string Subtitle) En = (
        "CyberSnap Floating Capture Widget",
        "Floating edge widget keeping every capture mode, screen recording, tools, Gallery, and Editor one click away");
    private static readonly (string Title, string Subtitle) Es = (
        "Panel flotante de CyberSnap",
        "Panel anclado al borde de pantalla con captura, grabación, herramientas y acceso a galería");

    [STAThread]
    private static int Main(string[] args)
    {
        var lang = args.Length > 0 ? args[0] : "en";
        var outPng = args.Length > 1 ? args[1] : "capture-widget-en.png";

        var culture = lang == "es" ? new CultureInfo("es") : new CultureInfo("en");
        Thread.CurrentThread.CurrentCulture = culture;
        Thread.CurrentThread.CurrentUICulture = culture;
        CultureInfo.DefaultThreadCurrentCulture = culture;
        CultureInfo.DefaultThreadCurrentUICulture = culture;

        // Stage a settings copy in a temp folder so the capture never writes
        // into the user's real profile.
        var tempDir = Path.Combine(Path.GetTempPath(), "cybersnap-widget-capture-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        var settingsPath = Path.Combine(tempDir, "settings.json");
        var realPath = SettingsService.LoadStatic() is not null
            ? ResolveRealSettingsPath()
            : null;
        if (realPath is not null && File.Exists(realPath))
        {
            File.Copy(realPath, settingsPath, overwrite: true);
        }

        var service = new SettingsService(settingsPath);
        service.Load();
        var settings = service.Settings;
        settings.InterfaceLanguage = lang;
        settings.ThemeMode = AppThemeMode.Dark;
        // Fixed tint so the EN and ES pairs render in the same accent.
        settings.AccentTint = "cyan";
        settings.ShowCaptureWidget = true;
        settings.WidgetAlwaysOnTop = true;
        settings.WidgetShowCaptureModes = true;
        settings.WidgetShowRecording = true;
        settings.WidgetShowTools = true;
        settings.WidgetShowGalleryEditor = true;
        settings.WidgetDockEdge = CaptureDockSide.Top;
        settings.WidgetMonitorIndex = WidgetPreferences.FollowActiveMonitor;
        settings.WidgetDockPositionOffset = 0.5;
        settings.WidgetHoverDelayMs = 250;
        settings.DefaultCaptureMode = CaptureMode.Rectangle;
        settings.ShowCaptureWidget = true;
        LocalizationService.ApplyCurrentCulture(lang);

        // The host never runs App.Startup, which is where mode and tint are
        // applied from settings. Apply them here so the pair renders in the
        // signature cyan instead of whatever tint the previous process left.
        // UiScale.Set first, or LoadIcons bakes the previous session's scale
        // into the icon raster sizes.
        UiScale.Set(settings.UiScale);
        Theme.SetMode(settings.ThemeMode);
        Theme.SetTint(Tints.DefaultId);
        Theme.Refresh();
        Console.WriteLine($"theme dark={Theme.IsDark} accent={Theme.Accent}");

        var app = new App();
        app.InitializeComponent();
        app.ShutdownMode = ShutdownMode.OnExplicitShutdown;

        var exitCode = 0;
        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(900) };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            try
            {
                exitCode = CaptureWidget(service, lang, outPng);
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
                app.Shutdown();
                frame.Continue = false;
            }
        };
        timer.Start();

        Dispatcher.PushFrame(frame);
        return exitCode;
    }

    private static string? ResolveRealSettingsPath()
    {
        try
        {
            var method = typeof(SettingsService).GetMethod("ResolveSettingsPath", BindingFlags.NonPublic | BindingFlags.Static);
            return method?.Invoke(null, [null]) as string;
        }
        catch
        {
            return null;
        }
    }

    private static int CaptureWidget(SettingsService service, string lang, string outPng)
    {
        // Something in the window construction restores the stored tint (the
        // real profile's amber). Force the default tint again, after the
        // window exists, so the pair renders in the signature cyan.
        var widget = new CaptureWidgetWindow(service);
        widget.Show();
        PumpFor(800);
        Theme.SetTint(Tints.DefaultId);
        Theme.Refresh();
        widget.RefreshLayout();
        PumpFor(400);
        Console.WriteLine($"before capture accent={Theme.Accent}");

        // The panel starts collapsed (peek). Expand it through the real code
        // path, then wait out the expand animation before asserting.
        typeof(CaptureWidgetWindow)
            .GetMethod("ExpandWidget", BindingFlags.NonPublic | BindingFlags.Instance)!
            .Invoke(widget, null);
        PumpFor(400);

        var expanded = (bool)typeof(CaptureWidgetWindow)
            .GetField("_isExpanded", BindingFlags.NonPublic | BindingFlags.Instance)!
            .GetValue(widget)!;
        if (!expanded)
            throw new InvalidOperationException("ASSERT FAIL: widget did not expand after ExpandWidget()");

        var panel = widget.FindName("MainPanelBorder") as FrameworkElement
            ?? throw new InvalidOperationException("ASSERT FAIL: MainPanelBorder not found");
        if (panel.ActualWidth < 150)
            throw new InvalidOperationException($"ASSERT FAIL: panel width {panel.ActualWidth}, expected expanded panel");
        var grip = widget.FindName("PeekGrip") as FrameworkElement
            ?? throw new InvalidOperationException("ASSERT FAIL: PeekGrip not found");
        if (grip.Visibility != Visibility.Collapsed)
            throw new InvalidOperationException($"ASSERT FAIL: PeekGrip is {grip.Visibility}, expected Collapsed when expanded");

        foreach (var name in new[] { "CaptureModeButtons", "VideoToolButton", "GifToolButton", "ToolsBlock", "GalleryEditorBlock" })
        {
            var block = widget.FindName(name) as FrameworkElement
                ?? throw new InvalidOperationException($"ASSERT FAIL: {name} not found");
            if (block.Visibility != Visibility.Visible)
                throw new InvalidOperationException($"ASSERT FAIL: {name} is {block.Visibility}, expected Visible");
        }

        var dpi = VisualTreeHelper.GetDpi(widget);
        var w = (int)Math.Ceiling(widget.ActualWidth * dpi.DpiScaleX);
        var h = (int)Math.Ceiling(widget.ActualHeight * dpi.DpiScaleY);
        if (w < 150 || h < 200)
            throw new InvalidOperationException($"ASSERT FAIL: widget too small ({w}x{h})");
        var rtb = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(widget);
        widget.Close();

        using var stream = new MemoryStream();
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(rtb));
        encoder.Save(stream);
        stream.Position = 0;
        using var shot = new DrawingBitmap(stream);
        Console.WriteLine($"widget {shot.Width}x{shot.Height}");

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

            var scale = Math.Min(545.0 / shot.Height, 1.0);
            var drawW = (int)(shot.Width * scale);
            var drawH = (int)(shot.Height * scale);
            var cx = (canvasW - drawW) / 2;
            g.DrawImage(shot, cx, 108, drawW, drawH);
        }
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outPng))!);
        canvas.Save(outPng, ImageFormat.Png);
        Console.WriteLine($"Captured {outPng}");
        return 0;
    }

    private static DrawingColor DrawingColorTranslatorHtml(string html) =>
        System.Drawing.ColorTranslator.FromHtml(html);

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
