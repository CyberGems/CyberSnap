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
                try
                {
                    foreach (var window in new Window[] { widget, tray })
                    {
                        window.Show(); Pump();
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
                        Assert(ReferenceEquals(button.Style, Application.Current.FindResource("UpdateNoticeButtonStyle")),
                            "widget and tray reuse the same update button style");
                        Assert(button.ActualWidth == 28 && button.ActualHeight == 28 && button.MinWidth == 0,
                            $"update shortcut stays compact without global button minimums (window={window.GetType().Name}, theme={theme}, language={language.Code}, width={button.ActualWidth}, height={button.ActualHeight}, minWidth={button.MinWidth})");
                        Assert(button.Template.FindName("UpdateNoticeArrow", button) is Path
                            && !VisualDescendants(button).OfType<Ellipse>().Any(), "update shortcut uses a down arrow instead of an LED");
                        Assert(!string.IsNullOrWhiteSpace(AutomationProperties.GetName(button)), "update shortcut has a localized accessible name");
                        Assert(button.Foreground is SolidColorBrush ink && ink.Color == Theme.Success,
                            "update shortcut ink follows the active theme");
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
