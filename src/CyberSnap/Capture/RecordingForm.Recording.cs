using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.Windows.Forms;
using System.Windows.Threading;
using CyberSnap.Native;
using CyberSnap.Helpers;
using CyberSnap.Services;
using CyberSnap.UI;

namespace CyberSnap.Capture;

public sealed partial class RecordingForm
{
    private const string VideoPreviewSeekOffset = "0.40";
    private IDisposable? _desktopAudioSoundSuppression;

    // ─── Recording lifecycle ──────────────────────────────────────────



    private void TogglePause()
    {
        if (_state != State.Recording) return;
        if (_videoRecorder == null && _recorder == null) return;

        _isPaused = !_isPaused;
        if (_isPaused)
        {
            _videoRecorder?.Pause();
            _recorder?.Pause();
            _pauseStartTime = DateTime.UtcNow;
        }
        else
        {
            _videoRecorder?.Resume();
            _recorder?.Resume();
            if (_pauseStartTime.HasValue)
            {
                _totalPausedDuration += DateTime.UtcNow - _pauseStartTime.Value;
                _pauseStartTime = null;
            }
        }

        _controlBarWpf?.SetPaused(_isPaused);
        Invalidate();
        RecordingPauseChanged?.Invoke(_isPaused);
    }

    private bool HandleRecordingHotkey(int vk)
    {
        if (vk == (int)User32.VK_SPACE)
        {
            if (_state == State.Recording)
                TogglePause();
            return true;
        }

        if (vk == (int)User32.VK_RETURN)
        {
            if (_state == State.PreRecording)
                StartActualRecording();
            else if (_state == State.Recording)
                StopRecording();
            return true;
        }

        return false;
    }

    private void StopRecording()
    {
        if (_state != State.Recording) return;
        if (_recorder == null && _videoRecorder == null) return;
        if (Interlocked.Exchange(ref _recordingStopRequested, 1) != 0) return;
        _state = State.Encoding;
        _tickTimer?.Stop();
        _controlBarWpf?.TransitionToEncoding();

        var gifRec = _recorder; _recorder = null;
        var vidRec = _videoRecorder; _videoRecorder = null;
        CloseControlBar();
        Close();

        // Finalize the recording in the background after the UI closes.
        ThreadPool.QueueUserWorkItem(_ =>
        {
            Bitmap? firstFrame = null;
            try
            {
                try { System.Windows.Application.Current?.Dispatcher.BeginInvoke(() => ToastWindow.ShowEncodingWait(LocalizationService.Translate("Recording"), LocalizationService.Translate("Encoding, please wait..."))); } catch { }

                // GIF temp frames are deleted at the end of StopAndEncode — grab a poster first.
                firstFrame = gifRec?.GetFirstFrame();
                gifRec?.StopAndEncode(_savePath);
                vidRec?.StopAndEncode(_savePath);

                // Honor the live bar toggle (not a possibly-stale settings snapshot).
                if (gifRec != null && _openTrimmerAfterCapture && _onGifEncodedForTrimmer != null)
                    _onGifEncodedForTrimmer(_savePath);

                _desktopAudioSoundSuppression?.Dispose();
                _desktopAudioSoundSuppression = null;
                SoundService.PlayRecordStopSound();

                firstFrame ??= vidRec?.GetFirstFrame();
                firstFrame ??= TryCreateToastPreviewFrame(_savePath);
                
                RecordingCompleted?.Invoke(_savePath, firstFrame, _openTrimmerAfterCapture);
            }
            catch (Exception ex)
            {
                AppDiagnostics.LogError("recording.stop-failed", ex, "Exception in StopRecording background task.");
                firstFrame?.Dispose();
                TryDeleteZeroByteRecordingOutput(_savePath);

                RecordingFailed?.Invoke(ex);
            }
            finally
            {
                _desktopAudioSoundSuppression?.Dispose();
                _desktopAudioSoundSuppression = null;
                gifRec?.Dispose();
                vidRec?.Dispose();
            }
        });
    }

    private void DiscardRecording()
    {
        if (_state == State.Recording && Interlocked.Exchange(ref _recordingStopRequested, 1) != 0)
            return;

        _recordingStartCts?.Cancel();
        _tickTimer?.Stop();
        if (_recorder != null) { _recorder.Discard(); _recorder.Dispose(); _recorder = null; }
        if (_videoRecorder != null) { _videoRecorder.Discard(); _videoRecorder.Dispose(); _videoRecorder = null; }
        _desktopAudioSoundSuppression?.Dispose();
        _desktopAudioSoundSuppression = null;
        CloseControlBar();
        RecordingCancelled?.Invoke();
        Close();
    }

    /// <summary>Net recorded material excluding paused spans.</summary>
    private TimeSpan RecordedMaterialElapsed()
    {
        var raw = _recorder?.Elapsed ?? _videoRecorder?.Elapsed ?? TimeSpan.Zero;
        var pausedNow = _isPaused && _pauseStartTime.HasValue ? DateTime.UtcNow - _pauseStartTime.Value : TimeSpan.Zero;
        var net = raw - _totalPausedDuration - pausedNow;
        return net < TimeSpan.Zero ? TimeSpan.Zero : net;
    }

    private bool HasRecordedMaterial() =>
        _state == State.Recording
        && (_recorder != null || _videoRecorder != null)
        && RecordedMaterialElapsed() >= TimeSpan.FromSeconds(1);

    private void ConfirmDiscardRecording()
    {
        // The bar is TOPMOST: without this it would cover the modal.
        _controlBarWpf?.SuspendTopmost();
        bool confirmed;
        try
        {
            confirmed = ThemedConfirmDialog.Confirm(
                Handle,
                LocalizationService.Translate("Discard recording?"),
                LocalizationService.Translate("The recorded material will be discarded. This action cannot be undone."),
                primaryText: LocalizationService.Translate("Discard"),
                secondaryText: LocalizationService.Translate("Keep recording"),
                danger: true);
        }
        finally
        {
            // Resume (not Assert): stray re-asserts fired while the dialog was up
            // buried it behind the topmost bar again.
            _controlBarWpf?.ResumeTopmost();
        }

        if (confirmed)
        {
            DiscardRecording();
        }
    }

    internal static bool ShouldBlockStartForMissingFfmpeg(Models.RecordingFormat format, string? ffmpegPath) =>
        format != Models.RecordingFormat.GIF && string.IsNullOrWhiteSpace(ffmpegPath);

    private void ShowMissingFfmpegAlert()
    {
        AppDiagnostics.LogWarning(
            "recording.ffmpeg-missing",
            "MP4 recording blocked before start because ffmpeg.exe was not found.");

        // The bar is TOPMOST; suspend it so the modal stays visible above it.
        _controlBarWpf?.SuspendTopmost();
        try
        {
            ThemedConfirmDialog.Alert(
                Handle,
                LocalizationService.Translate("Recording error"),
                LocalizationService.Translate("FFmpeg is required to record MP4 videos. Install FFmpeg or place ffmpeg.exe next to CyberSnap.exe, then try again."),
                error: true,
                okText: LocalizationService.Translate("OK"));
        }
        finally
        {
            _controlBarWpf?.ResumeTopmost();
        }
    }

    private void PrepareRecording()
    {
        _state = State.PreRecording;
        _magHelper?.Close();
        _selectionAdorner?.Close();
        _selectionAdorner?.Dispose();
        _selectionAdorner = null;
        EnsureSelectionMonitorFromRect(_selection);
        _selection = ClampRectToSelectionMonitor(_selection);
        _recordRegion = _selection;

        TransitionToRecordingSurface();
        ShowControlBar();
        RefreshRecordingChromeLayout();

        // Resolve the encoder while the user reviews the selected region, rather
        // than making the first Record click pay for PATH probing.
        _ = Task.Run(VideoRecorder.FindFfmpeg);

        Current = this;
        Invalidate(_selection);
    }

    private static void PersistRecordingFps(Models.RecordingFormat format, int fps)
    {
        // Live instance first so the in-memory copy (and every later save from it)
        // agrees with the file. Detached write is only a fallback.
        try
        {
            var dispatcher = System.Windows.Application.Current?.Dispatcher;
            if (dispatcher is not null)
            {
                if (dispatcher.CheckAccess())
                {
                    if (System.Windows.Application.Current is App app)
                    {
                        app.PersistRecordingFps(format, fps);
                        return;
                    }
                }
                else
                {
                    dispatcher.Invoke(() =>
                    {
                        if (System.Windows.Application.Current is App app)
                            app.PersistRecordingFps(format, fps);
                    });
                    return;
                }
            }
        }
        catch { /* fall through to detached write */ }

        try
        {
            using var svc = new SettingsService();
            svc.Load();
            if (format == Models.RecordingFormat.GIF)
                svc.Settings.GifFps = fps;
            else
                svc.Settings.RecordingFps = fps;
            svc.Save();
            svc.FlushPendingWrites();
        }
        catch { /* settings may be locked */ }
    }

    private static void PersistSendToTrimmer(Models.RecordingFormat format, bool enabled)
    {
        try
        {
            bool forGif = format == Models.RecordingFormat.GIF;
            void Persist()
            {
                if (System.Windows.Application.Current is App app)
                    app.PersistOpenTrimmerAfterCapture(forGif, enabled);
            }

            var dispatcher = System.Windows.Application.Current?.Dispatcher;
            if (dispatcher is null)
                return;

            // Sync so completion / next recording bar see the updated live settings.
            if (dispatcher.CheckAccess())
                Persist();
            else
                dispatcher.Invoke(Persist);
        }
        catch { /* settings may be locked */ }
    }

    private DispatcherOperation<RecordingControlBarWindow> PrepareControlBar(Rectangle screenRegion)
        => _controlBarPreparation ??= RecordingControlBarWindow.PrepareAsync(
            screenRegion, _format, _fps, _openTrimmerAfterCapture, this, _savePath);

    private async void ShowControlBar()
    {
        var preparation = PrepareControlBar(GetRecordRegionScreen());
        RecordingControlBarWindow bar;
        try
        {
            bar = await preparation.Task;
        }
        catch (Exception ex)
        {
            if (!ReferenceEquals(_controlBarPreparation, preparation))
                return;
            _controlBarPreparation = null;
            AppDiagnostics.LogError("recording.bar-prepare", ex);
            RecordingFailed?.Invoke(ex);
            Close();
            return;
        }

        if (!ReferenceEquals(_controlBarPreparation, preparation))
            return;
        _controlBarPreparation = null;
        _controlBarWpf = bar;
        ConnectControlBar(bar);
        if (_handleDragBarHidden)
            bar.SetDragInProgress(true);
        bar.ShowForSelection(GetRecordRegionScreen());

        if (_startWhenBarReady)
        {
            _startWhenBarReady = false;
            StartActualRecording();
        }
    }

    private static async Task ClosePreparedControlBarAsync(Task<RecordingControlBarWindow> preparation)
    {
        try
        {
            var bar = await preparation.ConfigureAwait(false);
            bar.CloseSafely();
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { AppDiagnostics.LogError("recording.bar-close-prepared", ex); }
    }

    private void ConnectControlBar(RecordingControlBarWindow bar)
    {
        bar.FpsChanged += fps =>
        {
            _fps = fps;
            PersistRecordingFps(_format, fps);
        };
        bar.SendToTrimmerChanged += enabled =>
        {
            _openTrimmerAfterCapture = enabled;
            PersistSendToTrimmer(_format, enabled);
        };
        bar.StartClicked += () =>
        {
            if (_state == State.PreRecording)
                StartActualRecording();
        };
        bar.StopClicked += () =>
        {
            if (_state == State.Recording)
                StopRecording();
            else if (_state == State.Starting)
                DiscardRecording();
        };
        bar.PauseClicked += () =>
        {
            if (_state == State.Recording)
                TogglePause();
        };
        bar.CancelClicked += () =>
        {
            if (_state is State.PreRecording or State.Starting)
            {
                DiscardRecording();
            }
            else if (_state is State.Recording)
            {
                if (HasRecordedMaterial())
                    ConfirmDiscardRecording();
                else
                    DiscardRecording();
            }
        };
    }

    private async void StartActualRecording()
    {
        if (_state != State.PreRecording)
            return;

        if (_controlBarPreparation is not null)
        {
            _startWhenBarReady = true;
            return;
        }

        // Never start a recorder with an empty region; fall back to area selection.
        if (_recordRegion.Width <= 0 || _recordRegion.Height <= 0)
        {
            CloseControlBar();
            _state = State.Selecting;
            Invalidate();
            return;
        }

        // MP4 needs FFmpeg to encode; GIF falls back to the in-process encoder.
        // Check before moving to the recording state, switching chrome or playing
        // the start sound so a missing binary never looks like a recording that
        // started and failed on stop. Keep the selection open so retry works after
        // installing or placing ffmpeg.exe (FindFfmpeg does not cache misses).
        if (ShouldBlockStartForMissingFfmpeg(_format, VideoRecorder.FindFfmpeg()))
        {
            ShowMissingFfmpegAlert();
            return;
        }

        _state = State.Starting;
        _recordingStopRequested = 0;
        _totalPausedDuration = TimeSpan.Zero;
        _pauseStartTime = null;
        _isPaused = false;

        // Prefer FPS selected on the floating bar (if present).
        if (_controlBarWpf is not null)
            _fps = _controlBarWpf.Fps;

        _screenshot?.Dispose();
        _screenshot = null;
        _hoveredRecordingSettings = false;
        _recordingChromeToolTip?.Hide();

        TransitionToRecordingSurface();
        _controlBarWpf?.TransitionToRecording();
        UpdateControlBarPosition();
        ResolveBarPillsCollision();
        Invalidate();
        Update();

        var screenRegion = new Rectangle(
            _recordRegion.X + _virtualBounds.X,
            _recordRegion.Y + _virtualBounds.Y,
            _recordRegion.Width, _recordRegion.Height);

        _recordingStartCts?.Cancel();
        _recordingStartCts?.Dispose();
        var startCts = new CancellationTokenSource();
        _recordingStartCts = startCts;
        var startToken = startCts.Token;
        var startWatch = System.Diagnostics.Stopwatch.StartNew();
        _desktopAudioSoundSuppression = _recordDesktop ? SoundService.SuppressPlayback() : null;
        try
        {
            SoundService.PlayRecordStartSound();
            var started = await Task.Run(() =>
            {
                GifRecorder? gif = null;
                VideoRecorder? video = null;
                try
                {
                    startToken.ThrowIfCancellationRequested();
                    if (_format == Models.RecordingFormat.GIF)
                    {
                        gif = new GifRecorder(screenRegion, _fps, _maxDuration, _showCursor);
                        gif.Start(RecordingWarmupDelayMs);
                    }
                    else
                    {
                        video = new VideoRecorder(
                            screenRegion,
                            VideoRecorder.Format.MP4,
                            _fps,
                            _maxDuration,
                            _maxHeight,
                            _showCursor,
                            _recordMic,
                            _micDeviceId,
                            _recordDesktop,
                            _desktopDeviceId);
                        video.Start(_savePath, RecordingWarmupDelayMs);
                    }

                    startToken.ThrowIfCancellationRequested();
                    return (Gif: gif, Video: video);
                }
                catch
                {
                    try { gif?.Discard(); } catch { }
                    try { video?.Discard(); } catch { }
                    gif?.Dispose();
                    video?.Dispose();
                    throw;
                }
            }, startToken);

            if (startToken.IsCancellationRequested || IsDisposed || Disposing)
            {
                try { started.Gif?.Discard(); } catch { }
                try { started.Video?.Discard(); } catch { }
                started.Gif?.Dispose();
                started.Video?.Dispose();
                return;
            }

            _recorder = started.Gif;
            _videoRecorder = started.Video;
            _state = State.Recording;
            AppDiagnostics.LogInfo(
                "recording.start-timing",
                $"{_format} recorder initialized in {startWatch.ElapsedMilliseconds} ms; warmup={RecordingWarmupDelayMs} ms.");
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (Exception ex)
        {
            if (startToken.IsCancellationRequested || IsDisposed || Disposing)
                return;
            _desktopAudioSoundSuppression?.Dispose();
            _desktopAudioSoundSuppression = null;
            _recorder?.Dispose();
            _recorder = null;
            _videoRecorder?.Dispose();
            _videoRecorder = null;
            CloseControlBar();
            RecordingFailed?.Invoke(ex);
            Close();
            return;
        }
        finally
        {
            if (ReferenceEquals(_recordingStartCts, startCts))
            {
                startCts.Dispose();
                _recordingStartCts = null;
            }
        }

        _tickTimer = new System.Windows.Forms.Timer { Interval = 200 };
        _tickTimer.Tick += (_, _) =>
        {
            if ((_recorder != null && !_recorder.IsRecording) || (_videoRecorder != null && !_videoRecorder.IsRecording))
            {
                StopRecording();
                return;
            }

            var rawElapsed = _recorder?.Elapsed ?? _videoRecorder?.Elapsed ?? TimeSpan.Zero;
            var pausedNow = _isPaused && _pauseStartTime.HasValue ? DateTime.UtcNow - _pauseStartTime.Value : TimeSpan.Zero;
            var elapsed = rawElapsed - _totalPausedDuration - pausedNow;
            _controlBarWpf?.SetElapsed(elapsed);
        };
        _tickTimer.Start();
        Invalidate();
        RecordingCaptureStarted?.Invoke();
        // Clicking Record (or punching the hollow region) hands focus to the
        // window in the hole. Starting with Enter keeps the overlay focused.
        // Reclaim after layout so Space/Enter stay on the bar until the user
        // clicks another app.
        BeginInvoke(new Action(ReclaimTransportHotkeys));
    }

    private void TransitionToRecordingSurface()
    {
        _selectionAdorner?.Hide();
        Opacity = 1;

        BackColor = TransKey;
        TransparencyKey = TransKey;

        BuildHollowRegion();
        CaptureWindowExclusion.SetLogicalBounds(Handle, GetRecordingChromeScreenBounds);
        Invalidate();
    }

    private Rectangle GetRecordingChromeScreenBounds()
    {
        // Frame chrome only — the floating control bar is excluded on its own handle.
        if (_recordRegion.Width <= 0 || _recordRegion.Height <= 0)
            return Rectangle.Empty;

        const int frameThickness = 15;
        var bounds = new Rectangle(
            _virtualBounds.X + _recordRegion.X - frameThickness,
            _virtualBounds.Y + _recordRegion.Y - frameThickness,
            _recordRegion.Width + frameThickness * 2,
            _recordRegion.Height + frameThickness * 2);

        foreach (var pill in new[] { _recordingSizeChipRect, _recordingSettingsPillRect })
        {
            if (pill.IsEmpty)
                continue;
            bounds = Rectangle.Union(bounds, ClientToScreenRect(pill));
        }
        return bounds;
    }

    /// <summary>External stop (called from tray menu).</summary>
    public void RequestStop()
    {
        if (_state == State.Recording)
            BeginInvoke(new Action(StopRecording));
    }

    private static Bitmap? TryCreateToastPreviewFrame(string path)
    {
        try
        {
            var ext = Path.GetExtension(path);
            if (ext.Equals(".gif", StringComparison.OrdinalIgnoreCase))
            {
                using var image = Image.FromFile(path);
                return new Bitmap(image);
            }

            var ffmpeg = VideoRecorder.FindFfmpeg();
            if (ffmpeg == null)
                return null;

            var tempPath = Path.Combine(Path.GetTempPath(), $"CyberSnap_media_preview_{Guid.NewGuid():N}.jpg");
            try
            {
                var startInfo = new System.Diagnostics.ProcessStartInfo
                {
                    FileName = ffmpeg,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardError = true
                };
                startInfo.ArgumentList.Add("-y");
                startInfo.ArgumentList.Add("-ss");
                startInfo.ArgumentList.Add(VideoPreviewSeekOffset);
                startInfo.ArgumentList.Add("-i");
                startInfo.ArgumentList.Add(path);
                startInfo.ArgumentList.Add("-vf");
                startInfo.ArgumentList.Add("scale=480:-1");
                startInfo.ArgumentList.Add("-frames:v");
                startInfo.ArgumentList.Add("1");
                startInfo.ArgumentList.Add(tempPath);
                using var proc = System.Diagnostics.Process.Start(startInfo);

                proc?.WaitForExit(8000);
                if (proc is null || proc.ExitCode != 0 || !File.Exists(tempPath))
                    return null;

                using var frame = Image.FromFile(tempPath);
                return new Bitmap(frame);
            }
            finally
            {
                TryDeleteRecordingPreviewTempFile(tempPath);
            }
        }
        catch
        {
            return null;
        }
    }

    private static void TryDeleteZeroByteRecordingOutput(string path)
    {
        try
        {
            AppDiagnostics.LogInfo("debug.zero-byte-delete-check", $"Checking zero-byte output for deletion: {path} (exists={File.Exists(path)})");
            if (File.Exists(path))
            {
                var length = new FileInfo(path).Length;
                AppDiagnostics.LogInfo("debug.zero-byte-delete-check", $"File size for {Path.GetFileName(path)} is {length} bytes.");
                if (length == 0)
                {
                    AppDiagnostics.LogInfo("debug.zero-byte-delete", $"Deleting zero-byte file: {path}");
                    File.Delete(path);
                }
            }
        }
        catch (Exception ex)
        {
            AppDiagnostics.LogWarning(
                "recording.output-cleanup",
                $"Failed to delete failed recording output {Path.GetFileName(path)}: {ex.Message}",
                ex);
        }
    }

    private static void TryDeleteRecordingPreviewTempFile(string tempPath)
    {
        try
        {
            if (File.Exists(tempPath))
                File.Delete(tempPath);
        }
        catch (Exception ex)
        {
            AppDiagnostics.LogWarning(
                "recording.preview-temp-cleanup",
                $"Failed to delete temporary recording preview file {Path.GetFileName(tempPath)}: {ex.Message}",
                ex);
        }
    }
}
