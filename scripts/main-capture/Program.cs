using System;
using System.Collections;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using CyberSnap;
using CyberSnap.Capture;
using CyberSnap.Models;
using CyberSnap.Services;
using DrawingBitmap = System.Drawing.Bitmap;
using DrawingColor = System.Drawing.Color;
using DrawingPoint = System.Drawing.Point;
using DrawingRectangle = System.Drawing.Rectangle;

// Capture host for the main gallery shot (SUITE-CAPTURES): stages the real
// RegionOverlayForm over the exported gallery backdrop, drags the selection
// with real mouse input, adds the demo annotations through the app's own
// models, renders the overlay and composites it 1:1 back over the same
// backdrop — so the pixels inside the selection are the backdrop's own
// pixels, exactly like a real capture. Settings are patched in memory only
// (language, dark theme); nothing on disk is modified.
//
// Usage: CyberSnapMainCapture <en|es> <backplatePng 1520x920> <outPng>
internal static class Program
{
    private const int CanvasW = 1520;
    private const int CanvasH = 920;
    private const int WorkH = 880;

    [STAThread]
    private static int Main(string[] args)
    {
        var lang = args.Length > 0 ? args[0] : "en";
        var backplatePath = args.Length > 1 ? args[1] : "backplate.png";
        var outPng = args.Length > 2 ? args[2] : "main-en.png";

        var culture = lang == "es" ? new CultureInfo("es") : new CultureInfo("en");
        Thread.CurrentThread.CurrentCulture = culture;
        Thread.CurrentThread.CurrentUICulture = culture;
        CultureInfo.DefaultThreadCurrentCulture = culture;
        CultureInfo.DefaultThreadCurrentUICulture = culture;
        // Teardown races must not mask a finished capture with a dialog crash.
        System.Windows.Forms.Application.SetUnhandledExceptionMode(System.Windows.Forms.UnhandledExceptionMode.CatchException);
        System.Windows.Forms.Application.ThreadException += (_, ex) =>
            Console.Error.WriteLine($"thread exception (ignored): {ex.Exception.Message}");

        // Prime the settings cache, then patch the cached instance itself
        // (LoadStatic hands out clones; the overlay reads the cache).
        _ = SettingsService.LoadStatic()
            ?? throw new InvalidOperationException("settings failed to load");
        PatchCachedSettings(lang);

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
                exitCode = Capture(lang, backplatePath, outPng);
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
                frame.Continue = false;
            }
        };
        timer.Start();

        Dispatcher.PushFrame(frame);
        return exitCode;
    }

    private static void PatchCachedSettings(string lang)
    {
        var cached = (AppSettings)typeof(SettingsService)
            .GetField("s_cachedSettings", BindingFlags.NonPublic | BindingFlags.Static)!
            .GetValue(null)!;
        cached.InterfaceLanguage = lang;
        cached.ThemeMode = AppThemeMode.Dark;
        cached.ShowAnnotationToolbar = true;
        LocalizationService.ApplyCurrentCulture(lang);
    }

    private static int Capture(string lang, string backplatePath, string outPng)
    {
        PatchCachedSettings(lang);

        using var backplate = new DrawingBitmap(backplatePath);
        if (backplate.Width != CanvasW || backplate.Height != CanvasH)
        {
            throw new InvalidOperationException(
                $"ASSERT FAIL: backplate is {backplate.Width}x{backplate.Height}, expected {CanvasW}x{CanvasH}");
        }
        using var workArea = backplate.Clone(
            new DrawingRectangle(0, 0, CanvasW, WorkH),
            System.Drawing.Imaging.PixelFormat.Format32bppArgb);

        var overlay = new RegionOverlayForm(
            workArea,
            new DrawingRectangle(0, 0, CanvasW, WorkH),
            CaptureMode.Rectangle)
        {
            ConfirmRegionBeforeCapture = true,
            UiScale = 1.0,
        };
        overlay.Show();
        PumpFor(700);

        // Real mouse drag creates the selection (215,130)-(1145,690).
        MouseDrag(215, 130, 1145, 690);
        PumpFor(700);

        var confirming = (bool)typeof(RegionOverlayForm)
            .GetField("_isConfirmingSelection", BindingFlags.NonPublic | BindingFlags.Instance)!
            .GetValue(overlay)!;
        var sel = (DrawingRectangle)typeof(RegionOverlayForm)
            .GetField(confirming ? "_confirmRect" : "_selectionRect", BindingFlags.NonPublic | BindingFlags.Instance)!
            .GetValue(overlay)!;
        Console.WriteLine($"selection {sel.X},{sel.Y} {sel.Width}x{sel.Height} confirming={confirming}");
        if (Math.Abs(sel.Width - 930) > 6 || Math.Abs(sel.Height - 560) > 6)
        {
            throw new InvalidOperationException(
                $"ASSERT FAIL: selection is {sel.Width}x{sel.Height}, expected ~930x560");
        }

        var stack = (IList)typeof(RegionOverlayForm)
            .GetField("_undoStack", BindingFlags.NonPublic | BindingFlags.Instance)!
            .GetValue(overlay)!;
        var red = DrawingColor.FromArgb(229, 72, 77);
        var yellow = DrawingColor.FromArgb(255, 197, 61);
        var cyan = DrawingColor.FromArgb(34, 211, 238);
        stack.Add(new ArrowAnnotation(new DrawingPoint(408, 268), new DrawingPoint(612, 288), red, 5f));
        stack.Add(new ArrowAnnotation(new DrawingPoint(996, 268), new DrawingPoint(838, 286), yellow, 5f));
        stack.Add(new StepNumberAnnotation(new DrawingPoint(392, 262), 1, red));
        stack.Add(new StepNumberAnnotation(new DrawingPoint(1012, 262), 2, yellow));
        stack.Add(new RectShapeAnnotation(new DrawingRectangle(465, 375, 450, 200), cyan, 3.5f));
        stack.Add(new RulerAnnotation(new DrawingPoint(520, 548), new DrawingPoint(895, 462)));
        stack.Add(new TextAnnotation(
            new DrawingPoint(560, 238),
            "CyberSnap",
            44f,
            DrawingColor.White,
            Bold: true,
            Italic: false,
            Stroke: false,
            Shadow: true,
            Background: false,
            FontFamily: "Segoe UI",
            Alignment: TextHAlign.Center));
        if (stack.Count != 7)
        {
            throw new InvalidOperationException(
                $"ASSERT FAIL: annotation stack has {stack.Count} items, expected 7");
        }
        overlay.Invalidate();
        PumpFor(300);
        // The borrowed user settings may hide the annotation toolbar; the
        // gallery shot shows it (published framing).
        typeof(RegionOverlayForm)
            .GetField("_showAnnotationToolbar", BindingFlags.NonPublic | BindingFlags.Instance)!
            .SetValue(overlay, true);
        typeof(RegionOverlayForm)
            .GetMethod("CalcToolbar", BindingFlags.NonPublic | BindingFlags.Instance)!
            .Invoke(overlay, null);
        overlay.Invalidate();
        PumpFor(300);

        // The annotation toolbar is a separate layered window rendering into
        // its own surface bitmap; hover its grip to expand it, then composite
        // the surface over the overlay shot at the toolbar window's rect.
        typeof(RegionOverlayForm)
            .GetMethod("PositionToolbarForm", BindingFlags.NonPublic | BindingFlags.Instance)?
            .Invoke(overlay, null);
        PumpFor(300);
        using var shot = new DrawingBitmap(CanvasW, WorkH);
        overlay.DrawToBitmap(shot, new DrawingRectangle(0, 0, CanvasW, WorkH));
        var toolbarForm = typeof(RegionOverlayForm)
            .GetField("_toolbarForm", BindingFlags.NonPublic | BindingFlags.Instance)?
            .GetValue(overlay) as System.Windows.Forms.Form;
        DrawingBitmap? toolbarShot = null;
        var toolbarOffset = new DrawingPoint(0, 0);
        var toolbarScale = 1.0;
        if (toolbarForm != null)
        {
            DrawingBitmap? Surface() => toolbarForm.GetType()
                .GetField("_surface", BindingFlags.NonPublic | BindingFlags.Instance)?
                .GetValue(toolbarForm) as DrawingBitmap;
            var before = Surface();
            if (before != null)
            {
                // Expand through the same snap path the hover trigger uses.
                typeof(RegionOverlayForm)
                    .GetMethod("SetAnnotationToolsExpandTarget", BindingFlags.NonPublic | BindingFlags.Instance)!
                    .Invoke(overlay, new object[] { 1f });
                PumpFor(500);
            }
            var surface = Surface();
            if (surface != null)
            {
                toolbarShot = new DrawingBitmap(surface);
                toolbarOffset = new DrawingPoint(toolbarForm.Bounds.X, toolbarForm.Bounds.Y);
                toolbarScale = surface.Width > 0
                    ? (double)toolbarForm.Bounds.Width / surface.Width
                    : 1.0;
                using var trimmedToolbar = Trim(toolbarShot);
                Console.WriteLine(
                    $"toolbar surface {surface.Width}x{surface.Height} trimmed content {trimmedToolbar.Width}x{trimmedToolbar.Height} scale {toolbarScale:F2}");
                if (trimmedToolbar.Height < 400)
                {
                    throw new InvalidOperationException(
                        $"ASSERT FAIL: annotation toolbar did not expand (trimmed height {trimmedToolbar.Height})");
                }
            }
        }
        try { overlay.Close(); }
        catch (Exception ex) { Console.Error.WriteLine($"cleanup (ignored): {ex.Message}"); }
        if (toolbarShot == null)
        {
            throw new InvalidOperationException("ASSERT FAIL: annotation toolbar surface not found");
        }

        // DrawToBitmap paints in DIP space (the client area at display
        // scale), so the painted region is a scaled copy of the canvas.
        // Scale it back uniformly over the same backplate it was fed: the
        // overlay screenshot and the backplate share source pixels, so the
        // selection edge stays seamless after the uniform scale.
        using var painted = Trim(shot);
        Console.WriteLine($"painted region {painted.Width}x{painted.Height}");
        using var final = new DrawingBitmap(backplatePath);
        using (var g = System.Drawing.Graphics.FromImage(final))
        {
            g.DrawImage(painted, 0, 0, CanvasW, WorkH);
            g.DrawImage(
                toolbarShot,
                toolbarOffset.X,
                toolbarOffset.Y,
                (int)(toolbarShot.Width * toolbarScale),
                (int)(toolbarShot.Height * toolbarScale));
        }
        toolbarShot.Dispose();
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outPng))!);
        final.Save(outPng, ImageFormat.Png);
        Console.WriteLine($"Captured {outPng}");
        try { overlay.Dispose(); }
        catch (Exception ex) { Console.Error.WriteLine($"cleanup (ignored): {ex.Message}"); }
        return 0;
    }

    private static void MouseDrag(int x0, int y0, int x1, int y1)
    {
        Native.SetCursorPos(x0, y0);
        PumpFor(150);
        Native.mouse_event(Native.LEFTDOWN, 0, 0, 0, UIntPtr.Zero);
        for (var i = 1; i <= 12; i++)
        {
            Native.SetCursorPos(
                x0 + (x1 - x0) * i / 12,
                y0 + (y1 - y0) * i / 12);
            PumpFor(40);
        }
        Native.mouse_event(Native.LEFTUP, 0, 0, 0, UIntPtr.Zero);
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
        if (maxX < 0) throw new InvalidOperationException("ASSERT FAIL: captured overlay is fully transparent");
        return copy.Clone(
            new DrawingRectangle(minX, minY, maxX - minX + 1, maxY - minY + 1),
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

    private static class Native
    {
        public const uint LEFTDOWN = 0x0002;
        public const uint LEFTUP = 0x0004;

        [DllImport("user32.dll")]
        public static extern bool SetCursorPos(int x, int y);

        [DllImport("user32.dll")]
        public static extern void mouse_event(uint dwFlags, int dx, int dy, uint dwData, UIntPtr dwExtraInfo);

        [DllImport("user32.dll")]
        public static extern bool GetWindowRect(IntPtr hWnd, out Rect rect);

        [StructLayout(LayoutKind.Sequential)]
        public struct Rect
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }


    }
}
