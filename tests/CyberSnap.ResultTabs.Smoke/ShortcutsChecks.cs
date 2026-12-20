using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using CyberSnap.Capture;
using CyberSnap.Models;
using CyberSnap.Services;
using CyberSnap.UI;
using Forms = System.Windows.Forms;

internal static partial class Program
{
    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsWindowEnabled(IntPtr hWnd);

    private static void CheckShortcuts(string temp, string? renders = null)
    {
        string previousLanguage = LocalizationService.CurrentLanguageSetting;
        ThemeMode previousThemeMode = Application.Current.ThemeMode;
        try
        {
            Application.Current.ThemeMode = ThemeMode.System;
            using var settings = new SettingsService(Path.Combine(temp, "shortcuts-settings.json"));
            settings.Settings.InterfaceLanguage = "en";
            settings.Save();

            // Catalog structure and live values.
            settings.Settings.SetToolHotkey("rect", 0x2 | 0x1, 0x41);
            settings.Settings.SetToolHotkey("_standaloneOcr", 0, 0);
            settings.Settings.SetEditorToolHotkey("editorPan", 0, 0);
            var groups = ShortcutsCatalog.Build(settings.Settings);
            Assert(groups.Select(group => group.Id).SequenceEqual(new[]
                { "general", "global", "capture", "editor", "editor-tools", "preview", "trimmer" }),
                "the shortcuts sheet has every shortcut group in order");
            Assert(groups.All(group => group.Rows.Count > 0 && group.Rows.All(row => !string.IsNullOrWhiteSpace(row.Label))),
                "every shortcuts group contains labeled entries");
            var ids = groups.SelectMany(group => group.Rows).Select(row => row.Id).ToArray();
            Assert(ids.Distinct(StringComparer.Ordinal).Count() == ids.Length, "shortcut entry ids are unique");

            var globalRows = groups.First(group => group.Id == "global").Rows;
            Assert(globalRows.Any(row => row.Id == "rect" && row.Chords.SequenceEqual(new[] { "Ctrl+Alt+A" })),
                "global shortcuts reflect the current area-capture hotkey");
            Assert(globalRows.Any(row => row.Id == "_standaloneOcr" && row.Chords.Count == 0
                && row.EmptyLabel == LocalizationService.Translate("Not set")),
                "unassigned global shortcuts show the localized Not set label");
            var editorRows = groups.First(group => group.Id == "editor-tools").Rows;
            Assert(editorRows.Any(row => row.Id == "editorPan" && row.Chords.Count == 0
                && row.EmptyLabel == LocalizationService.Translate("Not set")),
                "editor tool shortcuts reflect cleared bindings");
            Assert(editorRows.Any(row => row.Id == "editorMove" && row.Chords.Contains("F1"))
                && editorRows.Any(row => row.Id == "editorZoomFit" && row.Chords.Contains("9")),
                "default editor tools and view bindings appear in the sheet");

            // Search is case, accent and token insensitive.
            settings.Settings.InterfaceLanguage = "es";
            settings.Save();
            LocalizationService.ApplyCurrentCulture("es");
            var spanish = ShortcutsCatalog.Build(settings.Settings);
            var accented = ShortcutsCatalog.Filter(spanish, "anotacion");
            Assert(accented.SelectMany(group => group.Rows).Any(row => row.Id == "editor.duplicate"),
                "shortcut search ignores accents and case");
            var preview = ShortcutsCatalog.Filter(spanish, "vista previa y galeria");
            Assert(preview.Count == 1 && preview[0].Id == "preview", "shortcut search matches group titles and returns only matching groups");
            var combined = ShortcutsCatalog.Filter(spanish, "ctrl shift s");
            Assert(combined.SelectMany(group => group.Rows).Any(row => row.Id == "editor.saveAs"),
                "shortcut search matches all terms across chords");
            Assert(ShortcutsCatalog.Filter(spanish, "zzzz-no-match").Count == 0, "shortcut search can return no results");

            // Quick Start guides read the same shared catalog definitions.
            foreach (string language in new[] { "en", "es" })
            {
                settings.Settings.InterfaceLanguage = language;
                LocalizationService.ApplyCurrentCulture(language);
                foreach (var mode in new[]
                {
                    QuickStartGuide.GuideMode.Capture,
                    QuickStartGuide.GuideMode.Annotation,
                    QuickStartGuide.GuideMode.Scrolling,
                })
                {
                    using var guide = new QuickStartGuide();
                    SetField(guide, "_guideMode", mode);
                    Call(guide, "LoadStrings");
                    var expected = ShortcutsCatalog.GetGuideShortcuts(mode, null);
                    var keys = ((Array)Field(guide, "_shortcuts")).Cast<object>()
                        .Select(item => (string)item.GetType().GetProperty("Key")!.GetValue(item)!).ToArray();
                    var labels = ((Array)Field(guide, "_shortcuts")).Cast<object>()
                        .Select(item => (string)item.GetType().GetProperty("Label")!.GetValue(item)!).ToArray();
                    Assert(keys.SequenceEqual(expected.Select(item => item.Keys))
                        && labels.SequenceEqual(expected.Select(item => item.Label)),
                        $"Quick Start {mode} shortcuts come from the shared catalog ({language})");
                }
                var context = new QuickStartGuide.ConfirmationContext(
                    QuickStartGuide.ConfirmationPurpose.Pin, true, true, true);
                using var confirmGuide = new QuickStartGuide();
                SetField(confirmGuide, "_guideMode", QuickStartGuide.GuideMode.Confirmation);
                SetField(confirmGuide, "_confirmationContext", context);
                Call(confirmGuide, "LoadStrings");
                var expectedConfirm = ShortcutsCatalog.GetGuideShortcuts(QuickStartGuide.GuideMode.Confirmation, context);
                var confirmKeys = ((Array)Field(confirmGuide, "_shortcuts")).Cast<object>()
                    .Select(item => (string)item.GetType().GetProperty("Key")!.GetValue(item)!).ToArray();
                Assert(confirmKeys.SequenceEqual(expectedConfirm.Select(item => item.Keys)),
                    $"Quick Start confirmation shortcuts come from the shared catalog ({language})");
            }

            // Window behavior and themes.
            settings.Settings.InterfaceLanguage = "en";
            settings.Save();
            LocalizationService.ApplyCurrentCulture("en");
            foreach (var theme in new[] { AppThemeMode.Dark, AppThemeMode.Grayscale, AppThemeMode.Light })
            {
                Theme.SetMode(theme);
                Theme.ApplyTo(Application.Current.Resources);
                var window = new ShortcutsWindow(settings);
                try
                {
                    window.Show();
                    Pump();
                    window.UpdateLayout();
                    Assert(window.Title == LocalizationService.Translate("CyberSnap keyboard shortcuts guide")
                        && Element<TextBlock>(window, "TitleText").Text == LocalizationService.Translate("CyberSnap keyboard shortcuts guide"),
                        $"shortcuts window title is localized ({theme})");
                    var outerBorder = Element<Border>(window, "OuterBorder");
                    Assert(window.Owner is null && window.ShowInTaskbar && window.ResizeMode == ResizeMode.CanResize
                        && window.FindName("Veil") is null && window.FindName("CardFrame") is null
                        && outerBorder.Effect is null && VisualTreeHelper.GetParent(outerBorder) is Border frame
                        && frame.Effect is null && frame.Margin == new Thickness(1)
                        && frame.CornerRadius == new CornerRadius(10)
                        && outerBorder.CornerRadius == new CornerRadius(10)
                        && outerBorder.BorderThickness == new Thickness(1),
                        $"shortcuts window uses the flat shared chrome without shadow ({theme})");
                    var search = Element<TextBox>(window, "SearchBox");
                    var panel = Element<StackPanel>(window, "GroupsPanel");
                    var empty = Element<TextBlock>(window, "EmptyText");
                    var scroll = Element<ScrollViewer>(window, "GroupsScroll");
                    var clear = Element<Button>(window, "ClearSearchBtn");
                    var close = Element<Button>(window, "CloseBtn");
                    var footerSettings = Element<Button>(window, "FooterSettingsBtn");
                    var footerClose = Element<Button>(window, "FooterCloseBtn");
                    Assert(AutomationProperties.GetName(search) == LocalizationService.Translate("Search shortcuts...")
                        && AutomationProperties.GetName(close) == LocalizationService.Translate("Close")
                        && AutomationProperties.GetName(footerSettings) == LocalizationService.Translate("Keyboard settings")
                        && AutomationProperties.GetName(footerClose) == LocalizationService.Translate("Close"),
                        $"shortcuts window exposes accessible names ({theme})");
                    AssertShortcutsFooterLayout(window, theme.ToString());
                    Assert(AutomationProperties.GetAcceleratorKey(footerClose) == "Esc",
                        $"shortcuts footer close advertises Esc ({theme})");
                    Assert(window.ActualWidth > 0 && window.ActualHeight > 0
                        && panel.Children.Count > 1 && scroll.Visibility == Visibility.Visible
                        && empty.Visibility == Visibility.Collapsed,
                        $"shortcuts window renders grouped rows ({theme})");
                    AssertShortcutsScrollbarGutter(window, theme.ToString());
                    var defaultWidth = window.Width;
                    window.Width = window.MinWidth;
                    Pump();
                    window.UpdateLayout();
                    AssertShortcutsScrollbarGutter(window, $"{theme} at minimum width");
                    AssertShortcutsFooterLayout(window, $"{theme} at minimum width");
                    window.Width = defaultWidth;
                    Pump();
                    window.UpdateLayout();

                    window.Activate();
                    AwaitCondition(() => ReferenceEquals(Keyboard.FocusedElement, search),
                        $"shortcuts window did not focus search on open ({theme})", 4000);
                    int initialCount = panel.Children.Count;

                    search.Text = "zoom";
                    Pump();
                    Assert(panel.Children.Count > 0 && panel.Children.Count < initialCount
                        && empty.Visibility == Visibility.Collapsed && clear.Visibility == Visibility.Visible,
                        $"typing filters shortcut rows ({theme})");

                    search.Text = "no-such-shortcut";
                    Pump();
                    Assert(panel.Children.Count == 0 && empty.Visibility == Visibility.Visible
                        && scroll.Visibility == Visibility.Collapsed,
                        $"a search with no matches shows the localized empty state ({theme})");

                    var escape = ShortcutKeyEvent(window, Key.Escape);
                    window.RaiseEvent(escape);
                    Pump();
                    Assert(escape.Handled && string.IsNullOrEmpty(search.Text) && window.IsVisible
                        && empty.Visibility == Visibility.Collapsed && panel.Children.Count == initialCount,
                        $"Escape clears the query before closing ({theme})");

                    var tab = ShortcutKeyEvent(window, Key.Tab);
                    window.RaiseEvent(tab);
                    Pump();
                    Assert(tab.Handled && !ReferenceEquals(Keyboard.FocusedElement, search),
                        $"Tab moves focus inside the shortcuts window ({theme})");

                    var clearEvent = new RoutedEventArgs(Button.ClickEvent);
                    search.Text = "save";
                    Pump();
                    clear.RaiseEvent(clearEvent);
                    Pump();
                    Assert(string.IsNullOrEmpty(search.Text) && panel.Children.Count == initialCount,
                        $"the clear search button restores every group ({theme})");

                    Render(window, renders, $"shortcuts-{theme}.png");

                    var closeEvent = new RoutedEventArgs(Button.ClickEvent);
                    close.RaiseEvent(closeEvent);
                    Pump();
                    Assert(!window.IsVisible, $"the close button dismisses the shortcuts sheet ({theme})");
                }
                finally
                {
                    if (window.IsVisible)
                        window.Close();
                    Pump();
                }
            }

            // The shared Help submenu exposes Keyboard shortcuts with its Ctrl+/ gesture,
            // including the Configuration window's burger menu. Menu rows carry no duplicate tooltips.
            settings.Settings.InterfaceLanguage = "en";
            settings.Save();
            LocalizationService.ApplyCurrentCulture("en");
            var app = (CyberSnap.App)Application.Current;
            using (var history = new HistoryService())
            using (var search = new ImageSearchIndexService())
            {
                SetZoomAppField(app, "_historyService", history);
                SetZoomAppField(app, "_imageSearchIndexService", search);
                var settingsWindow = new SettingsWindow(settings, history, search);
                try
                {
                    settingsWindow.Show();
                    Pump();
                    var titleBar = Descendants(settingsWindow).OfType<CyberSnap.UI.Controls.CyberSnapTitleBar>().FirstOrDefault();
                    var burger = titleBar is null ? null : (Button)titleBar.FindName("BurgerBtn");
                    var menu = burger?.ContextMenu;
                    var help = menu?.Items.OfType<MenuItem>()
                        .SingleOrDefault(item => Equals(item.Header, LocalizationService.Translate("Help")));
                    var shortcutsItem = help?.Items.OfType<MenuItem>()
                        .SingleOrDefault(item => Equals(item.Header, LocalizationService.Translate("Keyboard shortcuts")));
                    Assert(shortcutsItem is not null && shortcutsItem.InputGestureText == "Ctrl+/",
                        "the Configuration Help menu exposes Keyboard shortcuts with its Ctrl+/ gesture");
                    Assert(WpfMenuItems(menu).All(item => item.ToolTip is null),
                        "shared More and Help menu items do not repeat their labels in tooltips");

                    shortcutsItem!.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                    ShortcutsWindow? fromConfig = null;
                    AwaitCondition(() => (fromConfig = app.Windows.OfType<ShortcutsWindow>()
                            .FirstOrDefault(w => w.IsVisible)) is not null,
                        "the Configuration Help entry did not open the shortcuts window", 5000);
                    Assert(fromConfig!.Owner is null && !fromConfig.Topmost
                        && ZoomAppField(app, "_shortcutsWindow") == fromConfig,
                        "Configuration opens the shortcuts window independently");
                    fromConfig.Close();
                    Pump();

                    SetZoomAppField(app, "_settingsWindow", settingsWindow);
                    var footerShortcuts = new ShortcutsWindow(settings);
                    try
                    {
                        footerShortcuts.Show();
                        Pump();
                        footerShortcuts.UpdateLayout();
                        Assert(Element<RadioButton>(settingsWindow, "HotkeysTab").IsChecked != true,
                            "Settings starts away from the Hotkeys tab before the footer action");
                        var footerSettings = Element<Button>(footerShortcuts, "FooterSettingsBtn");
                        footerSettings.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        Pump();
                        Assert(Element<RadioButton>(settingsWindow, "HotkeysTab").IsChecked == true
                            && Element<ScrollViewer>(settingsWindow, "HotkeysPanel").Visibility == Visibility.Visible,
                            "the shortcuts footer button opens Settings on the Hotkeys tab");
                    }
                    finally
                    {
                        if (footerShortcuts.IsVisible)
                            footerShortcuts.Close();
                        SetZoomAppField(app, "_settingsWindow", null);
                        Pump();
                    }
                }
                finally
                {
                    SetZoomAppField(app, "_settingsWindow", null);
                    settingsWindow.Close();
                    Pump();
                    SetZoomAppField(app, "_historyService", null);
                    SetZoomAppField(app, "_imageSearchIndexService", null);
                }
            }

            // App.ShowShortcuts opens one modeless, unowned window and never disables the launcher.
            settings.Settings.InterfaceLanguage = "en";
            settings.Save();
            LocalizationService.ApplyCurrentCulture("en");
            var launchHost = new Window
            {
                Width = 780, Height = 560, Left = 180, Top = 150, ShowInTaskbar = false,
                WindowStyle = WindowStyle.None, Background = Brushes.White
            };
            try
            {
                launchHost.Show();
                Pump();
                launchHost.UpdateLayout();
                IntPtr launchHandle = new System.Windows.Interop.WindowInteropHelper(launchHost).Handle;
                bool closed = false;
                app.ShowShortcuts(launchHost, IntPtr.Zero, () => closed = true);
                ShortcutsWindow? opened = null;
                AwaitCondition(() => (opened = app.Windows.OfType<ShortcutsWindow>()
                        .FirstOrDefault(w => w.IsVisible)) is not null,
                    "App.ShowShortcuts did not open the independent shortcuts window", 5000);
                Pump();
                opened!.UpdateLayout();
                Assert(!closed && opened.Owner is null && !opened.Topmost && IsWindowEnabled(launchHandle),
                    "App.ShowShortcuts opens a modeless, unowned window and leaves other windows enabled");
                Assert(app.Windows.OfType<ShortcutsWindow>().Count() == 1,
                    "App.ShowShortcuts keeps one shortcuts window");
                app.ShowShortcuts(launchHost, IntPtr.Zero);
                Pump();
                Assert(app.Windows.OfType<ShortcutsWindow>().Count() == 1,
                    "App.ShowShortcuts activates the existing window instead of stacking another");
                launchHost.Close();
                Pump();
                Assert(opened.IsVisible && !closed,
                    "the shortcuts window stays open when its launching window closes");
                opened.Close();
                Pump();
                AwaitCondition(() => closed && ZoomAppField(app, "_shortcutsWindow") is null,
                    "closing the shortcuts window runs the closed callback and releases it", 5000);
                Assert(!app.Windows.OfType<ShortcutsWindow>().Any(w => w.IsVisible),
                    "closing the shortcuts window releases its instance");
            }
            finally
            {
                foreach (var stray in app.Windows.OfType<ShortcutsWindow>().ToArray())
                    stray.Close();
                if (launchHost.IsVisible)
                    launchHost.Close();
                Pump();
            }

            // Raw HWND anchors (editor and capture overlay paths) stay modeless too.
            var handleHost = new Window
            {
                Width = 640, Height = 420, Left = 200, Top = 160, ShowInTaskbar = false,
                WindowStyle = WindowStyle.None, Background = Brushes.White
            };
            try
            {
                handleHost.Show();
                Pump();
                handleHost.UpdateLayout();
                IntPtr handle = new System.Windows.Interop.WindowInteropHelper(handleHost).Handle;
                bool closed = false;
                app.ShowShortcuts(null, handle, () => closed = true);
                ShortcutsWindow? opened = null;
                AwaitCondition(() => (opened = app.Windows.OfType<ShortcutsWindow>()
                        .FirstOrDefault(w => w.IsVisible)) is not null,
                    "App.ShowShortcuts did not open from a raw HWND anchor", 5000);
                Pump();
                Assert(opened!.Owner is null && !opened.Topmost && IsWindowEnabled(handle),
                    "a raw HWND anchor opens the modeless shortcuts window without disabling its source");
                opened.Close();
                Pump();
                AwaitCondition(() => closed, "the raw-anchor shortcuts window did not run its closed callback", 5000);

                handleHost.Topmost = true;
                Pump();
                closed = false;
                app.ShowShortcuts(handleHost, IntPtr.Zero, () => closed = true);
                ShortcutsWindow? topMost = null;
                AwaitCondition(() => (topMost = app.Windows.OfType<ShortcutsWindow>()
                        .FirstOrDefault(w => w.IsVisible)) is not null,
                    "App.ShowShortcuts did not open above a topmost overlay anchor", 5000);
                Pump();
                Assert(topMost!.Topmost && topMost.Owner is null && IsWindowEnabled(handle),
                    "a topmost overlay anchor keeps the standalone window above it without ownership");
                topMost.Close();
                Pump();
                AwaitCondition(() => closed, "the topmost-anchor shortcuts window did not run its closed callback", 5000);
            }
            finally
            {
                foreach (var stray in app.Windows.OfType<ShortcutsWindow>().ToArray())
                    stray.Close();
                if (handleHost.IsVisible)
                    handleHost.Close();
                Pump();
            }

            // Tray Help exposes the new entry next to the existing help actions.
            settings.Settings.InterfaceLanguage = "es";
            settings.Save();
            LocalizationService.ApplyCurrentCulture("es");
            var tray = new TrayContextMenuWindow(null!, new System.Drawing.Point(400, 400));
            try
            {
                tray.Show();
                Pump();
                Call(tray, "PanelMenu_Click", tray, new RoutedEventArgs());
                Pump();
                var helpPopup = (System.Windows.Controls.Primitives.Popup)Field(tray, "_panelHelpPopup");
                var helpShell = (Border)helpPopup.Child;
                var helpItems = (StackPanel)helpShell.Child;
                var labels = helpItems.Children.OfType<Button>()
                    .Select(AutomationProperties.GetName)
                    .ToArray();
                Assert(labels.Contains(LocalizationService.Translate("Keyboard shortcuts")),
                    "the tray Help menu opens the keyboard shortcuts sheet in the current language");
                Assert(helpItems.Children.OfType<Button>().All(row => row.ToolTip is null)
                    && Field(tray, "_panelMenuResetRow") is Button resetRow && resetRow.ToolTip is null,
                    "tray More rows and Help actions rely on their labels instead of tooltips");
            }
            finally
            {
                tray.Close();
                Pump();
            }

            var spanishWindow = new ShortcutsWindow(settings);
            try
            {
                spanishWindow.Show();
                Pump();
                spanishWindow.UpdateLayout();
                AssertShortcutsScrollbarGutter(spanishWindow, "Spanish");
                spanishWindow.Width = spanishWindow.MinWidth;
                Pump();
                spanishWindow.UpdateLayout();
                AssertShortcutsScrollbarGutter(spanishWindow, "Spanish at minimum width");
                AssertShortcutsFooterLayout(spanishWindow, "Spanish at minimum width");
                string expectedTitle = LocalizationService.Translate("CyberSnap keyboard shortcuts guide");
                string VisibleText(TextBlock block) => block.Inlines.Count > 0
                    ? string.Concat(block.Inlines.OfType<System.Windows.Documents.Run>().Select(run => run.Text))
                    : block.Text;
                string actualHeader = VisibleText(Element<TextBlock>(spanishWindow, "TitleText"));
                string actualPlaceholder = VisibleText(Element<TextBlock>(spanishWindow, "SearchPlaceholder"));
                string actualFooter = VisibleText(Element<TextBlock>(spanishWindow, "FooterCloseText"));
                string actualSettings = VisibleText(Element<TextBlock>(spanishWindow, "FooterSettingsText"));
                Assert(expectedTitle == "Guía de atajos de teclado de CyberSnap"
                    && spanishWindow.Title == expectedTitle
                    && actualHeader == expectedTitle
                    && actualPlaceholder == LocalizationService.Translate("Search shortcuts...")
                    && actualSettings == LocalizationService.Translate("Keyboard settings")
                    && actualFooter == LocalizationService.Translate("Close"),
                    $"the standalone shortcuts window localizes its title and content (header='{actualHeader}', placeholder='{actualPlaceholder}', settings='{actualSettings}', footer='{actualFooter}')");
            }
            finally
            {
                spanishWindow.Close();
                Pump();
            }

            // Overlay and editor menus expose the entry.
            settings.Settings.InterfaceLanguage = "en";
            settings.Save();
            LocalizationService.ApplyCurrentCulture("en");
            using (var source = new System.Drawing.Bitmap(1000, 800))
            using (var overlay = ConfirmationFixture(source, settings, CyberSnap.Models.CaptureMode.Rectangle, false, false))
            using (var menu = (Forms.ContextMenuStrip)Call(overlay, "BuildConfirmationOptionsMenu")!)
            {
                var item = menu.Items.Cast<Forms.ToolStripItem>()
                    .FirstOrDefault(entry => entry.Name == "keyboard-shortcuts");
                Assert(item is not null && item.Text == LocalizationService.Translate("Keyboard shortcuts"),
                    "the capture confirmation options menu opens the keyboard shortcuts sheet");
            }
        }
        finally
        {
            Application.Current.ThemeMode = previousThemeMode;
            Theme.SetMode(AppThemeMode.Dark);
            Theme.ApplyTo(Application.Current.Resources);
            LocalizationService.ApplyCurrentCulture(previousLanguage);
        }
    }

    private static void AssertShortcutsFooterLayout(Window window, string context)
    {
        var settingsButton = Element<Button>(window, "FooterSettingsBtn");
        var closeButton = Element<Button>(window, "FooterCloseBtn");
        Rect BoundsInWindow(FrameworkElement element) => element
            .TransformToAncestor(window)
            .TransformBounds(new Rect(element.RenderSize));
        var settingsBounds = BoundsInWindow(settingsButton);
        var closeBounds = BoundsInWindow(closeButton);
        Assert(settingsBounds.Width > 0 && closeBounds.Width > 0
            && settingsBounds.Right <= closeBounds.Left
            && !settingsBounds.IntersectsWith(closeBounds),
            $"shortcuts footer places Keyboard settings left of Close without overlap ({context})");
    }

    private static void AssertShortcutsScrollbarGutter(Window window, string context)
    {
        var scroll = Element<ScrollViewer>(window, "GroupsScroll");
        var panel = Element<StackPanel>(window, "GroupsPanel");
        var verticalBar = Descendants(scroll)
            .OfType<System.Windows.Controls.Primitives.ScrollBar>()
            .FirstOrDefault(bar => bar.Orientation == Orientation.Vertical && bar.IsVisible);
        Assert(verticalBar is not null, $"shortcuts window shows a vertical scrollbar ({context})");
        Rect BoundsInWindow(FrameworkElement element) => element
            .TransformToAncestor(window)
            .TransformBounds(new Rect(element.RenderSize));
        var barBounds = BoundsInWindow(verticalBar!);
        var chipStyle = (Style)window.FindResource("ShortcutKeyChip");
        var chipBounds = Descendants(panel)
            .OfType<Border>()
            .Where(border => ReferenceEquals(border.Style, chipStyle))
            .Select(BoundsInWindow)
            .ToArray();
        var scale = Element<Border>(window, "OuterBorder").LayoutTransform.Value.M11;
        var gutter = chipBounds.Length == 0
            ? 0
            : (barBounds.Left - chipBounds.Max(bounds => bounds.Right)) / scale;
        Assert(chipBounds.Length > 0
            && chipBounds.All(bounds => !bounds.IntersectsWith(barBounds))
            && gutter >= 8,
            $"shortcut badges keep a {gutter:0.0} px gutter before the vertical scrollbar ({context})");
    }

    private static IEnumerable<MenuItem> WpfMenuItems(ItemsControl? container)
    {
        if (container is null)
            yield break;
        foreach (var item in container.Items.OfType<MenuItem>())
        {
            yield return item;
            foreach (var child in WpfMenuItems(item))
                yield return child;
        }
    }

    private static KeyEventArgs ShortcutKeyEvent(Window window, Key key) =>
        new(Keyboard.PrimaryDevice, PresentationSource.FromVisual(window), Environment.TickCount, key)
        {
            RoutedEvent = Keyboard.PreviewKeyDownEvent
        };
}
