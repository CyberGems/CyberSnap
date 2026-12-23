using System.Collections.Concurrent;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using AnimatedGif;
using CyberSnap.Helpers;
using CyberSnap.Services;

namespace CyberSnap.Capture;

/// <summary>
/// Captures screen frames at a target FPS and encodes them to GIF.
/// Pure engine — no UI. Create, Start, Pause/Resume, Stop/Discard.
/// </summary>
public sealed class GifRecorder : IDisposable
{
    private const int DefaultInitialCaptureDelayMs = 0;
    private readonly Rectangle _region;
    private readonly int _fps;
    private readonly int _maxDurationMs;
    private readonly bool _showCursor;
    private readonly string _tempDir;
    private readonly CancellationTokenSource _cts = new();
    private readonly BlockingCollection<(Bitmap frame, int index)> _frameQueue = new(boundedCapacity: 60);
    private readonly string? _ffmpegPath;
    private readonly string? _rawFramePath;

    private Thread? _captureThread;
    private Thread? _writerThread;
    private int _frameCount;
    private int _writtenFrameCount;
    private DateTime _startTime;
    private long _activeStartTicks;
    private TimeSpan _recordedDuration;
    private volatile bool _captureClockStarted;
    private volatile bool _isPaused;
    private long _pausedTicksTotal;
    private long _pauseStartedTicks;
    private readonly object _pauseLock = new();
    private bool _disposed;
    private int _initialCaptureDelayMs = DefaultInitialCaptureDelayMs;

    public int FrameCount => _frameCount;
    public TimeSpan Elapsed => DateTime.UtcNow - _startTime;
    public bool IsRecording => _captureThread?.IsAlive == true;
    public bool IsPaused => _isPaused;

    public GifRecorder(Rectangle region, int fps = 15, int maxDurationSeconds = 30, bool showCursor = false)
    {
        _region = region;
        _fps = Math.Clamp(fps, 5, 30);
        _maxDurationMs = maxDurationSeconds * 1000;
        _showCursor = showCursor;
        _tempDir = Path.Combine(Path.GetTempPath(), $"CyberSnap_gif_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDir);
        _ffmpegPath = VideoRecorder.FindFfmpeg();
        _rawFramePath = _ffmpegPath is null ? null : Path.Combine(_tempDir, "frames.bgra");
    }

    public void Start(int initialCaptureDelayMs = DefaultInitialCaptureDelayMs)
    {
        _initialCaptureDelayMs = Math.Max(0, initialCaptureDelayMs);
        _startTime = DateTime.UtcNow;

        // Producer: capture frames
        _captureThread = new Thread(CaptureLoop) { IsBackground = true, Name = "GifCapture" };
        _captureThread.Start();

        // Consumer: write frames to disk
        _writerThread = new Thread(WriteLoop) { IsBackground = true, Name = "GifWriter" };
        _writerThread.Start();
    }

    private void CaptureLoop()
    {
        var ct = _cts.Token;
        int index = 0;
        Bitmap? lastFrame = null;

        if (_initialCaptureDelayMs > 0)
        {
            try { Thread.Sleep(_initialCaptureDelayMs); }
            catch (ThreadInterruptedException) { return; }
        }

        lock (_pauseLock)
        {
            _activeStartTicks = Stopwatch.GetTimestamp();
            _pausedTicksTotal = 0;
            if (_isPaused)
                _pauseStartedTicks = _activeStartTicks;
            _captureClockStarted = true;
        }

        try
        {
            while (!ct.IsCancellationRequested)
            {
                if (GetActiveElapsed().TotalMilliseconds >= _maxDurationMs)
                    break;

                if (!WaitWhilePaused(ct))
                    break;

                WaitForNextFrameSlot(ct);
                if (ct.IsCancellationRequested)
                    break;
                if (_isPaused)
                    continue;

                Bitmap? frameToEnqueue = null;
                try
                {
                    var captured = ScreenCapture.CaptureRegionForRecording(_region, _showCursor);
                    lastFrame?.Dispose();
                    lastFrame = (Bitmap)captured.Clone();
                    frameToEnqueue = captured;
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch
                {
                    if (lastFrame != null)
                        frameToEnqueue = new Bitmap(lastFrame);
                }

                if (frameToEnqueue == null)
                    continue;

                if (!EnqueueFrame(frameToEnqueue, ref index, ct))
                    break;

                if (lastFrame != null)
                    DuplicateQueuedFramesUntil(ref index, lastFrame, ct);
            }

            if (lastFrame != null && !ct.IsCancellationRequested)
                DuplicateQueuedFramesUntil(ref index, lastFrame, ct);
        }
        finally
        {
            if (_captureClockStarted)
                _recordedDuration = GetActiveElapsed();

            lastFrame?.Dispose();
            try { _frameQueue.CompleteAdding(); } catch (InvalidOperationException) { }
        }
    }

    public void Pause() => SetPausedState(true);

    public void Resume() => SetPausedState(false);

    private void SetPausedState(bool paused)
    {
        lock (_pauseLock)
        {
            if (paused)
            {
                if (_isPaused) return;
                _isPaused = true;
                _pauseStartedTicks = Stopwatch.GetTimestamp();
                return;
            }

            if (_isPaused && _pauseStartedTicks != 0)
                _pausedTicksTotal += Stopwatch.GetTimestamp() - _pauseStartedTicks;
            _pauseStartedTicks = 0;
            _isPaused = false;
            Monitor.PulseAll(_pauseLock);
        }
    }

    private TimeSpan GetActiveElapsed()
    {
        if (!_captureClockStarted)
            return TimeSpan.Zero;

        long pausedTicks = Interlocked.Read(ref _pausedTicksTotal);
        long pauseStart = Interlocked.Read(ref _pauseStartedTicks);
        if (_isPaused && pauseStart != 0)
            pausedTicks += Stopwatch.GetTimestamp() - pauseStart;

        long endTicks = Stopwatch.GetTimestamp() - pausedTicks;
        if (endTicks < _activeStartTicks)
            endTicks = _activeStartTicks;
        return Stopwatch.GetElapsedTime(_activeStartTicks, endTicks);
    }

    private bool WaitWhilePaused(CancellationToken ct)
    {
        lock (_pauseLock)
        {
            while (_isPaused && !ct.IsCancellationRequested)
                Monitor.Wait(_pauseLock, 100);
            return !ct.IsCancellationRequested;
        }
    }

    private void WaitForNextFrameSlot(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested && !_isPaused)
        {
            double nextDueSeconds = (double)_frameCount / _fps;
            double waitSeconds = nextDueSeconds - GetActiveElapsed().TotalSeconds;
            if (waitSeconds <= 0)
                break;

            int sleepMs = (int)Math.Min(20, waitSeconds * 1000);
            if (sleepMs <= 1)
            {
                Thread.Yield();
                continue;
            }

            try { Thread.Sleep(sleepMs); }
            catch (ThreadInterruptedException) { break; }
        }
    }

    private bool EnqueueFrame(Bitmap frame, ref int index, CancellationToken ct)
    {
        if (ct.IsCancellationRequested)
        {
            frame.Dispose();
            return false;
        }

        try
        {
            _frameQueue.Add((frame, index), ct);
        }
        catch (InvalidOperationException)
        {
            frame.Dispose();
            return false;
        }
        catch (OperationCanceledException)
        {
            frame.Dispose();
            return false;
        }

        Interlocked.Increment(ref _frameCount);
        index++;
        return true;
    }

    private void DuplicateQueuedFramesUntil(
        ref int index,
        Bitmap lastFrame,
        CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            int targetCount = VideoRecorder.GetExpectedFrameCount(GetActiveElapsed(), _fps);
            if (_frameCount >= targetCount)
                break;

            var duplicate = new Bitmap(lastFrame);
            if (!EnqueueFrame(duplicate, ref index, ct))
                break;
        }
    }

    private void WriteLoop()
    {
        try
        {
            if (_rawFramePath is not null)
            {
                WriteRawFrameStream();
                return;
            }

            foreach (var (frame, index) in _frameQueue.GetConsumingEnumerable())
            {
                string path = Path.Combine(_tempDir, $"frame_{index:D6}.bmp");
                using (frame)
                {
                    frame.Save(path, ImageFormat.Bmp);
                }
                Interlocked.Increment(ref _writtenFrameCount);
            }
        }
        catch (ObjectDisposedException) { }
    }

    private void WriteRawFrameStream()
    {
        using var stream = new BufferedStream(File.Create(_rawFramePath!), 1 << 20);
        byte[]? frameBuffer = null;
        foreach (var (frame, _) in _frameQueue.GetConsumingEnumerable())
        {
            using (frame)
            {
                frameBuffer = WriteBitmapBgra(frame, stream, frameBuffer);
            }
            Interlocked.Increment(ref _writtenFrameCount);
        }
    }

    /// <summary>Stops recording and encodes frames to GIF. Uses FFmpeg if available (10-50x faster).</summary>
    public string StopAndEncode(string outputPath)
    {
        _cts.Cancel();
        SetPausedState(false);
        // Ensure the consumer can drain and exit promptly.
        try { _frameQueue.CompleteAdding(); } catch { }

        // Wait for capture/writer threads to finish flushing frames to disk.
        if (_captureThread != null && !_captureThread.Join(10_000))
            throw new TimeoutException("GIF capture thread did not stop in time.");
        if (_writerThread != null && !_writerThread.Join(30_000))
            throw new TimeoutException("GIF writer thread did not flush frames in time.");

        try
        {
            var frameFiles = _rawFramePath is null
                ? Directory.EnumerateFiles(_tempDir, "frame_*.bmp").ToArray()
                : Array.Empty<string>();
            if (frameFiles.Length > 1)
                Array.Sort(frameFiles, StringComparer.Ordinal);

            int writtenFrameCount = Math.Max(_writtenFrameCount, frameFiles.Length);
            if (writtenFrameCount == 0)
                throw new InvalidOperationException("No frames captured.");

            int expectedFrameCount = VideoRecorder.GetExpectedFrameCount(_recordedDuration, _fps);
            if (expectedFrameCount > writtenFrameCount)
            {
                // Safety net only — in-loop duplication should already keep pace with the timer.
                PadFramesToCount(writtenFrameCount, expectedFrameCount);
                writtenFrameCount = expectedFrameCount;
            }

            if (_rawFramePath is null)
            {
                frameFiles = Directory.EnumerateFiles(_tempDir, "frame_*.bmp").ToArray();
                if (frameFiles.Length > 1)
                    Array.Sort(frameFiles, StringComparer.Ordinal);
            }

            // Try FFmpeg first (much faster GIF encoding with palette optimization).
            // If FFmpeg fails for any reason, fall back to in-process encoding.
            Exception? ffmpegError = null;
            var ffmpeg = _ffmpegPath;
            if (ffmpeg != null)
            {
                try
                {
                    if (_rawFramePath is not null && File.Exists(_rawFramePath))
                        EncodeFfmpegGifFromRaw(ffmpeg, outputPath, writtenFrameCount);
                    else
                        EncodeFfmpegGifFromBmpSequence(ffmpeg, outputPath);
                }
                catch (Exception ex)
                {
                    ffmpegError = ex;
                    TryDeleteTempFile(outputPath, "failed GIF output");
                }
            }

            if (!IsValidOutputFile(outputPath))
            {
                if (frameFiles.Length == 0)
                    throw new InvalidOperationException(
                        ffmpegError != null
                            ? $"GIF encoding failed. FFmpeg error: {ffmpegError.Message}"
                            : "GIF encoding failed.");

                try
                {
                    EncodeAnimatedGif(outputPath, frameFiles);
                }
                catch (Exception ex)
                {
                    throw new InvalidOperationException(
                        ffmpegError != null
                            ? $"GIF encoding failed. FFmpeg error: {ffmpegError.Message}"
                            : "GIF encoding failed.",
                        ex);
                }
            }

            if (!IsValidOutputFile(outputPath))
                throw new InvalidOperationException("GIF encoding failed — no output file produced.");

            return outputPath;
        }
        finally
        {
            Cleanup();
        }
    }

    private void PadFramesToCount(int currentCount, int targetCount)
    {
        if (currentCount <= 0 || targetCount <= currentCount)
            return;

        if (_rawFramePath is not null && File.Exists(_rawFramePath))
            PadRawFramesToCount(currentCount, targetCount);
        else
            PadBmpFramesToCount(currentCount, targetCount);
    }

    private void PadRawFramesToCount(int currentCount, int targetCount)
    {
        int frameBytes = _region.Width * _region.Height * 4;
        using var stream = new FileStream(_rawFramePath!, FileMode.Open, FileAccess.ReadWrite, FileShare.Read);
        long lastFrameOffset = (long)(currentCount - 1) * frameBytes;
        stream.Seek(lastFrameOffset, SeekOrigin.Begin);

        var lastFrame = new byte[frameBytes];
        if (stream.Read(lastFrame, 0, frameBytes) != frameBytes)
            return;

        stream.Seek(0, SeekOrigin.End);
        for (int i = currentCount; i < targetCount; i++)
            stream.Write(lastFrame, 0, frameBytes);
    }

    private void PadBmpFramesToCount(int currentCount, int targetCount)
    {
        string source = Path.Combine(_tempDir, $"frame_{currentCount - 1:D6}.bmp");
        if (!File.Exists(source))
            return;

        for (int i = currentCount; i < targetCount; i++)
        {
            string dest = Path.Combine(_tempDir, $"frame_{i:D6}.bmp");
            File.Copy(source, dest, overwrite: true);
        }
    }

    private void EncodeFfmpegGifFromRaw(string ffmpegPath, string outputPath, int frameCount)
    {
        string paletteFile = Path.Combine(_tempDir, "palette.png");
        string rawInput = _rawFramePath!;
        IReadOnlyList<string> inputArgs =
        [
            "-f", "rawvideo", "-pix_fmt", "bgra", "-s", $"{_region.Width}x{_region.Height}",
            "-framerate", _fps.ToString(System.Globalization.CultureInfo.InvariantCulture), "-i", rawInput
        ];

        RunFfmpegChecked(ffmpegPath,
            ["-y", ..inputArgs, "-vf", "format=bgr24,palettegen=stats_mode=diff:reserve_transparent=0", paletteFile],
            timeoutMs: 120_000);

        if (!File.Exists(paletteFile) || new FileInfo(paletteFile).Length == 0)
            throw new InvalidOperationException("FFmpeg palette generation failed — no palette file produced.");

        RunFfmpegChecked(ffmpegPath,
            ["-y", ..inputArgs, "-i", paletteFile, "-lavfi", "[0:v]format=bgr24[v];[v][1:v]paletteuse=dither=sierra2_4a",
                "-frames:v", frameCount.ToString(System.Globalization.CultureInfo.InvariantCulture), "-f", "gif", outputPath],
            timeoutMs: 120_000);

        if (!IsValidOutputFile(outputPath))
            throw new InvalidOperationException("FFmpeg GIF encoding failed — no output file produced.");
    }

    private void EncodeFfmpegGifFromBmpSequence(string ffmpegPath, string outputPath)
    {
        // FFmpeg two-pass: generate palette then encode with it for best quality
        string paletteFile = Path.Combine(_tempDir, "palette.png");
        string inputPattern = Path.Combine(_tempDir, "frame_%06d.bmp");

        // Pass 1: generate palette
        RunFfmpegChecked(ffmpegPath,
            ["-y", "-framerate", _fps.ToString(System.Globalization.CultureInfo.InvariantCulture), "-i", inputPattern,
                "-vf", "format=bgr24,palettegen=stats_mode=diff:reserve_transparent=0", paletteFile],
            timeoutMs: 120_000);

        if (!File.Exists(paletteFile) || new FileInfo(paletteFile).Length == 0)
            throw new InvalidOperationException("FFmpeg palette generation failed — no palette file produced.");

        // Pass 2: encode using palette
        RunFfmpegChecked(ffmpegPath,
            ["-y", "-framerate", _fps.ToString(System.Globalization.CultureInfo.InvariantCulture), "-i", inputPattern,
                "-i", paletteFile, "-lavfi", "[0:v]format=bgr24[v];[v][1:v]paletteuse=dither=sierra2_4a",
                "-f", "gif", outputPath],
            timeoutMs: 120_000);

        if (!IsValidOutputFile(outputPath))
            throw new InvalidOperationException("FFmpeg GIF encoding failed — no output file produced.");
    }

    private static void RunFfmpegChecked(string path, IReadOnlyList<string> args, int timeoutMs)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = path,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardError = true,
        };
        foreach (var arg in args)
            startInfo.ArgumentList.Add(arg);
        using var proc = new Process { StartInfo = startInfo };

        var stderr = new LimitedTextBuffer(32_768);
        proc.ErrorDataReceived += (_, e) =>
        {
            if (!string.IsNullOrWhiteSpace(e.Data))
                stderr.AppendLine(e.Data);
        };

        proc.Start();
        proc.BeginErrorReadLine();

        if (!proc.WaitForExit(timeoutMs))
        {
            try { proc.Kill(entireProcessTree: true); } catch { }
            try { proc.WaitForExit(2_000); } catch { }
            throw new TimeoutException("FFmpeg timed out while encoding GIF.");
        }

        try { proc.WaitForExit(500); } catch { } // allow async stderr flush

        if (proc.ExitCode != 0)
            throw new InvalidOperationException($"FFmpeg failed (exit code {proc.ExitCode}). {stderr}");
    }

    private void EncodeAnimatedGif(string outputPath, string[] frameFiles)
    {
        int delayMs = 1000 / _fps;
        using var gif = AnimatedGif.AnimatedGif.Create(outputPath, delayMs);
        foreach (var file in frameFiles)
        {
            using var img = Image.FromFile(file);
            gif.AddFrame(img, delay: -1, quality: GifQuality.Bit8);
        }
    }

    /// <summary>Gets the first frame as a Bitmap for preview. Caller must dispose.</summary>
    public Bitmap? GetFirstFrame()
    {
        try
        {
            var first = Path.Combine(_tempDir, "frame_000000.bmp");
            return File.Exists(first) ? BitmapPerf.LoadDetached(first) : null;
        }
        catch { return null; }
    }

    /// <summary>Cancels recording and discards all frames.</summary>
    public void Discard()
    {
        _cts.Cancel();
        SetPausedState(false);
        try { _frameQueue.CompleteAdding(); } catch { }
        _captureThread?.Join(10_000);
        _writerThread?.Join(10_000);
        Cleanup();
    }

    private void Cleanup()
    {
        TryDeleteTempDirectory(_tempDir);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _cts.Cancel();
        SetPausedState(false);
        while (_frameQueue.TryTake(out var pending))
            pending.frame.Dispose();
        _frameQueue.Dispose();
        _cts.Dispose();
        Cleanup();
    }

    private static bool IsValidOutputFile(string path)
    {
        try { return File.Exists(path) && new FileInfo(path).Length > 0; }
        catch { return false; }
    }

    private static void TryDeleteTempFile(string? path, string context)
    {
        if (string.IsNullOrWhiteSpace(path))
            return;

        try
        {
            if (File.Exists(path))
                File.Delete(path);
        }
        catch (Exception ex)
        {
            AppDiagnostics.LogWarning(
                "gif.temp-cleanup",
                $"Failed to delete {context} temporary file {Path.GetFileName(path)}: {ex.Message}",
                ex);
        }
    }

    private static void TryDeleteTempDirectory(string path)
    {
        try
        {
            if (Directory.Exists(path))
                Directory.Delete(path, true);
        }
        catch (Exception ex)
        {
            AppDiagnostics.LogWarning(
                "gif.temp-cleanup",
                $"Failed to delete GIF temporary directory {Path.GetFileName(path)}: {ex.Message}",
                ex);
        }
    }

    private static byte[] WriteBitmapBgra(Bitmap bitmap, Stream stream, byte[]? buffer)
    {
        var rect = new Rectangle(0, 0, bitmap.Width, bitmap.Height);
        var data = bitmap.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            int rowBytes = bitmap.Width * 4;
            int totalBytes = rowBytes * bitmap.Height;
            if (buffer is null || buffer.Length != totalBytes)
                buffer = new byte[totalBytes];

            if (data.Stride == rowBytes)
            {
                System.Runtime.InteropServices.Marshal.Copy(data.Scan0, buffer, 0, totalBytes);
            }
            else
            {
                for (int y = 0; y < bitmap.Height; y++)
                {
                    IntPtr rowPtr = IntPtr.Add(data.Scan0, y * data.Stride);
                    System.Runtime.InteropServices.Marshal.Copy(rowPtr, buffer, y * rowBytes, rowBytes);
                }
            }

            // Force alpha to 255 to prevent transparent green screen glitches
            for (int i = 3; i < totalBytes; i += 4)
            {
                buffer[i] = 255;
            }

            stream.Write(buffer, 0, totalBytes);
            return buffer;
        }
        finally
        {
            bitmap.UnlockBits(data);
        }
    }

    private sealed class LimitedTextBuffer(int maxChars)
    {
        private readonly int _maxChars = Math.Max(256, maxChars);
        private readonly System.Text.StringBuilder _sb = new();

        public void AppendLine(string line)
        {
            if (string.IsNullOrEmpty(line)) return;
            if (_sb.Length > 0) _sb.AppendLine();
            _sb.Append(line);

            if (_sb.Length <= _maxChars) return;
            int remove = _sb.Length - _maxChars;
            _sb.Remove(0, remove);
        }

        public override string ToString() => _sb.ToString();
    }
}
