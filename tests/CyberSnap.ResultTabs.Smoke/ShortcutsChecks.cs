using System.IO;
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
    private static void CheckShortcuts(string temp, string? renders = null)
    {
        string previousLanguage = LocalizationService.CurrentLanguageSetting;
        try
        {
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
                    Assert(window.Title == LocalizationService.Translate("CyberSnap · Keyboard shortcuts"),
                        $"shortcuts window title is localized ({theme})");
                    var search = Element<TextBox>(window, "SearchBox");
                    var panel = Element<StackPanel>(window, "GroupsPanel");
                    var empty = Element<TextBlock>(window, "EmptyText");
                    var scroll = Element<ScrollViewer>(window, "GroupsScroll");
                    var clear = Element<Button>(window, "ClearSearchBtn");
                    var close = Element<Button>(window, "CloseBtn");
                    var footerClose = Element<Button>(window, "FooterCloseBtn");
                    Assert(AutomationProperties.GetName(search) == LocalizationService.Translate("Search shortcuts...")
                        && AutomationProperties.GetName(close) == LocalizationService.Translate("Close")
                        && AutomationProperties.GetName(footerClose) == LocalizationService.Translate("Close"),
                        $"shortcuts window exposes accessible names ({theme})");
                    Assert(AutomationProperties.GetAcceleratorKey(footerClose) == "Esc",
                        $"shortcuts footer close advertises Esc ({theme})");
                    Assert(window.ActualWidth > 0 && window.ActualHeight > 0
                        && panel.Children.Count > 1 && scroll.Visibility == Visibility.Visible
                        && empty.Visibility == Visibility.Collapsed,
                        $"shortcuts window renders grouped rows ({theme})");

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

            // Clicking the veil dismisses the modal sheet; the veil matches the suite dim values,
            // and a host-configured sheet covers that host with the centered card above the veil.
            foreach (var theme in new[] { AppThemeMode.Dark, AppThemeMode.Light })
            {
                Theme.SetMode(theme);
                Theme.ApplyTo(Application.Current.Resources);
                var host = new Window { Width = 900, Height = 650, Left = 200, Top = 120, ShowInTaskbar = false };
                ShortcutsWindow? sheet = null;
                try
                {
                    host.Show();
                    Pump();
                    sheet = new ShortcutsWindow(settings, host);
                    sheet.Show();
                    Pump();
                    sheet.UpdateLayout();
                    var veil = Element<Border>(sheet, "Veil");
                    var card = Element<Border>(sheet, "CardFrame");
                    var color = ((SolidColorBrush)veil.Background).Color;
                    Assert(color == Color.FromArgb((byte)Math.Round((theme == AppThemeMode.Dark ? 0.52 : 0.36) * 255), 0, 0, 0),
                        $"shortcuts veil matches the suite dim strength ({theme})");
                    Assert(sheet.Left <= host.Left + 1 && sheet.Top <= host.Top + 1
                        && sheet.ActualWidth >= host.ActualWidth - 2 && sheet.ActualHeight >= host.ActualHeight - 2,
                        $"shortcuts sheet covers the host window ({theme})");
                    Assert(card.ActualWidth > 0 && card.ActualWidth < sheet.ActualWidth
                        && card.ActualHeight > 0 && card.ActualHeight < sheet.ActualHeight,
                        $"shortcuts card stays centered inside the veil ({theme})");
                    var click = new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left)
                    {
                        RoutedEvent = UIElement.MouseLeftButtonDownEvent
                    };
                    veil.RaiseEvent(click);
                    Pump();
                    Assert(!sheet.IsVisible && click.Handled, $"clicking outside dismisses the shortcuts sheet ({theme})");
                }
                finally
                {
                    if (sheet is { IsVisible: true })
                        sheet.Close();
                    host.Close();
                    Pump();
                }
            }

            // App.ShowShortcuts runs the real modal loop for WPF owners and raw HWND owners.
            settings.Settings.InterfaceLanguage = "en";
            settings.Save();
            LocalizationService.ApplyCurrentCulture("en");
            var modalHost = new Window
            {
                Width = 780, Height = 560, Left = 180, Top = 150, ShowInTaskbar = false,
                WindowStyle = WindowStyle.None, Background = Brushes.White
            };
            try
            {
                modalHost.Show();
                Pump();
                modalHost.UpdateLayout();
                IntPtr modalHostHandle = new System.Windows.Interop.WindowInteropHelper(modalHost).Handle;
                var app = (CyberSnap.App)Application.Current;
                foreach (var mode in new[] { "window", "handle" })
                {
                    bool closed = false;
                    ShortcutsWindow? opened = null;
                    bool coversHost = false;
                    Exception? timerFailure = null;
                    int ticks = 0;
                    var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(25) };
                    timer.Tick += (_, _) =>
                    {
                        try
                        {
                            opened = app.Windows.OfType<ShortcutsWindow>().FirstOrDefault(w => w.IsVisible);
                            if (opened is null)
                            {
                                if (++ticks > 200)
                                {
                                    timer.Stop();
                                    timerFailure = new TimeoutException($"App.ShowShortcuts did not open the modal sheet ({mode})");
                                }
                                return;
                            }
                            timer.Stop();
                            opened.UpdateLayout();
                            coversHost = opened.Left <= modalHost.Left + 2 && opened.Top <= modalHost.Top + 2
                                && opened.ActualWidth >= modalHost.ActualWidth - 3
                                && opened.ActualHeight >= modalHost.ActualHeight - 3;
                            var veil = Element<Border>(opened, "Veil");
                            var click = new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left)
                            {
                                RoutedEvent = UIElement.MouseLeftButtonDownEvent
                            };
                            veil.RaiseEvent(click);
                        }
                        catch (Exception ex)
                        {
                            timer.Stop();
                            timerFailure = ex;
                        }
                    };
                    timer.Start();
                    try
                    {
                        if (mode == "window")
                            app.ShowShortcuts(modalHost, IntPtr.Zero, () => closed = true);
                        else
                            app.ShowShortcuts(null, modalHostHandle, () => closed = true);
                        AwaitCondition(() => closed || timerFailure is not null,
                            $"App.ShowShortcuts modal did not close ({mode})", 5000);
                    }
                    finally
                    {
                        timer.Stop();
                    }
                    if (timerFailure is not null)
                        throw timerFailure;
                    Assert(opened is not null && coversHost && closed,
                        $"App.ShowShortcuts opens a host-covering modal sheet and runs its closed callback ({mode})");
                    Assert(!app.Windows.OfType<ShortcutsWindow>().Any(w => w.IsVisible),
                        $"App.ShowShortcuts closes and releases its modal sheet ({mode})");
                }
            }
            finally
            {
                modalHost.Close();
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
            }
            finally
            {
                tray.Close();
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
            Theme.SetMode(AppThemeMode.Dark);
            Theme.ApplyTo(Application.Current.Resources);
            LocalizationService.ApplyCurrentCulture(previousLanguage);
        }
    }

    private static KeyEventArgs ShortcutKeyEvent(Window window, Key key) =>
        new(Keyboard.PrimaryDevice, PresentationSource.FromVisual(window), Environment.TickCount, key)
        {
            RoutedEvent = Keyboard.PreviewKeyDownEvent
        };
}
