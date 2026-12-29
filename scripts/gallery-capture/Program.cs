using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using CyberSnap;
using CyberSnap.Capture;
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
using DrawingRectangle = System.Drawing.Rectangle;
using DrawingRectangleF = System.Drawing.RectangleF;
using DrawingSolidBrush = System.Drawing.SolidBrush;
using DrawingStringFormat = System.Drawing.StringFormat;

// Unified in-process capture host for CyberSnap gallery views (SUITE-CAPTURES):
//   history | ocr | video-trimmer | video-record | about
//
// Fully isolated via CYBERSNAP_USER_DATA_DIR pointing at a throwaway temp
// directory. Never touches the user's real profile or %APPDATA%.
//
// Usage: CyberSnapGalleryCapture <view> <en|es> <outPng> [optionalBasePng]
internal static class Program
{
    private const string SuiteRoot = @"C:\CyberGems";
    private const string WallpapersDir = @"C:\CyberGems\_Branding\capture-wallpapers";
    private const string FfmpegPath = @"C:\CyberGems\CyberSnap\publish-win64\ffmpeg.exe";

    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Length < 3)
        {
            Console.Error.WriteLine("Usage: CyberSnapGalleryCapture <history|ocr|video-trimmer|video-record|about|settings|achievements> <en|es> <outPng> [basePng]");
            return 1;
        }

        var view = args[0].Trim().ToLowerInvariant();
        var lang = args[1].Trim().ToLowerInvariant() == "es" ? "es" : "en";
        var outPng = Path.GetFullPath(args[2]);
        var basePng = args.Length > 3 && !string.IsNullOrWhiteSpace(args[3]) ? Path.GetFullPath(args[3]) : null;

        // Isolate profile BEFORE any CyberSnap type runs static init.
        var tempProfile = Path.Combine(Path.GetTempPath(), "cybersnap-gallery-capture-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempProfile);
        Environment.SetEnvironmentVariable("CYBERSNAP_USER_DATA_DIR", tempProfile);

        var culture = new CultureInfo(lang == "es" ? "es-ES" : "en-US");
        Thread.CurrentThread.CurrentCulture = culture;
        Thread.CurrentThread.CurrentUICulture = culture;
        CultureInfo.DefaultThreadCurrentCulture = culture;
        CultureInfo.DefaultThreadCurrentUICulture = culture;

        var capturesDir = Path.Combine(tempProfile, "captures");
        Directory.CreateDirectory(capturesDir);
        var settingsPath = Path.Combine(tempProfile, "settings.json");
        // Seed an empty JSON file so SettingsService.Load() does NOT trigger
        // TryMigrateLegacyPortableSettings() and copy the user's real settings.
        File.WriteAllText(settingsPath, "{}");

        var settingsService = new SettingsService(settingsPath);
        settingsService.Load();
        var settings = settingsService.Settings;
        settings.InterfaceLanguage = lang;
        settings.ThemeMode = AppThemeMode.Dark;
        settings.AccentTint = Tints.DefaultId;
        settings.UiScale = 1.0;
        settings.SaveDirectory = capturesDir;
        settings.HistoryCategoryFilter = 0;
        settings.OcrTranslationPanelExpanded = false;
        settingsService.Save();
        settingsService.FlushPendingWrites();

        UiScale.Set(1.0);
        Theme.SetMode(AppThemeMode.Dark);
        Theme.SetTint(Tints.DefaultId);
        Theme.Refresh();
        LocalizationService.ApplyCurrentCulture(lang);

        var app = new App();
        app.InitializeComponent();
        app.ShutdownMode = ShutdownMode.OnExplicitShutdown;

        var exitCode = 0;
        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            try
            {
                // Re-apply deterministic theme/tint/scale after App init.
                UiScale.Set(1.0);
                Theme.SetMode(AppThemeMode.Dark);
                Theme.SetTint(Tints.DefaultId);
                Theme.Refresh();
                LocalizationService.ApplyCurrentCulture(lang);

                exitCode = view switch
                {
                    "history" => CaptureHistory(settingsService, capturesDir, tempProfile, lang, outPng),
                    "ocr" => CaptureOcr(settingsService, lang, outPng),
                    "video-trimmer" => CaptureVideoTrimmer(settingsService, capturesDir, lang, outPng),
                    "video-record" => CaptureVideoRecord(capturesDir, lang, outPng, basePng),
                    "about" => CaptureAbout(settingsService, lang, outPng),
                    "settings" => CaptureSettings(settingsService, lang, outPng),
                    "achievements" => CaptureAchievements(settingsService, lang, outPng),
                    _ => throw new InvalidOperationException($"Unknown view: {view}")
                };
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine(ex);
                exitCode = 2;
            }
            finally
            {
                try
                {
                    if (Directory.Exists(tempProfile))
                        Directory.Delete(tempProfile, recursive: true);
                }
                catch { /* temp cleanup best effort */ }
                Environment.Exit(exitCode);
            }
        };
        timer.Start();
        Dispatcher.PushFrame(frame);
        return exitCode;
    }

    // ─────────────────────────────────────────────────────────────────────────
    // HISTORY / GALLERY
    // ─────────────────────────────────────────────────────────────────────────
    private static int CaptureHistory(SettingsService settingsService, string capturesDir, string tempProfile, string lang, string outPng)
    {
        var historyService = new HistoryService();
        historyService.Load();

        var searchIndex = new ImageSearchIndexService();
        searchIndex.Load();

        var bannerSrc = Path.Combine(SuiteRoot, "_Website", "dist", "banners", "cybersnap.png");
        var ogSrc = Path.Combine(SuiteRoot, "_Website", "dist", "og", "cybersnap.png");
        var samples = lang == "es"
            ? new (string Src, string Name, string Ocr)[]
            {
                (Path.Combine(WallpapersDir, "wave-cobalt.png"), "Ondas-Cobalto-Concepto.png", "CyberGems estudio ondas cobalto"),
                (Path.Combine(WallpapersDir, "landscape-aurora.png"), "Aurora-Nordica-Fondo.png", "Aurora boreal fiordo nórdico"),
                (Path.Combine(WallpapersDir, "landscape-coast.png"), "Horizonte-Costero.png", "Horizonte costero turquesa"),
                (Path.Combine(WallpapersDir, "wave-bloom.png"), "Paleta-Bloom-UI.png", "Paleta de color azul cian"),
                (Path.Combine(WallpapersDir, "landscape-dusk.png"), "Atardecer-Alpino.png", "Valle alpino atardecer sereno"),
                (Path.Combine(WallpapersDir, "wave-ribbon.png"), "Cinta-Cristal-UI.png", "Diseño minimalista vidrio esmerilado"),
                (bannerSrc, "CyberGems-Portada.png", "CyberSnap captura anota graba"),
                (ogSrc, "CyberSnap-Ficha-Previa.png", "CyberGems suite de escritorio"),
            }
            : new (string Src, string Name, string Ocr)[]
            {
                (Path.Combine(WallpapersDir, "wave-cobalt.png"), "Cobalt-Wave-Concept.png", "CyberGems studio cobalt wave design"),
                (Path.Combine(WallpapersDir, "landscape-aurora.png"), "Nordic-Aurora-Wallpaper.png", "Nordic fjord twilight aurora"),
                (Path.Combine(WallpapersDir, "landscape-coast.png"), "Coastal-Horizon-Study.png", "Calm turquoise coastal horizon"),
                (Path.Combine(WallpapersDir, "wave-bloom.png"), "Bloom-UI-Palette.png", "Cerulean cyan studio palette"),
                (Path.Combine(WallpapersDir, "landscape-dusk.png"), "Alpine-Dusk-Preview.png", "Alpine valley blue-hour dusk"),
                (Path.Combine(WallpapersDir, "wave-ribbon.png"), "Frosted-Ribbon-Mock.png", "Minimal frosted glass ribbon"),
                (bannerSrc, "CyberGems-Banner.png", "CyberSnap capture annotate record"),
                (ogSrc, "CyberSnap-Card-Preview.png", "CyberGems desktop suite"),
            };

        var now = DateTime.Now;
        var indexedPaths = new List<(string Path, string Ocr, long Size, long Ticks)>();

        for (var i = 0; i < samples.Length; i++)
        {
            var s = samples[i];
            if (!File.Exists(s.Src)) continue;
            var dstPath = Path.Combine(capturesDir, s.Name);
            ResizeToPng(s.Src, dstPath, 960, 540);
            var fi = new FileInfo(dstPath);
            var entry = historyService.TrackExistingCapture(dstPath, 960, 540, HistoryKind.Image);
            entry.CapturedAt = now.AddMinutes(-(i * 6 + 4));
            indexedPaths.Add((dstPath, s.Ocr, fi.Length, fi.LastWriteTimeUtc.Ticks));
        }

        // Add one crisp real CyberGems sample video.
        var videosDir = Path.Combine(capturesDir, "Videos");
        Directory.CreateDirectory(videosDir);
        var mp4Name = lang == "es" ? "CyberGems-Muestra.mp4" : "CyberGems-Showcase.mp4";
        var mp4Path = Path.Combine(videosDir, mp4Name);
        GenerateSampleMp4(mp4Path, durationSec: 6);
        var vidEntry = historyService.SaveVideoEntry(mp4Path);
        vidEntry.CapturedAt = now.AddMinutes(-18);

        // Save clean OCR, Color, and Code entries (ZERO Orion, ZERO version strings).
        var ocr1 = lang == "es"
            ? "CyberGems Studio\nEspacio de trabajo local listo.\nPerfiles de exportación verificados."
            : "CyberGems Studio\nLocal workspace ready.\nExport presets verified.";
        var ocr2 = lang == "es"
            ? "Nota de diseño: usa contraste equilibrado\ny márgenes amplios en las capturas."
            : "Design note: keep balanced contrast\nand generous margins in screenshots.";
        historyService.SaveOcrEntry(ocr1);
        historyService.SaveOcrEntry(ocr2);

        historyService.SaveColorEntry("#00F2FF");
        historyService.SaveColorEntry("#7A5CFF");
        historyService.SaveColorEntry("#10B981");
        historyService.SaveCodeEntry("https://cybergems.org", "QR Code");
        historyService.FlushPendingWrites();

        // Guard against any real-profile leakage.
        Console.WriteLine($"history isolated entries={historyService.Entries.Count} saveDir={settingsService.Settings.SaveDirectory}");
        if (historyService.Entries.Count > 25)
            throw new InvalidOperationException($"ASSERT FAIL: expected isolated sample entries (<=25), got {historyService.Entries.Count}");

        // Pre-populate ImageSearchIndexService records so ZERO "Index N remaining" badge appears.
        var recordsField = typeof(ImageSearchIndexService)
            .GetField("_records", BindingFlags.NonPublic | BindingFlags.Instance)
            ?? throw new InvalidOperationException("ASSERT FAIL: ImageSearchIndexService._records not found");
        var records = (Dictionary<string, ImageSearchIndexRecord>)recordsField.GetValue(searchIndex)!;
        var ocrTag = lang == "es" ? "es-ES" : "en-US";
        foreach (var item in indexedPaths)
        {
            records[item.Path] = new ImageSearchIndexRecord
            {
                FilePath = item.Path,
                FileLengthBytes = item.Size,
                LastWriteTimeUtcTicks = item.Ticks,
                OcrLanguageTag = ocrTag,
                OcrEngineId = "win-ocr",
                OcrCompleted = true,
                OcrState = ImageSearchOcrState.Indexed,
                OcrText = item.Ocr,
                IndexedAt = now,
            };
        }

        // Also ensure video thumbnail exists so the card displays a vivid image immediately.
        Directory.CreateDirectory(HistoryService.ThumbnailDir);
        var thumbPath = Path.Combine(HistoryService.ThumbnailDir, Path.GetFileNameWithoutExtension(mp4Path) + ".jpg");
        if (!File.Exists(thumbPath))
        {
            ExtractVideoThumb(mp4Path, thumbPath);
        }

        var win = new HistoryWindow(settingsService, historyService, searchIndex)
        {
            Width = 1120,
            Height = 760,
            WindowStartupLocation = WindowStartupLocation.Manual,
            Left = 80,
            Top = 40,
        };
        win.Show();
        win.Opacity = 1;
        PumpFor(2600);

        // Explicitly suppress any idle reindex button if pending check fires on background timer.
        if (win.FindName("ReindexAllBtn") is System.Windows.Controls.Button reindexBtn)
        {
            var pendingText = reindexBtn.Content?.ToString() ?? "";
            Console.WriteLine($"history ReindexAllBtn vis={reindexBtn.Visibility} text='{pendingText}'");
            if (pendingText.Contains("remaining", StringComparison.OrdinalIgnoreCase) ||
                pendingText.Contains("restante", StringComparison.OrdinalIgnoreCase))
            {
                reindexBtn.Visibility = Visibility.Collapsed;
            }
        }
        if (win.FindName("ReindexAllProgressPanel") is FrameworkElement progressPanel)
        {
            progressPanel.Visibility = Visibility.Collapsed;
        }
        PumpFor(800);

        // Verify window rendered non-blank content.
        var shot = RenderWindowTrimmed(win, forceW: 1120, forceH: 760);
        win.Close();
        SaveVerified(shot, outPng, minW: 900, minH: 560);
        return 0;
    }

    // ─────────────────────────────────────────────────────────────────────────
    // OCR / TRANSLATION
    // ─────────────────────────────────────────────────────────────────────────
    private static int CaptureOcr(SettingsService settingsService, string lang, string outPng)
    {
        var enText =
            "CYBERGEMS STUDIO · CAPTURE WORKFLOW\n" +
            "Local OCR engine: Active\n" +
            "Color profile: sRGB IEC61966\n" +
            "Export target: Lossless WebP\n" +
            "Status: Ready for review.";
        var esText =
            "CYBERGEMS STUDIO · FLUJO DE CAPTURA\n" +
            "Motor OCR local: Activo\n" +
            "Perfil de color: sRGB IEC61966\n" +
            "Destino de exportación: WebP sin pérdida\n" +
            "Estado: Listo para revisión.";

        var srcText = lang == "es" ? esText : enText;
        var dstText = lang == "es" ? enText : esText;

        var previewBmp = DrawOcrSampleCard(srcText);
        var previewSource = ToBitmapSource(previewBmp);
        previewBmp.Dispose();

        settingsService.Settings.OcrTranslationPanelExpanded = false;
        var win = new OcrResultWindow(srcText, settingsService, previewSource, alreadyCopiedText: null)
        {
            Width = 880,
            Height = 480,
            WindowStartupLocation = WindowStartupLocation.Manual,
            Left = 80,
            Top = 40,
        };
        win.Show();
        PumpFor(700);

        // Keep translation panel collapsed for a clean, compact OCR capture.
        if (win.FindName("TranslationPanel") is FrameworkElement tPanel && tPanel.Visibility != Visibility.Collapsed)
            throw new InvalidOperationException("ASSERT FAIL: TranslationPanel should be Collapsed before capture");
        if (win.FindName("TranslatedSection") is FrameworkElement tSection && tSection.Visibility != Visibility.Collapsed)
            throw new InvalidOperationException("ASSERT FAIL: TranslatedSection should be Collapsed before capture");

        System.Windows.Input.Keyboard.ClearFocus();
        PumpFor(400);
        var shot = RenderWindowTrimmed(win, forceW: 880, forceH: 480);
        win.Close();
        SaveVerified(shot, outPng, minW: 760, minH: 420);
        return 0;
    }

    private static void SelectComboLanguage(System.Windows.Controls.ComboBox? combo, string code)
    {
        if (combo is null) return;
        foreach (var item in combo.Items)
        {
            if (item is ComboBoxItem cbi)
            {
                var tag = cbi.Tag?.ToString() ?? "";
                var content = cbi.Content?.ToString() ?? "";
                if (tag.Equals(code, StringComparison.OrdinalIgnoreCase) ||
                    (code == "es" && (content.Contains("Spanish", StringComparison.OrdinalIgnoreCase) || content.Contains("Español", StringComparison.OrdinalIgnoreCase))) ||
                    (code == "en" && (content.Contains("English", StringComparison.OrdinalIgnoreCase) || content.Contains("Inglés", StringComparison.OrdinalIgnoreCase))))
                {
                    combo.SelectedItem = cbi;
                    return;
                }
            }
        }
    }

    private static DrawingBitmap DrawOcrSampleCard(string text)
    {
        const int w = 520;
        const int h = 300;
        var bmp = new DrawingBitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using var g = DrawingGraphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

        using (var bg = new System.Drawing.Drawing2D.LinearGradientBrush(new DrawingRectangle(0, 0, w, h),
            ColorTranslator.FromHtml("#0d1526"), ColorTranslator.FromHtml("#142238"), 135f))
        {
            g.FillRectangle(bg, 0, 0, w, h);
        }
        using (var border = new DrawingPen(ColorTranslator.FromHtml("#1f4e5f"), 2))
        {
            g.DrawRectangle(border, 12, 12, w - 24, h - 24);
        }

        var lines = text.Split('\n');
        using var titleFont = new DrawingFont("Segoe UI", 16, DrawingFontStyle.Bold, GraphicsUnit.Pixel);
        using var bodyFont = new DrawingFont("Consolas", 14.5f, DrawingFontStyle.Regular, GraphicsUnit.Pixel);
        using var cyanBrush = new DrawingSolidBrush(ColorTranslator.FromHtml("#22d3ee"));
        using var greenBrush = new DrawingSolidBrush(ColorTranslator.FromHtml("#6ee7b7"));
        using var textBrush = new DrawingSolidBrush(ColorTranslator.FromHtml("#e2e8f0"));

        float y = 44;
        for (var i = 0; i < lines.Length; i++)
        {
            var font = i == 0 ? titleFont : bodyFont;
            var brush = i == 0 ? cyanBrush : (i == 1 ? greenBrush : textBrush);
            g.DrawString(lines[i], font, brush, new DrawingRectangleF(32, y, w - 64, 34));
            y += i == 0 ? 48 : 38;
        }
        return bmp;
    }

    // ─────────────────────────────────────────────────────────────────────────
    // VIDEO TRIMMER
    // ─────────────────────────────────────────────────────────────────────────
    private static int CaptureVideoTrimmer(SettingsService settingsService, string capturesDir, string lang, string outPng)
    {
        var mp4Name = lang == "es" ? "CyberGems-Muestra.mp4" : "CyberGems-Showcase.mp4";
        var mp4Path = Path.Combine(capturesDir, mp4Name);
        GenerateSampleMp4(mp4Path, durationSec: 8);

        var posterPath = Path.Combine(capturesDir, "poster.png");
        ExtractVideoThumb(mp4Path, posterPath);
        using var posterBmp = File.Exists(posterPath) ? new DrawingBitmap(posterPath) : null;

        var win = new VideoTrimmerWindow(mp4Path, settingsService, posterFrame: posterBmp, ephemeral: true)
        {
            Width = 1080,
            Height = 720,
            WindowStartupLocation = WindowStartupLocation.Manual,
            Left = 60,
            Top = 40,
        };
        win.Show();

        // Wait until duration, filmstrip thumbnails, and audio waveform finish loading.
        var durField = typeof(VideoTrimmerWindow).GetField("_videoDurationSeconds", BindingFlags.NonPublic | BindingFlags.Instance);
        var startField = typeof(VideoTrimmerWindow).GetField("_startTimeSeconds", BindingFlags.NonPublic | BindingFlags.Instance);
        var endField = typeof(VideoTrimmerWindow).GetField("_endTimeSeconds", BindingFlags.NonPublic | BindingFlags.Instance);
        var sw = Stopwatch.StartNew();
        while (sw.ElapsedMilliseconds < 12000)
        {
            PumpFor(300);
            var dur = durField is not null ? (double)durField.GetValue(win)! : 0;
            if (dur > 1.0 && sw.ElapsedMilliseconds >= 2600)
                break;
        }

        var loadedDur = durField is not null ? (double)durField.GetValue(win)! : 8.0;
        Console.WriteLine($"trimmer loaded duration={loadedDur:F2}s elapsed={sw.ElapsedMilliseconds}ms");
        if (loadedDur > 3.0)
        {
            startField?.SetValue(win, 1.2);
            endField?.SetValue(win, Math.Min(6.4, loadedDur - 0.8));
            if (win.FindName("SetStartBtn") is System.Windows.Controls.Primitives.ToggleButton setStartBtn)
                setStartBtn.IsChecked = true;
            if (win.FindName("SetEndBtn") is System.Windows.Controls.Primitives.ToggleButton setEndBtn)
                setEndBtn.IsChecked = true;
            var flags = BindingFlags.NonPublic | BindingFlags.Instance;
            typeof(VideoTrimmerWindow).GetMethod("UpdateRangeBarDisplay", flags)?.Invoke(win, null);
            typeof(VideoTrimmerWindow).GetMethod("UpdateWaveformSelection", flags)?.Invoke(win, null);
            typeof(VideoTrimmerWindow).GetMethod("UpdateMarkerLabels", flags)?.Invoke(win, null);
            typeof(VideoTrimmerWindow).GetMethod("UpdateTimeStatus", flags)?.Invoke(win, null);
            typeof(VideoTrimmerWindow).GetMethod("EvaluateCropState", flags)?.Invoke(win, null);
        }
        PumpFor(1200);

        if (win.FindName("TrimBtn") is not System.Windows.Controls.Button trimBtn || !trimBtn.IsEnabled)
            throw new InvalidOperationException("ASSERT FAIL: TrimBtn is missing or disabled before capture");
        if (win.FindName("ResetBtn") is not System.Windows.Controls.Button resetBtn || !resetBtn.IsEnabled)
            throw new InvalidOperationException("ASSERT FAIL: ResetBtn is missing or disabled before capture");
        if (win.FindName("TrimBtnHost") is not FrameworkElement trimHost || trimHost.Opacity < 0.9)
            throw new InvalidOperationException($"ASSERT FAIL: TrimBtnHost opacity too low ({(win.FindName("TrimBtnHost") as FrameworkElement)?.Opacity ?? -1}) before capture");

        var shot = RenderWindowTrimmed(win, forceW: 1080, forceH: 720);
        SaveVerified(shot, outPng, minW: 900, minH: 560);
        // Skip win.Close() here because disposing the active MP4 decoder on a host
        // without App.OnStartup can block; Environment.Exit releases everything immediately.
        return 0;
    }

    // ─────────────────────────────────────────────────────────────────────────
    // VIDEO RECORDING (real RecordingControlBarWindow over desktop scene)
    // ─────────────────────────────────────────────────────────────────────────
    private static int CaptureVideoRecord(string capturesDir, string lang, string outPng, string? basePng)
    {
        const int canvasW = 1600;
        const int canvasH = 900;
        var region = new DrawingRectangle(250, 95, 1100, 615);
        var dummyOut = Path.Combine(capturesDir, "recording.mp4");
        // Seed a realistic ~2.4 MB file so the real WPF storage meter displays active output size instead of 0 B.
        File.WriteAllBytes(dummyOut, new byte[2_450_000]);

        // Construct the real WPF RecordingControlBarWindow via non-public constructor.
        var ctor = typeof(RecordingControlBarWindow).GetConstructor(
            BindingFlags.NonPublic | BindingFlags.Instance,
            null,
            new[] { typeof(DrawingRectangle), typeof(RecordingFormat), typeof(int), typeof(bool), typeof(string) },
            null) ?? throw new InvalidOperationException("ASSERT FAIL: RecordingControlBarWindow ctor not found");

        var bar = (RecordingControlBarWindow)ctor.Invoke(new object[] { region, RecordingFormat.MP4, 60, true, dummyOut });
        bar.Opacity = 1;
        bar.Left = 200;
        bar.Top = 60;
        bar.Show();
        bar.TransitionToRecording();
        bar.SetElapsed(TimeSpan.FromSeconds(18));
        bar.RefreshLocalization();
        PumpFor(900);

        using var barShot = RenderWindowTrimmed(bar);
        bar.CloseSafely();
        Console.WriteLine($"recording bar trimmed={barShot.Width}x{barShot.Height}");

        var bgSource = basePng is not null && File.Exists(basePng)
            ? basePng
            : Path.Combine(WallpapersDir, "wave-bloom.png");

        var drawFrameMethod = typeof(RecordingForm).GetMethod(
            "DrawRecordingFrame",
            BindingFlags.NonPublic | BindingFlags.Static)
            ?? throw new InvalidOperationException("ASSERT FAIL: RecordingForm.DrawRecordingFrame not found");

        using var canvas = new DrawingBitmap(canvasW, canvasH, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using (var g = DrawingGraphics.FromImage(canvas))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

            using (var bg = new DrawingBitmap(bgSource))
            {
                g.DrawImage(bg, new DrawingRectangle(0, 0, canvasW, canvasH));
            }

            // Draw CyberSnap's authentic recording frame (no dim veil during active recording).
            var stopColor = Theme.RecordingStop;
            var frameAccent = DrawingColor.FromArgb(stopColor.A, stopColor.R, stopColor.G, stopColor.B);
            drawFrameMethod.Invoke(null, new object?[] { g, region, frameAccent, null });

            // Tuck the real RecordingControlBarWindow neatly below the bottom-right corner of the frame.
            var barX = region.Right - barShot.Width;
            var barY = Math.Min(canvasH - barShot.Height - 20, region.Bottom + 18);
            g.DrawImage(barShot, barX, barY, barShot.Width, barShot.Height);
        }

        SaveVerified(canvas, outPng, minW: 1600, minH: 900);
        return 0;
    }

    // ─────────────────────────────────────────────────────────────────────────
    // ABOUT
    // ─────────────────────────────────────────────────────────────────────────
    private static int CaptureAbout(SettingsService settingsService, string lang, string outPng)
    {
        var win = new AboutWindow(settingsService)
        {
            WindowStartupLocation = WindowStartupLocation.Manual,
            Left = 100,
            Top = 80,
        };
        var curVer = UpdateService.GetCurrentVersion();
        var upToDate = new UpdateCheckResult(curVer, curVer, UpdateService.GetCurrentVersionLabel(), "https://github.com/CyberGems/CyberSnap/releases/latest", null, null, null);
        win.Show();
        win.ApplyThemeColors();
        win.RefreshLocalization();
        typeof(AboutWindow)
            .GetMethod("ApplyUpdateCheckResult", BindingFlags.NonPublic | BindingFlags.Instance)
            ?.Invoke(win, new object?[] { upToDate });
        PumpFor(900);

        var shot = RenderWindowTrimmed(win);
        win.Close();
        SaveVerified(shot, outPng, minW: 500, minH: 300);
        return 0;
    }

    // ─────────────────────────────────────────────────────────────────────────
    // SETTINGS (compact natural width so labels and controls sit close)
    // ─────────────────────────────────────────────────────────────────────────
    private static int CaptureSettings(SettingsService settingsService, string lang, string outPng)
    {
        var historyService = new HistoryService();
        historyService.Load();
        var searchIndex = new ImageSearchIndexService();
        searchIndex.Load();

        var win = new SettingsWindow(settingsService, historyService, searchIndex)
        {
            Width = 960,
            Height = 740,
            WindowStartupLocation = WindowStartupLocation.Manual,
            Left = 80,
            Top = 40,
        };
        win.Show();
        win.Opacity = 1.0;
        PumpFor(900);
        win.Opacity = 1.0;
        var shot = RenderWindowTrimmed(win, forceW: 960, forceH: 740);
        win.Close();
        SaveVerified(shot, outPng, minW: 800, minH: 600);
        return 0;
    }

    // ─────────────────────────────────────────────────────────────────────────
    // ACHIEVEMENTS (natural 780x700 width + lively active progress, Opacity=1)
    // ─────────────────────────────────────────────────────────────────────────
    private static int CaptureAchievements(SettingsService settingsService, string lang, string outPng)
    {
        var historyService = new HistoryService();
        historyService.Load();

        var p = settingsService.Settings;
        p.AchievementsStartedOn = new DateOnly(2026, 2, 14);
        p.AchievementHistoryInitialized = true;
        p.CelebrationCaptureCount = 2640;
        p.LastSeenMilestone = 2000;
        p.CurrentStreak = 18;
        p.LongestStreak = 42;
        p.ScreenshotCount = 1780;
        p.RecordingCount = 245;
        p.OcrCount = 310;
        p.ColorPickCount = 165;
        p.ScanCount = 85;
        p.ScrollCaptureCount = 55;
        p.HasFirstOcr = true; p.FirstOcrAt = "2026-02-14";
        p.HasFirstRecording = true; p.FirstRecordingAt = "2026-02-16";
        p.HasFirstScrollingCapture = true; p.FirstScrollCaptureAt = "2026-02-19";
        p.HasFirstColorPicker = true; p.FirstColorPickerAt = "2026-02-20";
        p.HasFirstScan = true; p.FirstScanAt = "2026-02-24";
        p.HasFirstRuler = true; p.FirstRulerAt = "2026-02-27";
        p.HasFirstEditor = true; p.FirstEditorAt = "2026-03-02";
        settingsService.Save();
        settingsService.FlushPendingWrites();

        var win = new AchievementsWindow(settingsService, historyService)
        {
            Width = 780,
            Height = 700,
            WindowStartupLocation = WindowStartupLocation.Manual,
            Left = 100,
            Top = 60,
        };
        win.Show();
        win.Opacity = 1.0;
        win.ApplyThemeColors();
        win.RefreshLocalization();
        win.RefreshAchievementContent(revealRail: false);
        PumpFor(900);
        win.Opacity = 1.0;

        var shot = RenderWindowTrimmed(win, forceW: 780, forceH: 700);
        win.Close();
        SaveVerified(shot, outPng, minW: 600, minH: 520);
        return 0;
    }

    // ─────────────────────────────────────────────────────────────────────────
    // HELPERS
    // ─────────────────────────────────────────────────────────────────────────
    private static DrawingBitmap RenderWindowTrimmed(Window win, double? forceW = null, double? forceH = null)
    {
        if (forceW.HasValue) win.Width = forceW.Value;
        if (forceH.HasValue) win.Height = forceH.Value;
        win.UpdateLayout();
        PumpFor(250);

        var dpi = VisualTreeHelper.GetDpi(win);
        var w = (int)Math.Ceiling((forceW ?? win.ActualWidth) * dpi.DpiScaleX);
        var h = (int)Math.Ceiling((forceH ?? win.ActualHeight) * dpi.DpiScaleY);
        if (w < 100 || h < 40)
            throw new InvalidOperationException($"ASSERT FAIL: invalid rendered window size {w}x{h}");

        var rtb = new RenderTargetBitmap(w, h, 96 * dpi.DpiScaleX, 96 * dpi.DpiScaleY, PixelFormats.Pbgra32);
        rtb.Render(win);

        using var ms = new MemoryStream();
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(rtb));
        enc.Save(ms);
        ms.Position = 0;
        using var raw = new DrawingBitmap(ms);
        return Trim(raw);
    }

    private static DrawingBitmap Trim(DrawingBitmap source)
    {
        using var ms = new MemoryStream();
        source.Save(ms, ImageFormat.Png);
        ms.Position = 0;
        using var copy = new DrawingBitmap(ms);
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
            throw new InvalidOperationException("ASSERT FAIL: captured window is fully transparent");
        return copy.Clone(
            new DrawingRectangle(minX, minY, maxX - minX + 1, maxY - minY + 1),
            System.Drawing.Imaging.PixelFormat.Format32bppArgb);
    }

    private static void SaveVerified(DrawingBitmap bmp, string outPng, int minW, int minH)
    {
        if (bmp.Width < minW || bmp.Height < minH)
            throw new InvalidOperationException($"ASSERT FAIL: captured image {bmp.Width}x{bmp.Height} smaller than {minW}x{minH}");

        var colors = new HashSet<int>();
        var stepX = Math.Max(1, bmp.Width / 50);
        var stepY = Math.Max(1, bmp.Height / 50);
        for (var y = 0; y < bmp.Height; y += stepY)
        {
            for (var x = 0; x < bmp.Width; x += stepX)
            {
                var c = bmp.GetPixel(x, y);
                colors.Add(((c.R >> 3) << 14) | ((c.G >> 3) << 9) | ((c.B >> 3) << 4) | (c.A >> 4));
                if (colors.Count >= 10) break;
            }
            if (colors.Count >= 10) break;
        }
        if (colors.Count < 4)
            throw new InvalidOperationException($"ASSERT FAIL: image appears blank ({colors.Count} sampled colors)");

        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outPng))!);
        bmp.Save(outPng, ImageFormat.Png);
        Console.WriteLine($"Captured {outPng} ({bmp.Width}x{bmp.Height})");
    }

    private static void ResizeToPng(string srcPath, string dstPath, int width, int height)
    {
        using var src = new DrawingBitmap(srcPath);
        using var dst = new DrawingBitmap(width, height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using var g = DrawingGraphics.FromImage(dst);
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.DrawImage(src, new DrawingRectangle(0, 0, width, height));
        dst.Save(dstPath, ImageFormat.Png);
    }

    private static void GenerateSampleMp4(string outMp4, int durationSec)
    {
        if (!File.Exists(FfmpegPath))
            throw new InvalidOperationException($"ffmpeg not found at {FfmpegPath}");
        var wp1 = Path.Combine(WallpapersDir, "wave-cobalt.png");
        var wp2 = Path.Combine(WallpapersDir, "landscape-aurora.png");
        var wp3 = Path.Combine(WallpapersDir, "wave-bloom.png");
        var wp4 = Path.Combine(WallpapersDir, "landscape-coast.png");
        var segStr = Math.Max(1.0, durationSec / 4.0).ToString("F1", CultureInfo.InvariantCulture);
        var args =
            $"-y -loop 1 -t {segStr} -i \"{wp1}\" -loop 1 -t {segStr} -i \"{wp2}\" " +
            $"-loop 1 -t {segStr} -i \"{wp3}\" -loop 1 -t {segStr} -i \"{wp4}\" " +
            $"-f lavfi -t {durationSec} -i \"aevalsrc='0.35*sin(2*PI*330*t)*(0.5+0.45*sin(2*PI*1.3*t))+0.18*sin(2*PI*550*t)*(0.5+0.5*cos(2*PI*2.1*t))':s=44100\" " +
            $"-filter_complex \"[0:v]scale=960:540,setsar=1[v0];[1:v]scale=960:540,setsar=1[v1];[2:v]scale=960:540,setsar=1[v2];[3:v]scale=960:540,setsar=1[v3];[v0][v1][v2][v3]concat=n=4:v=1:a=0,format=yuv420p[vout]\" " +
            $"-map \"[vout]\" -map 4:a -c:v libx264 -preset ultrafast -crf 24 -c:a aac -b:a 128k -shortest \"{outMp4}\"";
        RunProcess(FfmpegPath, args);
    }

    private static void ExtractVideoThumb(string mp4Path, string outImage)
    {
        if (!File.Exists(FfmpegPath)) return;
        RunProcess(FfmpegPath, $"-y -ss 1 -i \"{mp4Path}\" -frames:v 1 -q:v 2 \"{outImage}\"");
    }

    private static void RunProcess(string exe, string args)
    {
        var psi = new ProcessStartInfo(exe, args)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardError = true,
            RedirectStandardOutput = true,
        };
        using var proc = Process.Start(psi) ?? throw new InvalidOperationException($"Failed to start {exe}");
        var err = proc.StandardError.ReadToEnd();
        proc.WaitForExit(30000);
        if (proc.ExitCode != 0)
            throw new InvalidOperationException($"ffmpeg failed ({proc.ExitCode}): {err.Substring(Math.Max(0, err.Length - 400))}");
    }

    private static BitmapSource ToBitmapSource(DrawingBitmap bmp)
    {
        using var ms = new MemoryStream();
        bmp.Save(ms, ImageFormat.Png);
        ms.Position = 0;
        var bi = new BitmapImage();
        bi.BeginInit();
        bi.CacheOption = BitmapCacheOption.OnLoad;
        bi.StreamSource = ms;
        bi.EndInit();
        bi.Freeze();
        return bi;
    }

    private static GraphicsPath RoundedRect(DrawingRectangleF rect, float radius)
    {
        var d = radius * 2;
        var path = new GraphicsPath();
        path.AddArc(rect.X, rect.Y, d, d, 180, 90);
        path.AddArc(rect.Right - d, rect.Y, d, d, 270, 90);
        path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
        path.AddArc(rect.X, rect.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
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
