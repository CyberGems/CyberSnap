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

                // Editor keeps a constrained width with no horizontal scrolling,
                // even at the minimum frame and maximum UI scale.
                SelectTag(Element<ComboBox>(window, "InterfaceLanguageCombo"), "en");
                Pump();
                foreach (double scale in new[] { 1.0, 1.1, 1.4 })
                {
                    UiScale.Set(scale);
                    Call(window, "ApplyThemeColors");
                    Pump();
                    window.Width = window.MinWidth;
                    window.Height = window.MinHeight;
                    Pump();
                    Call(window, "SelectSettingsTab", "editor");
                    window.UpdateLayout();
                    Pump();
                    var editorPanel = Element<ScrollViewer>(window, "EditorPanel");
                    AwaitCondition(() => editorPanel.IsVisible && editorPanel.ActualWidth > 0
                        && Descendants<CheckBox>(editorPanel).Any(box => box.IsVisible && box.ActualWidth > 0),
                        $"editor page lays out at minimum width and scale {scale:0.0}", 3000);
                    Assert(editorPanel.HorizontalScrollBarVisibility == ScrollBarVisibility.Disabled
                        && editorPanel.ScrollableWidth <= 0.5,
                        $"editor page has no horizontal scroll at minimum width and scale {scale:0.0} (visibility={editorPanel.HorizontalScrollBarVisibility}, scrollable={editorPanel.ScrollableWidth:0.#})");
                    var viewport = editorPanel.TransformToAncestor(window).TransformBounds(new Rect(editorPanel.RenderSize));
                    var switches = Descendants<CheckBox>(editorPanel)
                        .Where(box => box.IsVisible && box.ActualWidth > 0 && box.ActualHeight > 0).ToArray();
                    Assert(switches.Length > 0 && switches.All(box =>
                    {
                        var bounds = box.TransformToAncestor(window).TransformBounds(new Rect(box.RenderSize));
                        return bounds.Left >= viewport.Left - 0.5 && bounds.Right <= viewport.Right - 8;
                    }), $"editor controls stay inside the viewport at minimum width and scale {scale:0.0} (viewport={viewport.Left:0.#}..{viewport.Right:0.#})");
                }

                // Hotkeys stacks the three shortcut sections vertically when the
                // content grid is narrow and pairs them in two columns when wide.
                UiScale.Set(1.1);
                Call(window, "ApplyThemeColors");
                Pump();
                window.Width = window.MinWidth;
                window.Height = window.MinHeight;
                Pump();
                Call(window, "SelectSettingsTab", "hotkeys");
                window.UpdateLayout();
                Pump();
                var hotkeysGrid = Element<Grid>(window, "HotkeysColumnsGrid");
                var globalSection = Element<StackPanel>(window, "GlobalShortcutsSection");
                var annotationSection = Element<StackPanel>(window, "AnnotationShortcutsSection");
                var editorSection = Element<StackPanel>(window, "EditorShortcutsSection");
                AwaitCondition(() => hotkeysGrid.IsVisible && hotkeysGrid.ActualWidth > 0
                    && Grid.GetColumn(globalSection) == 0 && Grid.GetRow(globalSection) == 0
                    && Grid.GetColumn(annotationSection) == 0 && Grid.GetRow(annotationSection) == 1
                    && Grid.GetColumn(editorSection) == 0 && Grid.GetRow(editorSection) == 2,
                    "hotkeys layout settles into one column at minimum width", 3000);
                var globalPoint = globalSection.TranslatePoint(new Point(0, 0), hotkeysGrid);
                var annotationPoint = annotationSection.TranslatePoint(new Point(0, 0), hotkeysGrid);
                var editorPoint = editorSection.TranslatePoint(new Point(0, 0), hotkeysGrid);
                Assert(Math.Abs(annotationPoint.X - globalPoint.X) <= 0.5
                    && Math.Abs(editorPoint.X - globalPoint.X) <= 0.5
                    && annotationPoint.Y >= globalPoint.Y + globalSection.ActualHeight - 0.5
                    && editorPoint.Y >= annotationPoint.Y + annotationSection.ActualHeight - 0.5
                    && globalSection.ActualWidth > hotkeysGrid.ActualWidth * 0.9
                    && annotationSection.ActualWidth > hotkeysGrid.ActualWidth * 0.9
                    && editorSection.ActualWidth > hotkeysGrid.ActualWidth * 0.9,
                    $"hotkeys sections stack full width in one column at minimum width (grid={hotkeysGrid.ActualWidth:0.#}, global={globalSection.ActualWidth:0.#}, annotation={annotationSection.ActualWidth:0.#}, editor={editorSection.ActualWidth:0.#})");

                // Drive the content grid width directly: smaller CI desktops cannot
                // make the window wide enough for the two-column breakpoint, and the
                // explicit width still goes through the same SizeChanged layout path.
                hotkeysGrid.Width = 900;
                hotkeysGrid.HorizontalAlignment = HorizontalAlignment.Left;
                Pump();
                window.UpdateLayout();
                Pump();
                AwaitCondition(() => hotkeysGrid.ActualWidth >= 800
                    && Grid.GetColumn(annotationSection) == 2 && Grid.GetRow(annotationSection) == 0
                    && Grid.GetColumn(editorSection) == 0 && Grid.GetRow(editorSection) == 1,
                    "hotkeys layout settles into two columns on a wide window", 3000);
                globalPoint = globalSection.TranslatePoint(new Point(0, 0), hotkeysGrid);
                annotationPoint = annotationSection.TranslatePoint(new Point(0, 0), hotkeysGrid);
                editorPoint = editorSection.TranslatePoint(new Point(0, 0), hotkeysGrid);
                Assert(Grid.GetColumn(globalSection) == 0 && Grid.GetRow(globalSection) == 0
                    && Grid.GetColumn(annotationSection) == 2 && Grid.GetRow(annotationSection) == 0
                    && Grid.GetColumn(editorSection) == 0 && Grid.GetRow(editorSection) == 1
                    && Math.Abs(annotationPoint.Y - globalPoint.Y) <= 0.5
                    && annotationPoint.X >= globalPoint.X + globalSection.ActualWidth - 0.5
                    && globalSection.ActualWidth > hotkeysGrid.ActualWidth * 0.4
                    && annotationSection.ActualWidth > hotkeysGrid.ActualWidth * 0.4
                    && annotationSection.ActualWidth < hotkeysGrid.ActualWidth * 0.6
                    && editorPoint.Y >= globalPoint.Y + globalSection.ActualHeight - 0.5
                    && editorPoint.Y >= annotationPoint.Y + annotationSection.ActualHeight - 0.5,
                    $"hotkeys sections pair side by side on a wide grid (grid={hotkeysGrid.ActualWidth:0.#}, global={globalSection.ActualWidth:0.#}, annotation={annotationSection.ActualWidth:0.#}, editor={editorSection.ActualWidth:0.#})");

                hotkeysGrid.ClearValue(FrameworkElement.WidthProperty);
                hotkeysGrid.HorizontalAlignment = HorizontalAlignment.Stretch;
                window.UpdateLayout();
                Pump();
                AwaitCondition(() => Grid.GetColumn(annotationSection) == 0 && Grid.GetRow(annotationSection) == 1
                    && Grid.GetColumn(editorSection) == 0 && Grid.GetRow(editorSection) == 2,
                    "hotkeys layout returns to one column when narrowed again", 3000);
                Assert(Math.Abs(annotationSection.TranslatePoint(new Point(0, 0), hotkeysGrid).X
                    - globalSection.TranslatePoint(new Point(0, 0), hotkeysGrid).X) <= 0.5,
                    "removing the wide grid width restores the single-column hotkeys layout");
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
