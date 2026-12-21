using System;
using System.IO;
using System.Linq;
using CyberSnap.Services;

namespace CyberSnap.Tests;

/// <summary>
/// Delete semantics of the Gallery: removing metadata must not touch the file,
/// while deleting a capture and clearing a category must.
/// </summary>
[Collection("UserDataProfile")]
public class HistoryDeleteTests : IDisposable
{
    private const string Variable = "CYBERSNAP_USER_DATA_DIR";
    private readonly string? _originalValue;
    private readonly string _profile;

    public HistoryDeleteTests()
    {
        _originalValue = Environment.GetEnvironmentVariable(Variable);
        _profile = Path.Combine(Path.GetTempPath(), "cybersnap-history-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_profile);
        Environment.SetEnvironmentVariable(Variable, _profile);
    }

    public void Dispose()
    {
        Environment.SetEnvironmentVariable(Variable, _originalValue);
        try { Directory.Delete(_profile, recursive: true); } catch { }
    }

    [Fact]
    public void RemoveEntry_keeps_the_file_while_DeleteEntry_removes_it()
    {
        var keptPath = CreateCapture("kept.png");
        var deletedPath = CreateCapture("deleted.png");

        using var service = new HistoryService();
        service.Load();
        var kept = service.TrackExistingCapture(keptPath, 1, 1);
        var deleted = service.TrackExistingCapture(deletedPath, 1, 1);

        service.RemoveEntry(kept);
        service.DeleteEntry(deleted);

        Assert.True(File.Exists(keptPath), "removing the Gallery entry must keep the file on disk");
        Assert.False(File.Exists(deletedPath), "deleting the capture must remove the file");
        Assert.DoesNotContain(service.Entries, entry => string.Equals(entry.FilePath, keptPath, StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(service.Entries, entry => string.Equals(entry.FilePath, deletedPath, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void ClearMedia_removes_videos_and_gifs_but_keeps_images()
    {
        var imagePath = CreateCapture("image.png");
        var gifPath = CreateCapture("clip.gif");
        var videoPath = CreateCapture("clip.mp4");

        using var service = new HistoryService();
        service.Load();
        service.TrackExistingCapture(imagePath, 1, 1, HistoryKind.Image);
        service.TrackExistingCapture(gifPath, 0, 0, HistoryKind.Gif);
        service.TrackExistingCapture(videoPath, 0, 0, HistoryKind.Video);

        service.ClearMedia();

        Assert.True(File.Exists(imagePath), "clearing media must leave screenshots alone");
        Assert.False(File.Exists(gifPath), "clearing media must delete GIFs");
        Assert.False(File.Exists(videoPath), "clearing media must delete videos");
        Assert.Single(service.ImageEntries);
        Assert.Empty(service.MediaEntries);
    }

    private string CreateCapture(string fileName)
    {
        var path = Path.Combine(_profile, "captures", fileName);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, new byte[] { 1 });
        return path;
    }
}
