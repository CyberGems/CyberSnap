using System.Reflection;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using CyberSnap.Models;
using CyberSnap.Services;
using CyberSnap.UI;

internal static partial class Program
{
    private static void CheckUpdateShortcuts(string temp, string? renderDirectory)
    {
        string originalLanguage = LocalizationService.CurrentLanguageSetting;
        try
        {
            foreach (var theme in new[] { AppThemeMode.Dark, AppThemeMode.Grayscale, AppThemeMode.Light })
            foreach (var language in LocalizationService.Languages)
            {
                using var settings = new SettingsService(System.IO.Path.Combine(temp, $"update-{theme}-{language.Code}.json"));
                settings.Settings.InterfaceLanguage = language.Code;
                settings.Settings.ThemeMode = theme;
                settings.Settings.DisableAnimations = true;
                settings.Save(); settings.FlushPendingWrites();
                Theme.SetMode(theme);
                LocalizationService.ApplyCurrentCulture(language.Code);
                var widget = new CaptureWidgetWindow(settings);
                var tray = new TrayContextMenuWindow(null!, new System.Drawing.Point(400, 400));
                // Keep the layout measurements independent of foreground activity on the shared desktop:
                // the real tray panel closes itself when another window takes focus.
                tray.Deactivated -= (EventHandler)Delegate.CreateDelegate(typeof(EventHandler), tray,
                    typeof(TrayContextMenuWindow).GetMethod("Window_Deactivated", BindingFlags.Instance | BindingFlags.NonPublic)!);
                try
                {
                    foreach (var window in new Window[] { widget, tray })
                    {
                        window.Show();
                        AwaitCondition(() => window.IsLoaded && window.IsVisible,
                            $"{window.GetType().Name} did not finish opening ({theme}, {language.Code})", 3000);
                        if (window == widget)
                        {
                            GetField<System.Windows.Threading.DispatcherTimer>(widget, "_activeMonitorTimer").Stop();
                            SetField(widget, "_contextMenuOpen", true);
                            SetField(widget, "_isExpanded", true);
                            widget.PositionWindow(); Pump();
                        }
                        var button = Element<Button>(window, "UpdateLed");
                        button.Visibility = Visibility.Visible;
                        window.UpdateLayout();
                        button.ApplyTemplate();
                        Pump();
                        button.UpdateLayout();
                        PumpUntilLaidOut(window, button);
                        Assert(button.IsVisible && button.ActualWidth > 0 && button.ActualHeight > 0,
                            $"{window.GetType().Name} laid out the update shortcut before measuring it (theme={theme}, language={language.Code}, size={button.ActualWidth}x{button.ActualHeight}, windowVisible={window.IsVisible})");
                        Assert(ReferenceEquals(button.Style, Application.Current.FindResource("UpdateNoticeButtonStyle")),
                            "widget and tray reuse the same update button style");
                        // The suite standard sizes this control from the header buttons beside it,
                        // never from a number picked here, so the test reads the real sibling.
                        var sibling = Element<Button>(window, window == widget ? "WidgetMoreButton" : "PanelMenuBtn");
                        sibling.UpdateLayout();
                        PumpUntilLaidOut(window, sibling);
                        Assert(button.ActualWidth == sibling.ActualWidth
                            && button.ActualHeight == sibling.ActualHeight
                            && button.MinWidth == 0,
                            $"update shortcut matches the header buttons beside it (window={window.GetType().Name}, theme={theme}, language={language.Code}, width={button.ActualWidth}, height={button.ActualHeight}, sibling={sibling.ActualWidth}x{sibling.ActualHeight}, minWidth={button.MinWidth})");
                        Assert(button.Template.FindName("UpdateNoticeArrow", button) is Path
                            && !VisualDescendants(button).OfType<Ellipse>().Any(), "update shortcut uses a down arrow instead of an LED");
                        Assert(!string.IsNullOrWhiteSpace(AutomationProperties.GetName(button)), "update shortcut has a localized accessible name");
                        // The accent, not the green "saved" state: a pending update is a notice.
                        Assert(button.Foreground is SolidColorBrush ink && ink.Color == Theme.Accent,
                            "update shortcut ink follows the theme accent");
                        Assert(button.IsVisible, "update shortcut is visible inside its actual surface");
                        Render(window, renderDirectory, $"update-shortcut-{window.GetType().Name}-{theme}-{language.Code}.png");
                        window.Hide();
                    }
                }
                finally { widget.Close(); tray.Close(); Pump(); }
            }
        }
        finally
        {
            Theme.SetMode(AppThemeMode.Dark);
            LocalizationService.ApplyCurrentCulture(originalLanguage);
        }
    }
}
