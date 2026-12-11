using System.IO;
using CyberSnap.Services;

namespace CyberSnap.Tests;

/// <summary>
/// A save must notify only the instance that saved. A static event reached every open
/// settings instance, so one window's save could refresh another window and put older
/// values back.
/// </summary>
public class SettingsChangeNotificationTests
{
    private static string TempSettingsPath()
    {
        string path = Path.Combine(Path.GetTempPath(), "CyberSnap-notify-" + Guid.NewGuid().ToString("N"), "settings.json");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        return path;
    }

    [Fact]
    public void SaveRaisesChangedOnTheSavingInstance()
    {
        string path = TempSettingsPath();
        try
        {
            using var service = new SettingsService(path);
            int raised = 0;
            service.Changed += () => raised++;

            service.Settings.PreviewShowCheckerboard = false;
            service.Save();

            Assert.Equal(1, raised);
        }
        finally
        {
            try { Directory.Delete(Path.GetDirectoryName(path)!, recursive: true); } catch { }
        }
    }

    [Fact]
    public void SaveDoesNotReachAnotherInstance()
    {
        string path = TempSettingsPath();
        try
        {
            using var first = new SettingsService(path);
            using var second = new SettingsService(path);
            int firstRaised = 0, secondRaised = 0;
            first.Changed += () => firstRaised++;
            second.Changed += () => secondRaised++;

            first.Settings.PreviewShowCheckerboard = false;
            first.Save();
            first.FlushPendingWrites();

            Assert.Equal(1, firstRaised);
            Assert.Equal(0, secondRaised);
        }
        finally
        {
            try { Directory.Delete(Path.GetDirectoryName(path)!, recursive: true); } catch { }
        }
    }

    [Fact]
    public void PublishingDeliveryPreferencesUsesTheExplicitEventOnly()
    {
        string path = TempSettingsPath();
        int published = 0;
        void OnPublished() => published++;
        SettingsService.AutoCopyPreferencesChanged += OnPublished;
        try
        {
            using var service = new SettingsService(path);
            int changed = 0;
            service.Changed += () => changed++;

            SettingsService.PublishAutoCopyPreferences(service.Settings);

            Assert.Equal(1, published);
            Assert.Equal(0, changed);
        }
        finally
        {
            SettingsService.AutoCopyPreferencesChanged -= OnPublished;
            try { Directory.Delete(Path.GetDirectoryName(path)!, recursive: true); } catch { }
        }
    }

    [Fact]
    public void SaveAfterDisposeDoesNotRaiseChanged()
    {
        string path = TempSettingsPath();
        try
        {
            var service = new SettingsService(path);
            int raised = 0;
            service.Changed += () => raised++;
            service.Dispose();

            service.Save();

            Assert.Equal(0, raised);
        }
        finally
        {
            try { Directory.Delete(Path.GetDirectoryName(path)!, recursive: true); } catch { }
        }
    }
}
