using System.IO;
using System.Text.Json;
using CyberSnap.Models;
using CyberSnap.Services;
using CyberSnap.UI;

namespace CyberSnap.Tests;

/// <summary>
/// Pure onboarding decisions: pending/legacy completion, replay-compatible
/// completion with save failure, and the work-area fit used by the 3-step shell.
/// </summary>
public class OnboardingTests
{
    private static string TempPath(string fileName)
    {
        string dir = Path.Combine(Path.GetTempPath(), "CyberSnap-onboarding-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        return Path.Combine(dir, fileName);
    }

    [Fact]
    public void FreshSettingsArePendingAndCompletedSettingsAreNot()
    {
        var fresh = new AppSettings();
        Assert.True(OnboardingFlow.IsPending(fresh));

        fresh.HasCompletedSetup = true;
        Assert.False(OnboardingFlow.IsPending(fresh));
    }

    [Fact]
    public void LegacySettingsRespectThePersistedCompletionFlag()
    {
        string path = TempPath("settings.json");
        try
        {
            File.WriteAllText(path, JsonSerializer.Serialize(new AppSettings { HasCompletedSetup = true }));
            using (var loaded = new SettingsService(path))
            {
                loaded.Load();
                Assert.False(OnboardingFlow.IsPending(loaded.Settings));
            }

            File.WriteAllText(path, "{}");
            using (var legacy = new SettingsService(path))
            {
                legacy.Load();
                Assert.True(OnboardingFlow.IsPending(legacy.Settings));
            }
        }
        finally
        {
            try { Directory.Delete(Path.GetDirectoryName(path)!, recursive: true); } catch { }
        }
    }

    [Fact]
    public void PreselectedLanguageNeverReturnsAuto()
    {
        var settings = new AppSettings { InterfaceLanguage = LocalizationService.AutoLanguageCode };
        string resolved = OnboardingFlow.PreselectLanguage(settings);
        Assert.NotEqual(LocalizationService.AutoLanguageCode, resolved);
        Assert.Contains(LocalizationService.Languages, language => language.Code == resolved);

        settings.InterfaceLanguage = "es";
        Assert.Equal("es", OnboardingFlow.PreselectLanguage(settings));
    }

    [Fact]
    public void LanguagePickerPutsEnglishAndSpanishFirst()
    {
        var ordered = OnboardingFlow.OrderLanguages(LocalizationService.Languages);
        Assert.Equal(LocalizationService.Languages.Count, ordered.Count);
        Assert.Equal("en", ordered[0].Code);
        Assert.Equal("es", ordered[1].Code);
        var expectedRest = LocalizationService.Languages
            .Where(language => language.Code is not ("en" or "es"))
            .Select(language => language.Code);
        Assert.Equal(expectedRest, ordered.Skip(2).Select(language => language.Code));
    }

    [Fact]
    public void CompleteSetsTheFlagWhenTheSaveSucceeds()
    {
        var settings = new AppSettings();
        bool saved = OnboardingFlow.Complete(settings, () => true);
        Assert.True(saved);
        Assert.True(settings.HasCompletedSetup);
    }

    [Fact]
    public void CompleteRestoresThePreviousFlagWhenTheSaveFails()
    {
        var settings = new AppSettings();
        bool saved = OnboardingFlow.Complete(settings, () => false);
        Assert.False(saved);
        Assert.False(settings.HasCompletedSetup);

        settings.HasCompletedSetup = true;
        saved = OnboardingFlow.Complete(settings, () => throw new IOException("disk full"));
        Assert.False(saved);
        Assert.True(settings.HasCompletedSetup);
    }

    [Fact]
    public void TrySaveNowReportsSuccessAndFailure()
    {
        string path = TempPath("blocked.json");
        try
        {
            using var service = new SettingsService(path);
            service.Settings.InterfaceLanguage = "es";
            Assert.True(service.TrySaveNow(), "a writable settings path saves synchronously");

            using (var reloaded = new SettingsService(path))
            {
                reloaded.Load();
                Assert.Equal("es", reloaded.Settings.InterfaceLanguage);
            }

            // Replace the destination file with a directory so both the atomic
            // move and the fallback write fail while the service stays alive.
            File.Delete(path);
            Directory.CreateDirectory(path);
            service.Settings.InterfaceLanguage = "fr";
            Assert.False(service.TrySaveNow(), "a blocked destination reports failure");
            Assert.Equal("fr", service.Settings.InterfaceLanguage);

            Directory.Delete(path);
            Assert.True(service.TrySaveNow(), "retry succeeds once the destination is writable");
            using (var reloaded = new SettingsService(path))
            {
                reloaded.Load();
                Assert.Equal("fr", reloaded.Settings.InterfaceLanguage);
                Assert.True(reloaded.Settings.HasCompletedSetup == false);
            }
        }
        finally
        {
            try { Directory.Delete(Path.GetDirectoryName(path)!, recursive: true); } catch { }
        }
    }

    [Fact]
    public void LayoutFitsTheStandardSizeAndSmallerWorkAreas()
    {
        var standard = OnboardingLayout.Fit(1920, 1040);
        Assert.Equal(600, standard.Width);
        Assert.Equal(600, standard.Height);

        // 1024x768 at 125% leaves roughly 534 DIP of work-area height after the taskbar.
        var scaled = OnboardingLayout.Fit(819, 534);
        Assert.Equal(600, scaled.Width);
        Assert.True(scaled.Height <= 534 - OnboardingLayout.EdgeInset * 2);
        Assert.Equal(502, scaled.Height);

        var tiny = OnboardingLayout.Fit(300, 200);
        Assert.True(tiny.Width > 0 && tiny.Width <= 300 - OnboardingLayout.EdgeInset * 2);
        Assert.True(tiny.Height > 0 && tiny.Height <= 200 - OnboardingLayout.EdgeInset * 2);
        Assert.True(OnboardingLayout.FitMinHeight(200) <= tiny.Height);
    }

    [Fact]
    public void LayoutBoundsStayInsideTheWorkAreaWithTheEdgeInset()
    {
        var centered = OnboardingLayout.FitBounds(0, 0, 1920, 1040);
        Assert.Equal(600, centered.Width);
        Assert.Equal(600, centered.Height);
        Assert.Equal(660, centered.Left);
        Assert.Equal(220, centered.Top);

        var clamped = OnboardingLayout.FitBounds(100, 50, 819, 534);
        Assert.Equal(600, clamped.Width);
        Assert.Equal(502, clamped.Height);
        Assert.InRange(clamped.Left, 100 + OnboardingLayout.EdgeInset, 100 + 819 - clamped.Width - OnboardingLayout.EdgeInset);
        Assert.InRange(clamped.Top, 50 + OnboardingLayout.EdgeInset, 50 + 534 - clamped.Height - OnboardingLayout.EdgeInset);
        Assert.Equal(100 + (819 - 600) / 2.0, clamped.Left);
        Assert.Equal(50 + OnboardingLayout.EdgeInset, clamped.Top);
    }
}
