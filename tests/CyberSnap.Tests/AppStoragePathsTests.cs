using System;
using System.IO;
using CyberSnap.Services;

namespace CyberSnap.Tests;

/// <summary>
/// Contract for the test-only profile override. A shipped launch must never
/// move off Roaming AppData or share a single-instance slot with a test
/// profile, so both directions are pinned here.
/// </summary>
[Collection("UserDataProfile")]
public class AppStoragePathsTests : IDisposable
{
    private const string Variable = "CYBERSNAP_USER_DATA_DIR";
    private readonly string? _originalValue;

    public AppStoragePathsTests()
    {
        _originalValue = Environment.GetEnvironmentVariable(Variable);
    }

    public void Dispose()
    {
        Environment.SetEnvironmentVariable(Variable, _originalValue);
    }

    [Fact]
    public void Without_override_the_profile_stays_on_roaming_appdata()
    {
        Environment.SetEnvironmentVariable(Variable, null);

        Assert.Null(AppStoragePaths.UserDataDirectoryOverride());

        var expected = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "CyberSnap");
        Assert.Equal(expected, AppStoragePaths.GetStorageDirectory());
        Assert.Equal(Path.Combine(expected, "settings.json"), AppStoragePaths.SettingsPath);
    }

    [Fact]
    public void With_override_every_profile_file_follows_it()
    {
        var profile = Path.Combine(Path.GetTempPath(), "cybersnap-unit-" + Guid.NewGuid().ToString("N"));
        Environment.SetEnvironmentVariable(Variable, profile);
        try
        {
            Assert.Equal(profile, AppStoragePaths.GetStorageDirectory());
            Assert.Equal(Path.Combine(profile, "settings.json"), AppStoragePaths.SettingsPath);
            Assert.Equal(Path.Combine(profile, "logs"), AppStoragePaths.LogDirectory);
            Assert.Equal(Path.Combine(profile, "gallery"), AppStoragePaths.GalleryDataDirectory);
        }
        finally
        {
            Environment.SetEnvironmentVariable(Variable, null);
        }
    }

    [Fact]
    public void A_relative_or_blank_value_is_ignored()
    {
        Environment.SetEnvironmentVariable(Variable, "   ");
        Assert.Null(AppStoragePaths.UserDataDirectoryOverride());

        Environment.SetEnvironmentVariable(Variable, "relative\\profile");
        Assert.Null(AppStoragePaths.UserDataDirectoryOverride());
        Assert.EndsWith(Path.Combine("CyberSnap"), AppStoragePaths.GetStorageDirectory());
    }

    [Fact]
    public void Single_instance_identity_is_unchanged_without_override()
    {
        Environment.SetEnvironmentVariable(Variable, null);
        Assert.Equal("CyberSnapScreenshotTool_SingleInstance", SingleInstanceIdentity.MutexName);
        Assert.Equal("CyberSnap_SingleInstance_IPC", SingleInstanceIdentity.PipeName);
    }

    [Fact]
    public void A_test_profile_gets_its_own_single_instance_slot()
    {
        var profile = Path.Combine(Path.GetTempPath(), "cybersnap-unit-" + Guid.NewGuid().ToString("N"));
        Environment.SetEnvironmentVariable(Variable, profile);
        try
        {
            Assert.StartsWith("CyberSnapScreenshotTool_SingleInstance_", SingleInstanceIdentity.MutexName);
            Assert.StartsWith("CyberSnap_SingleInstance_IPC_", SingleInstanceIdentity.PipeName);

            // Case-insensitive: Windows paths are, so the same profile must map
            // to the same slot however the caller spells it.
            var upper = SingleInstanceIdentity.MutexName;
            Environment.SetEnvironmentVariable(Variable, profile.ToUpperInvariant());
            Assert.Equal(upper, SingleInstanceIdentity.MutexName);

            // A different profile must not collide with the first one.
            Environment.SetEnvironmentVariable(Variable, profile + "-other");
            Assert.NotEqual(upper, SingleInstanceIdentity.MutexName);
        }
        finally
        {
            Environment.SetEnvironmentVariable(Variable, null);
        }
    }
}
