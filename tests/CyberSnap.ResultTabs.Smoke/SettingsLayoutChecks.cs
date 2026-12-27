using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using CyberSnap.Models;
using CyberSnap.Services;
using CyberSnap.UI;

internal static partial class Program
{
    /// <summary>
    /// Guards the three SettingsWindow layout contracts that regressed before:
    /// saved bounds scale with UiScale (and small saved heights are not floored),
    /// pages share one content width whether or not they scroll, and the six tool
    /// sub-tabs stay on one row at the minimum window width in every shipped locale.
    /// </summary>
    private static void CheckSettingsLayout(string temp, string? renderDirectory)
    {
        string originalLanguage = LocalizationService.CurrentLanguageSetting;
        double originalScale = UiScale.Current;
        TextFieldContextMenu.Initialize();
        try
        {
            using var settings = new SettingsService(Path.Combine(temp, "settings-layout.json"));
            settings.Settings.InterfaceLanguage = "en";
            settings.Settings.DisableAnimations = true;
            settings.Settings.ThemeMode = AppThemeMode.Dark;
            settings.Settings.UiScale = 1.0;
            settings.Settings.SettingsWindowLeft = 40;
            settings.Settings.SettingsWindowTop = 30;
            settings.Settings.SettingsWindowWidth = 400;
            settings.Settings.SettingsWindowHeight = 300;
            settings.Save();
            settings.FlushPendingWrites();

            UiScale.Set(1.0);
            Theme.SetMode(AppThemeMode.Dark);
            LocalizationService.ApplyCurrentCulture("en");
            using var history = new HistoryService();
            using var search = new ImageSearchIndexService();
            var window = new SettingsWindow(settings, history, search);
            double layoutMinWidth = window.MinWidth;
            double layoutMinHeight = window.MinHeight;
            try
            {
                // Keep the bounds fixture independent of the production minimum so
                // scaling is measured directly instead of being clamped by MinWidth.
                window.MinWidth = 120;
                window.MinHeight = 100;
                window.Show();
                AwaitCondition(() => window.IsLoaded && window.IsVisible
                    && (bool)Field(window, "_didCenterOnOpen") && window.Opacity > 0.99,
                    "settings layout fixture finishes opening", 3000);

                Assert(Math.Abs(window.Width - 400) <= 0.5 && Math.Abs(window.Height - 300) <= 0.5,
                    $"saved settings window bounds load unchanged at scale 1.0 (actual {window.Width:0.#}x{window.Height:0.#})");

                // Saved bounds are layout units: scale both dimensions and never
                // apply the old default-height floor.
                settings.Settings.UiScale = 1.1;
                UiScale.Set(1.1);
                Call(window, "LoadWindowBounds");
                Pump();
                Assert(Math.Abs(window.Width - 440) <= 0.5 && Math.Abs(window.Height - 330) <= 0.5,
                    $"settings window bounds scale with UiScale (actual {window.Width:0.#}x{window.Height:0.#})");

                settings.Settings.UiScale = 1.0;
                UiScale.Set(1.0);
                Call(window, "LoadWindowBounds");
                Pump();
                Assert(Math.Abs(window.Width - 400) <= 0.5 && Math.Abs(window.Height - 300) <= 0.5,
                    "settings window bounds restore at scale 1.0");

                // Live scale changes go through ApplyThemeColors in the selector path.
                UiScale.Set(1.4);
                Call(window, "ApplyThemeColors");
                Pump();
                Assert(Math.Abs(window.Width - 560) <= 0.5 && Math.Abs(window.Height - 420) <= 0.5,
                    $"changing UI scale resizes the open settings window (actual {window.Width:0.#}x{window.Height:0.#})");

                // Persisting must convert the scaled frame back to layout units.
                window.Left = 40;
                window.Top = 30;
                window.Width = 700;
                window.Height = 500;
                Call(window, "SaveWindowBounds");
                Assert(Math.Abs(settings.Settings.SettingsWindowWidth - 500) <= 0.1
                    && Math.Abs(settings.Settings.SettingsWindowHeight - (500 / 1.4)) <= 0.1,
                    "saved settings window bounds normalize UI scale back to layout units");

                settings.Settings.UiScale = 1.0;
                UiScale.Set(1.0);
                Call(window, "ApplyThemeColors");
                Pump();
                window.MinWidth = layoutMinWidth;
                window.MinHeight = layoutMinHeight;
                window.Width = 900;
                window.Height = 680;
                Pump();

                // Editor is taller than the viewport while Uploads fits; with the
                // old Auto scrollbar the fitting page grew 12 DIP wider.
                Call(window, "SelectSettingsTab", "editor");
                Pump();
                var editor = Element<ScrollViewer>(window, "EditorPanel");
                AwaitCondition(() => editor.IsLoaded && editor.IsVisible && editor.ActualHeight > 0
                    && editor.Content is FrameworkElement && editor.ScrollableHeight > 0.5,
                    "editor page scrolls for the scrollbar gutter fixture", 3000);
                var editorContent = (FrameworkElement)editor.Content;
                double editorWidth = editorContent.ActualWidth;

                Call(window, "SelectSettingsTab", "uploads");
                Pump();
                var uploads = Element<ScrollViewer>(window, "UploadsPanel");
                AwaitCondition(() => uploads.IsLoaded && uploads.IsVisible && uploads.ActualHeight > 0
                    && uploads.Content is FrameworkElement,
                    "uploads page lays out for the scrollbar gutter fixture", 3000);
                window.UpdateLayout();
                Pump();
                var uploadsContent = (FrameworkElement)uploads.Content;
                Assert(editor.ScrollableHeight > 0.5 && uploads.ScrollableHeight <= 0.5,
                    $"gutter fixture contrasts a scrolling page with a fitting page (editor={editor.ScrollableHeight:0.#}, uploads={uploads.ScrollableHeight:0.#}, height={window.ActualHeight:0.#})");
                Assert(Math.Abs(editorWidth - uploadsContent.ActualWidth) <= 0.5,
                    $"pages with and without a scrollbar share one content width (editor={editorWidth:0.#}, uploads={uploadsContent.ActualWidth:0.#})");

                // Minimum frame width + default 1.1 UI scale is the tightest shipped layout.
                UiScale.Set(1.1);
                Call(window, "ApplyThemeColors");
                Pump();
                window.Width = window.MinWidth;
                window.Height = window.MinHeight;
                Pump();
                Assert(window.ActualWidth <= window.MinWidth + 2,
                    $"tool sub-tabs fixture uses the minimum window width (actual={window.ActualWidth:0.#}, min={window.MinWidth:0.#})");
                Call(window, "SelectSettingsTab", "tools");
                Pump();
                var strip = Element<WrapPanel>(window, "ToolsTabStrip");
                foreach (string language in LocalizationService.Languages.Select(language => language.Code))
                {
                    SelectTag(Element<ComboBox>(window, "InterfaceLanguageCombo"), language);
                    Pump();
                    Call(window, "SelectSettingsTab", "tools");
                    window.UpdateLayout();
                    Pump();
                    AwaitCondition(() => strip.IsLoaded && strip.IsVisible && strip.ActualWidth > 0
                        && strip.Children.OfType<RadioButton>().All(button => button.ActualWidth > 0),
                        $"tool sub-tabs lay out at minimum width in {language}", 3000);
                    var tabs = strip.Children.OfType<RadioButton>().ToArray();
                    Assert(tabs.Length == 6, $"tools page keeps its six sub-tabs in {language}", false);
                    var tops = tabs.Select(button => button.TranslatePoint(new Point(0, 0), strip).Y).ToArray();
                    Assert(tops.Max() - tops.Min() <= 0.5,
                        $"tool sub-tabs stay on one row at minimum width in {language} (tops={string.Join(',', tops.Select(y => y.ToString("0.#", CultureInfo.InvariantCulture)))}, width={strip.ActualWidth:0.#})",
                        false);
                    var rights = tabs.Select(button => button.TranslatePoint(new Point(button.ActualWidth, 0), strip).X).ToArray();
                    Assert(rights.Max() <= strip.ActualWidth + 0.5,
                        $"tool sub-tabs fit inside the strip in {language} (right={rights.Max().ToString("0.#", CultureInfo.InvariantCulture)}, width={strip.ActualWidth.ToString("0.#", CultureInfo.InvariantCulture)})",
                        false);
                    var windowRights = tabs.Select(button => button.TransformToAncestor(window)
                        .TransformBounds(new Rect(button.RenderSize)).Right).ToArray();
                    Assert(windowRights.Max() <= window.ActualWidth - 8,
                        $"tool sub-tabs stay clear of the window edge in {language} (right={windowRights.Max().ToString("0.#", CultureInfo.InvariantCulture)}, window={window.ActualWidth.ToString("0.#", CultureInfo.InvariantCulture)})",
                        false);
                    Render(window, renderDirectory, $"settings-layout-tools-{language}.png");
                }
            }
            finally
            {
                window.Close();
                Pump();
            }
        }
        finally
        {
            UiScale.Set(originalScale);
            Theme.SetMode(AppThemeMode.Dark);
            LocalizationService.ApplyCurrentCulture(originalLanguage);
        }
    }
}
