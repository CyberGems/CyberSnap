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
                    var cards = Element<System.Windows.Controls.Primitives.UniformGrid>(wizard, "WizLanguageCardsHost")
                        .Children.OfType<System.Windows.Controls.RadioButton>()
                        .ToDictionary(card => (string)card.Tag!);
                    var english = cards["en"];
                    var spanish = cards["es"];

                    spanish.IsChecked = true; Pump();
                    Assert(changes == 1, "a wizard language change reaches the app-wide handler");

                    english.IsChecked = true; Pump();
                    Assert(changes == 2, "restoring the language notifies again");
                }
                finally
                {
                    wizard.Close();
                }

                // Code-populated lists must be rebuilt, because ApplyTo caches
                // the already-translated item text as its translation source.
                Call(window, "LoadOcrTab");
                Pump();

                var languageCombo = Element<ComboBox>(window, "InterfaceLanguageCombo");
                var french = languageCombo.Items.OfType<ComboBoxItem>().First(item => (string?)item.Tag == "fr");
                languageCombo.SelectedItem = french; Pump();

                var ocrLanguage = Element<ComboBox>(window, "OcrLanguageCombo");
                Assert(ocrLanguage.Items.Count > 0 &&
                    (string)((ComboBoxItem)ocrLanguage.Items[0]).Content == LocalizationService.Translate("Auto (system language)"),
                    "OCR language list is rebuilt in the new language");

                var toastMonitor = Element<ComboBox>(window, "ToastMonitorCombo");
                Assert(toastMonitor.Items.Count > 1, "toast monitor list stays populated");
                var monitorTemplate = LocalizationService.Translate("Monitor {0} ({1})");
                var monitorPrefix = monitorTemplate[..monitorTemplate.IndexOf("{0}", StringComparison.Ordinal)];
                Assert(((ComboBoxItem)toastMonitor.Items[^1]).Content.ToString()!.StartsWith(monitorPrefix, StringComparison.Ordinal),
                    "toast monitor labels are rebuilt in the new language");

                var burgerMenu = window.SettingsTitleBar.BurgerBtn.ContextMenu;
                Assert(burgerMenu is not null &&
                    burgerMenu.Items.OfType<MenuItem>().Any(item =>
                        item.Header?.ToString()?.StartsWith(LocalizationService.Translate("Capture Gallery"), StringComparison.Ordinal) == true),
                    "title-bar action menu is rebuilt in the new language");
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
