using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using CyberSnap.Models;
using CyberSnap.Services;
using CyberSnap.UI;
using CyberSnap.UI.Controls;

internal static partial class Program
{
    /// <summary>
    /// Drives the accent row in Settings and in the wizard: it has to list one
    /// swatch per tint, preselect the stored one, save a pick, and honour the
    /// active tint on Dark, Gray and Light (including Silver for monochrome gray).
    /// This is the check that would have caught a swatch row that renders but
    /// never reaches the settings file.
    /// </summary>
    private static void CheckAccentTint(string temp, string? renderDirectory)
    {
        string originalLanguage = LocalizationService.CurrentLanguageSetting;
        try
        {
            using var settings = new SettingsService(Path.Combine(temp, "accent-tint.json"));
            settings.Settings.InterfaceLanguage = "en";
            settings.Settings.DisableAnimations = true;
            settings.Settings.ThemeMode = AppThemeMode.Dark;
            settings.Settings.AccentTint = "coral";
            settings.Save(); settings.FlushPendingWrites();

            LocalizationService.ApplyCurrentCulture("en");
            UiScale.Set(1);
            Theme.SetMode(AppThemeMode.Dark);
            Theme.SetTint("coral");

            using var history = new HistoryService();
            using var search = new ImageSearchIndexService();
            var window = new SettingsWindow(settings, history, search);
            try
            {
                window.Show(); Pump();

                var host = Element<StackPanel>(window, "TintSwatchHost");
                Assert(host.Children.Count == CyberSnap.UI.Tints.All.Length,
                    $"settings lists all {CyberSnap.UI.Tints.All.Length} accent swatches");

                // Each swatch is colour-only, so its shared tooltip and accessible
                // name must both carry the localized tint name.
                foreach (RadioButton swatch in host.Children.OfType<RadioButton>())
                {
                    var id = (string)swatch.Tag!;
                    var label = LocalizationService.Translate(id);
                    Assert(swatch.ToolTip?.ToString() == label,
                        $"the {id} swatch exposes its localized name as its tooltip");
                    Assert(System.Windows.Automation.AutomationProperties.GetName(swatch) == label,
                        $"the {id} swatch exposes the same name to assistive tech");
                }

                // Theme and tint live in one shared card with the standard titles
                // and helpers; the theme cards no longer sit in their own row.
                Assert(Element<FrameworkElement>(window, "ThemeSettingRow").Parent
                        == Element<FrameworkElement>(window, "TintSettingRow").Parent,
                    "theme and accent tint share one card container");

                var checkedSwatches = host.Children.OfType<RadioButton>().Where(r => r.IsChecked == true).ToList();
                Assert(checkedSwatches.Count == 1 && (string?)checkedSwatches[0].Tag == "coral",
                    "settings preselects the stored tint");

                // Picking another swatch has to reach the settings service.
                var violet = host.Children.OfType<RadioButton>()
                    .First(r => (string?)r.Tag == "violet");
                violet.IsChecked = true; Pump();
                Assert(settings.Settings.AccentTint == "violet", "picking a swatch persists the tint");
                Assert(Theme.TintId == "violet", "picking a swatch repaints the live accent");

                // The accent has to change with it, which is what the eye sees.
                var violetTint = CyberSnap.UI.Tints.Resolve("violet");
                var coral = CyberSnap.UI.Tints.Resolve("coral");
                Assert(Theme.Accent != coral.Dark, "the painted accent follows the picked tint");

                // The selected theme card's highlight is the most visible element
                // in the panel and it carried the accent from the moment the card
                // was built. A tint change has to repaint it, not wait for the
                // theme itself to be switched.
                var cards = Descendants<ThemeCard>(window).ToList();
                var selectedCard = cards.FirstOrDefault(c => c.IsChecked == true)
                    ?? throw new InvalidOperationException("FAIL: no theme card is selected");
                var highlight = selectedCard.HighlightBrush as SolidColorBrush;
                Assert(highlight is not null && highlight.Color == violetTint.Dark,
                    "the selected theme card repaints its highlight on a tint change");

                var otherTint = CyberSnap.UI.Tints.Resolve("amber");
                var amber = host.Children.OfType<RadioButton>().First(r => (string?)r.Tag == "amber");
                amber.IsChecked = true; Pump();
                var amberHighlight = (selectedCard.HighlightBrush as SolidColorBrush)?.Color;
                Assert(amberHighlight == otherTint.Dark,
                    "the highlight follows every tint change, not only the first");

                // Gray honours the active tint too, and keeps swatches enabled so
                // users can switch freely or pick Silver for monochrome gray.
                var cyanTint = CyberSnap.UI.Tints.Resolve(CyberSnap.UI.Tints.DefaultId);
                settings.Settings.ThemeMode = AppThemeMode.Grayscale;
                Theme.SetMode(AppThemeMode.Grayscale);
                Call(window, "UpdateTintAvailability"); Pump();
                Assert(host.Children.OfType<RadioButton>().All(r => r.IsEnabled),
                    "the accent row stays enabled on the Gray theme");
                var hint = Element<FrameworkElement>(window, "TintSettingHint");
                Assert(Math.Abs(hint.Opacity - 1.0) < 0.01,
                    "the accent hint stays at full opacity on the Gray theme");
                Assert(Theme.Accent == otherTint.Dark,
                    "the Gray theme preserves the active accent tint");
                Assert(Theme.PreviewPalette(AppThemeMode.Grayscale).Accent == otherTint.Dark,
                    "the Gray preview card reflects the active accent tint");
                Assert(Theme.BrandAccent == cyanTint.Dark,
                    "the brand accent stays signature cyan when a non-cyan tint is active");

                var silverTint = CyberSnap.UI.Tints.Resolve("silver");
                var silverSwatch = host.Children.OfType<RadioButton>().First(r => (string?)r.Tag == "silver");
                silverSwatch.IsChecked = true; Pump();
                Assert(settings.Settings.AccentTint == "silver",
                    "picking Silver on Gray persists the tint");
                Assert(Theme.Accent == silverTint.Dark,
                    "picking Silver switches the Gray theme to monochrome silver");
                Assert(Theme.BrandAccent == cyanTint.Dark,
                    "the brand accent stays signature cyan when Silver is selected");

                settings.Settings.ThemeMode = AppThemeMode.Dark;
                Theme.SetMode(AppThemeMode.Dark);
                Call(window, "UpdateTintAvailability"); Pump();
                Assert(host.Children.OfType<RadioButton>().All(r => r.IsEnabled),
                    "the accent row stays enabled when leaving Gray");
                Assert(Theme.Accent == silverTint.Dark,
                    "leaving Gray preserves the selected tint");

                Render(window, renderDirectory, "accent-tint-settings.png");

                // The pale face paints the darkened value, so the row has to show
                // it too instead of advertising the bright dark-face colour.
                settings.Settings.ThemeMode = AppThemeMode.Light;
                Theme.SetMode(AppThemeMode.Light);
                Call(window, "UpdateTintAvailability"); Pump();
                Assert(Theme.Accent == silverTint.Light, "the pale face paints the tint's darkened value");
                Assert(Theme.BrandAccent == cyanTint.Light, "the brand accent keeps light-face cyan on Light");
                Render(window, renderDirectory, "accent-tint-settings-light.png");
            }
            finally
            {
                window.Close();
            }

            // The wizard offers the same palette, so the first-run flow is not
            // stuck with the default accent.
            settings.Settings.AccentTint = "rose";
            settings.Settings.ThemeMode = AppThemeMode.Dark;
            settings.Save(); settings.FlushPendingWrites();
            Theme.SetMode(AppThemeMode.Dark);
            Theme.SetTint("rose");

            var wizard = new SetupWizard(settings);
            try
            {
                wizard.Show(); Pump();
                var wizardHost = Element<StackPanel>(wizard, "WizTintSwatchHost");
                Assert(wizardHost.Children.Count == CyberSnap.UI.Tints.All.Length,
                    "the wizard lists the same accent swatches as settings");
                var wizardChecked = wizardHost.Children.OfType<RadioButton>().Where(r => r.IsChecked == true).ToList();
                Assert(wizardChecked.Count == 1 && (string?)wizardChecked[0].Tag == "rose",
                    "the wizard preselects the stored tint");
                foreach (RadioButton swatch in wizardHost.Children.OfType<RadioButton>())
                {
                    var id = (string)swatch.Tag!;
                    var label = LocalizationService.Translate(id);
                    Assert(swatch.ToolTip?.ToString() == label,
                        $"the wizard {id} swatch exposes its localized name as its tooltip");
                }
                settings.Settings.ThemeMode = AppThemeMode.Grayscale;
                Theme.SetMode(AppThemeMode.Grayscale);
                Call(wizard, "UpdateWizTintAvailability"); Pump();
                Assert(wizardHost.Children.OfType<RadioButton>().All(r => r.IsEnabled),
                    "the wizard accent swatches stay enabled on the Gray theme");
                // The row sits below the fold and the page fades in on navigation,
                // so a screenshot here would capture an empty shell. The assertions
                // above already prove the wizard builds and preselects the row; the
                // Settings screenshot covers how the same control paints.
            }
            finally
            {
                wizard.Close();
            }

            settings.Settings.AccentTint = "cyan";
            settings.Settings.ThemeMode = AppThemeMode.Dark;
            settings.Save(); settings.FlushPendingWrites();
            Theme.SetMode(AppThemeMode.Dark);
            Theme.SetTint("cyan");
        }
        finally
        {
            LocalizationService.ApplyCurrentCulture(originalLanguage);
        }
    }

    /// <summary>Every descendant of the given type, in visual-tree order.</summary>
    private static IEnumerable<T> Descendants<T>(DependencyObject root) where T : DependencyObject
    {
        for (var i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = System.Windows.Media.VisualTreeHelper.GetChild(root, i);
            if (child is T match) yield return match;
            foreach (var nested in Descendants<T>(child)) yield return nested;
        }
    }
}
