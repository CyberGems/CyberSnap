using System;
using System.IO;
using CyberSnap.Capture;
using CyberSnap.Helpers;
using CyberSnap.Models;
using CyberSnap.Services;

namespace CyberSnap.Tests;

public class FfmpegResolutionTests
{
    [Fact]
    public void FindInPathValuesReturnsFirstExistingHitInPathOrder()
    {
        string root = CreateTempRoot();
        try
        {
            string emptyDir = Directory.CreateDirectory(Path.Combine(root, "empty")).FullName;
            string secondDir = Directory.CreateDirectory(Path.Combine(root, "second")).FullName;
            string thirdDir = Directory.CreateDirectory(Path.Combine(root, "third")).FullName;
            string secondFfmpeg = Path.Combine(secondDir, "ffmpeg.exe");
            string thirdFfmpeg = Path.Combine(thirdDir, "ffmpeg.exe");
            File.WriteAllText(secondFfmpeg, "");
            File.WriteAllText(thirdFfmpeg, "");

            string? found = ExecutablePathFinder.FindInPathValues(
                [$"{emptyDir}{Path.PathSeparator}{secondDir}{Path.PathSeparator}{thirdDir}"],
                "ffmpeg.exe");

            Assert.Equal(secondFfmpeg, found);
        }
        finally
        {
            TryDeleteDirectory(root);
        }
    }

    [Fact]
    public void FindInPathValuesHandlesQuotesWhitespaceAndVariableExpansion()
    {
        string root = CreateTempRoot();
        try
        {
            string nestedDir = Directory.CreateDirectory(Path.Combine(root, "tools with space", "bin")).FullName;
            string expected = Path.Combine(nestedDir, "ffmpeg.exe");
            File.WriteAllText(expected, "");

            string? quotedHit = ExecutablePathFinder.FindInPathValues(
                [null, "", "   ", $"  \"{nestedDir}\"  "],
                "ffmpeg.exe");
            Assert.Equal(expected, quotedHit);

            string? expandedHit = ExecutablePathFinder.FindInPathValues(
                [$"%FFMPEG_TEST_ROOT%\\bin"],
                "ffmpeg.exe",
                expandEnvironmentVariables: value => value.Replace("%FFMPEG_TEST_ROOT%", Path.Combine(root, "tools with space"), StringComparison.Ordinal));
            Assert.Equal(expected, expandedHit);
        }
        finally
        {
            TryDeleteDirectory(root);
        }
    }

    [Fact]
    public void FindInPathValuesSkipsInvalidEntriesAndThrowingProbesWithoutFailing()
    {
        string root = CreateTempRoot();
        try
        {
            string validDir = Directory.CreateDirectory(Path.Combine(root, "valid")).FullName;
            string expected = Path.Combine(validDir, "ffmpeg.exe");
            File.WriteAllText(expected, "");

            string? found = ExecutablePathFinder.FindInPathValues(
                [$"bad\0entry{Path.PathSeparator}C:\\definitely-missing-ffmpeg-dir{Path.PathSeparator}{validDir}"],
                "ffmpeg.exe",
                expandEnvironmentVariables: value =>
                    value.StartsWith("bad", StringComparison.Ordinal)
                        ? throw new ArgumentException("Simulated expansion failure")
                        : value);

            Assert.Equal(expected, found);
        }
        finally
        {
            TryDeleteDirectory(root);
        }
    }

    [Fact]
    public void FindInPathValuesReturnsNullWhenExecutableIsMissingEverywhere()
    {
        string? found = ExecutablePathFinder.FindInPathValues(
            [null, "", "C:\\definitely-missing-dir-a;C:\\definitely-missing-dir-b"],
            "cybersnap-test-missing-ffmpeg.exe");

        Assert.Null(found);
    }

    [Fact]
    public void FindOnPathFallsBackToWinGetLinksDirectoryForMissingExecutable()
    {
        string root = CreateTempRoot();
        try
        {
            string linksDir = Directory.CreateDirectory(Path.Combine(root, "Links")).FullName;
            string uniqueName = $"cybersnap-unique-test-{Guid.NewGuid():N}.exe";
            string expected = Path.Combine(linksDir, uniqueName);
            File.WriteAllText(expected, "");

            string? found = ExecutablePathFinder.FindOnPath(uniqueName, winGetLinksDirectory: linksDir);

            Assert.Equal(expected, found);
        }
        finally
        {
            TryDeleteDirectory(root);
        }
    }

    [Fact]
    public void CachedPathResolverDoesNotCacheNullAndRetriesUntilFound()
    {
        string? currentResult = null;
        int resolveCalls = 0;
        var cache = new CachedPathResolver(
            () =>
            {
                resolveCalls++;
                return currentResult;
            },
            _ => true);

        Assert.Null(cache.GetPath());
        Assert.Equal(1, resolveCalls);

        currentResult = @"C:\installed\ffmpeg.exe";
        Assert.Equal(currentResult, cache.GetPath());
        Assert.Equal(2, resolveCalls);

        // Positive results stay cached without re-running the search.
        Assert.Equal(currentResult, cache.GetPath());
        Assert.Equal(2, resolveCalls);
    }

    [Fact]
    public void CachedPathResolverReResolvesWhenCachedBinaryDisappears()
    {
        bool fileExists = true;
        string currentPath = @"C:\old\ffmpeg.exe";
        int resolveCalls = 0;
        var cache = new CachedPathResolver(
            () =>
            {
                resolveCalls++;
                return currentPath;
            },
            _ => fileExists);

        Assert.Equal(currentPath, cache.GetPath());
        Assert.Equal(1, resolveCalls);

        fileExists = false;
        currentPath = @"C:\moved\ffmpeg.exe";
        Assert.Equal(currentPath, cache.GetPath());
        Assert.Equal(2, resolveCalls);

        fileExists = true;
        Assert.Equal(currentPath, cache.GetPath());
        Assert.Equal(2, resolveCalls);
    }

    [Theory]
    [InlineData(RecordingFormat.MP4, null, true)]
    [InlineData(RecordingFormat.MP4, "", true)]
    [InlineData(RecordingFormat.MP4, "   ", true)]
    [InlineData(RecordingFormat.MP4, @"C:\ffmpeg\bin\ffmpeg.exe", false)]
    [InlineData(RecordingFormat.GIF, null, false)]
    [InlineData(RecordingFormat.GIF, "", false)]
    public void ShouldBlockStartForMissingFfmpegBlocksMp4Only(RecordingFormat format, string? ffmpegPath, bool expected)
    {
        Assert.Equal(expected, RecordingForm.ShouldBlockStartForMissingFfmpeg(format, ffmpegPath));
    }

    [Fact]
    public void MissingFfmpegMessagesAreTranslatedInEveryShippedLocale()
    {
        const string messageKey = "FFmpeg is required to record MP4 videos. Install FFmpeg or place ffmpeg.exe next to CyberSnap.exe, then try again.";
        string english = LocalizationService.Translate("en", messageKey);
        Assert.Equal(messageKey, english);

        foreach (string locale in new[] { "es", "de", "fr", "it", "pt-BR" })
        {
            string translated = LocalizationService.Translate(locale, messageKey);
            Assert.False(string.IsNullOrWhiteSpace(translated), $"Missing translation in {locale}");
            Assert.NotEqual(english, translated);

            string detail = LocalizationService.Translate(locale, "FFmpeg binary not found.");
            Assert.False(string.IsNullOrWhiteSpace(detail), $"Missing detail translation in {locale}");
            Assert.NotEqual("FFmpeg binary not found.", detail);
        }
    }

    [Fact]
    public void FfmpegNotFoundExceptionDerivesFromFileNotFound()
    {
        var exception = new FfmpegNotFoundException();
        Assert.IsAssignableFrom<FileNotFoundException>(exception);
        Assert.Contains("ffmpeg.exe", exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    private static string CreateTempRoot()
    {
        string path = Path.Combine(Path.GetTempPath(), "CyberSnapFfmpegTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        return path;
    }

    private static void TryDeleteDirectory(string path)
    {
        try
        {
            if (Directory.Exists(path))
                Directory.Delete(path, recursive: true);
        }
        catch
        {
            // Best-effort cleanup of temp test fixtures.
        }
    }
}
