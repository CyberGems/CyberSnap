using CyberSnap.Services.Upload.Providers;

namespace CyberSnap.Tests;

public sealed class UploadUniqueNameTests
{
    private static Func<string, Task<bool>> Existing(params string[] names)
    {
        var taken = new HashSet<string>(names, StringComparer.Ordinal);
        return name => Task.FromResult(taken.Contains(name));
    }

    [Fact]
    public async Task KeepsTheOriginalNameWhenItIsFree()
    {
        var name = await CustomUploadHelpers.PickAvailableFileNameAsync(
            "capture.png", 50, Existing());

        Assert.Equal("capture.png", name);
    }

    [Fact]
    public async Task AddsASuffixWhenTheOriginalNameExists()
    {
        var name = await CustomUploadHelpers.PickAvailableFileNameAsync(
            "capture.png", 50, Existing("capture.png"));

        Assert.Equal("capture-1.png", name);
    }

    [Fact]
    public async Task SkipsEveryTakenSuffixUntilItFindsAFreeName()
    {
        var name = await CustomUploadHelpers.PickAvailableFileNameAsync(
            "capture.png", 50, Existing("capture.png", "capture-1.png", "capture-2.png"));

        Assert.Equal("capture-3.png", name);
    }

    [Fact]
    public async Task KeepsFilesWithoutAnExtensionReadable()
    {
        var name = await CustomUploadHelpers.PickAvailableFileNameAsync(
            "capture", 50, Existing("capture"));

        Assert.Equal("capture-1", name);
    }

    [Fact]
    public async Task ReturnsNullWhenEveryCandidateIsTaken()
    {
        var name = await CustomUploadHelpers.PickAvailableFileNameAsync(
            "capture.png", 3, Existing("capture.png", "capture-1.png", "capture-2.png"));

        Assert.Null(name);
    }

    [Fact]
    public async Task RejectsANonPositiveAttemptLimit()
    {
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            CustomUploadHelpers.PickAvailableFileNameAsync("capture.png", 0, Existing()));
    }
}
