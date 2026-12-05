using System.IO;
using System.Windows;
using System.Windows.Controls;
using CyberSnap.Models;
using CyberSnap.Services;
using CyberSnap.UI;

internal static partial class Program
{
    /// <summary>
    /// Drives the accent row in Settings and in the wizard: it has to list one
    /// swatch per tint, preselect the stored one, save a pick, and dim the row
    /// on the Gray theme. This is the check that would have caught a swatch row
    /// that renders but never reaches the settings file.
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
            settings.Settings.AccentTint = "teal";
            settings.Save(); settings.FlushPendingWrites();

            LocalizationService.ApplyCurrentCulture("en");
            UiScale.Set(1);
            Theme.SetMode(AppThemeMode.Dark);
            Theme.SetTint("teal");

            using var history = new HistoryService();
            using var search = new ImageSearchIndexService();
            var window = new SettingsWindow(settings, history, search);
            try
            {
                window.Show(); Pump();

                var host = Element<StackPanel>(window, "TintSwatchHost");
                Assert(host.Children.Count == CyberSnap.UI.Tints.All.Length,
                    $"settings lists all {CyberSnap.UI.Tints.All.Length} accent swatches");

                var checkedSwatches = host.Children.OfType<RadioButton>().Where(r => r.IsChecked == true).ToList();
                Assert(checkedSwatches.Count == 1 && (string?)checkedSwatches[0].Tag == "teal",
                    "settings preselects the stored tint");

                // Picking another swatch has to reach the settings service.
                var violet = host.Children.OfType<RadioButton>()
                    .First(r => (string?)r.Tag == "violet");
                violet.IsChecked = true; Pump();
                Assert(settings.Settings.AccentTint == "violet", "picking a swatch persists the tint");
                Assert(Theme.TintId == "violet", "picking a swatch repaints the live accent");

                // The accent has to change with it, which is what the eye sees.
                var teal = CyberSnap.UI.Tints.Resolve("teal");
                Assert(Theme.Accent != teal.Dark, "the painted accent follows the picked tint");

                // Gray is monochrome: the row stays visible but unusable.
                settings.Settings.ThemeMode = AppThemeMode.Grayscale;
                Theme.SetMode(AppThemeMode.Grayscale);
                Call(window, "UpdateTintAvailability"); Pump();
                Assert(host.Children.OfType<RadioButton>().All(r => !r.IsEnabled),
                    "the accent row is disabled on the Gray theme");

                settings.Settings.ThemeMode = AppThemeMode.Dark;
                Theme.SetMode(AppThemeMode.Dark);
                Call(window, "UpdateTintAvailability"); Pump();
                Assert(host.Children.OfType<RadioButton>().All(r => r.IsEnabled),
                    "the accent row returns when the theme leaves Gray");

                Render(window, renderDirectory, "accent-tint-settings.png");

                // The pale face paints the darkened value, so the row has to show
                // it too instead of advertising the bright dark-face colour.
                settings.Settings.ThemeMode = AppThemeMode.Light;
                Theme.SetMode(AppThemeMode.Light);
                Call(window, "UpdateTintAvailability"); Pump();
                var lightTint = CyberSnap.UI.Tints.Resolve("violet");
                Assert(Theme.Accent == lightTint.Light, "the pale face paints the tint's darkened value");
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
}
