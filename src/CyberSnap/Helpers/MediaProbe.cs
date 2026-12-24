using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using CyberSnap.Capture;

namespace CyberSnap.Helpers;

/// <summary>
/// Single place for ffprobe-based media inspection (duration, audio presence).
/// Replaces ad-hoc ffmpeg-stderr parsing, which breaks with locales and codecs.
/// All methods are best-effort and return fallback values on any failure.
/// </summary>
internal static class MediaProbe
{
    /// <summary>Locates ffprobe next to the bundled ffmpeg, or on PATH, or null when missing.
    /// Older installs bundled only ffmpeg.exe, so the PATH fallback matters there.</summary>
    public static string? FindFfprobe()
    {
        string? ffmpeg = VideoRecorder.FindFfmpeg();
        if (ffmpeg != null)
        {
            string? directory = Path.GetDirectoryName(ffmpeg);
            string ffprobePath = directory == null
                ? "ffprobe.exe"
                : Path.Combine(directory, "ffprobe.exe");

            if (!File.Exists(ffprobePath))
            {
                if (ffmpeg.EndsWith("ffmpeg.exe", StringComparison.OrdinalIgnoreCase))
                    ffprobePath = ffmpeg[..^"ffmpeg.exe".Length] + "ffprobe.exe";
                else if (ffmpeg.EndsWith("ffmpeg", StringComparison.OrdinalIgnoreCase))
                    ffprobePath = ffmpeg[..^"ffmpeg".Length] + "ffprobe";
            }

            if (File.Exists(ffprobePath))
                return ffprobePath;
        }

        return FindOnPath("ffprobe.exe");
    }

    /// <summary>First hit for <paramref name="executable"/> on PATH, or null.</summary>
    private static string? FindOnPath(string executable)
    {
        try
        {
            var psi = new ProcessStartInfo("where")
            {
                RedirectStandardOutput = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            psi.ArgumentList.Add(executable);
            using var proc = Process.Start(psi);
            var output = proc?.StandardOutput.ReadToEnd().Trim();
            proc?.WaitForExit(3000);
            if (string.IsNullOrEmpty(output))
                return null;

            var first = output.Split('\n')[0].Trim();
            return File.Exists(first) ? first : null;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>Container duration in seconds via ffprobe, with an ffmpeg-metadata fallback
    /// for installs where ffprobe is unavailable. Returns 0 when unreadable.</summary>
    public static double TryGetDurationSeconds(string mediaPath)
    {
        if (!File.Exists(mediaPath))
            return 0;

        string? ffprobe = FindFfprobe();
        if (ffprobe != null)
        {
            double viaProbe = ReadDurationFromProcess(ffprobe,
                ["-v", "error", "-show_entries", "format=duration", "-of", "default=noprint_wrappers=1:nokey=1", mediaPath],
                readsError: false);
            if (viaProbe > 0.05)
                return viaProbe;
        }

        // Older installs bundled only ffmpeg.exe. Its own metadata line carries the same
        // container duration ("Duration: 00:00:02.80, ..."), written to stderr.
        return TryGetDurationViaFfmpeg(mediaPath);
    }

    private static double ReadDurationFromProcess(string fileName, IReadOnlyList<string> arguments, bool readsError)
    {
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = fileName,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = !readsError,
                RedirectStandardError = readsError
            };
            foreach (var argument in arguments)
                psi.ArgumentList.Add(argument);
            using var process = Process.Start(psi);

            if (process == null)
                return 0;

            string output = readsError
                ? process.StandardError.ReadToEnd().Trim()
                : process.StandardOutput.ReadToEnd().Trim();
            process.WaitForExit(5000);

            return double.TryParse(output, NumberStyles.Float, CultureInfo.InvariantCulture, out double seconds)
                ? seconds
                : 0;
        }
        catch
        {
            return 0;
        }
    }

    private static double TryGetDurationViaFfmpeg(string mediaPath)
    {
        string? ffmpeg = VideoRecorder.FindFfmpeg();
        if (ffmpeg == null)
            return 0;

        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = ffmpeg,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardError = true
            };
            psi.ArgumentList.Add("-hide_banner");
            psi.ArgumentList.Add("-i");
            psi.ArgumentList.Add(mediaPath);
            using var process = Process.Start(psi);

            if (process == null)
                return 0;

            // ffmpeg exits with code 1 (no output file requested) after printing the metadata.
            string stderr = process.StandardError.ReadToEnd();
            process.WaitForExit(5000);

            var match = System.Text.RegularExpressions.Regex.Match(
                stderr, @"Duration:\s*(\d+):(\d+):(\d+(?:\.\d+)?)");
            if (!match.Success)
                return 0;

            return int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture) * 3600
                + int.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture) * 60
                + double.Parse(match.Groups[3].Value, CultureInfo.InvariantCulture);
        }
        catch
        {
            return 0;
        }
    }

    /// <summary>Duration from frame count × frame rate (more reliable for GIFs), or 0.</summary>
    public static double TryGetFrameCountDuration(string mediaPath)
    {
        string? ffprobe = FindFfprobe();
        if (ffprobe == null || !File.Exists(mediaPath))
            return 0;

        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = ffprobe,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true
            };
            psi.ArgumentList.Add("-v");
            psi.ArgumentList.Add("error");
            psi.ArgumentList.Add("-select_streams");
            psi.ArgumentList.Add("v:0");
            psi.ArgumentList.Add("-show_entries");
            psi.ArgumentList.Add("stream=nb_frames,r_frame_rate");
            psi.ArgumentList.Add("-of");
            psi.ArgumentList.Add("csv=p=0");
            psi.ArgumentList.Add(mediaPath);
            using var process = Process.Start(psi);

            if (process == null)
                return 0;

            string output = process.StandardOutput.ReadToEnd().Trim();
            process.WaitForExit(5000);
            if (string.IsNullOrWhiteSpace(output))
                return 0;

            string[] parts = output.Split(',');
            if (parts.Length < 2)
                return 0;

            if (!int.TryParse(parts[0].Trim(), out int frames) || frames <= 0)
                return 0;

            double fps = ParseFrameRate(parts[1].Trim());
            return fps > 0 ? frames / fps : 0;
        }
        catch
        {
            return 0;
        }
    }

    /// <summary>True when the file has at least one audio stream.</summary>
    public static bool HasAudioTrack(string mediaPath)
    {
        if (!File.Exists(mediaPath))
            return false;

        bool? probed = null;
        string? ffprobe = FindFfprobe();
        if (ffprobe != null)
            probed = TryProbeAudioTrack(ffprobe, mediaPath);

        // Older installs bundled only ffmpeg.exe; its stream list carries the
        // same audio stream entries as ffprobe.
        return probed ?? HasAudioTrackViaFfmpeg(mediaPath);
    }

    /// <summary>Async variant used by the Trimmer so probing never blocks the UI thread.</summary>
    public static async Task<bool> HasAudioTrackAsync(string mediaPath, CancellationToken ct = default)
    {
        if (!File.Exists(mediaPath))
            return false;

        bool? probed = null;
        string? ffprobe = FindFfprobe();
        if (ffprobe != null)
            probed = await TryProbeAudioTrackAsync(ffprobe, mediaPath, ct).ConfigureAwait(false);

        if (probed.HasValue)
            return probed.Value;

        return await HasAudioTrackViaFfmpegAsync(mediaPath, ct).ConfigureAwait(false);
    }

    private static bool? TryProbeAudioTrack(string ffprobe, string mediaPath)
    {
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = ffprobe,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true
            };
            psi.ArgumentList.Add("-v");
            psi.ArgumentList.Add("error");
            psi.ArgumentList.Add("-select_streams");
            psi.ArgumentList.Add("a");
            psi.ArgumentList.Add("-show_entries");
            psi.ArgumentList.Add("stream=index");
            psi.ArgumentList.Add("-of");
            psi.ArgumentList.Add("csv=p=0");
            psi.ArgumentList.Add(mediaPath);
            using var process = Process.Start(psi);

            if (process == null)
                return null;

            string output = process.StandardOutput.ReadToEnd().Trim();
            process.WaitForExit(5000);
            if (process.ExitCode != 0)
                return null;

            return !string.IsNullOrWhiteSpace(output);
        }
        catch
        {
            return null;
        }
    }

    private static async Task<bool?> TryProbeAudioTrackAsync(string ffprobe, string mediaPath, CancellationToken ct)
    {
        Process? process = null;
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(5000);
            var psi = new ProcessStartInfo
            {
                FileName = ffprobe,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true
            };
            psi.ArgumentList.Add("-v");
            psi.ArgumentList.Add("error");
            psi.ArgumentList.Add("-select_streams");
            psi.ArgumentList.Add("a");
            psi.ArgumentList.Add("-show_entries");
            psi.ArgumentList.Add("stream=index");
            psi.ArgumentList.Add("-of");
            psi.ArgumentList.Add("csv=p=0");
            psi.ArgumentList.Add(mediaPath);
            process = Process.Start(psi);
            if (process == null)
                return null;

            string output = await process.StandardOutput.ReadToEndAsync(timeout.Token).ConfigureAwait(false);
            await process.WaitForExitAsync(timeout.Token).ConfigureAwait(false);
            if (process.ExitCode != 0)
                return null;

            return !string.IsNullOrWhiteSpace(output);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            TryKillProcess(process);
            throw;
        }
        catch
        {
            TryKillProcess(process);
            return null;
        }
        finally
        {
            process?.Dispose();
        }
    }

    /// <summary>Audio detection from ffmpeg metadata for installs without ffprobe.</summary>
    internal static bool HasAudioTrackViaFfmpeg(string mediaPath)
    {
        string? ffmpeg = VideoRecorder.FindFfmpeg();
        if (ffmpeg == null || !File.Exists(mediaPath))
            return false;

        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = ffmpeg,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardError = true
            };
            psi.ArgumentList.Add("-hide_banner");
            psi.ArgumentList.Add("-i");
            psi.ArgumentList.Add(mediaPath);
            using var process = Process.Start(psi);

            if (process == null)
                return false;

            // ffmpeg exits with code 1 (no output file requested) after printing the metadata.
            string stderr = process.StandardError.ReadToEnd();
            process.WaitForExit(5000);
            return HasAudioStreamInLog(stderr);
        }
        catch
        {
            return false;
        }
    }

    internal static async Task<bool> HasAudioTrackViaFfmpegAsync(string mediaPath, CancellationToken ct = default)
    {
        string? ffmpeg = VideoRecorder.FindFfmpeg();
        if (ffmpeg == null || !File.Exists(mediaPath))
            return false;

        Process? process = null;
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(5000);
            var psi = new ProcessStartInfo
            {
                FileName = ffmpeg,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardError = true
            };
            psi.ArgumentList.Add("-hide_banner");
            psi.ArgumentList.Add("-i");
            psi.ArgumentList.Add(mediaPath);
            process = Process.Start(psi);
            if (process == null)
                return false;

            string stderr = await process.StandardError.ReadToEndAsync(timeout.Token).ConfigureAwait(false);
            await process.WaitForExitAsync(timeout.Token).ConfigureAwait(false);
            return HasAudioStreamInLog(stderr);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            TryKillProcess(process);
            throw;
        }
        catch
        {
            TryKillProcess(process);
            return false;
        }
        finally
        {
            process?.Dispose();
        }
    }

    private static bool HasAudioStreamInLog(string stderr) =>
        System.Text.RegularExpressions.Regex.IsMatch(stderr, @"Stream #\d+:\d+[^\r\n]*:\s*Audio:");

    private static void TryKillProcess(Process? process)
    {
        try
        {
            if (process is { HasExited: false })
                process.Kill(entireProcessTree: true);
        }
        catch
        {
            // The process may have exited between the check and the kill.
        }
    }

    private static double ParseFrameRate(string rate)
    {
        string[] segments = rate.Split('/');
        if (segments.Length == 2
            && double.TryParse(segments[0], NumberStyles.Float, CultureInfo.InvariantCulture, out double numerator)
            && double.TryParse(segments[1], NumberStyles.Float, CultureInfo.InvariantCulture, out double denominator)
            && denominator > 0)
        {
            return numerator / denominator;
        }

        return double.TryParse(rate, NumberStyles.Float, CultureInfo.InvariantCulture, out double direct)
            ? direct
            : 0;
    }

    public sealed record VideoStreamInfo(
        string Codec,
        int Width,
        int Height,
        double Fps,
        string PixelFormat,
        long BitRate);

    public sealed record AudioStreamInfo(
        string Codec,
        int Channels,
        int SampleRate,
        long BitRate);

    public sealed record MediaInfo(
        double DurationSeconds,
        long SizeBytes,
        string FormatName,
        long FormatBitRate,
        VideoStreamInfo? Video,
        AudioStreamInfo? Audio);

    /// <summary>
    /// Full container + first video/audio stream inspection in a single ffprobe
    /// call. Best-effort: null when ffprobe is missing or the file is unreadable,
    /// individual fields fall back to 0/empty when a tag is absent.
    /// </summary>
    public static MediaInfo? TryGetMediaInfo(string mediaPath)
    {
        string? ffprobe = FindFfprobe();
        if (ffprobe == null || !File.Exists(mediaPath))
            return null;

        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = ffprobe,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true
            };
            psi.ArgumentList.Add("-v");
            psi.ArgumentList.Add("error");
            psi.ArgumentList.Add("-show_format");
            psi.ArgumentList.Add("-show_streams");
            psi.ArgumentList.Add("-of");
            psi.ArgumentList.Add("json");
            psi.ArgumentList.Add(mediaPath);
            using var process = Process.Start(psi);

            if (process == null)
                return null;

            string output = process.StandardOutput.ReadToEnd();
            process.WaitForExit(8000);
            return ParseMediaInfo(output);
        }
        catch
        {
            return null;
        }
    }

    /// <summary>Async variant used by the Trimmer so stream bitrates never block the UI thread.</summary>
    public static async Task<MediaInfo?> TryGetMediaInfoAsync(string mediaPath, CancellationToken ct = default)
    {
        string? ffprobe = FindFfprobe();
        if (ffprobe == null || !File.Exists(mediaPath))
            return null;

        Process? process = null;
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(8000);
            var psi = new ProcessStartInfo
            {
                FileName = ffprobe,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true
            };
            psi.ArgumentList.Add("-v");
            psi.ArgumentList.Add("error");
            psi.ArgumentList.Add("-show_format");
            psi.ArgumentList.Add("-show_streams");
            psi.ArgumentList.Add("-of");
            psi.ArgumentList.Add("json");
            psi.ArgumentList.Add(mediaPath);
            process = Process.Start(psi);
            if (process == null)
                return null;

            string output = await process.StandardOutput.ReadToEndAsync(timeout.Token).ConfigureAwait(false);
            await process.WaitForExitAsync(timeout.Token).ConfigureAwait(false);
            return ParseMediaInfo(output);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            TryKillProcess(process);
            throw;
        }
        catch
        {
            TryKillProcess(process);
            return null;
        }
        finally
        {
            process?.Dispose();
        }
    }

    private static MediaInfo? ParseMediaInfo(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return null;

        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;

            double duration = 0;
            long size = 0;
            string formatName = "";
            long formatBitRate = 0;
            if (root.TryGetProperty("format", out var format))
            {
                duration = GetDouble(format, "duration");
                size = GetInt64(format, "size");
                formatName = GetString(format, "format_name");
                formatBitRate = GetInt64(format, "bit_rate");
            }

            VideoStreamInfo? video = null;
            AudioStreamInfo? audio = null;
            if (root.TryGetProperty("streams", out var streams)
                && streams.ValueKind == JsonValueKind.Array)
            {
                foreach (var stream in streams.EnumerateArray())
                {
                    string codecType = GetString(stream, "codec_type");
                    if (video is null && string.Equals(codecType, "video", StringComparison.OrdinalIgnoreCase))
                    {
                        double fps = ParseFrameRate(GetString(stream, "r_frame_rate"));
                        if (fps <= 0)
                            fps = ParseFrameRate(GetString(stream, "avg_frame_rate"));
                        video = new VideoStreamInfo(
                            GetString(stream, "codec_name"),
                            GetInt32(stream, "width"),
                            GetInt32(stream, "height"),
                            fps,
                            GetString(stream, "pix_fmt"),
                            GetInt64(stream, "bit_rate"));
                    }
                    else if (audio is null && string.Equals(codecType, "audio", StringComparison.OrdinalIgnoreCase))
                    {
                        audio = new AudioStreamInfo(
                            GetString(stream, "codec_name"),
                            GetInt32(stream, "channels"),
                            GetInt32(stream, "sample_rate"),
                            GetInt64(stream, "bit_rate"));
                    }
                }
            }

            return new MediaInfo(duration, size, formatName, formatBitRate, video, audio);
        }
        catch
        {
            return null;
        }
    }

    private static string GetString(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? ""
            : "";

    private static double GetDouble(JsonElement element, string name)
    {
        if (!element.TryGetProperty(name, out var value))
            return 0;
        if (value.ValueKind == JsonValueKind.Number && value.TryGetDouble(out double number))
            return number;
        if (value.ValueKind == JsonValueKind.String
            && double.TryParse(value.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out double parsed))
            return parsed;
        return 0;
    }

    private static long GetInt64(JsonElement element, string name)
    {
        if (!element.TryGetProperty(name, out var value))
            return 0;
        if (value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out long number))
            return number;
        if (value.ValueKind == JsonValueKind.String
            && long.TryParse(value.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out long parsed))
            return parsed;
        return 0;
    }

    private static int GetInt32(JsonElement element, string name)
    {
        long value = GetInt64(element, name);
        return value is >= int.MinValue and <= int.MaxValue ? (int)value : 0;
    }
}
