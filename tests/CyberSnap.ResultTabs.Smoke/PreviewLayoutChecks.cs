using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using CyberSnap.Models;
using CyberSnap.Services;
using CyberSnap.UI;
using Bitmap = System.Drawing.Bitmap;

internal static partial class Program
{
    private static void CheckPreviewLayout(string temp, string? renders, bool quick = false)
    {
        string originalLanguage = LocalizationService.CurrentLanguageSetting;
        double originalScale = UiScale.Current;
        try
        {
            foreach (string language in new[] { "en", "es" })
            foreach (var theme in new[] { AppThemeMode.Dark, AppThemeMode.Grayscale, AppThemeMode.Light })
            {
                using var settings = new SettingsService(Path.Combine(temp, $"preview-layout-{language}-{theme}.json"));
                settings.Settings.InterfaceLanguage = language;
                settings.Settings.UiScale = 1;
                settings.Settings.DisableAnimations = true;
                settings.Settings.CapturePreviewTimeoutSeconds = 0;
                settings.Settings.SaveToFile = true;
                settings.Save(); settings.FlushPendingWrites();
                LocalizationService.ApplyCurrentCulture(language);
                var pixels = new Bitmap(1200, 800);
                using (var graphics = System.Drawing.Graphics.FromImage(pixels))
                {
                    graphics.Clear(System.Drawing.Color.SteelBlue);
                    using var brush = new System.Drawing.SolidBrush(System.Drawing.Color.Gold);
                    graphics.FillRectangle(brush, 100, 100, 1000, 600);
                }
                string savedPath = Path.Combine(temp, $"preview-layout-{language}-{theme}.png");
                CaptureOutputService.SavePng(pixels, savedPath);
                Theme.SetMode(theme);
                var preview = new CapturePreviewDialog(pixels, settings, savedFilePath: savedPath, clipboardAlreadyCopied: true);
                try
                {
                    preview.Show();
                    AwaitCondition(() => preview.Opacity == 1, "Preview did not finish its opening layout", 6000);
                    Call(preview, "ZoomToFitWindow"); Pump();
                    foreach (double scale in (quick ? new[] { UiScale.Default } : new[] { 1.0, UiScale.Default, UiScale.Max }))
                    {
                        UiScale.Set(scale);
                        UiScale.ApplyToWindow(preview, Element<FrameworkElement>(preview, "RootBorder"), true);
                        foreach (double height in (quick ? new[] { 440.0 } : new[] { 520.0, 440.0 }))
                        foreach (double width in (quick ? new[] { 580.0 } : new[] { 860.0, 700.0, 699.0, 580.0, 728.0, 580.0 }))
                        {
                            preview.Width = width * scale;
                            preview.Height = height * scale;
                            Pump(); preview.UpdateLayout(); Pump();
                            CheckCompletePreview(preview, $"{language}, {theme}, UI={scale}, {width}x{height}");
                        }
                        if (scale == UiScale.Default)
                            Render(preview, renders, $"preview-narrow-{language}-{theme}.png");
                    }
                    // Very wide/tall captures must also fit a narrow viewport in Fit mode.
                    foreach (var size in new[] { new System.Drawing.Size(8192, 128), new System.Drawing.Size(128, 8192) })
                    {
                        Call(preview, "AddSession", new Bitmap(size.Width, size.Height), null!, true, CaptureKind.Screenshot);
                        Call(preview, "ZoomToFitWindow"); Pump();
                        CheckCompletePreview(preview, $"{language}, extreme capture {size}");
                    }
                }
                finally { preview.CloseFromReplace(); Pump(); }
            }
        }
        finally
        {
            LocalizationService.ApplyCurrentCulture(originalLanguage);
            UiScale.Set(originalScale);
            Theme.SetMode(AppThemeMode.Dark);
        }
    }

    private static void CheckCompletePreview(CapturePreviewDialog preview, string context)
    {
        var layout = Element<Grid>(preview, "MainLayout");
        var frame = Element<Border>(preview, "PreviewFrame");
        var actions = Element<Border>(preview, "ActionsPanel");
        var image = Element<Image>(preview, "PreviewImage");
        var viewport = Element<ScrollViewer>(preview, "ZoomViewport");
        Rect previewBounds = frame.TransformToAncestor(layout).TransformBounds(new Rect(frame.RenderSize));
        Rect actionBounds = actions.TransformToAncestor(layout).TransformBounds(new Rect(actions.RenderSize));
        Assert(frame.IsVisible && frame.ActualWidth > 200 && frame.ActualHeight > 200
            && previewBounds.Right <= actionBounds.Left && Math.Abs(previewBounds.Top - actionBounds.Top) < 1
            && Math.Abs(previewBounds.Bottom - actionBounds.Bottom) < 1,
            $"capture and actions remain side by side with usable height: {context}", false);
        Assert(actionBounds.Right <= layout.ActualWidth + 1 && actionBounds.Bottom <= layout.ActualHeight + 1
            && Element<UniformGrid>(preview, "OptionalActionsPanel").Columns == 2,
            $"actions keep their complete layout inside the window: {context}", false);
        Assert(image.ActualWidth > 0 && image.ActualHeight > 0
            && image.ActualWidth <= viewport.ViewportWidth + 1 && image.ActualHeight <= viewport.ViewportHeight + 1,
            $"fitted image stays fully inside the shrinking viewport: {context}; image={image.RenderSize}, viewport={viewport.ViewportWidth}x{viewport.ViewportHeight}", false);
        var toolbar = Element<Border>(preview, "PreviewControlsOverlay");
        var toolbarBounds = toolbar.TransformToAncestor(frame).TransformBounds(new Rect(toolbar.RenderSize));
        Assert(toolbarBounds.Left >= 0 && toolbarBounds.Top >= 0
            && toolbarBounds.Right <= frame.ActualWidth + 1 && toolbarBounds.Bottom <= frame.ActualHeight + 1,
            $"the toolbar stays inside the shrinking viewport: {context}", false);
        foreach (string name in new[] { "ZoomOutBtn", "ZoomLevelBtn", "ZoomInBtn", "ZoomFitBtn", "PreviewBackgroundBtn",
            "PreviewBackgroundColorBtn", "PreviewOutlineBtn", "Scale1xBtn", "Scale2xBtn", "Scale4xBtn", "ScaleScaledText" })
        {
            var control = Element<FrameworkElement>(preview, name);
            var bounds = control.TransformToAncestor(toolbar).TransformBounds(new Rect(control.RenderSize));
            Assert(bounds.Width > 0 && bounds.Height > 0 && bounds.Left >= 0 && bounds.Top >= 0
                && bounds.Right <= toolbar.ActualWidth + 1 && bounds.Bottom <= toolbar.ActualHeight + 1,
                $"{name} remains inside the wrapping toolbar: {context}", false);
        }
        foreach (string name in new[] { "AfterCaptureHeaderLabel", "EditAfterCaptureSettingsBtn", "CancelBtn" })
        {
            var control = Element<FrameworkElement>(preview, name);
            var bounds = control.TransformToAncestor(actions).TransformBounds(new Rect(control.RenderSize));
            Assert(control.IsVisible && bounds.Left >= 0 && bounds.Top >= 0
                && bounds.Right <= actions.ActualWidth + 1 && bounds.Bottom <= actions.ActualHeight + 1,
                $"{name} remains available: {context}", false);
        }
    }
}
