using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using CyberSnap.AppModel.Settings;
using CyberSnap.Models;
using CyberSnap.Services;
using CyberSnap.UI;

internal static partial class Program
{
    private static void CheckSettingsSearchSidebar(string temp, string? renderDirectory)
    {
        string originalLanguage = LocalizationService.CurrentLanguageSetting;
        double originalScale = UiScale.Current;
        TextFieldContextMenu.Initialize();
        try
        {
            foreach (var theme in new[] { AppThemeMode.Dark, AppThemeMode.Grayscale, AppThemeMode.Light })
            foreach (string language in new[] { "en", "es" })
            {
                using var settings = new SettingsService(Path.Combine(temp, $"search-{theme}-{language}.json"));
                settings.Settings.InterfaceLanguage = language;
                settings.Settings.DisableAnimations = true;
                settings.Settings.ThemeMode = theme;
                settings.Save(); settings.FlushPendingWrites();
                UiScale.Set(1);
                Theme.SetMode(theme);
                LocalizationService.ApplyCurrentCulture(language);
                using var history = new HistoryService();
                using var search = new ImageSearchIndexService();
                var window = new SettingsWindow(settings, history, search);
                try
                {
                    window.Show();
                    AwaitCondition(() => window.IsLoaded && window.IsVisible,
                        $"Settings window did not finish opening ({theme}, {language})", 3000);
                    Assert(LocalizationService.CurrentLanguageCode == language && Theme.IsGray == (theme == AppThemeMode.Grayscale)
                        && Theme.IsDark == (theme != AppThemeMode.Light), "fixture applies the requested language and theme");
                    CheckEverySearchEntryHasAControl(window, language);
                    var box = Element<TextBox>(window, "SettingsSearchBox");
                    AwaitCondition(() => box.IsKeyboardFocused,
                        $"opening settings focuses sidebar search after centering ({theme}, {language})", 3000);
                    Assert(box.IsKeyboardFocused, "opening settings focuses sidebar search after centering");
                    var sidebar = Element<Border>(window, "SettingsSidebar");
                    var bar = Element<CyberSnap.UI.Controls.SearchField>(window, "SettingsSearchBar");
                    Assert(sidebar.IsAncestorOf(box), "search belongs to sidebar");
                    foreach (double scale in new[] { 1.0, 1.4 })
                    {
                        UiScale.Set(scale);
                        window.Width = window.MinWidth;
                        Pump();
                        window.FocusSearchBox();
                        AwaitCondition(() => box.IsKeyboardFocused,
                            $"Ctrl+F entry point focuses sidebar search ({theme}, {language}, {scale})", 3000);
                        Assert(box.IsKeyboardFocused, "Ctrl+F entry point focuses sidebar search");
                        box.Text = LocalizationService.Translate("Keyboard shortcut");
                        Call(window, "ApplySettingsSearch"); Pump();
                        var count = Element<TextBlock>(window, "SettingsSearchCount");
                        Assert(count.Text.Length > 0 && count.TranslatePoint(new Point(), bar).Y >= box.TranslatePoint(new Point(0, box.ActualHeight), bar).Y,
                            "result count stays below the editable search field");
                        Assert(box.ActualWidth >= 90 && bar.TranslatePoint(new Point(bar.ActualWidth, 0), sidebar).X <= sidebar.ActualWidth,
                            "search remains usable at minimum width and enlarged UI scale");
                        Render(window, renderDirectory, $"settings-search-{theme}-{language}-{scale}.png");
                        Call(window, "ClearSearch"); Pump();
                    }
                    box.Text = "search";
                    box.Focus();
                    box.SelectAll();
                    // Exercise the routed event raised by right-click, including the app-wide handler.
                    var opening = (ContextMenuEventArgs)Activator.CreateInstance(typeof(ContextMenuEventArgs),
                        BindingFlags.Instance | BindingFlags.NonPublic, null, new object[] { box, true }, null)!;
                    box.RaiseEvent(opening);
                    Pump();
                    var menu = box.ContextMenu ?? throw new InvalidOperationException("Right-click did not create a context menu.");
                    Assert(opening.Handled && menu is { IsOpen: true }, "right-click opening event shows the shared editing menu");
                    Assert(menu.Items.Count == 7 && menu.Style is not null, "search uses seven themed editing commands");
                    Render(menu, renderDirectory, $"settings-search-menu-{theme}-{language}.png");
                    Assert(menu.Items.OfType<MenuItem>().Select(item => item.Header?.ToString()).SequenceEqual(
                        new[] { "Undo", "Redo", "Cut", "Copy", "Paste", "Select all", "Delete" }.Select(LocalizationService.Translate)),
                        "editing menu labels follow the selected language");
                    foreach (var item in menu.Items.OfType<MenuItem>())
                        Assert(ReferenceEquals(item.CommandTarget, box) && item.Icon is not null, "editing commands target their originating field");
                    var delete = (MenuItem)menu.Items[6];
                    Assert(delete.IsEnabled, $"selected search text can be deleted (selection={box.SelectionLength}, readOnly={box.IsReadOnly}, command={System.Windows.Documents.EditingCommands.Delete.CanExecute(null, box)})");
                    menu.IsOpen = false;
                    ((RoutedUICommand)delete.Command).Execute(null, box);
                    Assert(box.Text.Length == 0, "delete acts on selected search text");
                    Assert(ApplicationCommands.Undo.CanExecute(null, box), "search retains undo history");
                    ApplicationCommands.Undo.Execute(null, box);
                    Assert(box.Text == "search", "undo restores search text");
                    Assert(ApplicationCommands.Redo.CanExecute(null, box), "search retains redo history");
                    ApplicationCommands.Redo.Execute(null, box);
                    Assert(box.Text.Length == 0, "redo reapplies deletion");
                    box.IsUndoEnabled = false;
                    box.IsUndoEnabled = true;
                    menu = TextFieldContextMenu.Create(box);
                    box.ContextMenu = menu;
                    menu.IsOpen = true; Pump();
                    Assert(new[] { 0, 1, 2, 3, 5, 6 }.All(index => !((MenuItem)menu.Items[index]).IsEnabled),
                        "empty fields without history disable unavailable editing actions");
                    menu.IsOpen = false;
                    Render(window, renderDirectory, $"settings-search-idle-{theme}-{language}.png");
                }
                finally { window.Close(); Pump(); }
            }
        }
        finally
        {
            UiScale.Set(originalScale);
            Theme.SetMode(AppThemeMode.Dark);
            LocalizationService.ApplyCurrentCulture(originalLanguage);
        }
    }

    /// <summary>
    /// Fails when a Settings search entry cannot reach a control. A catalog entry that
    /// names a removed or renamed control stays in the results but leads nowhere, which
    /// is how the screenshot-styling entries broke. Every catalog entry must have a
    /// resolver key. Pages are materialized on demand, so a resolved control may sit
    /// outside the current visual tree: a non-null control is the contract. It exists
    /// and can be reached after navigation.
    /// </summary>
    private static void CheckEverySearchEntryHasAControl(Window window, string language)
    {
        foreach (var page in SettingsSchemaCatalog.Pages)
        foreach (var section in page.Sections)
        foreach (var setting in section.Items)
        {
            var key = setting.BindingPath ?? setting.Key;
            Assert(Call(window, "FindSettingControl", key) is FrameworkElement,
                $"search entry leads to a control: {page.Key}/{setting.Key} -> {key} ({language})");
        }
    }
}
