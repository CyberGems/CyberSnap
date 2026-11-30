using System.Runtime.ExceptionServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using CyberSnap.Services;

namespace CyberSnap.Tests;

/// <summary>
/// ApplyTo has to localize the accessibility names declared in XAML, and a second
/// pass after a language change has to translate the original text again instead
/// of treating the previous translation as a new source string.
/// </summary>
public class AutomationLocalizationTests
{
    [Fact]
    public void AppliesAndReappliesAutomationTranslationFromTheCachedSource()
    {
        OnSta(() =>
        {
            var element = new Button
            {
                Content = "Cancel",
                ToolTip = "Cancel"
            };
            AutomationProperties.SetName(element, "Cancel");
            AutomationProperties.SetHelpText(element, "Close settings");

            LocalizationService.ApplyTo(element, "fr");
            Assert.Equal("Annuler", AutomationProperties.GetName(element));
            Assert.NotEqual("Close settings", AutomationProperties.GetHelpText(element));

            LocalizationService.ApplyTo(element, "es");
            Assert.NotEqual("Annuler", AutomationProperties.GetName(element));
            Assert.Equal("Cancelar", AutomationProperties.GetName(element));

            LocalizationService.ApplyTo(element, "en");
            Assert.Equal("Cancel", AutomationProperties.GetName(element));
            Assert.Equal("Close settings", AutomationProperties.GetHelpText(element));
        });
    }

    private static void OnSta(Action action)
    {
        Exception? captured = null;
        var thread = new Thread(() =>
        {
            try
            {
                action();
            }
            catch (Exception ex)
            {
                captured = ex;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        if (captured != null)
            ExceptionDispatchInfo.Capture(captured).Throw();
    }
}
