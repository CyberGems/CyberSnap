using System;
using System.Collections;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;
using CyberSnap.Capture;
using CyberSnap.Helpers;
using CyberSnap.Models;
using CyberSnap.Services;
using CyberSnap.UI;
using DrawingBitmap = System.Drawing.Bitmap;
using DrawingColor = System.Drawing.Color;
using DrawingGraphics = System.Drawing.Graphics;
using DrawingPoint = System.Drawing.Point;
using DrawingRectangle = System.Drawing.Rectangle;

// Capture host for the main gallery shot (SUITE-CAPTURES): stages the real
// RegionOverlayForm over the exported gallery backdrop, enters confirm mode over
// a 980x560 selection, expands the full vertical annotation toolbar, adds centered
// demo annotations through the app's own models, renders the overlay 1:1 over the
// backdrop, and verifies exact pixel continuity across the selection boundary.
// Settings are patched in memory only; nothing on disk is modified.
//
// Usage: CyberSnapMainCapture <en|es> <backplatePng 1520x920> <outPng>
internal static class Program
{
    private const int CanvasW = 1520;
    private const int CanvasH = 920;

    [STAThread]
    private static int Main(string[] args)
    {
        string lang = (args.Length > 0 ? args[0] : "en").Trim().ToLowerInvariant() == "es" ? "es" : "en";
        string backplatePath = args.Length > 1 ? args[1] : "backplate.png";
        string outPng = args.Length > 2 ? args[2] : $"main-{lang}.png";

        var culture = new CultureInfo(lang == "es" ? "es-ES" : "en-US");
        Thread.CurrentThread.CurrentCulture = culture;
        Thread.CurrentThread.CurrentUICulture = culture;
        CultureInfo.DefaultThreadCurrentCulture = culture;
        CultureInfo.DefaultThreadCurrentUICulture = culture;

        _ = SettingsService.LoadStatic() ?? throw new InvalidOperationException("SettingsService.LoadStatic failed.");
        var cachedField = typeof(SettingsService).GetField("s_cachedSettings", BindingFlags.NonPublic | BindingFlags.Static)
            ?? throw new InvalidOperationException("s_cachedSettings field not found.");
        var settings = (AppSettings)cachedField.GetValue(null)!;
        settings.InterfaceLanguage = lang;
        settings.ThemeMode = AppThemeMode.Dark;
        settings.ShowAnnotationToolbar = true;
        settings.ConfirmDoneShowLabel = true;
        settings.ConfirmPillShowLabels = false;
        settings.RememberAnnotationTool = false;

        LocalizationService.ApplyCurrentCulture(lang);
        Theme.SetMode(AppThemeMode.Dark);
        UiChrome.SetUiScale(1.0);

        using var loaded = new DrawingBitmap(backplatePath);
        if (loaded.Width != CanvasW || loaded.Height != CanvasH)
            throw new InvalidOperationException($"ASSERT FAIL: backplate is {loaded.Width}x{loaded.Height}, expected {CanvasW}x{CanvasH}.");

        // Keep source in Format32bppArgb with its raw metadata so the overlay's own
        // pixel-exact bitmap copy guarantees zero DPI-zoom mismatch inside the selection.
        using var source = new DrawingBitmap(CanvasW, CanvasH, PixelFormat.Format32bppArgb);
        source.SetResolution(loaded.HorizontalResolution, loaded.VerticalResolution);
        using (var gSrc = DrawingGraphics.FromImage(source))
        {
            gSrc.CompositingMode = CompositingMode.SourceCopy;
            gSrc.DrawImage(loaded, new DrawingRectangle(0, 0, CanvasW, CanvasH), new DrawingRectangle(0, 0, CanvasW, CanvasH), GraphicsUnit.Pixel);
        }

        using var overlay = new RegionOverlayForm(
            source,
            new DrawingRectangle(0, 0, CanvasW, CanvasH),
            CaptureMode.Rectangle,
            WindowDetectionMode.Off)
        {
            ConfirmRegionBeforeCapture = true,
            UiScale = 1.0,
        };

        _ = overlay.Handle;
        overlay.ClientSize = new System.Drawing.Size(CanvasW, CanvasH);

        var confirmRect = new DrawingRectangle(212, 132, 980, 560);
        InvokeNonPublic(overlay, "EnterConfirmMode", confirmRect, (DrawingPoint?)null);

        SetField(overlay, "_showAnnotationToolbar", true);
        SetField(overlay, "_toolbarAnim", 1f);
        SetField(overlay, "_dockShinePhase", 0f);
        InvokeNonPublic(overlay, "ResetAnnotationToolsExpanded", false);

        var flyoutTools = (ToolDef[])GetField(overlay, "_flyoutTools")!;
        var mainTools = (ToolDef[])GetField(overlay, "_mainBarTools")!;
        var arrowTool = flyoutTools.Concat(mainTools)
            .FirstOrDefault(t => string.Equals(t.Id, "arrow", StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException("Arrow tool not found.");
        InvokeNonPublic(overlay, "SetTool", arrowTool, false);

        InvokeNonPublic(overlay, "CalcToolbar");
        InvokeNonPublic(overlay, "LayoutConfirmChromeRects");
        InvokeNonPublic(overlay, "RefreshConfirmSizeReadoutRect");

        var toolbarRect = (DrawingRectangle)GetField(overlay, "_toolbarRect")!;
        if (toolbarRect.Height < 400)
            throw new InvalidOperationException($"ASSERT FAIL: annotation toolbar is collapsed ({toolbarRect}).");

        const string titleText = "CyberSnap";
        const float titleFontSize = 38f;
        var titleBounds = TextAnnotationPainter.Measure(
            DrawingPoint.Empty, titleText, titleFontSize, "Segoe UI",
            bold: true, italic: false, background: false);

        int textX = (int)Math.Round(confirmRect.Left + (confirmRect.Width - titleBounds.Width) / 2f);
        int textY = confirmRect.Top + 106;
        int textCenterY = (int)Math.Round(textY + titleBounds.Height / 2f);
        int textRight = (int)Math.Round(textX + titleBounds.Width);

        string pillText = lang == "es" ? "Anota, enmarca y mide" : "Annotate, frame & measure";

        const int rectW = 470;
        const int rectH = 214;
        int rectX = confirmRect.Left + (confirmRect.Width - rectW) / 2;
        int rectY = confirmRect.Top + 236;

        var pillBg = DrawingColor.FromArgb(228, 13, 21, 36);
        var red = DrawingColor.FromArgb(229, 72, 77);
        var yellow = DrawingColor.FromArgb(255, 197, 61);
        var cyan = DrawingColor.FromArgb(34, 211, 238);

        var stack = (IList)GetField(overlay, "_undoStack")!;
        stack.Clear();
        stack.Add(new TextAnnotation(
            new DrawingPoint(confirmRect.Left + 24, confirmRect.Top + 20),
            pillText,
            12f,
            pillBg,
            Bold: true,
            Italic: false,
            Stroke: false,
            Shadow: false,
            Background: true,
            FontFamily: "Segoe UI"));
        stack.Add(new ArrowAnnotation(
            new DrawingPoint(textX - 188, textCenterY - 22),
            new DrawingPoint(textX - 18, textCenterY + 2),
            red,
            4.5f));
        stack.Add(new ArrowAnnotation(
            new DrawingPoint(textRight + 188, textCenterY - 22),
            new DrawingPoint(textRight + 18, textCenterY + 2),
            yellow,
            4.5f));
        stack.Add(new StepNumberAnnotation(new DrawingPoint(textX - 210, textCenterY - 24), 1, red));
        stack.Add(new StepNumberAnnotation(new DrawingPoint(textRight + 210, textCenterY - 24), 2, yellow));
        stack.Add(new RectShapeAnnotation(new DrawingRectangle(rectX, rectY, rectW, rectH), cyan, 3f));
        stack.Add(new RulerAnnotation(new DrawingPoint(rectX + 46, rectY + 158), new DrawingPoint(rectX + 426, rectY + 73)));
        stack.Add(new TextAnnotation(
            new DrawingPoint(textX, textY),
            titleText,
            titleFontSize,
            DrawingColor.White,
            Bold: true,
            Italic: false,
            Stroke: false,
            Shadow: true,
            Background: false,
            FontFamily: "Segoe UI"));

        if (stack.Count != 8)
            throw new InvalidOperationException($"ASSERT FAIL: annotation stack has {stack.Count} items, expected 8.");

        SetField(overlay, "_committedAnnotationsDirty", true);

        using var canvas = new DrawingBitmap(CanvasW, CanvasH, PixelFormat.Format32bppArgb);
        canvas.SetResolution(96f, 96f);
        using (var g = DrawingGraphics.FromImage(canvas))
        {
            InvokeNonPublic(overlay, "PaintOverlayFrame", new PaintEventArgs(g, new DrawingRectangle(0, 0, CanvasW, CanvasH)));
            InvokeNonPublic(overlay, "PaintToolbar", g);
        }

        double insideMaxDelta = 0;
        double outsideTotalDelta = 0;
        int samples = 0;
        for (int i = 0; i < 8; i++)
        {
            int xTop = confirmRect.Left + 540 + i * 50;
            insideMaxDelta = Math.Max(insideMaxDelta, CompareInsidePixel(canvas, source, xTop, confirmRect.Top + 24));
            outsideTotalDelta += CompareOutsidePixel(canvas, source, xTop, confirmRect.Top - 10);

            int ySide = confirmRect.Top + 100 + i * 45;
            if (Math.Abs(ySide - (confirmRect.Top + confirmRect.Height / 2)) < 24) continue;
            insideMaxDelta = Math.Max(insideMaxDelta, CompareInsidePixel(canvas, source, confirmRect.Left + 24, ySide));
            outsideTotalDelta += CompareOutsidePixel(canvas, source, confirmRect.Left - 10, ySide);
            samples += 2;
        }
        double outsideAvgDelta = outsideTotalDelta / samples;
        Console.WriteLine($"[{lang}] ToolbarRect={toolbarRect} InsideMaxDelta={insideMaxDelta:F2} OutsideAvgDelta={outsideAvgDelta:F2}");
        if (insideMaxDelta > 0.5 || outsideAvgDelta > 2.5)
            throw new InvalidOperationException($"ASSERT FAIL: wallpaper continuity check failed (insideMax={insideMaxDelta:F2}, outsideAvg={outsideAvgDelta:F2}).");

        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outPng))!);
        canvas.Save(outPng, ImageFormat.Png);
        Console.WriteLine($"Captured {outPng}");
        return 0;
    }

    private static double CompareInsidePixel(DrawingBitmap bmp, DrawingBitmap src, int x, int y)
    {
        DrawingColor a = bmp.GetPixel(x, y);
        DrawingColor b = src.GetPixel(x, y);
        return (Math.Abs(a.R - b.R) + Math.Abs(a.G - b.G) + Math.Abs(a.B - b.B)) / 3.0;
    }

    private static double CompareOutsidePixel(DrawingBitmap bmp, DrawingBitmap src, int x, int y)
    {
        DrawingColor cOut = bmp.GetPixel(x, y);
        DrawingColor s = src.GetPixel(x, y);
        double gray = 0.299 * s.R + 0.587 * s.G + 0.114 * s.B;
        double expected = gray * (255.0 - 105.0) / 255.0;
        double actual = (cOut.R + cOut.G + cOut.B) / 3.0;
        return Math.Abs(actual - expected);
    }

    private static object? GetField(object target, string name) =>
        typeof(RegionOverlayForm)
            .GetField(name, BindingFlags.NonPublic | BindingFlags.Instance)!
            .GetValue(target);

    private static void SetField(object target, string name, object? value) =>
        typeof(RegionOverlayForm)
            .GetField(name, BindingFlags.NonPublic | BindingFlags.Instance)!
            .SetValue(target, value);

    private static void InvokeNonPublic(object target, string name, params object?[] args) =>
        typeof(RegionOverlayForm)
            .GetMethod(name, BindingFlags.NonPublic | BindingFlags.Instance)!
            .Invoke(target, args);
}
