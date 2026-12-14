using System.IO;

namespace CyberSnap.Services;

internal static class AppStoragePaths
{
    private static readonly string RoamingCyberSnapDirectory = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "CyberSnap");

    /// <summary>
    /// Test-only profile override. The desktop end-to-end test sets this so the
    /// app reads and writes a throwaway directory instead of the user's real
    /// profile. Nothing else reads it: a normal launch always stays on Roaming
    /// AppData, and the value is ignored when it does not name an absolute path.
    /// </summary>
    internal const string UserDataOverrideVariable = "CYBERSNAP_USER_DATA_DIR";

    public static string SettingsPath => Path.Combine(GetStorageDirectory(), "settings.json");
    public static string LogDirectory => Path.Combine(GetStorageDirectory(), "logs");

    /// <summary>
    /// Gallery index, thumbnails, and search DB. Never named "History" —
    /// capture files themselves live only in the user-configured save folder.
    /// </summary>
    public static string GalleryDataDirectory => Path.Combine(GetStorageDirectory(), "gallery");

    /// <summary>
    /// The directory that holds settings, achievements, logs and gallery data.
    /// A test profile wins only when its variable is set; the shipped path is
    /// always <see cref="RoamingCyberSnapDirectory"/>.
    /// </summary>
    public static string GetStorageDirectory()
    {
        var overridePath = UserDataDirectoryOverride();
        return overridePath ?? ResolveStorageDirectory(InstallService.GetRunningAppDirectory(), InstallService.IsInstalled());
    }

    /// <summary>Full path of the test override, or null when it is unset or unusable.</summary>
    internal static string? UserDataDirectoryOverride()
    {
        var value = Environment.GetEnvironmentVariable(UserDataOverrideVariable);
        if (string.IsNullOrWhiteSpace(value))
            return null;
        // Rootedness is checked before normalizing: GetFullPath would happily
        // turn a relative value into an absolute one against the process CWD.
        if (!Path.IsPathFullyQualified(value.Trim()))
            return null;
        try
        {
            return Path.GetFullPath(value.Trim()).TrimEnd(Path.DirectorySeparatorChar);
        }
        catch (Exception)
        {
            // A malformed value must never take the app down; fall back to the real profile.
            return null;
        }
    }

    /// <summary>
    /// Single unified storage location: always Roaming AppData, whether the app runs
    /// installed, portable, or from a dev build. Prevents diverging settings/achievement
    /// profiles when alternating between dev and installed copies.
    /// </summary>
    internal static string ResolveStorageDirectory(string? runningDirectory, bool isInstalled)
        => RoamingCyberSnapDirectory;

    public static string ResolveSettingsPath(string? explicitSettingsPath)
    {
        if (!string.IsNullOrWhiteSpace(explicitSettingsPath))
            return Path.GetFullPath(explicitSettingsPath);

        return Path.GetFullPath(SettingsPath);
    }
}
