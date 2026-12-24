using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using CyberSnap.Services;
using CyberSnap.Helpers;
using CyberSnap.Capture;
using System.Windows.Controls.Primitives;

namespace CyberSnap.UI
{
    public partial class VideoTrimmerWindow : Window
    {
        private string _mediaFilePath;
        private readonly SettingsService _settingsService;
        private DateTime _lastPlaybackUpdate;
        private bool _isSliderDragging;
        private bool _isHandleDragging;
        private DateTime _lastHandleSeekTime = DateTime.MinValue;
        private double _videoDurationSeconds;

        private double _startTimeSeconds;
        private double _endTimeSeconds;
        private double _fps = 30.0;
        private double _lastTargetSeekSeconds = -1;
        private bool _hasAudioTrack;
        private bool _isGif;
        private bool _suppressLoadBanner;
        private readonly DispatcherTimer _audioPersistTimer;
        private bool _audioPersistPending;
        private bool _trimButtonVisible;
        private double _trimButtonExpandedWidth;
        private bool _detailedTimeDisplay = true;
        private bool _loopEnabled = true;
        private bool _preciseCut;

        private static readonly SolidColorBrush GreenLedBrush = new(Theme.StatusGreen);
        private static readonly SolidColorBrush GreenLedAuraBrush = new(Theme.WithAlpha(Theme.StatusGreen, 50));
        private static readonly SolidColorBrush OrangeLedBrush = new(Theme.WarningAccent);
        private static readonly SolidColorBrush OrangeLedAuraBrush = new(Theme.WithAlpha(Theme.WarningAccent, 50));

        private DispatcherTimer? _bannerTimer;
        private int _bannerTicks;

        private double _userTargetSeconds = -1;
        private DateTime _lastUserDragTime = DateTime.MinValue;
        private DateTime _gifPlayAnchorUtc;
        private double _gifPlayAnchorPosition;
        private double _gifPausedTimelineSeconds;
        private bool _gifTimelinePaused;
        private GifFrameSequence? _gifSequence;
        private Mp4FrameSequence? _mp4Sequence;
        private int _gifDisplayedFrameIndex = -1;
        private int _gifLoadVersion;
        private int _mp4LoadVersion;
        private long _sourceFileBytes;
        private long _videoBitRate;
        private CancellationTokenSource? _exportCts;
        private CancellationTokenSource? _previewLoadCts;
        private bool _isExporting;
        private const double MinSegmentSeconds = 0.05;
        // The precise path re-encodes audio as AAC at this bitrate.
        private const long PreciseAudioBitRate = 192_000;
        private const int WaveformBuckets = 180;
        private const double FilmstripThumbHeight = 30;
        private double _filmstripAspect;
        private int _filmstripCount;
        private DispatcherTimer? _filmstripResizeTimer;

        public VideoTrimmerWindow(string filePath, SettingsService settingsService, Bitmap? posterFrame = null, bool ephemeral = false)
        {
            _mediaFilePath = Path.GetFullPath(filePath);
            _settingsService = settingsService;
            _isGif = string.Equals(Path.GetExtension(filePath), ".gif", StringComparison.OrdinalIgnoreCase);

            _audioPersistTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
            _audioPersistTimer.Tick += (_, _) =>
            {
                _audioPersistTimer.Stop();
                if (!_audioPersistPending)
                    return;

                _audioPersistPending = false;
                if (Application.Current is App app)
                    app.PersistVideoTrimmerAudio(VolumeControl.Volume, VolumeControl.IsExportMuted);
            };
            
            InitializeComponent();

            // Register with handledEventsToo=true so these handlers fire even
            // when the Slider's IsMoveToPointEnabled class handler marks the
            // tunneling PreviewMouseDown event as Handled (which suppresses
            // normal XAML-registered instance handlers).
            TimeSlider.AddHandler(UIElement.PreviewMouseDownEvent,
                new MouseButtonEventHandler(TimeSlider_PreviewMouseDown), true);
            TimeSlider.AddHandler(UIElement.PreviewMouseUpEvent,
                new MouseButtonEventHandler(TimeSlider_PreviewMouseUp), true);

            CyberSnapWindowChrome.Apply(this, fitMaximizedToWorkArea: true);
            UiScale.Set(settingsService.Settings.UiScale);
            UiScale.ApplyToWindow(this, RootBorder, scaleWindowBounds: true);
            
            ApplyTheme();
            SetupPreviewZoom();
            DpiChanged += (_, _) => UpdateZoomCursor();
            
            _lastPlaybackUpdate = DateTime.UtcNow;
            CompositionTarget.Rendering += OnRendering;
            StateChanged += (_, _) => RecenterPreviewOnStateChange();
            
            // Determine FPS from settings
            _fps = _isGif ? settingsService.Settings.GifFps : settingsService.Settings.RecordingFps;
            if (_fps <= 0) _fps = 30.0;

            _restoringSession = true;
            InitializeVolumeControl();
            _restoringSession = false;
            CacheTrimButtonWidth();
            SetTrimButtonVisible(false, animate: false);

            _preciseCut = settingsService.Settings.VideoTrimmerPreciseCut;
            PreciseCutToggleBtn.IsChecked = _preciseCut;
            _loopEnabled = settingsService.Settings.VideoTrimmerLoopEnabled;
            LoopToggleBtn.IsChecked = _loopEnabled;
            _detailedTimeDisplay = settingsService.Settings.VideoTrimmerDetailedTimeDisplay;
            RefreshLocalization();

            // Open animation: start slightly scaled down and transparent, animate in when Loaded
            RootBorder.Opacity = 0;
            RootScale.ScaleX = 0.97;
            RootScale.ScaleY = 0.97;
            Loaded += (_, _) => PlayOpenAnimation();

            InitializeTabs(filePath, posterFrame, ephemeral);
        }
        
        /// <summary>Re-reads every catalog string after an interface language change.</summary>
        public void RefreshLocalization()
        {
            var lang = _settingsService.Settings.InterfaceLanguage;
            LocalizationService.ApplyCurrentCulture(lang);
            LocalizationService.ApplyTo(this, lang);
            WindowTitles.ApplyTaskbar(this, WindowTitles.Trimmer, lang);
            TrimmerTitleBar.Title = LocalizationService.Translate(lang, WindowTitles.Trimmer);
            TrimmerTitleBar.RefreshLocalization();
            CopyFileBtn.Content = LocalizationService.Translate(lang, "Copy");
            SaveAsNewBtn.Content = LocalizationService.Translate(lang, "Save as...");
            TrimBtn.Content = LocalizationService.Translate(lang, "Trim");
            ResetBtn.Content = LocalizationService.Translate(lang, "Reset");
            PropsBtn.Content = LocalizationService.Translate(lang, "Properties");
            PropsBtn.ToolTip = LocalizationService.Translate(lang, "Show media properties");
            VolumeControl.InterfaceLanguage = lang;
            VolumeControl.UpdateTooltips();
            UpdatePreciseCutTooltip();
            UpdatePlayPauseToolTip();
            UpdateAllTooltips();
        }

        public void ApplyTheme()
        {
            Theme.Refresh();
            RootBorder.Background = Theme.Brush(Theme.BgPrimary);
            RootBorder.BorderBrush = Theme.Brush(Theme.WindowBorder);
            RootBorder.BorderThickness = new Thickness(1);

            Resources["ThemeTextPrimaryBrush"] = Theme.Brush(Theme.TextPrimary);
            Resources["ThemeTextSecondaryBrush"] = Theme.Brush(Theme.TextSecondary);
            Resources["ThemeMutedBrush"] = Theme.Brush(Theme.TextMuted);
            Resources["ThemeCardBrush"] = Theme.Brush(Theme.BgCard);
            Resources["ThemeInputBackgroundBrush"] = Theme.Brush(Theme.BgSecondary);
            Resources["ThemeInputBorderBrush"] = Theme.Brush(Theme.BorderSubtle);
            Resources["ThemeWindowBorderBrush"] = Theme.Brush(Theme.WindowBorder);
            Resources["ThemeAccentBrush"] = Theme.Brush(Theme.Accent);
            Resources["ThemeAccentSubtleBrush"] = Theme.Brush(Theme.AccentSubtle);
            Resources["ThemeAccentHoverBrush"] = Theme.Brush(Theme.AccentHover);
            Resources["ThemeSeparatorBrush"] = Theme.Brush(Theme.Separator);
            Resources["ThemeTrimmerLedGreenBrush"] = GreenLedBrush;
            Resources["ThemeTrimmerLedGreenAuraBrush"] = GreenLedAuraBrush;
            Resources["ThemeTrimmerLedHighlightBrush"] = Theme.Brush(Theme.TrimmerLedHighlight);
            Resources["ThemeTrimmerHandleMarkBrush"] = Theme.Brush(Theme.TrimmerHandleMark);
            Resources["ThemeTrimmerHandleHoverBorderBrush"] = Theme.Brush(Theme.TrimmerHandleHoverBorder);
            Resources["ThemeTrimmerHandleDraggingFillBrush"] = Theme.Brush(Theme.TrimmerHandleDraggingFill);
            Resources["ThemeTrimmerCutSegmentBrush"] = Theme.Brush(Theme.TrimmerCutSegment);
            Resources["ThemeTrimmerKeepSegmentBrush"] = Theme.Brush(Theme.TrimmerKeepSegment);
            PreviewFrame.Background = Theme.Brush(Theme.OverlayBlack);
            ProgressOverlay.Background = Theme.Brush(Theme.TrimmerProgressOverlay);
            Waveform.BarBrush = Theme.Brush(Theme.TextSecondary);
            VolumeControl.RefreshThemeBrushes();
            Icon = WindowIcons.Wpf(WindowIconKind.Trimmer);

            // Setup dynamic colors for the action banner overlay to match the Annotation Editor style precisely
            var accentBrush = Theme.Brush(Theme.Accent) as SolidColorBrush;
            var cardBrush = Theme.Brush(Theme.BgCard) as SolidColorBrush;
            if (accentBrush != null && cardBrush != null)
            {
                BannerBorder.Background = new SolidColorBrush(System.Windows.Media.Color.FromArgb(200, cardBrush.Color.R, cardBrush.Color.G, cardBrush.Color.B));
                BannerBorder.BorderBrush = new SolidColorBrush(System.Windows.Media.Color.FromArgb(150, accentBrush.Color.R, accentBrush.Color.G, accentBrush.Color.B));
                
                var shadow = BannerBorder.Effect as System.Windows.Media.Effects.DropShadowEffect;
                if (shadow != null)
                {
                    shadow.Color = accentBrush.Color;
                }
            }

            TrimmerTitleBar.RefreshIcons();
            InitZoomIcons();
            if (_active is not null) RefreshTabs();
        }

        private void TitleBar_DragWindow(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton == MouseButton.Left)
            {
                if (e.ClickCount == 2)
                {
                    this.WindowState = this.WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
                }
                else
                {
                    this.DragMove();
                }
            }
        }
        
        private void OnRendering(object? sender, EventArgs e)
        {
            // Throttle to ~20 updates/sec (50 ms), matching the original timer interval
            var now = DateTime.UtcNow;
            if ((now - _lastPlaybackUpdate).TotalMilliseconds < 50)
                return;
            _lastPlaybackUpdate = now;

            if (!_isSliderDragging && !_isHandleDragging && _videoDurationSeconds > 0)
            {
                bool isPlaying = IsPlaying();

                if (_isGif || _mp4Sequence != null)
                {
                    if (_isGif && _gifSequence == null)
                        return;
                    if (!_isGif && _mp4Sequence == null)
                        return;

                    if (isPlaying)
                    {
                        double timeline = GetGifTimelinePosition();

                        if (timeline >= _endTimeSeconds - 0.02)
                        {
                            if (_loopEnabled)
                            {
                                if (Math.Abs(_lastTargetSeekSeconds - _startTimeSeconds) > 0.01)
                                {
                                    RestartPreviewLoop();
                                    return;
                                }
                            }
                            else
                            {
                                PausePlayback();
                                SeekMediaTo(_endTimeSeconds);
                                TimeSlider.Value = _endTimeSeconds;
                                UpdateTimeStatus();
                                return;
                            }
                        }
                        else if (timeline < _endTimeSeconds - 0.2)
                        {
                            _lastTargetSeekSeconds = -1;
                        }

                        UpdatePreviewFrameDisplay(timeline);
                        TimeSlider.Value = timeline;
                        UpdateTimeStatus();
                    }

                    return;
                }
            }
        }
        
        private void DisposeGifSequence()
        {
            _gifSequence?.Dispose();
            _gifSequence = null;
            _gifDisplayedFrameIndex = -1;
        }

        private void ShowProgressOverlay(string message)
        {
            ProgressText.Text = message;
            CancelExportBtn.Visibility = Visibility.Collapsed;
            ExportProgressBar.IsIndeterminate = true;
            ProgressOverlay.Visibility = Visibility.Visible;
            UpdateZoomControlsVisibility();
        }

        private void HideProgressOverlay()
        {
            CancelExportBtn.Visibility = Visibility.Collapsed;
            ExportProgressBar.IsIndeterminate = true;
            ExportProgressBar.Value = 0;
            ProgressOverlay.Visibility = Visibility.Collapsed;
            UpdateZoomControlsVisibility();
        }

        private void ShowExportProgress()
        {
            string lang = _settingsService.Settings.InterfaceLanguage;
            ProgressText.Text = LocalizationService.Translate(lang, "Exporting...");
            ExportProgressBar.IsIndeterminate = false;
            ExportProgressBar.Minimum = 0;
            ExportProgressBar.Maximum = 1;
            ExportProgressBar.Value = 0;
            CancelExportBtn.Content = LocalizationService.Translate(lang, "Cancel");
            CancelExportBtn.Visibility = Visibility.Visible;
            ProgressOverlay.Visibility = Visibility.Visible;
            UpdateZoomControlsVisibility();
        }

        private void UpdateExportProgress(double fraction)
        {
            string lang = _settingsService.Settings.InterfaceLanguage;
            fraction = Math.Clamp(fraction, 0, 1);
            ExportProgressBar.Value = fraction;
            ProgressText.Text = $"{LocalizationService.Translate(lang, "Exporting...")} {Math.Round(fraction * 100)}%";
        }

        private void CancelExportBtn_Click(object sender, RoutedEventArgs e)
        {
            _exportCts?.Cancel();
        }

        private static void TryKillProcess(Process process)
        {
            try
            {
                if (!process.HasExited)
                    process.Kill(entireProcessTree: true);
            }
            catch (Exception ex)
            {
                AppDiagnostics.LogWarning("ffmpeg.trim-kill", $"Could not kill FFmpeg process: {ex.Message}", ex);
            }
        }

        private void DisposeMp4Sequence()
        {
            _mp4Sequence?.Dispose();
            _mp4Sequence = null;
            _gifDisplayedFrameIndex = -1;
        }

        /// <summary>
        /// Detaches live playback and releases decoded frames + the audio player
        /// before a reload/overwrite. Shared by Trim / Save as... / file switch
        /// so the three paths cannot diverge.
        /// </summary>
        private void TeardownPreviewForReload()
        {
            // Preserve the captured session while its player is unavailable.
            // Modal close prompts can run during the export replacement delay.
            _previewReady = false;
            CompositionTarget.Rendering -= OnRendering;
            ReleaseDecodedMedia();
            try { MediaPlayer.Close(); } catch { }
        }

        private void ReleaseDecodedMedia()
        {
            CancelPreviewLoad();
            DisposeGifSequence();
            DisposeMp4Sequence();
            GifPreviewImage.Source = null;
            _filmstripResizeTimer?.Stop();
            Filmstrip.Children.Clear();
            Waveform.Peaks = new float[WaveformBuckets];
            UpdateWaveformSelection();
        }

        private void ReattachPreviewRendering()
        {
            CompositionTarget.Rendering -= OnRendering;
            CompositionTarget.Rendering += OnRendering;
        }

        private CancellationToken NewPreviewLoadToken()
        {
            // NOTE: must NOT bump _gifLoadVersion/_mp4LoadVersion here.
            // The caller already incremented its version to invalidate any
            // previous load; bumping again would instantly invalidate the new
            // load itself and leave the "Loading..." overlay stuck forever.
            try { _previewLoadCts?.Cancel(); } catch { }
            _previewLoadCts?.Dispose();
            _previewLoadCts = new CancellationTokenSource();
            return _previewLoadCts.Token;
        }

        private void CancelPreviewLoad()
        {
            Interlocked.Increment(ref _gifLoadVersion);
            Interlocked.Increment(ref _mp4LoadVersion);
            try { _previewLoadCts?.Cancel(); } catch { }
            _previewLoadCts?.Dispose();
            _previewLoadCts = null;
        }

        private double GetSegmentSeconds() => Math.Max(_endTimeSeconds - _startTimeSeconds, 0);

        private bool IsSegmentValid()
            => _videoDurationSeconds > 0
            && _endTimeSeconds > _startTimeSeconds
            && GetSegmentSeconds() >= MinSegmentSeconds;

        private bool IsCropModified()
            => _startTimeSeconds > MinSegmentSeconds
            || _endTimeSeconds < (_videoDurationSeconds - MinSegmentSeconds);

        private async Task LoadMp4PreviewAsync()
        {
            var session = _active;
            int loadVersion = Interlocked.Increment(ref _mp4LoadVersion);
            string path = _mediaFilePath;
            string lang = _settingsService.Settings.InterfaceLanguage;
            CancellationToken previewCt = NewPreviewLoadToken();

            ShowProgressOverlay(LocalizationService.Translate(lang, "Loading video..."));
            MediaPlayer.Visibility = Visibility.Collapsed;

            await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.Render);

            Mp4FrameSequence? sequence = null;
            MediaProbe.MediaInfo? mediaInfo = null;
            bool hasAudioTrack = false;
            Exception? loadError = null;
            try
            {
                sequence = await Mp4FrameSequence.OpenAsync(path, _fps, previewCt);
                mediaInfo = await MediaProbe.TryGetMediaInfoAsync(path, previewCt);
                hasAudioTrack = mediaInfo != null ? mediaInfo.Audio is not null : await MediaHasAudioTrackAsync(path, previewCt);
            }
            catch (OperationCanceledException)
            {
                sequence?.Dispose();
                return;
            }
            catch (Exception ex)
            {
                loadError = ex;
            }

            if (_sessionsFinalized || !ReferenceEquals(session, _active) || loadVersion != _mp4LoadVersion)
            {
                sequence?.Dispose();
                return;
            }

            if (loadError != null)
            {
                sequence?.Dispose();
                HideProgressOverlay();
                AppDiagnostics.LogError("trimmer.mp4-load", loadError);
                ToastWindow.ShowError(
                    LocalizationService.Translate(lang, "Media load failed"),
                    LocalizationService.Translate(lang, loadError.Message));
                return;
            }

            ApplyAudioTrackState(hasAudioTrack);
            ApplyLoadedMp4Preview(sequence!, lang, loadVersion, mediaInfo);
        }

        private void ApplyLoadedMp4Preview(Mp4FrameSequence sequence, string lang, int loadVersion, MediaProbe.MediaInfo? mediaInfo)
        {
            if (loadVersion != _mp4LoadVersion)
            {
                sequence.Dispose();
                return;
            }

            DisposeMp4Sequence();
            _mp4Sequence = sequence;
            ResetPreviewZoom();

            MediaPlayer.Visibility = Visibility.Collapsed;
            GifPreviewImage.Visibility = Visibility.Visible;

            _videoDurationSeconds = _mp4Sequence.TotalDurationSeconds;
            _sourceFileBytes = TryGetFileSize(_mediaFilePath);
            _videoBitRate = 0;
            if (mediaInfo is { } info)
            {
                _videoBitRate = info.Video is { BitRate: > 0 } video
                    ? video.BitRate
                    : info.FormatBitRate > 0
                        ? Math.Max(0, info.FormatBitRate - (info.Audio?.BitRate ?? 0))
                        : 0;
            }
            TimeSlider.Maximum = _videoDurationSeconds;
            _startTimeSeconds = 0;
            _endTimeSeconds = _videoDurationSeconds;

            SetStartBtn.IsChecked = false;
            SetEndBtn.IsChecked = false;

            RefreshTimeDisplay();
            UpdateMarkerLabels();
            EvaluateCropState();

            if (!_suppressLoadBanner)
                ShowBanner(LocalizationService.Translate(lang, "MP4 loaded"));
            _suppressLoadBanner = false;

            if (_hasAudioTrack)
            {
                MediaPlayer.Source = new Uri(_mediaFilePath, UriKind.Absolute);
                MediaPlayer.Pause();
            }

            ResetGifPlayAnchor(0);
            _gifTimelinePaused = false;
            UpdatePreviewFrameDisplay(0, force: true);
            SetPlayPauseIcon(true);
            UpdatePlayPauseToolTip();
            BuildFilmstrip();
            StartWaveformLoad(loadVersion);
            HideProgressOverlay();

            RestoreLoadedSession();
        }

        private void LoadMp4Preview()
        {
            TrackPreviewLoad(LoadMp4PreviewAsync());
        }

        private void SyncMp4Audio(double seconds, bool play)
        {
            if (!_hasAudioTrack)
                return;

            seconds = Math.Clamp(seconds, 0, _videoDurationSeconds);
            MediaPlayer.Position = TimeSpan.FromSeconds(seconds);
            if (play)
                MediaPlayer.Play();
            else
                MediaPlayer.Pause();
        }

        private async Task LoadGifPreviewAsync()
        {
            var session = _active;
            int loadVersion = Interlocked.Increment(ref _gifLoadVersion);
            string path = _mediaFilePath;
            int defaultDelayMs = Math.Max(1, (int)Math.Round(1000.0 / _fps));
            string lang = _settingsService.Settings.InterfaceLanguage;
            CancellationToken previewCt = NewPreviewLoadToken();

            ShowProgressOverlay(LocalizationService.Translate(lang, "Loading GIF..."));
            GifPreviewImage.Visibility = Visibility.Collapsed;
            MediaPlayer.Visibility = Visibility.Collapsed;

            // Let the window and loading overlay paint before decoding the GIF on a worker thread.
            await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.Render);

            GifFrameSequence? sequence = null;
            Exception? loadError = null;
            try
            {
                sequence = await Task.Run(() => GifFrameSequence.Open(path, defaultDelayMs), previewCt);
            }
            catch (OperationCanceledException)
            {
                sequence?.Dispose();
                return;
            }
            catch (Exception ex)
            {
                loadError = ex;
            }

            if (_sessionsFinalized || !ReferenceEquals(session, _active) || loadVersion != _gifLoadVersion)
            {
                sequence?.Dispose();
                return;
            }

            if (loadError != null)
            {
                sequence?.Dispose();
                HideProgressOverlay();
                AppDiagnostics.LogError("trimmer.gif-load", loadError);
                ToastWindow.ShowError(
                    LocalizationService.Translate(lang, "Media load failed"),
                    LocalizationService.Translate(lang, loadError.Message));
                return;
            }

            ApplyLoadedGifPreview(sequence!, lang, loadVersion);
        }

        private void ApplyLoadedGifPreview(GifFrameSequence sequence, string lang, int loadVersion)
        {
            if (loadVersion != _gifLoadVersion)
            {
                sequence.Dispose();
                return;
            }

            DisposeGifSequence();
            _gifSequence = sequence;
            ResetPreviewZoom();

            MediaPlayer.Visibility = Visibility.Collapsed;
            GifPreviewImage.Visibility = Visibility.Visible;

            double duration = _gifSequence.TotalDurationSeconds;
            if (duration <= 0.05)
                duration = ResolveGifDuration(0);

            _videoDurationSeconds = duration;
            _sourceFileBytes = TryGetFileSize(_mediaFilePath);
            _videoBitRate = 0;
            TimeSlider.Maximum = _videoDurationSeconds;
            _startTimeSeconds = 0;
            _endTimeSeconds = _videoDurationSeconds;

            SetStartBtn.IsChecked = false;
            SetEndBtn.IsChecked = false;

            RefreshTimeDisplay();
            UpdateMarkerLabels();
            EvaluateCropState();

            if (!_suppressLoadBanner)
                ShowBanner(LocalizationService.Translate(lang, "GIF loaded"));
            _suppressLoadBanner = false;

            ResetGifPlayAnchor(0);
            _gifTimelinePaused = false;
            UpdatePreviewFrameDisplay(0, force: true);
            SetPlayPauseIcon(true);
            UpdatePlayPauseToolTip();
            BuildFilmstrip();
            HideProgressOverlay();
            RestoreLoadedSession();
        }

        private void LoadGifPreview()
        {
            TrackPreviewLoad(LoadGifPreviewAsync());
        }

        private void UpdatePreviewFrameDisplay(double seconds, bool force = false)
        {
            int frameIndex;
            BitmapSource source;

            if (_isGif)
            {
                if (_gifSequence == null)
                    return;

                frameIndex = _gifSequence.GetFrameIndexAt(seconds);
                if (!force && frameIndex == _gifDisplayedFrameIndex)
                    return;

                source = _gifSequence.GetFrameSource(frameIndex);
            }
            else
            {
                if (_mp4Sequence == null)
                    return;

                frameIndex = _mp4Sequence.GetFrameIndexAt(seconds);
                if (!force && frameIndex == _gifDisplayedFrameIndex)
                    return;

                source = _mp4Sequence.GetFrameSource(frameIndex);
            }

            GifPreviewImage.Source = source;
            _gifDisplayedFrameIndex = frameIndex;
            NotifyPreviewFrameReady();
        }

        private void NotifyPreviewFrameReady()
        {
            if (GifPreviewImage.Source is not BitmapSource bmp)
                return;

            bool sizeChanged = bmp.PixelWidth != _previewPixelW || bmp.PixelHeight != _previewPixelH;
            if (!_didInitialContain || sizeChanged)
            {
                _previewPixelW = bmp.PixelWidth;
                _previewPixelH = bmp.PixelHeight;
                ApplyZoom();
                TryApplyInitialContain();
            }
        }

        private void RestartPreviewLoop()
        {
            _lastTargetSeekSeconds = _startTimeSeconds;
            _gifTimelinePaused = false;
            ResetGifPlayAnchor(_startTimeSeconds);
            UpdatePreviewFrameDisplay(_startTimeSeconds, force: true);
            if (!_isGif)
                SyncMp4Audio(_startTimeSeconds, play: true);
        }

        private void ResetGifPlayAnchor(double timelineSeconds)
        {
            _gifPlayAnchorUtc = DateTime.UtcNow;
            _gifPlayAnchorPosition = timelineSeconds;
            _gifPausedTimelineSeconds = timelineSeconds;
        }

        private double GetGifTimelinePosition()
        {
            if (_gifTimelinePaused || !IsPlaying())
                return _gifPausedTimelineSeconds;

            double elapsed = (DateTime.UtcNow - _gifPlayAnchorUtc).TotalSeconds;
            return Math.Min(_gifPlayAnchorPosition + elapsed, _endTimeSeconds);
        }

        private double GetCurrentTimelineSeconds()
        {
            if (_isGif || _mp4Sequence != null)
                return GetGifTimelinePosition();

            return 0;
        }

        private void SyncGifTimelineAfterSeek(double timelineSeconds)
        {
            timelineSeconds = Math.Clamp(timelineSeconds, 0, _videoDurationSeconds);
            _gifPausedTimelineSeconds = timelineSeconds;
            _gifPlayAnchorPosition = timelineSeconds;
            _gifPlayAnchorUtc = DateTime.UtcNow;
        }

        private double ResolveGifDuration(double naturalDurationSeconds)
        {
            double ffprobeDuration = GetMediaDurationViaFfprobe(_mediaFilePath);
            if (ffprobeDuration > 0.05)
                return ffprobeDuration;

            double frameDuration = GetGifDurationFromFrameCount(_mediaFilePath, _fps);
            if (frameDuration > 0.05)
                return frameDuration;

            try
            {
                double gdiDuration = GetGifDuration(_mediaFilePath);
                if (gdiDuration > 0.05)
                    return gdiDuration;
            }
            catch (Exception ex)
            {
                AppDiagnostics.LogWarning("trimmer.gif-duration", $"Failed to read GIF duration via GDI+: {ex.Message}", ex);
            }

            if (naturalDurationSeconds > 0.05)
                return naturalDurationSeconds;

            return 0;
        }

        private static double GetGifDurationFromFrameCount(string filePath, double fps)
        {
            if (fps <= 0)
                return 0;

            int frameCount = GetGifFrameCount(filePath);
            return frameCount > 0 ? frameCount / fps : 0;
        }

        private static int GetGifFrameCount(string filePath)
        {
            if (!File.Exists(filePath))
                return 0;

            try
            {
                using var img = System.Drawing.Image.FromFile(filePath);
                var dimension = new System.Drawing.Imaging.FrameDimension(img.FrameDimensionsList[0]);
                return img.GetFrameCount(dimension);
            }
            catch
            {
                return 0;
            }
        }

        private static double GetMediaDurationViaFfprobe(string mediaPath)
        {
            double fromFrames = MediaProbe.TryGetFrameCountDuration(mediaPath);
            if (fromFrames > 0.05)
                return fromFrames;

            return MediaProbe.TryGetDurationSeconds(mediaPath);
        }

        private void MediaPlayer_MediaOpened(object sender, RoutedEventArgs e)
        {
            if (_isGif || !_hasAudioTrack || _mp4Sequence == null)
                return;

            SyncMp4Audio(GetGifTimelinePosition(), play: IsPlaying());
        }

        private static double GetGifDuration(string filePath)
        {
            if (!File.Exists(filePath))
                return 0;

            try
            {
                using var img = System.Drawing.Image.FromFile(filePath);
                var dimension = new System.Drawing.Imaging.FrameDimension(img.FrameDimensionsList[0]);
                int frameCount = img.GetFrameCount(dimension);
                if (frameCount <= 0)
                    return 0;

                int durationMs = 0;
                const int PropertyTagFrameDelay = 0x5100;
                
                bool hasDelayProp = false;
                foreach (int id in img.PropertyIdList)
                {
                    if (id == PropertyTagFrameDelay)
                    {
                        hasDelayProp = true;
                        break;
                    }
                }

                if (hasDelayProp)
                {
                    var propItem = img.GetPropertyItem(PropertyTagFrameDelay);
                    if (propItem != null && propItem.Value != null)
                    {
                        byte[] bytes = propItem.Value;
                        for (int i = 0; i < frameCount; i++)
                        {
                            if (i * 4 + 3 < bytes.Length)
                            {
                                int centiseconds = BitConverter.ToInt32(bytes, i * 4);
                                // Netscape extension treats 0 as ~10 ms; matches browser/MF timing better.
                                int delay = centiseconds <= 0 ? 10 : centiseconds * 10;
                                durationMs += delay;
                            }
                        }
                    }
                }

                if (durationMs <= 0)
                {
                    durationMs = frameCount * 100; // default 100ms per frame
                }

                return durationMs / 1000.0;
            }
            catch
            {
                return 0;
            }
        }
        
        private void MediaPlayer_MediaEnded(object sender, RoutedEventArgs e)
        {
            if (_isGif || _mp4Sequence == null)
                return;

            if (_loopEnabled)
                RestartPreviewLoop();
            else
            {
                PausePlayback();
                SeekMediaTo(_endTimeSeconds);
                TimeSlider.Value = _endTimeSeconds;
                UpdateTimeStatus();
            }
        }

        private void MediaPlayer_MediaFailed(object sender, ExceptionRoutedEventArgs e)
        {
            var msg = e.ErrorException?.Message ?? LocalizationService.Translate("Unknown error");
            AppDiagnostics.LogError("trimmer.media-failed", e.ErrorException ?? new Exception(msg));
            ToastWindow.ShowError(
                LocalizationService.Translate("Media load failed"),
                LocalizationService.Translate(msg));
        }
        
        private void PlayPauseBtn_Click(object sender, RoutedEventArgs e)
        {
            if (!IsPlaying()) // Play glyph
            {
                double current = GetCurrentTimelineSeconds();
                if (_videoDurationSeconds > 0 && (current < _startTimeSeconds - 0.1 || current >= _endTimeSeconds - 0.1))
                {
                    RestartPreviewLoop();
                }
                else
                {
                    if (_isGif)
                    {
                        _gifTimelinePaused = false;
                        _gifPlayAnchorUtc = DateTime.UtcNow;
                        _gifPlayAnchorPosition = _gifPausedTimelineSeconds;
                    }
                    else
                    {
                        _gifTimelinePaused = false;
                        _gifPlayAnchorUtc = DateTime.UtcNow;
                        _gifPlayAnchorPosition = _gifPausedTimelineSeconds;
                        SyncMp4Audio(_gifPausedTimelineSeconds, play: true);
                    }
                }
                SetPlayPauseIcon(true); // Pause glyph
            }
            else
            {
                PausePlayback();
            }
            UpdatePlayPauseToolTip();
        }

        private void UpdatePlayPauseToolTip()
        {
            string lang = _settingsService.Settings.InterfaceLanguage;
            PlayPauseBtn.ToolTip = HotkeyToolTipContent.WithShortcut(
                LocalizationService.Translate(lang, IsPlaying() ? "Pause" : "Play"), "Space");
        }

        private bool IsPlaying()
        {
            if (PlayPauseIconPath == null) return false;
            return PlayPauseIconPath.Tag?.ToString() == "Pause";
        }

        private void SetPlayPauseIcon(bool isPlaying)
        {
            if (PlayPauseIconPath == null) return;
            if (isPlaying)
            {
                PlayPauseIconPath.Data = (Geometry)FindResource("PauseIconGeometry");
                PlayPauseIconPath.Tag = "Pause";
            }
            else
            {
                PlayPauseIconPath.Data = (Geometry)FindResource("PlayIconGeometry");
                PlayPauseIconPath.Tag = "Play";
            }
        }

        private void InitializeVolumeControl()
        {
            string lang = _settingsService.Settings.InterfaceLanguage;
            VolumeControl.InterfaceLanguage = lang;
            VolumeControl.Volume = Math.Clamp(_settingsService.Settings.VideoTrimmerVolume, 0.0, 1.0);
            VolumeControl.IsExportMuted = _settingsService.Settings.VideoTrimmerExportMuted;
            VolumeControl.UpdateTooltips();

            if (_isGif)
            {
                VolumeControl.SetGifMode();
                return;
            }

            // Audio detection runs asynchronously with the preview load. Keep
            // the control hidden until the probe confirms an audio stream.
            VolumeControl.HasAudioTrack = false;
        }

        private void SyncMediaAudio()
        {
            if (!_hasAudioTrack)
                return;

            MediaPlayer.Volume = VolumeControl.Volume;
            MediaPlayer.IsMuted = VolumeControl.IsExportMuted || VolumeControl.Volume <= 0.001;
        }

        private void ScheduleAudioPersist()
        {
            if (_restoringSession) return;
            _audioPersistPending = true;
            _audioPersistTimer.Stop();
            _audioPersistTimer.Start();
        }

        private void VolumeControl_VolumeChanged(object sender, RoutedEventArgs e)
        {
            SyncMediaAudio();
            ScheduleAudioPersist();
            if (!_restoringSession)
                RefreshTimeDisplay();
        }

        private void VolumeControl_ExportMuteChanged(object sender, RoutedEventArgs e)
        {
            SyncMediaAudio();
            ScheduleAudioPersist();

            if (!this.IsLoaded || _restoringSession)
                return;

            RefreshTimeDisplay();
            string lang = _settingsService.Settings.InterfaceLanguage;
            string msg = VolumeControl.IsExportMuted
                ? LocalizationService.Translate(lang, "Muted")
                : LocalizationService.Translate(lang, "Unmuted");
            ShowBanner(msg);
        }

        private static Task<bool> MediaHasAudioTrackAsync(string mediaPath, CancellationToken ct) =>
            MediaProbe.HasAudioTrackAsync(mediaPath, ct);

        private void ApplyAudioTrackState(bool hasAudioTrack)
        {
            _hasAudioTrack = hasAudioTrack;
            if (_isGif)
                return;

            if (!hasAudioTrack)
            {
                VolumeControl.SetNoAudioMode();
                return;
            }

            VolumeControl.HasAudioTrack = true;
            VolumeControl.UpdateTooltips();
            SyncMediaAudio();
        }

        internal static IReadOnlyList<string> BuildTrimArguments(
            string input,
            string output,
            double start,
            double end,
            bool hasAudio,
            double volume,
            bool exportMuted,
            bool precise = false)
        {
            var invariant = System.Globalization.CultureInfo.InvariantCulture;

            if (precise)
            {
                // Accurate path: seek after -i decodes up to the target frame and
                // re-encodes, so cuts land exactly on start/end at the cost of speed.
                string preciseStart = start.ToString("0.000", invariant);
                string duration = Math.Max(end - start, 0.05).ToString("0.000", invariant);

                var args = new List<string>
                {
                    "-y", "-i", input, "-ss", preciseStart, "-t", duration,
                    "-c:v", "libx264", "-preset", "veryfast", "-crf", "18", "-pix_fmt", "yuv420p", "-movflags", "+faststart"
                };
                if (!hasAudio || exportMuted || volume <= 0.001)
                {
                    args.Add("-an");
                    args.Add(output);
                    return args;
                }

                if (Math.Abs(volume - 1.0) < 0.001)
                {
                    args.Add("-c:a");
                    args.Add("aac");
                    args.Add("-b:a");
                    args.Add("192k");
                }
                else
                {
                    args.Add("-af");
                    args.Add($"volume={volume.ToString("0.###", invariant)}");
                    args.Add("-c:a");
                    args.Add("aac");
                    args.Add("-b:a");
                    args.Add("192k");
                }
                args.Add(output);
                return args;
            }

            string cultureStart = start.ToString("0.000", invariant);
            string cultureEnd = end.ToString("0.000", invariant);

            if (!hasAudio || exportMuted || volume <= 0.001)
                return ["-y", "-ss", cultureStart, "-to", cultureEnd, "-i", input, "-c:v", "copy", "-an", output];

            if (Math.Abs(volume - 1.0) < 0.001)
                return ["-y", "-ss", cultureStart, "-to", cultureEnd, "-i", input, "-c", "copy", output];

            string cultureVolume = volume.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
            return ["-y", "-ss", cultureStart, "-to", cultureEnd, "-i", input, "-map", "0:v", "-map", "0:a?",
                "-c:v", "copy", "-af", $"volume={cultureVolume}", "-c:a", "aac", "-b:a", "192k", output];
        }

        private void SeekBySeconds(double delta) => SeekToSeconds(GetCurrentTimelineSeconds() + delta);

        private void SeekToSeconds(double target)
        {
            PausePlayback();
            target = Math.Clamp(target, 0, _videoDurationSeconds);
            SeekMediaTo(target);
            TimeSlider.Value = target;
            UpdateTimeStatus();
        }

        /// <summary>Snaps a marker to the frame grid so cuts land on real frames.</summary>
        private double SnapToFrame(double seconds)
        {
            if (_fps <= 0 || _videoDurationSeconds <= 0)
                return seconds;

            return Math.Clamp(Math.Round(seconds * _fps) / _fps, 0, _videoDurationSeconds);
        }

        private void StepBackBtn_Click(object sender, RoutedEventArgs e)
        {
            PausePlayback();

            double target = GetCurrentTimelineSeconds() - (1.0 / _fps);
            if (target < 0) target = 0;

            SeekMediaTo(target);
            TimeSlider.Value = target;
            UpdateTimeStatus();
        }

        private void StepForwardBtn_Click(object sender, RoutedEventArgs e)
        {
            PausePlayback();

            double target = GetCurrentTimelineSeconds() + (1.0 / _fps);
            if (target > _videoDurationSeconds) target = _videoDurationSeconds;

            SeekMediaTo(target);
            TimeSlider.Value = target;
            UpdateTimeStatus();
        }

        private void PausePlayback()
        {
            if (_isGif || _mp4Sequence != null)
            {
                _gifPausedTimelineSeconds = GetGifTimelinePosition();
                _gifTimelinePaused = true;
                if (!_isGif)
                    SyncMp4Audio(_gifPausedTimelineSeconds, play: false);
            }

            SetPlayPauseIcon(false);
            UpdatePlayPauseToolTip();
        }

        private void SeekMediaTo(double seconds)
        {
            if (_isGif || _mp4Sequence != null)
            {
                SyncGifTimelineAfterSeek(seconds);
                UpdatePreviewFrameDisplay(seconds, force: true);
                if (!_isGif)
                    SyncMp4Audio(seconds, play: false);
            }
        }

        private void StartSeekBtn_Click(object sender, RoutedEventArgs e)
        {
            PausePlayback();
            SeekMediaTo(_startTimeSeconds);
            TimeSlider.Value = _startTimeSeconds;
            UpdateTimeStatus();
        }

        private void EndSeekBtn_Click(object sender, RoutedEventArgs e)
        {
            PausePlayback();
            SeekMediaTo(_endTimeSeconds);
            TimeSlider.Value = _endTimeSeconds;
            UpdateTimeStatus();
        }

        private void PlaybackTimeBtn_Click(object sender, RoutedEventArgs e)
        {
            _detailedTimeDisplay = !_detailedTimeDisplay;
            if (Application.Current is App timeApp)
                timeApp.PersistVideoTrimmerView(_loopEnabled, _detailedTimeDisplay);
            RefreshTimeDisplay();
        }
        
        private void TimeSlider_PreviewMouseDown(object sender, MouseButtonEventArgs e)
        {
            _isSliderDragging = true;
            PausePlayback();

            // IsMoveToPointEnabled="True" causes the Slider's class handler
            // (OnPreviewMouseLeftButtonDown) to position the Thumb via
            // Track.ValueFromPoint BEFORE this instance handler fires.
            // Just seek the media to the already-correct slider value.
            SeekMediaTo(TimeSlider.Value);
            _userTargetSeconds = TimeSlider.Value;
            _lastUserDragTime = DateTime.UtcNow;
            UpdateTimeStatus();
        }
        
        private void TimeSlider_PreviewMouseUp(object sender, MouseButtonEventArgs e)
        {
            if (_isSliderDragging)
            {
                _isSliderDragging = false;
                SeekMediaTo(TimeSlider.Value);
                _userTargetSeconds = TimeSlider.Value;
                _lastUserDragTime = DateTime.UtcNow;
            }
        }

        private void TimeSlider_LostMouseCapture(object sender, System.Windows.Input.MouseEventArgs e)
        {
            // Safety net: if the Thumb's internal capture is lost unexpectedly,
            // ensure we clear the drag flag so OnRendering resumes updating.
            _isSliderDragging = false;
        }
        
        private void TimeSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (_isSliderDragging)
            {
                SeekMediaTo(TimeSlider.Value);
                _userTargetSeconds = TimeSlider.Value;
                _lastUserDragTime = DateTime.UtcNow;
                UpdateTimeStatus();
            }
        }

        private void TimeSlider_MouseEnter(object sender, System.Windows.Input.MouseEventArgs e)
        {
            TimelineHoverTooltip.Visibility = Visibility.Visible;
        }

        private void TimeSlider_MouseLeave(object sender, System.Windows.Input.MouseEventArgs e)
        {
            TimelineHoverTooltip.Visibility = Visibility.Hidden;
        }

        private void TimeSlider_MouseMove(object sender, System.Windows.Input.MouseEventArgs e)
        {
            if (_videoDurationSeconds <= 0 || TimeSlider.ActualWidth <= 0)
                return;

            System.Windows.Point mousePos = e.GetPosition(TimeSlider);
            // The slider track is inset by the template/time-range margins (6px each side).
            const double trackMargin = 6;
            double travel = TimeSlider.ActualWidth - trackMargin * 2;
            if (travel <= 0)
                return;
            double percent = (mousePos.X - trackMargin) / travel;
            percent = Math.Clamp(percent, 0.0, 1.0);

            double hoverTimeSeconds = percent * _videoDurationSeconds;

            string baseText = _detailedTimeDisplay
                ? FormatTime(hoverTimeSeconds)
                : FormatSimpleTime(hoverTimeSeconds);
            if (_fps > 0 && _videoDurationSeconds > 0)
            {
                int frame = (int)Math.Round(hoverTimeSeconds * _fps) + 1;
                int totalFrames = Math.Max(1, (int)Math.Round(_videoDurationSeconds * _fps));
                frame = Math.Clamp(frame, 1, totalFrames);
                string frameLabel = LocalizationService.Translate(_settingsService.Settings.InterfaceLanguage, "Frame");
                baseText += $" · {frameLabel} {frame}/{totalFrames}";
            }
            HoverTooltipText.Text = baseText;

            // Force layout update so TimelineHoverTooltip.ActualWidth gets calculated correctly based on the new text
            TimelineHoverTooltip.UpdateLayout();

            double tooltipX = mousePos.X - (TimelineHoverTooltip.ActualWidth / 2);
            double maxX = TimeSlider.ActualWidth - TimelineHoverTooltip.ActualWidth;

            if (tooltipX < 0) tooltipX = 0;
            if (tooltipX > maxX) tooltipX = maxX;

            HoverTooltipTransform.X = tooltipX;
        }
        
        private void UpdateTimeStatus()
        {
            RefreshTimeDisplay();
        }

        private void RefreshTimeDisplay()
        {
            double currentSeconds = GetCurrentTimelineSeconds();
            if (_detailedTimeDisplay)
            {
                TimeStatusText.Text = FormatTime(currentSeconds);
                TimeStatusSeparator.Visibility = Visibility.Visible;
                DurationStatusText.Visibility = Visibility.Visible;
                DurationStatusText.Text = FormatTime(_videoDurationSeconds);
            }
            else
            {
                TimeStatusText.Text = FormatSimpleTime(currentSeconds);
                TimeStatusSeparator.Visibility = Visibility.Collapsed;
                DurationStatusText.Visibility = Visibility.Collapsed;
            }

            // Show segment duration when there is an active crop
            bool isModified = IsCropModified();
            if (isModified && _detailedTimeDisplay)
            {
                double segmentSeconds = _endTimeSeconds - _startTimeSeconds;
                SegmentDurationSeparator.Visibility = Visibility.Visible;
                SegmentDurationText.Visibility = Visibility.Visible;
                SegmentDurationText.Text = FormatSegmentSummary(segmentSeconds);
            }
            else
            {
                SegmentDurationSeparator.Visibility = Visibility.Collapsed;
                SegmentDurationText.Visibility = Visibility.Collapsed;
            }
        }

        private string FormatSegmentSummary(double segmentSeconds)
        {
            string summary = FormatSegmentDuration(segmentSeconds);
            if (_videoDurationSeconds > 0.05)
                summary += $" · {segmentSeconds / _videoDurationSeconds * 100:0}%";

            long estimate = EstimateOutputBytes(segmentSeconds);
            if (estimate > 0)
                summary += $" · ~{FormatBytes(estimate)}";

            return summary;
        }

        /// <summary>
        /// Rough output size. Fast trims stream-copy, so the source size prorates
        /// to the kept segment. Precise trims re-encode: the video keeps roughly
        /// its stream bitrate and the audio becomes AAC at 192 kbps, so both are
        /// priced per second. A GIF takes the palette path in both modes.
        /// </summary>
        private long EstimateOutputBytes(double segmentSeconds)
        {
            if (_sourceFileBytes <= 0 || _videoDurationSeconds <= 0.05 || segmentSeconds <= 0)
                return 0;

            if (_preciseCut && !_isGif && _videoBitRate > 0)
            {
                long audioBitRate = _hasAudioTrack && !VolumeControl.IsExportMuted && VolumeControl.Volume > 0.001
                    ? PreciseAudioBitRate
                    : 0;
                return (long)((_videoBitRate + audioBitRate) * segmentSeconds / 8);
            }

            return (long)(_sourceFileBytes * (segmentSeconds / _videoDurationSeconds));
        }

        private static long TryGetFileSize(string path)
        {
            try
            {
                return new FileInfo(path).Length;
            }
            catch
            {
                return 0;
            }
        }

        private static string FormatBytes(long bytes)
        {
            if (bytes < 1024)
                return $"{bytes} B";
            double kb = bytes / 1024.0;
            if (kb < 1024)
                return $"{kb:0.0} KB";
            double mb = kb / 1024.0;
            if (mb < 1024)
                return $"{mb:0.0} MB";
            double gb = mb / 1024.0;
            return $"{gb:0.0} GB";
        }

        private static string FormatSegmentDuration(double seconds)
        {
            if (seconds < 0) seconds = 0;
            var t = TimeSpan.FromSeconds(seconds);
            if (t.TotalHours >= 1)
                return $"{(int)t.TotalHours}h {t.Minutes}m";
            if (t.TotalMinutes >= 1)
                return $"{(int)t.TotalMinutes}m {t.Seconds}s";
            return $"{t.TotalSeconds:0.0}s";
        }
        
        private string FormatTime(double seconds)
        {
            if (seconds < 0) seconds = 0;
            var t = TimeSpan.FromSeconds(seconds);
            string tenths = $"{t.Milliseconds / 100:D1}";
            if (t.TotalHours >= 1)
                return $"{(int)t.TotalHours}:{t.Minutes:D2}:{t.Seconds:D2}.{tenths}";
            return $"{t.Minutes:D2}:{t.Seconds:D2}.{tenths}";
        }

        private static string FormatSimpleTime(double seconds)
        {
            if (seconds < 0) seconds = 0;
            var t = TimeSpan.FromSeconds(seconds);
            if (t.TotalHours >= 1)
                return $"{(int)t.TotalHours}:{t.Minutes:D2}:{t.Seconds:D2}";
            return $"{t.Minutes:D2}:{t.Seconds:D2}";
        }
        
        private void SetStartBtn_Click(object sender, RoutedEventArgs e)
        {
            PausePlayback();
            string lang = _settingsService.Settings.InterfaceLanguage;
            if (SetStartBtn.IsChecked == true)
            {
                double current = GetCurrentTimelineSeconds();
                if (current < _endTimeSeconds)
                {
                    _startTimeSeconds = current;
                    ShowBanner(LocalizationService.Translate(lang, "Start position set"));
                }
                else
                {
                    SetStartBtn.IsChecked = false;
                }
            }
            else
            {
                _startTimeSeconds = 0;
                ShowBanner(LocalizationService.Translate(lang, "Start position cleared"));
            }
            UpdateMarkerLabels();
            EvaluateCropState();
        }
        
        private void SetEndBtn_Click(object sender, RoutedEventArgs e)
        {
            PausePlayback();
            string lang = _settingsService.Settings.InterfaceLanguage;
            if (SetEndBtn.IsChecked == true)
            {
                double current = GetCurrentTimelineSeconds();
                if (current > _startTimeSeconds)
                {
                    _endTimeSeconds = current;
                    ShowBanner(LocalizationService.Translate(lang, "End position set"));
                }
                else
                {
                    SetEndBtn.IsChecked = false;
                }
            }
            else
            {
                _endTimeSeconds = _videoDurationSeconds;
                ShowBanner(LocalizationService.Translate(lang, "End position cleared"));
            }
            UpdateMarkerLabels();
            EvaluateCropState();
        }
        
        private void UpdateMarkerLabels()
        {
            StartPointText.Text = FormatTime(_startTimeSeconds);
            EndPointText.Text = FormatTime(_endTimeSeconds);

            string lang = _settingsService.Settings.InterfaceLanguage;
            SetStartBtn.ToolTip = HotkeyToolTipContent.WithShortcut(
                LocalizationService.Translate(lang, SetStartBtn.IsChecked == true
                    ? "Clear crop start position"
                    : "Set the current time as the crop start position"), "I");
            SetEndBtn.ToolTip = HotkeyToolTipContent.WithShortcut(
                LocalizationService.Translate(lang, SetEndBtn.IsChecked == true
                    ? "Clear crop end position"
                    : "Set the current time as the crop end position"), "O");

            StartSeekBtn.ToolTip = HotkeyToolTipContent.WithShortcut(
                LocalizationService.Translate(lang, "Click to seek · Double-click to edit"), "Shift+I");
            EndSeekBtn.ToolTip = HotkeyToolTipContent.WithShortcut(
                LocalizationService.Translate(lang, "Click to seek · Double-click to edit"), "Shift+O");

            string startHandleName = LocalizationService.Translate(lang, "Crop start handle");
            string endHandleName = LocalizationService.Translate(lang, "Crop end handle");
            System.Windows.Automation.AutomationProperties.SetName(StartThumb, startHandleName);
            System.Windows.Automation.AutomationProperties.SetName(EndThumb, endHandleName);
            StartThumb.ToolTip = $"{startHandleName} ({FormatTime(_startTimeSeconds)} · ←/→)";
            EndThumb.ToolTip = $"{endHandleName} ({FormatTime(_endTimeSeconds)} · ←/→)";

            UpdateRangeBarDisplay();
        }

        private void BuildFilmstrip()
        {
            Filmstrip.Children.Clear();
            _filmstripAspect = 0;
            _filmstripCount = 0;
            _filmstripResizeTimer?.Stop();

            bool hasFrames = _isGif ? _gifSequence != null : _mp4Sequence != null;
            if (!hasFrames || _videoDurationSeconds <= 0.05)
            {
                // Host stays reserved (blank) so late data never shifts the layout.
                return;
            }

            int version = _isGif ? _gifLoadVersion : _mp4LoadVersion;
            _ = BuildFilmstripAsync(version);
        }

        private async Task BuildFilmstripAsync(int version)
        {
            var session = _active;
            bool isGif = _isGif;
            const double thumbHeight = FilmstripThumbHeight;

            // First frame settles the aspect so the strip can be divided into
            // cells that match the content: no voids, no deceptive crops.
            double aspect = _filmstripAspect;
            if (aspect <= 0)
            {
                aspect = GetFirstFrameAspect();
                if (aspect > 0)
                    _filmstripAspect = aspect;
            }

            int thumbCount = ComputeFilmstripCount(aspect, thumbHeight);
            _filmstripCount = thumbCount;
            var thumbs = new List<BitmapSource>(thumbCount);

            for (int i = 0; i < thumbCount; i++)
            {
                if (_sessionsFinalized || !ReferenceEquals(session, _active) || (isGif ? _gifLoadVersion : _mp4LoadVersion) != version)
                    return;

                double t = thumbCount > 1
                    ? _videoDurationSeconds * i / (thumbCount - 1)
                    : 0;
                try
                {
                    int frameIndex = _isGif
                        ? _gifSequence!.GetFrameIndexAt(t)
                        : _mp4Sequence!.GetFrameIndexAt(t);
                    BitmapSource source = _isGif
                        ? _gifSequence!.GetFrameSource(frameIndex)
                        : _mp4Sequence!.GetFrameSource(frameIndex);

                    // Store a small frozen thumbnail instead of the full-res frame
                    // so the strip costs ~8x60px instead of 8x1080p in memory.
                    if (source.PixelHeight > (int)(thumbHeight * 2) && source.PixelHeight > 0)
                    {
                        double scale = thumbHeight * 2 / source.PixelHeight;
                        var scaled = new TransformedBitmap(source, new ScaleTransform(scale, scale));
                        scaled.Freeze();
                        thumbs.Add(scaled);
                    }
                    else
                    {
                        thumbs.Add(source);
                    }
                }
                catch
                {
                    // Best effort: skip a thumbnail that fails to decode.
                }

                // Yield so the loading overlay can paint between decodes.
                await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.Background);
            }

            if (_sessionsFinalized || !ReferenceEquals(session, _active) || (isGif ? _gifLoadVersion : _mp4LoadVersion) != version)
                return;

            Filmstrip.Children.Clear();
            Filmstrip.Columns = Math.Max(1, thumbCount);
            foreach (BitmapSource thumb in TopUpThumbs(thumbs, thumbCount))
            {
                // Uniform (never fill): every aspect ratio shows its full frame.
                // Cropping sides or bands off misleads trimming, so letterbox gaps
                // are preferable to a deceptive crop.
                Filmstrip.Children.Add(new System.Windows.Controls.Image
                {
                    Source = thumb,
                    Stretch = Stretch.Uniform,
                    Height = thumbHeight,
                    HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
                    Margin = new Thickness(1, 0, 1, 0)
                });
            }

            FilmstripHost.Visibility = Visibility.Visible;
        }

        /// <summary>
        /// Pads decode shortfalls by cycling decoded frames so the row always has
        /// exactly thumbCount cells: a repeated neighbor beats a trailing void.
        /// </summary>
        private static List<BitmapSource> TopUpThumbs(List<BitmapSource> thumbs, int thumbCount)
        {
            if (thumbs.Count == 0 || thumbs.Count >= thumbCount)
                return thumbs;

            var filled = new List<BitmapSource>(thumbs);
            for (int i = filled.Count; i < thumbCount; i++)
                filled.Add(thumbs[i % thumbs.Count]);
            return filled;
        }

        /// <summary>Aspect of the first decodable frame, or 0 when unknown.</summary>
        private double GetFirstFrameAspect()
        {
            try
            {
                int frameIndex = _isGif ? _gifSequence!.GetFrameIndexAt(0) : _mp4Sequence!.GetFrameIndexAt(0);
                BitmapSource source = _isGif
                    ? _gifSequence!.GetFrameSource(frameIndex)
                    : _mp4Sequence!.GetFrameSource(frameIndex);
                if (source.PixelHeight > 0 && source.PixelWidth > 0)
                    return (double)source.PixelWidth / source.PixelHeight;
            }
            catch { /* best effort: caller falls back to 8 */ }
            return 0;
        }

        /// <summary>
        /// How many thumbs fill the strip with cells close to the content shape.
        /// Math cannot fully close the gap (fixed height, mixed aspects, bounded
        /// decode cost), but matching the count to the aspect keeps voids minimal.
        /// </summary>
        private int ComputeFilmstripCount(double aspect, double thumbHeight)
        {
            double stripWidth = Filmstrip.ActualWidth;
            if (stripWidth <= 0 || aspect <= 0)
                return 8;
            int count = (int)Math.Round(stripWidth / (thumbHeight * aspect));
            return Math.Clamp(count, 6, 32);
        }

        private void Filmstrip_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            if (_filmstripAspect <= 0 || _videoDurationSeconds <= 0.05)
                return;

            if (_filmstripResizeTimer is null)
            {
                _filmstripResizeTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
                _filmstripResizeTimer.Tick += FilmstripResizeTimer_Tick;
            }
            _filmstripResizeTimer.Stop();
            _filmstripResizeTimer.Start();
        }

        private void FilmstripResizeTimer_Tick(object? sender, EventArgs e)
        {
            _filmstripResizeTimer?.Stop();
            if (ComputeFilmstripCount(_filmstripAspect, FilmstripThumbHeight) == _filmstripCount)
                return;
            int version = _isGif ? _gifLoadVersion : _mp4LoadVersion;
            _ = BuildFilmstripAsync(version);
        }

        private void Filmstrip_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (_videoDurationSeconds <= MinSegmentSeconds || Filmstrip.ActualWidth <= 0)
                return;

            double percent = Math.Clamp(e.GetPosition(Filmstrip).X / Filmstrip.ActualWidth, 0.0, 1.0);
            SeekToSeconds(percent * _videoDurationSeconds);
        }

        private void StartWaveformLoad(int version)
        {
            if (_isGif || !_hasAudioTrack)
            {
                // Reserved flat line: the file carries no audio to draw.
                Waveform.Peaks = new float[WaveformBuckets];
                UpdateWaveformSelection();
                WaveformHost.ToolTip = LocalizationService.Translate(
                    _settingsService.Settings.InterfaceLanguage,
                    "No audio track in this file");
                return;
            }

            WaveformHost.ToolTip = LocalizationService.Translate(
                _settingsService.Settings.InterfaceLanguage,
                "Audio waveform — click to seek");
            CancellationToken ct = _previewLoadCts?.Token ?? CancellationToken.None;
            TrackPreviewLoad(LoadWaveformAsync(version, ct));
        }

        private async Task LoadWaveformAsync(int version, CancellationToken ct)
        {
            var session = _active;
            float[]? peaks = await AudioWaveform.GetPeaksAsync(session.FilePath, WaveformBuckets, ct);
            if (_sessionsFinalized || !ReferenceEquals(session, _active) || version != _mp4LoadVersion)
                return;

            await Dispatcher.InvokeAsync(() =>
            {
                if (_sessionsFinalized || !ReferenceEquals(session, _active) || version != _mp4LoadVersion)
                    return;

                // Blank flat line on failure: the host stays reserved either way.
                Waveform.Peaks = peaks is { Length: > 0 } ? peaks : new float[WaveformBuckets];
                UpdateWaveformSelection();
                WaveformHost.Visibility = Visibility.Visible;
            });
        }

        private void UpdateWaveformSelection()
        {
            if (_videoDurationSeconds <= 0)
            {
                Waveform.SelectionStart = 0;
                Waveform.SelectionEnd = 1;
                return;
            }

            Waveform.SelectionStart = Math.Clamp(_startTimeSeconds / _videoDurationSeconds, 0, 1);
            Waveform.SelectionEnd = Math.Clamp(_endTimeSeconds / _videoDurationSeconds, 0, 1);
        }

        private void Waveform_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (_videoDurationSeconds <= MinSegmentSeconds || Waveform.ActualWidth <= 0)
                return;

            double percent = Math.Clamp(e.GetPosition(Waveform).X / Waveform.ActualWidth, 0.0, 1.0);
            SeekToSeconds(percent * _videoDurationSeconds);
        }

        private void UpdateRangeBarDisplay()
        {
            if (_videoDurationSeconds <= 0) return;
            
            double startCut = _startTimeSeconds;
            double keep = _endTimeSeconds - _startTimeSeconds;
            double endCut = _videoDurationSeconds - _endTimeSeconds;
            
            // Ensure no negative values
            if (startCut < 0) startCut = 0;
            if (keep < 0) keep = 0;
            if (endCut < 0) endCut = 0;
            
            ColStartCut.Width = new GridLength(startCut, GridUnitType.Star);
            ColKeep.Width = new GridLength(keep, GridUnitType.Star);
            ColEndCut.Width = new GridLength(endCut, GridUnitType.Star);

            if (ColStartHandle != null && ColKeepHandle != null && ColEndHandle != null)
            {
                ColStartHandle.Width = new GridLength(startCut, GridUnitType.Star);
                ColKeepHandle.Width = new GridLength(keep, GridUnitType.Star);
                ColEndHandle.Width = new GridLength(endCut, GridUnitType.Star);
            }

            UpdateWaveformSelection();
        }

        private void StartThumb_DragStarted(object sender, DragStartedEventArgs e)
        {
            _isHandleDragging = true;
            PausePlayback();
        }

        private void StartThumb_DragCompleted(object sender, DragCompletedEventArgs e)
        {
            _isHandleDragging = false;
            SeekMediaTo(_startTimeSeconds);
            _userTargetSeconds = _startTimeSeconds;
            _lastUserDragTime = DateTime.UtcNow;
            TimeSlider.Value = _startTimeSeconds;
        }

        private void StartThumb_DragDelta(object sender, DragDeltaEventArgs e)
        {
            if (_videoDurationSeconds <= 0) return;

            double totalWidth = TimeSlider.ActualWidth;
            if (totalWidth <= 0) return;

            double deltaSeconds = (e.HorizontalChange / totalWidth) * _videoDurationSeconds;
            double newStart = _startTimeSeconds + deltaSeconds;

            double maxStart = _endTimeSeconds - 0.05;
            if (newStart < 0) newStart = 0;
            if (newStart > maxStart) newStart = maxStart;
            newStart = SnapToFrame(newStart);
            if (newStart < 0) newStart = 0;
            if (newStart > maxStart) newStart = maxStart;

            _startTimeSeconds = newStart;

            SeekMediaTo(_startTimeSeconds);
            _userTargetSeconds = _startTimeSeconds;
            _lastUserDragTime = DateTime.UtcNow;
            TimeSlider.Value = _startTimeSeconds;

            UpdateRangeBarDisplay();
            UpdateMarkerLabels();
            UpdateTimeStatus();
            EvaluateCropState();

            SetStartBtn.IsChecked = _startTimeSeconds > 0.05;
        }

        private void EndThumb_DragStarted(object sender, DragStartedEventArgs e)
        {
            _isHandleDragging = true;
            PausePlayback();
        }

        private void EndThumb_DragCompleted(object sender, DragCompletedEventArgs e)
        {
            _isHandleDragging = false;
            SeekMediaTo(_endTimeSeconds);
            _userTargetSeconds = _endTimeSeconds;
            _lastUserDragTime = DateTime.UtcNow;
            TimeSlider.Value = _endTimeSeconds;
        }

        private void EndThumb_DragDelta(object sender, DragDeltaEventArgs e)
        {
            if (_videoDurationSeconds <= 0) return;

            double totalWidth = TimeSlider.ActualWidth;
            if (totalWidth <= 0) return;

            double deltaSeconds = (e.HorizontalChange / totalWidth) * _videoDurationSeconds;
            double newEnd = _endTimeSeconds + deltaSeconds;

            double minEnd = _startTimeSeconds + 0.05;
            if (newEnd < minEnd) newEnd = minEnd;
            if (newEnd > _videoDurationSeconds) newEnd = _videoDurationSeconds;
            newEnd = SnapToFrame(newEnd);
            if (newEnd < minEnd) newEnd = minEnd;
            if (newEnd > _videoDurationSeconds) newEnd = _videoDurationSeconds;

            _endTimeSeconds = newEnd;

            SeekMediaTo(_endTimeSeconds);
            _userTargetSeconds = _endTimeSeconds;
            _lastUserDragTime = DateTime.UtcNow;
            TimeSlider.Value = _endTimeSeconds;

            UpdateRangeBarDisplay();
            UpdateMarkerLabels();
            UpdateTimeStatus();
            EvaluateCropState();

            SetEndBtn.IsChecked = _endTimeSeconds < (_videoDurationSeconds - 0.05);
        }
        
        private void ResetBtn_Click(object sender, RoutedEventArgs e)
        {
            PausePlayback();
            _startTimeSeconds = 0;
            _endTimeSeconds = _videoDurationSeconds;
            SetStartBtn.IsChecked = false;
            SetEndBtn.IsChecked = false;
            UpdateMarkerLabels();
            EvaluateCropState();
            SeekMediaTo(_startTimeSeconds);
            TimeSlider.Value = _startTimeSeconds;
            UpdateTimeStatus();
        }

        private void EvaluateCropState()
        {
            bool isModified = _previewReady ? IsCropModified() : _active?.Modified == true;
            bool canTrim = _previewReady && isModified && IsSegmentValid();
            SetTrimButtonVisible(canTrim);
            ResetBtn.IsEnabled = isModified;
            UpdateTitleState(isModified);
            if (_active is not null) RefreshTabs();
        }

        private void UpdateTitleState(bool isModified)
        {
            if (LedCore == null || LedAura == null || TitleFileNameText == null || TitleContainer == null)
                return;

            string lang = _settingsService.Settings.InterfaceLanguage;
            if (isModified)
            {
                LedCore.Fill = OrangeLedBrush;
                LedAura.Fill = OrangeLedAuraBrush;
                TitleContainer.ToolTip = LocalizationService.Translate(lang, "Unsaved changes");
            }
            else
            {
                LedCore.Fill = GreenLedBrush;
                LedAura.Fill = GreenLedAuraBrush;
                TitleContainer.ToolTip = LocalizationService.Translate(lang, "Saved");
            }

            TitleFileNameText.Text = Path.GetFileName(_mediaFilePath);
        }

        private void ShowBanner(string text)
        {
            if (!_settingsService.Settings.ShowToolBanners)
                return;

            if (BannerText == null || BannerBorder == null)
                return;

            BannerText.Text = text;
            BannerBorder.Visibility = Visibility.Visible;

            if (_bannerTimer == null)
            {
                _bannerTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) };
                _bannerTimer.Tick += BannerTimer_Tick;
            }
            _bannerTimer.Stop();

            BannerBorder.BeginAnimation(UIElement.OpacityProperty, null);
            if (BannerSlide != null)
                BannerSlide.BeginAnimation(TranslateTransform.YProperty, null);

            bool alreadyUp = BannerBorder.Opacity > 0.2;
            var fadeIn = new DoubleAnimation
            {
                From = alreadyUp ? BannerBorder.Opacity : 0,
                To = 1.0,
                Duration = TimeSpan.FromMilliseconds(90),
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            };
            BannerBorder.BeginAnimation(UIElement.OpacityProperty, fadeIn);

            if (BannerSlide != null)
            {
                var slide = new DoubleAnimation
                {
                    From = alreadyUp ? BannerSlide.Y : -10,
                    To = 0,
                    Duration = TimeSpan.FromMilliseconds(90),
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                };
                BannerSlide.BeginAnimation(TranslateTransform.YProperty, slide);
            }

            _bannerTicks = 0;
            _bannerTimer.Start();
        }

        private void BannerBorder_MouseEnter(object sender, System.Windows.Input.MouseEventArgs e) => HideBanner(fast: true);

        private void BannerTimer_Tick(object? sender, EventArgs e)
        {
            _bannerTicks++;
            if (_bannerTicks >= 16)
                HideBanner(fast: false);
        }

        private void HideBanner(bool fast)
        {
            _bannerTimer?.Stop();
            if (BannerBorder == null)
                return;

            int ms = fast ? 50 : 100;
            BannerBorder.BeginAnimation(UIElement.OpacityProperty, null);
            var fadeOut = new DoubleAnimation
            {
                To = 0.0,
                Duration = TimeSpan.FromMilliseconds(ms),
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn }
            };
            fadeOut.Completed += (_, _) =>
            {
                if (BannerBorder != null && BannerBorder.Opacity == 0.0)
                    BannerBorder.Visibility = Visibility.Collapsed;
            };
            BannerBorder.BeginAnimation(UIElement.OpacityProperty, fadeOut);

            if (BannerSlide != null)
            {
                BannerSlide.BeginAnimation(TranslateTransform.YProperty, null);
                var slide = new DoubleAnimation
                {
                    To = -10,
                    Duration = TimeSpan.FromMilliseconds(ms),
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn }
                };
                BannerSlide.BeginAnimation(TranslateTransform.YProperty, slide);
            }
        }

        private void CacheTrimButtonWidth()
        {
            TrimBtn.Measure(new System.Windows.Size(double.PositiveInfinity, double.PositiveInfinity));
            _trimButtonExpandedWidth = Math.Max(TrimBtn.DesiredSize.Width + TrimBtn.Margin.Right, 96);
        }

        /// <summary>
        /// The Trim button always occupies layout space now (no shift when a crop
        /// becomes active); only its enabled/opacity state toggles.
        /// </summary>
        private void SetTrimButtonVisible(bool visible, bool animate = true)
        {
            if (_trimButtonVisible == visible && TrimBtn.IsEnabled == visible)
                return;

            _trimButtonVisible = visible;

            if (_trimButtonExpandedWidth <= 0)
                CacheTrimButtonWidth();

            TrimBtnHost.BeginAnimation(FrameworkElement.MaxWidthProperty, null);
            TrimBtnHost.BeginAnimation(UIElement.OpacityProperty, null);
            TrimBtnHost.MaxWidth = _trimButtonExpandedWidth;
            TrimBtn.IsEnabled = visible;

            double targetOpacity = visible ? 1.0 : 0.45;
            if (!animate)
            {
                TrimBtnHost.Opacity = targetOpacity;
                return;
            }

            var opacityAnimation = new DoubleAnimation
            {
                From = TrimBtnHost.Opacity,
                To = targetOpacity,
                Duration = TimeSpan.FromMilliseconds(160),
                EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut },
                FillBehavior = FillBehavior.Stop
            };
            opacityAnimation.Completed += (_, _) => TrimBtnHost.Opacity = targetOpacity;
            TrimBtnHost.BeginAnimation(UIElement.OpacityProperty, opacityAnimation);
        }
        
        private void TitleBar_CloseRequested(object? sender, EventArgs e)
        {
            Close();
        }

        private void PlayOpenAnimation()
        {
            RootBorder.BeginAnimation(UIElement.OpacityProperty,
                Motion.To(1, 220, Motion.SmoothOut));
            RootScale.BeginAnimation(System.Windows.Media.ScaleTransform.ScaleXProperty,
                Motion.To(1, 220, Motion.SmoothOut));
            RootScale.BeginAnimation(System.Windows.Media.ScaleTransform.ScaleYProperty,
                Motion.To(1, 220, Motion.SmoothOut));
        }

        private void LoopToggleBtn_Click(object sender, RoutedEventArgs e)
        {
            _loopEnabled = LoopToggleBtn.IsChecked == true;
            UpdateLoopTooltip();

            if (Application.Current is App loopApp)
                loopApp.PersistVideoTrimmerView(_loopEnabled, _detailedTimeDisplay);

            string lang = _settingsService.Settings.InterfaceLanguage;
            string msg = _loopEnabled
                ? LocalizationService.Translate(lang, "Loop on")
                : LocalizationService.Translate(lang, "Loop off");
            ShowBanner(msg);
        }

        private void UpdateLoopTooltip()
        {
            string lang = _settingsService.Settings.InterfaceLanguage;
            LoopToggleBtn.ToolTip = HotkeyToolTipContent.WithShortcut(
                LocalizationService.Translate(lang, _loopEnabled ? "Disable loop" : "Enable loop"), "L");
        }

        private void PreciseCutToggleBtn_Click(object sender, RoutedEventArgs e)
        {
            _preciseCut = PreciseCutToggleBtn.IsChecked == true;
            UpdatePreciseCutTooltip();

            if (Application.Current is App app)
                app.PersistVideoTrimmerPreciseCut(_preciseCut);
            UpdateTimeStatus();

            string lang = _settingsService.Settings.InterfaceLanguage;
            string msg = _preciseCut
                ? LocalizationService.Translate(lang, "Exact trim on. Export takes longer.")
                : LocalizationService.Translate(lang, "Fast trim on. The cut can be a little off.");
            ShowBanner(msg);
        }

        private void UpdatePreciseCutTooltip()
        {
            string lang = _settingsService.Settings.InterfaceLanguage;
            PreciseCutLabel.Text = LocalizationService.Translate(lang, "Precise");
            PreciseCutToggleBtn.ToolTip = HotkeyToolTipContent.WithShortcut(
                LocalizationService.Translate(lang, _preciseCut
                    ? "Exact trim is on. The video starts and ends on your marks, and export takes longer."
                    : "Fast trim is on. The video can start a little before or after your marks."), "P");
            System.Windows.Automation.AutomationProperties.SetName(PreciseCutToggleBtn,
                LocalizationService.Translate(lang, _preciseCut ? "Exact trim" : "Fast trim"));
        }

        private void UpdateAllTooltips()
        {
            string lang = _settingsService.Settings.InterfaceLanguage;
            StepBackBtn.ToolTip = HotkeyToolTipContent.WithShortcut(
                LocalizationService.Translate(lang, "Step Backward"), "← · Shift+← −1s");
            StepForwardBtn.ToolTip = HotkeyToolTipContent.WithShortcut(
                LocalizationService.Translate(lang, "Step Forward"), "→ · Shift+→ +1s");
            CopyFileBtn.ToolTip = LocalizationService.Translate(lang, "Copy the original file (without audio when muted)");
            SaveAsNewBtn.ToolTip = HotkeyToolTipContent.WithShortcut(
                LocalizationService.Translate(lang, "Save the trimmed segment as a new file and open it in this tab"), "Ctrl+S");
            TrimBtn.ToolTip = HotkeyToolTipContent.WithShortcut(
                LocalizationService.Translate(lang, "Overwrite the original file with the trimmed version"), "Ctrl+T");
            ResetBtn.ToolTip = HotkeyToolTipContent.WithShortcut(
                LocalizationService.Translate(lang, "Reset crop range"), "R");
            WaveformHost.ToolTip = (_isGif || !_hasAudioTrack)
                ? LocalizationService.Translate(lang, "No audio track in this file")
                : LocalizationService.Translate(lang, "Audio waveform — click to seek");
            UpdateLoopTooltip();
            UpdatePreciseCutTooltip();
            InitZoomIcons();
        }

        // --- Time Input Editing ---

        private void StartSeekBtn_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            ActivateTimeInput(StartTimeInput, StartPointText, FormatTime(_startTimeSeconds));
            e.Handled = true;
        }

        private void EndSeekBtn_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            ActivateTimeInput(EndTimeInput, EndPointText, FormatTime(_endTimeSeconds));
            e.Handled = true;
        }

        private void ActivateTimeInput(System.Windows.Controls.TextBox input, TextBlock display, string currentValue)
        {
            PausePlayback();
            display.Visibility = Visibility.Hidden;
            input.Visibility = Visibility.Visible;
            input.Text = currentValue;
            input.SelectAll();
            input.Focus();
        }

        private void DeactivateTimeInput(System.Windows.Controls.TextBox input, TextBlock display)
        {
            input.Visibility = Visibility.Collapsed;
            display.Visibility = Visibility.Visible;
        }

        private void TimeInput_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
        {
            if (sender is not System.Windows.Controls.TextBox textBox)
                return;

            if (e.Key is Key.Enter or Key.Return)
            {
                CommitTimeInput(textBox);
                e.Handled = true;
            }
            else if (e.Key == Key.Escape)
            {
                CancelTimeInput(textBox);
                e.Handled = true;
            }
        }

        private void StartTimeInput_LostFocus(object sender, RoutedEventArgs e)
        {
            if (StartTimeInput.Visibility == Visibility.Visible)
                CommitTimeInput(StartTimeInput);
        }

        private void EndTimeInput_LostFocus(object sender, RoutedEventArgs e)
        {
            if (EndTimeInput.Visibility == Visibility.Visible)
                CommitTimeInput(EndTimeInput);
        }

        private void CommitTimeInput(System.Windows.Controls.TextBox textBox)
        {
            bool isStart = textBox == StartTimeInput;
            TextBlock display = isStart ? StartPointText : EndPointText;

            if (TryParseTime(textBox.Text, out double seconds))
            {
                seconds = Math.Clamp(seconds, 0, _videoDurationSeconds);

                if (isStart)
                {
                    if (seconds < _endTimeSeconds)
                    {
                        _startTimeSeconds = seconds;
                        SetStartBtn.IsChecked = _startTimeSeconds > 0.05;
                    }
                }
                else
                {
                    if (seconds > _startTimeSeconds)
                    {
                        _endTimeSeconds = seconds;
                        SetEndBtn.IsChecked = _endTimeSeconds < (_videoDurationSeconds - 0.05);
                    }
                }

                UpdateMarkerLabels();
                EvaluateCropState();
                SeekMediaTo(seconds);
                TimeSlider.Value = seconds;
                UpdateTimeStatus();
            }

            DeactivateTimeInput(textBox, display);
        }

        private void CancelTimeInput(System.Windows.Controls.TextBox textBox)
        {
            bool isStart = textBox == StartTimeInput;
            TextBlock display = isStart ? StartPointText : EndPointText;
            DeactivateTimeInput(textBox, display);
        }

        private static bool TryParseTime(string input, out double seconds)
        {
            seconds = 0;
            if (string.IsNullOrWhiteSpace(input))
                return false;

            input = input.Trim().Replace(',', '.');

            // Try h:mm:ss.d, mm:ss.d or mm:ss
            if (input.Contains(':'))
            {
                var parts = input.Split(':');
                if (parts.Length is 2 or 3)
                {
                    double total = 0;
                    // All but last part must be integer minutes/hours.
                    for (int i = 0; i < parts.Length - 1; i++)
                    {
                        if (!double.TryParse(parts[i], NumberStyles.Integer, CultureInfo.InvariantCulture, out double head) || head < 0)
                            return false;
                        total = total * 60 + head;
                    }

                    if (!double.TryParse(parts[^1], NumberStyles.Float, CultureInfo.InvariantCulture, out double tail) || tail < 0 || tail >= 60)
                        return false;

                    seconds = total * 60 + tail;
                    return seconds >= 0;
                }
                return false;
            }

            // Try plain seconds (e.g. "5.3" or "12")
            if (double.TryParse(input, NumberStyles.Float, CultureInfo.InvariantCulture, out double plainSeconds))
            {
                seconds = plainSeconds;
                return seconds >= 0;
            }

            return false;
        }
        
        protected override void OnContentRendered(EventArgs e)
        {
            base.OnContentRendered(e);
            Activate();
            Focus();
            
        }
        
        private void Window_PreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
        {
            if (HandleTabHotkey(e)) return;
            if (_isExporting || !_previewReady)
            {
                if (e.Key == Key.Escape)
                {
                    if (_isExporting) Close();
                    else CloseSessionAt(_sessions.IndexOf(_active));
                }
                e.Handled = true;
                return;
            }
            // Don't process shortcuts when a time input TextBox has focus
            if (e.OriginalSource is System.Windows.Controls.TextBox)
                return;

            if (TryHandleZoomHotkey(e))
                return;

            if ((Keyboard.Modifiers & ModifierKeys.Control) != 0 && e.Key == Key.S)
            {
                SaveAsNewBtn_Click(SaveAsNewBtn, new RoutedEventArgs());
                e.Handled = true;
                return;
            }
            if ((Keyboard.Modifiers & ModifierKeys.Control) != 0 && (e.Key == Key.T || e.Key is Key.Enter or Key.Return))
            {
                if (TrimBtn.IsEnabled)
                    TrimBtn_Click(TrimBtn, new RoutedEventArgs());
                e.Handled = true;
                return;
            }

            switch (e.Key)
            {
                case Key.Escape:
                    CloseSessionAt(_sessions.IndexOf(_active));
                    break;
                case Key.Space:
                case Key.K:
                    PlayPauseBtn_Click(PlayPauseBtn, new RoutedEventArgs());
                    e.Handled = true;
                    break;
                case Key.J:
                    SeekBySeconds(-1);
                    e.Handled = true;
                    break;
                case Key.Left:
                    if ((Keyboard.Modifiers & ModifierKeys.Shift) != 0)
                        SeekBySeconds(-1);
                    else
                        StepBackBtn_Click(StepBackBtn, new RoutedEventArgs());
                    e.Handled = true;
                    break;
                case Key.Right:
                    if ((Keyboard.Modifiers & ModifierKeys.Shift) != 0)
                        SeekBySeconds(1);
                    else
                        StepForwardBtn_Click(StepForwardBtn, new RoutedEventArgs());
                    e.Handled = true;
                    break;
                case Key.Home:
                    SeekToSeconds(0);
                    e.Handled = true;
                    break;
                case Key.End:
                    SeekToSeconds(_videoDurationSeconds);
                    e.Handled = true;
                    break;
                case Key.I:
                    if ((Keyboard.Modifiers & ModifierKeys.Shift) != 0)
                        StartSeekBtn_Click(StartSeekBtn, new RoutedEventArgs());
                    else
                    {
                        SetStartBtn.IsChecked = !(SetStartBtn.IsChecked == true);
                        SetStartBtn_Click(SetStartBtn, new RoutedEventArgs());
                    }
                    e.Handled = true;
                    break;
                case Key.O:
                    if ((Keyboard.Modifiers & ModifierKeys.Shift) != 0)
                        EndSeekBtn_Click(EndSeekBtn, new RoutedEventArgs());
                    else
                    {
                        SetEndBtn.IsChecked = !(SetEndBtn.IsChecked == true);
                        SetEndBtn_Click(SetEndBtn, new RoutedEventArgs());
                    }
                    e.Handled = true;
                    break;
                case Key.L:
                    LoopToggleBtn.IsChecked = !LoopToggleBtn.IsChecked;
                    LoopToggleBtn_Click(LoopToggleBtn, new RoutedEventArgs());
                    e.Handled = true;
                    break;
                case Key.P:
                    PreciseCutToggleBtn.IsChecked = !PreciseCutToggleBtn.IsChecked;
                    PreciseCutToggleBtn_Click(PreciseCutToggleBtn, new RoutedEventArgs());
                    e.Handled = true;
                    break;
                case Key.R:
                    if (ResetBtn.IsEnabled)
                        ResetBtn_Click(ResetBtn, new RoutedEventArgs());
                    e.Handled = true;
                    break;
            }
        }
        
        private static void TryDeleteFile(string path)
        {
            try
            {
                if (File.Exists(path))
                    File.Delete(path);
            }
            catch (Exception ex)
            {
                AppDiagnostics.LogWarning("trim.cleanup-temp", $"Could not delete temp file '{path}': {ex.Message}", ex);
            }
        }
        
        private void LoadMediaFile(string newPath)
        {
            _active.FilePath = Path.GetFullPath(newPath);
            _active.Initialized = false;
            _active.Start = _active.End = _active.Position = 0;
            _active.Playing = true;
            _active.Zoom = 1;
            _active.Fit = _active.DidInitialContain = false;
            _active.PanX = _active.PanY = 0;
            LoadActiveSession();
            RefreshTabs();
        }

        private void Window_DragOver(object sender, System.Windows.DragEventArgs e)
        {
            e.Effects = GetSupportedDropPath(e) != null ? System.Windows.DragDropEffects.Copy : System.Windows.DragDropEffects.None;
            e.Handled = true;
        }

        private void Window_Drop(object sender, System.Windows.DragEventArgs e)
        {
            if (e.Data.GetData(System.Windows.DataFormats.FileDrop) is not string[] paths) return;
            AddDroppedFiles(paths);
            e.Handled = true;
        }

        private void AddDroppedFiles(string[] paths)
        {
            foreach (string path in paths)
                if (File.Exists(path) && (path.EndsWith(".mp4", StringComparison.OrdinalIgnoreCase)
                    || path.EndsWith(".gif", StringComparison.OrdinalIgnoreCase))) AddFile(path);
        }

        private static string? GetSupportedDropPath(System.Windows.DragEventArgs e)
        {
            if (!e.Data.GetDataPresent(System.Windows.DataFormats.FileDrop))
                return null;

            if (e.Data.GetData(System.Windows.DataFormats.FileDrop) is not string[] files)
                return null;

            foreach (string file in files)
            {
                if (!File.Exists(file))
                    continue;

                string ext = Path.GetExtension(file);
                if (string.Equals(ext, ".mp4", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(ext, ".gif", StringComparison.OrdinalIgnoreCase))
                {
                    return file;
                }
            }

            return null;
        }
        
        private async System.Threading.Tasks.Task<bool> RunFfmpegTrimAsync(TrimmerExportJob job, CancellationToken ct)
        {
            string input = job.SourcePath, output = job.OutputPath, lang = job.Language;
            double start = job.Start, end = job.End;
            string? ffmpeg = VideoRecorder.FindFfmpeg();
            if (ffmpeg == null)
            {
                ThemedConfirmDialog.Alert(this,
                    LocalizationService.Translate(lang, "Error"),
                    LocalizationService.Translate(lang, "FFmpeg binary not found."),
                    error: true);
                return false;
            }

            double expectedSeconds = Math.Max(end - start, 0.05);
            if (!File.Exists(input))
            {
                ThemedConfirmDialog.Alert(this,
                    LocalizationService.Translate(lang, "Error"),
                    LocalizationService.Translate(lang, "The source file no longer exists."),
                    error: true);
                return false;
            }


            bool isGif = string.Equals(Path.GetExtension(input), ".gif", StringComparison.OrdinalIgnoreCase);
            _currentExport = job;
            var progress = new Progress<double>(f => { if (_isExporting && ReferenceEquals(_currentExport, job)) UpdateExportProgress(f); });

            try
            {
                if (isGif)
                    return await RunGifTrimAsync(ffmpeg, input, output, start, end, expectedSeconds, lang, job.Precise, progress, ct);

                IReadOnlyList<string> args = BuildTrimArguments(input, output, start, end, job.HasAudio, job.Volume, job.Muted, job.Precise);
                return await RunFfmpegPassAsync(ffmpeg, args, expectedSeconds, progress, lang, ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { return false; }
            catch (Exception ex)
            {
                AppDiagnostics.LogError("ffmpeg.trim-exception", ex);
                ThemedConfirmDialog.Alert(this,
                    LocalizationService.Translate(lang, "Error"),
                    $"{LocalizationService.Translate(lang, "Error running FFmpeg: ")}{ex.Message}",
                    error: true);
                return false;
            }
        }

        /// <summary>
        /// Trims a GIF with a two-pass palette (palettegen + paletteuse) so the
        /// output keeps clean colors instead of ffmpeg's default single-pass palette.
        /// </summary>
        private async Task<bool> RunGifTrimAsync(
            string ffmpeg,
            string input,
            string output,
            double start,
            double end,
            double expectedSeconds,
            string lang,
            bool precise,
            IProgress<double> progress,
            CancellationToken ct)
        {
            var invariant = System.Globalization.CultureInfo.InvariantCulture;
            IReadOnlyList<string> range = precise
                ? ["-i", input, "-ss", start.ToString("0.000", invariant), "-t", Math.Max(end - start, 0.05).ToString("0.000", invariant)]
                : ["-ss", start.ToString("0.000", invariant), "-to", end.ToString("0.000", invariant), "-i", input];

            string palettePath = Path.Combine(Path.GetTempPath(), $"cybersnap-palette-{Guid.NewGuid():N}.png");
            try
            {
                // Pass 1 (0-20%): analyze the segment colors. Decode-only, no output file pressure.
                var pass1Progress = new Progress<double>(f => progress.Report(f * 0.2));
                if (!await RunFfmpegPassAsync(ffmpeg, ["-y", ..range, "-vf", "palettegen", palettePath], expectedSeconds, pass1Progress, lang, ct))
                    return false;

                // Pass 2 (20-100%): encode the GIF with the custom palette.
                var pass2Progress = new Progress<double>(f => progress.Report(0.2 + f * 0.8));
                return await RunFfmpegPassAsync(ffmpeg, ["-y", ..range, "-i", palettePath, "-lavfi", "paletteuse", "-loop", "0", output], expectedSeconds, pass2Progress, lang, ct);
            }
            finally
            {
                TryDeleteFile(palettePath);
            }
        }

        /// <summary>
        /// Runs one ffmpeg pass with machine-readable progress. Returns false on
        /// failure or cancellation (silent when cancelled by the user).
        /// </summary>
        private async Task<bool> RunFfmpegPassAsync(
            string ffmpeg,
            IReadOnlyList<string> args,
            double expectedSeconds,
            IProgress<double> progress,
            string lang,
            CancellationToken ct,
            string failureKey = "Trim failed")
        {
            var psi = new ProcessStartInfo
            {
                FileName = ffmpeg,
                CreateNoWindow = true,
                UseShellExecute = false,
                RedirectStandardError = true,
                RedirectStandardOutput = true
            };
            foreach (var arg in new List<string> { "-hide_banner", "-nostats", "-progress", "pipe:1" }.Concat(args))
                psi.ArgumentList.Add(arg);

            using (var process = new Process { StartInfo = psi })
            {
                process.Start();
                Task progressTask = ConsumeFfmpegProgressAsync(process, expectedSeconds, progress, ct);
                // Drain stderr concurrently: ffmpeg writes the encode log there and
                // would block once the pipe buffer fills if nobody reads it.
                Task<string> stderrTask = process.StandardError.ReadToEndAsync(ct);

                bool cancelled = false;
                try
                {
                    await process.WaitForExitAsync(ct);
                }
                catch (OperationCanceledException)
                {
                    cancelled = true;
                    TryKillProcess(process);
                    await process.WaitForExitAsync();
                }

                // The progress reader ends when ffmpeg closes stdout.
                await progressTask;
                string err;
                try
                {
                    err = await stderrTask;
                }
                catch (OperationCanceledException)
                {
                    err = string.Empty;
                }

                if (cancelled)
                    return false;

                if (process.ExitCode != 0)
                {
                    AppDiagnostics.LogError("ffmpeg.trim-fail", new Exception(err));
                    ThemedConfirmDialog.Alert(this,
                        LocalizationService.Translate(lang, failureKey),
                        $"{LocalizationService.Translate(lang, failureKey)} ({process.ExitCode}): {err}",
                        error: true);
                    return false;
                }
            }
            return true;
        }

        private static async Task ConsumeFfmpegProgressAsync(
            Process process,
            double expectedSeconds,
            IProgress<double> progress,
            CancellationToken ct)
        {
            const string prefix = "out_time_ms=";
            try
            {
                string? line;
                while ((line = await process.StandardOutput.ReadLineAsync(ct)) != null)
                {
                    if (!line.StartsWith(prefix, StringComparison.Ordinal))
                        continue;

                    if (long.TryParse(line.AsSpan(prefix.Length), NumberStyles.Integer, CultureInfo.InvariantCulture, out long micros) && micros >= 0)
                        progress.Report(micros / 1_000_000.0 / expectedSeconds);
                }
            }
            catch (OperationCanceledException)
            {
                // Export cancelled: stdout closes when the process is killed.
            }
            catch (InvalidOperationException)
            {
                // Process already exited; nothing left to read.
            }
        }

        private void PreviewArea_ContextMenuOpening(object sender, ContextMenuEventArgs e)
        {
            string lang = _settingsService.Settings.InterfaceLanguage;

            // Translate menu headers
            MenuShowInFolder.Header = LocalizationService.Translate(lang, "Show in folder");
            MenuCopyFile.Header = LocalizationService.Translate(lang, "Copy file");
            MenuOpenInGallery.Header = LocalizationService.Translate(lang, "Open in Gallery");
            MenuTrim.Header = LocalizationService.Translate(lang, "Trim");
            MenuSaveAs.Header = LocalizationService.Translate(lang, "Save as...");
            MenuExportAudio.Header = LocalizationService.Translate(lang, "Export audio...");
            MenuClose.Header = LocalizationService.Translate(lang, "Close");

            MenuCopyFile.IsEnabled = CanUseFileActionsFromMenu;
            MenuOpenInGallery.IsEnabled = CanUseFileActionsFromMenu;
            MenuShowInFolder.IsEnabled = CanUseFileActionsFromMenu;
            MenuSaveAs.IsEnabled = CanSaveAsFromMenu;
            MenuExportAudio.IsEnabled = CanExportAudioFromMenu;
            MenuTrim.IsEnabled = CanTrimOverwriteFromMenu;
            // Closing and file actions wait for the running export to settle.
            MenuClose.IsEnabled = !_isExporting;
        }

        // Shared state for the preview context menu and the title-bar More menu.
        internal bool CanUseFileActionsFromMenu => !string.IsNullOrEmpty(_mediaFilePath)
            && File.Exists(_mediaFilePath) && !_isExporting;

        internal bool CanSaveAsFromMenu => CanUseFileActionsFromMenu && _previewReady && IsSegmentValid();

        internal bool CanExportAudioFromMenu => CanUseFileActionsFromMenu && _previewReady
            && !_isGif && _hasAudioTrack && IsSegmentValid();

        internal bool CanTrimOverwriteFromMenu => CanUseFileActionsFromMenu && _previewReady
            && IsCropModified() && IsSegmentValid();

        internal bool CanChangeOptionsFromMenu => _previewReady && !_isExporting;

        internal bool PreciseCutFromMenu => _preciseCut;

        internal bool LoopFromMenu => _loopEnabled;

        internal void ExportAudioFromMoreMenu() => MenuExportAudio_Click(this, new RoutedEventArgs());

        internal void SaveAsFromMoreMenu() => MenuSaveAs_Click(this, new RoutedEventArgs());

        internal void TrimOverwriteFromMoreMenu() => MenuTrim_Click(this, new RoutedEventArgs());

        internal void CopyFileFromMoreMenu() => MenuCopyFile_Click(this, new RoutedEventArgs());

        internal void ShowInFolderFromMoreMenu() => MenuShowInFolder_Click(this, new RoutedEventArgs());

        internal void OpenInGalleryFromMoreMenu() => MenuOpenInGallery_Click(this, new RoutedEventArgs());

        internal void SetPreciseCutFromMenu(bool enabled)
        {
            if (_isExporting || _preciseCut == enabled) return;
            PreciseCutToggleBtn.IsChecked = enabled;
            PreciseCutToggleBtn_Click(PreciseCutToggleBtn, new RoutedEventArgs());
        }

        internal void SetLoopFromMenu(bool enabled)
        {
            if (_isExporting || _loopEnabled == enabled) return;
            LoopToggleBtn.IsChecked = enabled;
            LoopToggleBtn_Click(LoopToggleBtn, new RoutedEventArgs());
        }

        private void MenuShowInFolder_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrEmpty(_mediaFilePath) || !File.Exists(_mediaFilePath)) return;
            try
            {
                var psi = new System.Diagnostics.ProcessStartInfo
                {
                    FileName = "explorer.exe",
                    Arguments = $"/select,\"{Path.GetFullPath(_mediaFilePath)}\"",
                    UseShellExecute = true
                };
                System.Diagnostics.Process.Start(psi);
            }
            catch (Exception ex)
            {
                AppDiagnostics.LogError("trimmer.context-menu.show-in-folder", ex);
            }
        }

        private void PropsBtn_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                MediaPropertiesWindow.Show(
                    this,
                    _mediaFilePath,
                    _startTimeSeconds,
                    _endTimeSeconds,
                    _videoDurationSeconds);
            }
            catch (Exception ex)
            {
                AppDiagnostics.LogError("trimmer.properties", ex);
            }
        }

        private void CopyFileBtn_Click(object sender, RoutedEventArgs e) => _ = CopyMediaFileToClipboardAsync();

        private void MenuCopyFile_Click(object sender, RoutedEventArgs e) => _ = CopyMediaFileToClipboardAsync();

        private async System.Threading.Tasks.Task CopyMediaFileToClipboardAsync()
        {
            string lang = _settingsService.Settings.InterfaceLanguage;
            if (string.IsNullOrEmpty(_mediaFilePath) || !File.Exists(_mediaFilePath))
            {
                ShowBanner(LocalizationService.Translate(lang, "Clipboard copy failed."));
                return;
            }
            if (_isExporting)
                return;

            BeginExport();
            try
            {
                // Fast path: untouched audio rides along in the original file.
                // Otherwise export the full range (mute/volume honored) to temp.
                bool passthrough = _isGif
                    || !_hasAudioTrack
                    || (!VolumeControl.IsExportMuted
                        && VolumeControl.Volume > 0.001
                        && Math.Abs(VolumeControl.Volume - 1.0) < 0.001);
                string copyPath = _mediaFilePath;
                if (!passthrough)
                {
                    string tempPath = GetClipboardTempPath(Path.GetExtension(_mediaFilePath));
                    PruneStaleClipboardTempFiles();
                    var job = CaptureExportJob(tempPath, 0, _videoDurationSeconds);
                    bool success = await RunFfmpegTrimAsync(job, _exportCts!.Token);
                    if (!success)
                    {
                        TryDeleteFile(tempPath);
                        return;
                    }
                    copyPath = tempPath;
                }

                if (_closeAfterExport || _exportCts!.IsCancellationRequested) return;
                ClipboardService.CopyFileToClipboard(copyPath);
                ShowBanner(LocalizationService.Translate(lang, "File copied to clipboard"));
            }
            catch (Exception ex)
            {
                AppDiagnostics.LogError("trimmer.copy-file", ex);
                ShowBanner(LocalizationService.Translate(lang, "Clipboard copy failed."));
            }
            finally { EndExport(); }
        }

        private static string GetClipboardTempPath(string extension)
        {
            string dir = Path.Combine(Path.GetTempPath(), "CyberSnapClipboard");
            Directory.CreateDirectory(dir);
            return Path.Combine(dir, $"copy-{Guid.NewGuid():N}{extension}");
        }

        private static void PruneStaleClipboardTempFiles()
        {
            try
            {
                string dir = Path.Combine(Path.GetTempPath(), "CyberSnapClipboard");
                if (!Directory.Exists(dir))
                    return;
                foreach (string file in Directory.GetFiles(dir, "copy-*"))
                {
                    try
                    {
                        if (File.GetLastWriteTimeUtc(file) < DateTime.UtcNow.AddDays(-7))
                            TryDeleteFile(file);
                    }
                    catch { /* per-file best effort */ }
                }
            }
            catch { /* housekeeping must never break copy */ }
        }

        private void MenuOpenInGallery_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrEmpty(_mediaFilePath) || !File.Exists(_mediaFilePath))
                return;

            try
            {
                if (Application.Current is App app)
                    app.ShowHistory(_mediaFilePath);
            }
            catch (Exception ex)
            {
                AppDiagnostics.LogError("trimmer.open-gallery", ex);
            }
        }

        private void MenuTrim_Click(object sender, RoutedEventArgs e)
        {
            TrimBtn_Click(sender, e);
        }

        private void MenuSaveAs_Click(object sender, RoutedEventArgs e)
        {
            SaveAsNewBtn_Click(sender, e);
        }

        private void MenuClose_Click(object sender, RoutedEventArgs e)
        {
            CloseSessionAt(_sessions.IndexOf(_active));
        }
    }
}
