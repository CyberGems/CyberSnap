using System.IO;

namespace CyberSnap.Capture;

/// <summary>
/// Thrown when MP4 recording is requested but ffmpeg.exe cannot be located.
/// Lets callers show a specific localized message instead of a generic encode failure.
/// </summary>
internal sealed class FfmpegNotFoundException : FileNotFoundException
{
    public FfmpegNotFoundException()
        : base("FFmpeg not found. Place ffmpeg.exe in the app folder or install it to PATH.")
    {
    }
}
