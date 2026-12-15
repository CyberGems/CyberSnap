using System.IO;
using System.Linq;
using System.Windows.Controls;
using CyberSnap.Models;
using CyberSnap.Services;
using CyberSnap.UI;

internal static partial class Program
{
    /// <summary>
    /// The setup wizard can change the interface language while Settings is
    /// open behind it. That switch has to reach the app-wide localization
    /// handler, or every other open window keeps the previous language.
    /// </summary>
    private static void CheckSetupWizardLanguagePropagation(string temp)
    {
        string originalLanguage = LocalizationService.CurrentLanguageSetting;
        try
        {
            using var settings = new SettingsService(Path.Combine(temp, "setup-language.json"));
            settings.Settings.InterfaceLanguage = "en";
            settings.Settings.DisableAnimations = true;
            settings.Save();
            settings.FlushPendingWrites();

            LocalizationService.ApplyCurrentCulture("en");
            UiScale.Set(1);
            Theme.SetMode(AppThemeMode.Dark);

            using var history = new HistoryService();
            using var search = new ImageSearchIndexService();
            var window = new SettingsWindow(settings, history, search);
            try
            {
                window.Show(); Pump();

                var changes = 0;
                window.LocalizationChanged += () => changes++;

                var wizard = window.CreateSetupWizard();
                try
                {
                    wizard.Show(); Pump();
                    var combo = Element<ComboBox>(wizard, "WizLanguageCombo");
                    var english = combo.Items.OfType<ComboBoxItem>().First(item => (string?)item.Tag == "en");
                    var spanish = combo.Items.OfType<ComboBoxItem>().First(item => (string?)item.Tag == "es");

                    combo.SelectedItem = spanish; Pump();
                    Assert(changes == 1, "a wizard language change reaches the app-wide handler");

                    combo.SelectedItem = english; Pump();
                    Assert(changes == 2, "restoring the language notifies again");
                }
                finally
                {
                    wizard.Close();
                }
            }
            finally
            {
                window.Close();
            }
        }
        finally
        {
            LocalizationService.ApplyCurrentCulture(originalLanguage);
        }
    }
}
