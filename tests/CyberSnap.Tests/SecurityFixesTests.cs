using System.Text.Json;
using CyberSnap.Capture;
using CyberSnap.Models;
using CyberSnap.Services;
using CyberSnap.UI;

namespace CyberSnap.Tests;

public class SecurityFixesTests
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    [Theory]
    [InlineData("secret-key")]
    [InlineData("a value with \"quotes\" and ; metacharacters")]
    public void ProtectForStorageNeverStoresTheSecretInPlaintext(string secret)
    {
        var settings = new AppSettings { GoogleTranslateApiKey = secret };

        var stored = SensitiveSettingsProtection.ProtectForStorage(settings, JsonOptions);
        var serialized = JsonSerializer.Serialize(stored, JsonOptions);

        Assert.DoesNotContain(secret, serialized, StringComparison.Ordinal);
        Assert.StartsWith("dpapi:v1:", stored.GoogleTranslateApiKey ?? "");

        var restored = JsonSerializer.Deserialize<AppSettings>(serialized, JsonOptions)!;
        SensitiveSettingsProtection.Unprotect(restored);
        Assert.Equal(secret, restored.GoogleTranslateApiKey);
    }

    [Fact]
    public void UnprotectDropsAnUndecryptableProtectedValueInsteadOfReturningTheBlob()
    {
        var settings = new AppSettings { GoogleTranslateApiKey = "dpapi:v1:not-valid-base64!!!" };

        SensitiveSettingsProtection.Unprotect(settings);

        Assert.Equal("", settings.GoogleTranslateApiKey);
    }

    [Fact]
    public void ProtectForStorageIsIdempotentForAlreadyProtectedValues()
    {
        var settings = new AppSettings { UploadImgurClientId = "dpapi:v1:already-protected" };

        var stored = SensitiveSettingsProtection.ProtectForStorage(settings, JsonOptions);

        Assert.Equal("dpapi:v1:already-protected", stored.UploadImgurClientId);
    }

    [Theory]
    [InlineData(@"C:\captures\clip ""quoted"".mp4")]
    [InlineData(@"C:\temp\clip; rm -rf C:\.mp4")]
    [InlineData(@"C:\captures\clip $(evil).mp4")]
    public void BuildMuxArgumentsKeepsPathsAsSingleArguments(string videoPath)
    {
        var args = VideoRecorder.BuildMuxArguments(
            videoPath, ["audio.wav"], @"C:\out\video_muxed.mp4", "aac", 1.5);

        Assert.Equal(videoPath, args[2]);
        Assert.Equal(@"C:\out\video_muxed.mp4", args[^1]);
        Assert.DoesNotContain(args, arg => arg.Contains(videoPath) && arg != videoPath);
    }

    [Fact]
    public void BuildVideoCodecArgumentsOmitsScaleWhenDimensionsMatch()
    {
        var withScale = VideoRecorder.BuildVideoCodecArguments(VideoRecorder.Format.MP4, 100, 200, 50, 100, fps: 30);
        var withoutScale = VideoRecorder.BuildVideoCodecArguments(VideoRecorder.Format.MP4, 100, 200, 100, 200, fps: 30);

        Assert.Contains("scale=50:100:flags=lanczos", withScale);
        Assert.DoesNotContain("-vf", withoutScale);
        Assert.Equal("-g", withScale[6]);
        Assert.Equal("30", withScale[7]);
    }

    [Fact]
    public void BuildTrimArgumentsPlacesTheInputPathAsASingleArgument()
    {
        var args = VideoTrimmerWindow.BuildTrimArguments(
            @"C:\media\clip ""quoted"".mp4", @"C:\out\trim.mp4", 1.5, 3.25,
            hasAudio: true, volume: 1.0, exportMuted: false, precise: false);

        Assert.Equal(@"C:\media\clip ""quoted"".mp4", args[6]);
        Assert.Equal(@"C:\out\trim.mp4", args[^1]);
        Assert.Contains("-c", args);
    }

    [Fact]
    public void BuildAudioExportArgumentsKeepsPathsAsSingleArguments()
    {
        var args = VideoTrimmerWindow.BuildAudioExportArguments(
            @"C:\media\clip ""quoted"".mp4", @"C:\out\audio.mp3", 1.0, 2.0, mp3: true);

        Assert.Equal(@"C:\media\clip ""quoted"".mp4", args[6]);
        Assert.Equal(@"C:\out\audio.mp3", args[^1]);
        Assert.Contains("libmp3lame", args);
    }
}
