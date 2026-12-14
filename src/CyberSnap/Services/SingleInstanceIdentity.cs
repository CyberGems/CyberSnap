using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace CyberSnap.Services;

/// <summary>
/// Identity of the running profile for the single-instance guard.
///
/// Normally every launch shares one mutex and one IPC pipe, which is exactly
/// what keeps a second double-click from opening a second CyberSnap. The
/// desktop end-to-end test needs a profile that is fully independent from the
/// one the user may already have open, so when
/// <see cref="AppStoragePaths.UserDataOverrideVariable"/> is set the identity is
/// derived from that directory instead of being a fixed string.
///
/// A normal launch therefore keeps the exact mutex and pipe names shipped
/// today, and a test profile can never talk to, or be mistaken for, the user's
/// session.
/// </summary>
internal static class SingleInstanceIdentity
{
    private const string BaseMutexName = "CyberSnapScreenshotTool_SingleInstance";
    private const string BasePipeName = "CyberSnap_SingleInstance_IPC";

    /// <summary>Mutex name this process must own to be the primary instance.</summary>
    internal static string MutexName
    {
        get
        {
            var profile = AppStoragePaths.UserDataDirectoryOverride();
            return profile is null ? BaseMutexName : BaseMutexName + "_" + ProfileSuffix(profile);
        }
    }

    /// <summary>Named pipe this process listens on (and secondary launches write to).</summary>
    internal static string PipeName
    {
        get
        {
            var profile = AppStoragePaths.UserDataDirectoryOverride();
            return profile is null ? BasePipeName : BasePipeName + "_" + ProfileSuffix(profile);
        }
    }

    /// <summary>
    /// Short, stable, filesystem- and pipe-safe suffix for a profile directory.
    /// Case-insensitive because Windows paths are, so the same profile always
    /// produces the same identity.
    /// </summary>
    private static string ProfileSuffix(string profileDirectory)
    {
        var normalized = Path.GetFullPath(profileDirectory).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(normalized.ToUpperInvariant()));
        return Convert.ToHexString(bytes, 0, 8).ToLowerInvariant();
    }
}
