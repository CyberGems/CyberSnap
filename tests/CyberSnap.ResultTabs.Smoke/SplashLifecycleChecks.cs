using System.IO;
using System.Windows;
using CyberSnap.Helpers;
using CyberSnap.Models;
using CyberSnap.Services;
using CyberSnap.UI;

internal static partial class Program
{
    private static void CheckGallerySplash(CyberSnap.App app, SettingsService settings)
    {
        using var history = new HistoryService();
        using var search = new ImageSearchIndexService();
        object? previousHistory = ZoomAppField(app, "_historyService");
        object? previousSearch = ZoomAppField(app, "_imageSearchIndexService");
        var previousHistoryPrimary = HistoryService.PrimaryInstance;
        var previousSearchPrimary = ImageSearchIndexService.PrimaryInstance;
        bool previousAutoIndex = settings.Settings.AutoIndexImages;
        SetZoomAppField(app, "_historyService", history);
        SetZoomAppField(app, "_imageSearchIndexService", search);
        settings.Settings.AutoIndexImages = false;
        // The fixture history is empty; skip directory recovery so maintenance never reads a profile folder.
        SetZoomAppField(app, "_historyRecovered", true);
        try
        {
            (ZoomAppField(app, "_historyWindow") as Window)?.Close();
            AwaitCondition(() => ZoomAppField(app, "_historyWindow") is null,
                "Gallery is closed before the splash check", 5000);
            Pump();

            int shown = WindowStartupSplash.ShownCount;
            int disposed = WindowStartupSplash.DisposedCount;

            app.ShowHistory();
            AwaitCondition(() => ZoomAppField(app, "_historyWindow") is Window { IsVisible: true },
                "ShowHistory opens the Gallery window", 10000);
            Assert(WindowStartupSplash.ShownCount == shown + 1,
                "opening Gallery shows the shared startup splash");
            AwaitCondition(() => WindowStartupSplash.DisposedCount == disposed + 1,
                "the Gallery startup splash is released after the window opens", 5000);
            Assert(WindowStartupSplash.ActiveCount == 0,
                "no Gallery startup splash remains active once the window is visible");

            var gallery = (Window)ZoomAppField(app, "_historyWindow")!;
            app.ShowHistory();
            Pump();
            Assert(WindowStartupSplash.ShownCount == shown + 1
                && ReferenceEquals(ZoomAppField(app, "_historyWindow"), gallery),
                "asking for Gallery while it is open reuses the window without another splash");

            gallery.Close();
            AwaitCondition(() => ZoomAppField(app, "_historyWindow") is null,
                "closing Gallery releases the window", 5000);
            Pump();
        }
        finally
        {
            (ZoomAppField(app, "_historyWindow") as Window)?.Close();
            settings.Settings.AutoIndexImages = previousAutoIndex;
            SetZoomAppField(app, "_historyService", previousHistory);
            SetZoomAppField(app, "_imageSearchIndexService", previousSearch);
            HistoryService.PrimaryInstance = previousHistoryPrimary;
            ImageSearchIndexService.PrimaryInstance = previousSearchPrimary;
            Pump();
        }
    }

    private static void CheckSettingsSplash(CyberSnap.App app, SettingsService settings)
    {
        using var history = new HistoryService();
        using var search = new ImageSearchIndexService();
        object? previousHistory = ZoomAppField(app, "_historyService");
        object? previousSearch = ZoomAppField(app, "_imageSearchIndexService");
        var previousHistoryPrimary = HistoryService.PrimaryInstance;
        var previousSearchPrimary = ImageSearchIndexService.PrimaryInstance;
        bool previousAutoIndex = settings.Settings.AutoIndexImages;
        SetZoomAppField(app, "_historyService", history);
        SetZoomAppField(app, "_imageSearchIndexService", search);
        settings.Settings.AutoIndexImages = false;
        SetZoomAppField(app, "_historyRecovered", true);
        try
        {
            (ZoomAppField(app, "_settingsWindow") as Window)?.Close();
            AwaitCondition(() => ZoomAppField(app, "_settingsWindow") is null,
                "Configuration is closed before the splash check", 5000);
            Pump();

            int shown = WindowStartupSplash.ShownCount;
            int disposed = WindowStartupSplash.DisposedCount;

            app.ShowSettings();
            AwaitCondition(() => ZoomAppField(app, "_settingsWindow") is Window { IsVisible: true },
                "ShowSettings opens the Configuration window", 10000);
            Assert(WindowStartupSplash.ShownCount == shown + 1,
                "opening Configuration shows the shared startup splash");
            AwaitCondition(() => WindowStartupSplash.DisposedCount == disposed + 1,
                "the Configuration startup splash is released after the window opens", 5000);
            Assert(WindowStartupSplash.ActiveCount == 0,
                "no Configuration startup splash remains active once the window is visible");

            var configuration = (Window)ZoomAppField(app, "_settingsWindow")!;
            app.ShowSettings();
            Pump();
            Assert(WindowStartupSplash.ShownCount == shown + 1
                && ReferenceEquals(ZoomAppField(app, "_settingsWindow"), configuration),
                "asking for Configuration while it is open reuses the window without another splash");

            configuration.Close();
            AwaitCondition(() => ZoomAppField(app, "_settingsWindow") is null,
                "closing Configuration releases the window", 5000);
            Pump();
        }
        finally
        {
            (ZoomAppField(app, "_settingsWindow") as Window)?.Close();
            settings.Settings.AutoIndexImages = previousAutoIndex;
            SetZoomAppField(app, "_historyService", previousHistory);
            SetZoomAppField(app, "_imageSearchIndexService", previousSearch);
            HistoryService.PrimaryInstance = previousHistoryPrimary;
            ImageSearchIndexService.PrimaryInstance = previousSearchPrimary;
            Pump();
        }
    }

    private static void CheckSplashReferenceRenders(string? renderDirectory)
    {
        string previousLanguage = LocalizationService.CurrentLanguageSetting;
        try
        {
            LocalizationService.ApplyCurrentCulture("en");
            foreach (var mode in new[] { AppThemeMode.Dark, AppThemeMode.Grayscale, AppThemeMode.Light })
            {
                Theme.SetMode(mode);
                Theme.ApplyTo(Application.Current.Resources);
                using var splash = WindowStartupSplash.RenderPreview(
                    LocalizationService.Translate("About CyberSnap"), WindowIconKind.About);
                Assert(splash.Width == 340 && splash.Height == 164,
                    $"the About splash reference render keeps the real card size ({mode})");
                Assert(DistinctColorCount(splash) >= 16,
                    $"the About splash reference render contains painted content in the {mode} theme");
                if (renderDirectory is null)
                    continue;

                Directory.CreateDirectory(renderDirectory);
                splash.Save(Path.Combine(renderDirectory, $"about-splash-{mode}.png"),
                    System.Drawing.Imaging.ImageFormat.Png);
            }
        }
        finally
        {
            LocalizationService.ApplyCurrentCulture(previousLanguage);
            Theme.SetMode(AppThemeMode.Dark);
            Theme.ApplyTo(Application.Current.Resources);
        }
    }

    private static int DistinctColorCount(System.Drawing.Bitmap bitmap)
    {
        var colors = new HashSet<int>();
        for (int y = 0; y < bitmap.Height; y++)
        for (int x = 0; x < bitmap.Width; x++)
            colors.Add(bitmap.GetPixel(x, y).ToArgb());
        return colors.Count;
    }
}
