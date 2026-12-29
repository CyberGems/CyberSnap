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

// Capture host for the floating capture widget gallery shot (SUITE-CAPTURES):
// stages the real CaptureWidgetWindow expanded with every section visible,
// ASSERTS the expanded layout really shows every section, trims transparent
// outer padding to the visible panel bounds, and saves the clean real widget
// without baked titles or synthetic poster backdrops. Settings are patched on
// an in-memory service over a temp copy of the settings file, so nothing on
// disk is modified.
//
// Usage: CyberSnapWidgetCapture <en|es> <outPng>
internal static class Program
{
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
        // Force deterministic scale and tint so captures never inherit local profile settings.
        // 1.15 renders crisp native WPF vectors sized clearly along the right edge of 1600x900.
        settings.UiScale = 1.15;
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
        var rtb = new RenderTargetBitmap(w, h, 96 * dpi.DpiScaleX, 96 * dpi.DpiScaleY, PixelFormats.Pbgra32);
        rtb.Render(widget);
        widget.Close();

        using var stream = new MemoryStream();
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(rtb));
        encoder.Save(stream);
        stream.Position = 0;
        using var rawShot = new DrawingBitmap(stream);
        using var trimmed = Trim(rawShot);
        Console.WriteLine($"widget raw={rawShot.Width}x{rawShot.Height} trimmed={trimmed.Width}x{trimmed.Height}");

        if (trimmed.Width < 200 || trimmed.Width > 550 || trimmed.Height < 350 || trimmed.Height > 720)
        {
            throw new InvalidOperationException(
                $"ASSERT FAIL: trimmed widget bounds {trimmed.Width}x{trimmed.Height} outside expected 200..550 x 350..720");
        }
        AssertNotBlank(trimmed);

        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outPng))!);
        trimmed.Save(outPng, ImageFormat.Png);
        Console.WriteLine($"Captured {outPng}");
        return 0;
    }

    private static DrawingBitmap Trim(DrawingBitmap source)
    {
        using var stream = new MemoryStream();
        source.Save(stream, ImageFormat.Png);
        stream.Position = 0;
        using var copy = new DrawingBitmap(stream);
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
        if (maxX < 0)
            throw new InvalidOperationException("ASSERT FAIL: captured widget window is fully transparent");
        return copy.Clone(
            new System.Drawing.Rectangle(minX, minY, maxX - minX + 1, maxY - minY + 1),
            System.Drawing.Imaging.PixelFormat.Format32bppArgb);
    }

    private static void AssertNotBlank(DrawingBitmap bmp)
    {
        var colors = new System.Collections.Generic.HashSet<int>();
        var stepX = Math.Max(1, bmp.Width / 40);
        var stepY = Math.Max(1, bmp.Height / 40);
        for (var y = 0; y < bmp.Height; y += stepY)
        {
            for (var x = 0; x < bmp.Width; x += stepX)
            {
                var c = bmp.GetPixel(x, y);
                colors.Add(((c.R >> 3) << 14) | ((c.G >> 3) << 9) | ((c.B >> 3) << 4) | (c.A >> 4));
                if (colors.Count >= 8) return;
            }
        }
        throw new InvalidOperationException($"ASSERT FAIL: widget capture appears blank ({colors.Count} sampled colors)");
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
