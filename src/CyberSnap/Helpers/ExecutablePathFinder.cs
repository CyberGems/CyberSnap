using System;
using System.Collections.Generic;
using System.IO;

namespace CyberSnap.Helpers;

/// <summary>
/// Finds executables by scanning PATH directories directly instead of spawning
/// where.exe, which itself fails when System32 is absent from the process PATH.
/// Persisted user and machine PATH values act as fallbacks so a process launched
/// from a shell with a stripped or stale PATH can still find installed tools.
/// </summary>
internal static class ExecutablePathFinder
{
    public static string? FindOnPath(
        string executableName,
        string? winGetLinksDirectory = null,
        Func<string, bool>? fileExists = null)
    {
        string? found = FindInPathValues(GetDefaultPathValues(), executableName, fileExists);
        if (found is not null)
            return found;

        string? linksDirectory = winGetLinksDirectory ?? TryGetWinGetLinksDirectory();
        if (string.IsNullOrWhiteSpace(linksDirectory))
            return null;

        return FindInPathValues(new[] { linksDirectory }, executableName, fileExists);
    }

    /// <summary>
    /// Scans path values in order (each split by Path.PathSeparator) and returns the
    /// first existing directory/executableName hit. Handles quotes, whitespace,
    /// %VAR% expansion and malformed entries without throwing.
    /// </summary>
    internal static string? FindInPathValues(
        IEnumerable<string?> pathValues,
        string executableName,
        Func<string, bool>? fileExists = null,
        Func<string, string>? expandEnvironmentVariables = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(executableName);
        ArgumentNullException.ThrowIfNull(pathValues);

        var checkFile = fileExists ?? File.Exists;
        foreach (string? rawPathValue in pathValues)
        {
            string? expanded = TryExpandPathValue(rawPathValue, expandEnvironmentVariables);
            if (string.IsNullOrWhiteSpace(expanded))
                continue;

            string[] entries;
            try { entries = expanded.Split(Path.PathSeparator); }
            catch { continue; }

            foreach (string entry in entries)
            {
                string? directory = NormalizeDirectoryEntry(entry);
                if (directory is null)
                    continue;

                string? candidate = TryCombine(directory, executableName);
                if (candidate is null)
                    continue;

                try
                {
                    if (checkFile(candidate))
                        return candidate;
                }
                catch
                {
                    // Ignore inaccessible or invalid candidate paths and keep scanning.
                }
            }
        }

        return null;
    }

    private static string?[] GetDefaultPathValues() =>
    [
        TryGetEnvironmentVariable("PATH"),
        TryGetTargetPath(EnvironmentVariableTarget.User),
        TryGetTargetPath(EnvironmentVariableTarget.Machine),
    ];

    private static string? TryGetEnvironmentVariable(string name)
    {
        try { return Environment.GetEnvironmentVariable(name); }
        catch { return null; }
    }

    private static string? TryGetTargetPath(EnvironmentVariableTarget target)
    {
        try { return Environment.GetEnvironmentVariable("Path", target); }
        catch { return null; }
    }

    private static string? TryGetWinGetLinksDirectory()
    {
        try
        {
            string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            return string.IsNullOrWhiteSpace(localAppData)
                ? null
                : Path.Combine(localAppData, "Microsoft", "WinGet", "Links");
        }
        catch
        {
            return null;
        }
    }

    private static string? TryExpandPathValue(string? pathValue, Func<string, string>? expandEnvironmentVariables)
    {
        if (string.IsNullOrWhiteSpace(pathValue))
            return null;

        try
        {
            return expandEnvironmentVariables is null
                ? Environment.ExpandEnvironmentVariables(pathValue)
                : expandEnvironmentVariables(pathValue);
        }
        catch
        {
            return pathValue;
        }
    }

    private static string? NormalizeDirectoryEntry(string rawEntry)
    {
        string trimmed = rawEntry.Trim();
        if (trimmed.Length >= 2 && trimmed[0] == '"' && trimmed[^1] == '"')
            trimmed = trimmed[1..^1].Trim();

        if (trimmed.Length == 0)
            return null;

        try
        {
            if (trimmed.IndexOfAny(Path.GetInvalidPathChars()) >= 0)
                return null;
        }
        catch
        {
            return null;
        }

        return trimmed;
    }

    private static string? TryCombine(string directory, string fileName)
    {
        try { return Path.Combine(directory, fileName); }
        catch { return null; }
    }
}
