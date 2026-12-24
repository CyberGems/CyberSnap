using System;
using System.IO;

namespace CyberSnap.Helpers;

/// <summary>
/// Caches a resolved executable path only while the file still exists. Missing
/// results (null) are never cached, so installing the binary or fixing PATH later
/// is picked up on the next call without restarting the process.
/// </summary>
internal sealed class CachedPathResolver(Func<string?> resolve, Func<string, bool>? fileExists = null)
{
    private readonly object _gate = new();
    private readonly Func<string, bool> _fileExists = fileExists ?? File.Exists;
    private string? _cachedPath;

    public string? GetPath()
    {
        lock (_gate)
        {
            string? cached = _cachedPath;
            if (!string.IsNullOrEmpty(cached) && IsFileAvailable(cached))
                return cached;

            string? resolved = resolve();
            _cachedPath = string.IsNullOrEmpty(resolved) ? null : resolved;
            return _cachedPath;
        }
    }

    private bool IsFileAvailable(string path)
    {
        try { return _fileExists(path); }
        catch { return false; }
    }
}
