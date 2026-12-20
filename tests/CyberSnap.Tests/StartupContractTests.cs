using System.IO;
using CyberSnap.Models;
using CyberSnap.Services;

namespace CyberSnap.Tests;

/// <summary>
/// Keeps the suite start-with-Windows contract: fresh profiles default off,
/// the HKCU Run value is the source of truth, startup never recreates it from a
/// saved boolean, and the installer preserves updates while defaulting off.
/// </summary>
public sealed class StartupContractTests
{
    [Fact]
    public void FreshSettingsDoNotEnableStartup()
    {
        Assert.False(new AppSettings().StartWithWindows);
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData("", false)]
    [InlineData("   ", false)]
    [InlineData("\"C:\\Program Files\\CyberSnap\\CyberSnap.exe\"", true)]
    public void OnlyANonEmptyRunValueCountsAsRegistered(string? command, bool expected)
    {
        Assert.Equal(expected, UninstallService.IsStartupCommandRegistered(command));
    }

    [Theory]
    [InlineData(false, false, false)]
    [InlineData(false, true, true)]
    [InlineData(true, false, true)]
    [InlineData(true, true, false)]
    public void ReconcileFollowsTheOsRegistration(bool saved, bool osRegistered, bool expectedChanged)
    {
        var settings = new AppSettings { StartWithWindows = saved };
        Assert.Equal(expectedChanged, UninstallService.ApplyOsStartupState(settings, osRegistered));
        Assert.Equal(osRegistered, settings.StartWithWindows);
    }

    [Fact]
    public void StartupAndSettingsReconcileInsteadOfWritingTheRunValue()
    {
        string root = FindRepositoryRoot();
        string startup = File.ReadAllText(Path.Combine(root, "src", "CyberSnap", "App", "App.Startup.cs"));
        Assert.Contains("ReconcileStartupState(_settingsService)", startup);
        Assert.DoesNotContain("SetStartupEntry", startup);

        string settings = File.ReadAllText(Path.Combine(
            root, "src", "CyberSnap", "UI", "Settings", "SettingsWindow.Appearance.cs"));
        Assert.Contains("ReconcileStartupState(_settingsService)", settings);
    }

    [Fact]
    public void InstallerDefaultsStartupOffAndPreservesUpdates()
    {
        string script = File.ReadAllText(Path.Combine(FindRepositoryRoot(), "CyberSnap.iss"));
        Assert.Matches(
            @"(?m)^Name:\s*""startup"".*Flags:\s*unchecked;.*Check:\s*IsFreshInstall\s*$",
            script);
        Assert.Contains("UpdateInstall := ExistingInstallation;", script);
        Assert.Contains("if UpdateInstall then", script);
        Assert.Contains("RegWriteStringValue(HKCU, StartupRunKey, StartupRunValue", script);
        Assert.Contains("RegDeleteValue(HKCU, StartupRunKey, StartupRunValue)", script);
        Assert.DoesNotContain("Tasks: startup", script);
    }

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "CyberSnap.iss")))
                return directory.FullName;
            directory = directory.Parent;
        }
        throw new InvalidOperationException("Could not locate the CyberSnap repository root.");
    }
}
