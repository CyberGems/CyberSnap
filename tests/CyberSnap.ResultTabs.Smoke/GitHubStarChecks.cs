using System.Reflection;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using CyberSnap.Helpers;
using CyberSnap.Models;
using CyberSnap.Services;
using CyberSnap.UI;
using CyberSnap.UI.Controls;

internal static partial class Program
{
    private static void CheckGitHubStarSurfaces(SettingsService settings, string? renders)
    {
        string languageBefore = LocalizationService.CurrentLanguageSetting;
        string settingBefore = settings.Settings.InterfaceLanguage;
        var themeBefore = settings.Settings.ThemeMode;
        try
        {
            Assert(FluentIcons.HasIcon("star"), "the shared icon catalog supplies the star");
            foreach (var theme in new[] { AppThemeMode.Dark, AppThemeMode.Grayscale, AppThemeMode.Light })
            foreach (string language in new[] { "en", "es" })
            {
                settings.Settings.InterfaceLanguage = language;
                settings.Settings.ThemeMode = theme;
                Theme.SetMode(theme);
                LocalizationService.ApplyCurrentCulture(language);
                string expectedStar = language == "es" ? "Dar una estrella en GitHub" : "Star on GitHub";
                string expectedHelp = language == "es" ? "Ayuda" : "Help";
                string expectedShortcuts = language == "es" ? "Atajos de teclado" : "Keyboard shortcuts";
                string context = $"{theme}-{language}";
                var about = new AboutWindow(settings) { Width = 600, Height = 680 };
                try
                {
                    about.Show();
                    Pump();
                    Assert(LocalizationService.CurrentLanguageCode == language, "the fixture retains the requested UI language: " + context);
                    var star = Element<Button>(about, "AboutFooterStarBtn");
                    Assert(AutomationProperties.GetName(star) == expectedStar, "About star has an explicit accessible name: " + context);
                    Assert(star.IsVisible && star.ActualWidth > 0, "About exposes a star button: " + context);
                    Assert((string)star.ToolTip == expectedStar, "About star is localized: " + context);
                    var bounds = AboutBounds(star, about);
                    Assert(!bounds.IntersectsWith(AboutBounds(Element<Button>(about, "AboutFooterGithubBtn"), about)), "About footer links do not overlap: " + context);
                    Render(about, renders, "github-about-" + context + ".png");

                    var title = new CyberSnapTitleBar();
                    var buildHelp = typeof(CyberSnapTitleBar).GetMethod("CreateHelpSubmenu", BindingFlags.Instance | BindingFlags.NonPublic)!;
                    var help = (MenuItem)buildHelp.Invoke(title, new object?[] { new ContextMenu() })!;
                    var helpItems = help.Items.OfType<MenuItem>().ToList();
                    Assert(helpItems.Count > 0 && (string)helpItems[0].Header == expectedShortcuts,
                        "titlebar Help follows the standard order: " + context);
                    var starItem = helpItems.SingleOrDefault(item => (string)item.Header == expectedStar);
                    var starIndex = starItem is null ? -1 : help.Items.IndexOf(starItem);
                    Assert(starItem is not null && starIndex > 0 && help.Items[starIndex - 1] is Separator,
                        "titlebar star keeps its own separator inside Help: " + context);
                }
                finally { about.Close(); Pump(); }

                var tray = new TrayContextMenuWindow(null!, new System.Drawing.Point(400, 400));
                try
                {
                    tray.Show();
                    Pump();
                    Call(tray, "PanelMenu_Click", tray, new RoutedEventArgs());
                    Pump();
                    var popup = (Popup)typeof(TrayContextMenuWindow).GetField("_panelPopup", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(tray)!;
                    Assert(popup.IsOpen, "tray More opens: " + context);
                    var shell = (Border)popup.Child;
                    var rows = (StackPanel)shell.Child;
                    var helpRow = (Button)rows.Children[^1];
                    Assert(AutomationProperties.GetName(helpRow) == expectedHelp, "tray More contains Help: " + context);
                    helpRow.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    Pump();
                    var helpPopup = (Popup)typeof(TrayContextMenuWindow)
                        .GetField("_panelHelpPopup", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(tray)!;
                    var helpShell = (Border)helpPopup.Child;
                    var helpItems = (StackPanel)helpShell.Child;
                    Assert(helpPopup.IsOpen && helpShell.IsVisible, "tray Help opens as a flyout beside More: " + context);
                    var starButton = helpItems.Children.OfType<Button>()
                        .SingleOrDefault(button => AutomationProperties.GetName(button) == expectedStar);
                    var starChildIndex = starButton is null ? -1 : helpItems.Children.IndexOf(starButton);
                    Assert(helpItems.Children[0] is Button firstButton
                        && AutomationProperties.GetName(firstButton) == expectedShortcuts,
                        "tray Help follows the standard order: " + context);
                    Assert(starButton is not null && starChildIndex > 0
                        && helpItems.Children[starChildIndex - 1] is Border divider && divider.Height == 1,
                        "tray star keeps its own separator inside Help: " + context);
                    Render(helpShell, renders, "github-tray-help-" + context + ".png");
                }
                finally { tray.Close(); Pump(); }
            }
        }
        finally
        {
            settings.Settings.InterfaceLanguage = settingBefore;
            settings.Settings.ThemeMode = themeBefore;
            LocalizationService.ApplyCurrentCulture(languageBefore);
            Theme.SetMode(themeBefore);
        }
    }
}
