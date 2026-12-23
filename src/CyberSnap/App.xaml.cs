using System.Windows;
using System.Windows.Threading;
using CyberSnap.Services;
using CyberSnap.UI;

namespace CyberSnap;

public partial class App : Application
{
    public App() => TextFieldContextMenu.Initialize();

    [STAThread]
    public static void Main()
    {
        var app = new App();
        app.InitializeComponent();
        app.Run();
    }

    private static Mutex? _mutex;
    /// <summary>True when this process acquired the single-instance mutex. Only the owning
    /// thread may release it; second instances exit without ownership.</summary>
    private static bool _mutexOwned;
    private HotkeyService? _hotkeyService;
    private SettingsService? _settingsService;
    private AutomaticBackupService? _backupService;
    private HistoryService? _historyService;
    private ImageSearchIndexService? _imageSearchIndexService;
    private readonly object _historyGate = new();
    private TrayIcon? _trayIcon;
    private TrayPinTipWindow? _trayPinTipWindow;
    private SettingsWindow? _settingsWindow;
    private AboutWindow? _aboutWindow;
    private ShortcutsWindow? _shortcutsWindow;
    private readonly List<Action> _shortcutsClosedCallbacks = new();
    private AchievementsWindow? _achievementsWindow;
    private CaptureWidgetWindow? _widgetWindow;
    /// <summary>Currently open capture-preview dialog. One window can stack multiple
    /// captures as tabs; a new capture while it is open is appended instead of replacing it.</summary>
    private UI.CapturePreviewDialog? _activePreviewDialog;
    private bool _previewHiddenForCapture;
    private DispatcherTimer? _idleTrimTimer;
    private int _isCapturing;
    /// <summary>Standalone tools (OCR/picker/ruler/scan) that run outside the capture overlay.</summary>
    private int _activeStandaloneTools;
    private bool _historyRecovered;
    private bool _historyChangedHooked;
    private bool _historyMaintenanceScheduled;
    private int _historyIndexRefreshScheduled;
    private int _settingsWindowOpening;
    private int _aboutWindowOpening;
    private int _shortcutsWindowOpening;
    private int _achievementsWindowOpening;
    private int _settingsHiddenForCapture;
    private int _idleTrimInProgress;
    private DateTime _lastIdleTrimUtc = DateTime.MinValue;
    private HistoryWindow? _historyWindow;
    private int _historyWindowOpening;

    internal SettingsService SettingsService => _settingsService ??= new SettingsService();
    internal AutomaticBackupService BackupService => _backupService ??= new AutomaticBackupService(SettingsService);

    /// <summary>Currently open capture-preview dialog, or null when no preview is showing.
    /// Read-only for widgets / handlers that need to know whether their clicks should be
    /// replaced with a "close the preview first" feedback.</summary>
    internal UI.CapturePreviewDialog? ActivePreviewDialog => _activePreviewDialog;

    /// <summary>
    /// Attempts to claim the capture slot (<see cref="_isCapturing"/>) for a new capture.
    /// An open preview no longer holds this slot, so a follow-up capture can run while
    /// previous captures stay stacked in the preview. The preview is hidden first so it
    /// is not included in the new screenshot.
    /// Returns false only when another capture is genuinely in flight (overlay / recording).
    /// </summary>
    internal bool TryClaimCaptureSlotAllowingPreviewReplace()
    {
        if (Interlocked.CompareExchange(ref _isCapturing, 1, 0) != 0)
            return false;

        _captureFrameNotBefore = 0;
        HideActivePreviewForCapture();
        HideWidgetForCaptureIfNeeded();
        return true;
    }

    /// <summary>
    /// Hides the floating widget for the duration of the capture session when
    /// <see cref="Models.AppSettings.WidgetHideDuringCapture"/> is on. The widget restores
    /// itself through <see cref="SessionBecameIdle"/> when the session ends, so captures and
    /// recordings never show it.
    /// </summary>
    internal void HideWidgetForCaptureIfNeeded()
    {
        var widget = _widgetWindow;
        if (widget is null)
            return;
        if (!(_settingsService?.Settings.WidgetHideDuringCapture ?? true))
            return;

        if (!Dispatcher.CheckAccess())
        {
            _ = Dispatcher.BeginInvoke(HideWidgetForCaptureIfNeeded);
            return;
        }

        widget.HideForExternalSession(this);
    }

    private void HideActivePreviewForCapture()
    {
        if (_activePreviewDialog is not { } preview || !preview.CanAcceptSessions)
            return;
        if (!preview.IsVisible && preview.Opacity <= 0)
            return;

        try { preview.HideForCapture(); }
        catch (Exception ex) { AppDiagnostics.LogWarning("preview.hide-for-capture", ex.Message, ex); }
        _previewHiddenForCapture = true;
    }

    private void RestorePreviewAfterCapture()
    {
        if (!_previewHiddenForCapture)
            return;
        _previewHiddenForCapture = false;
        if (_activePreviewDialog is not { } preview || !preview.CanAcceptSessions)
            return;
        try { preview.RestoreAfterCapture(); }
        catch (Exception ex) { AppDiagnostics.LogWarning("preview.restore-after-capture", ex.Message, ex); }
    }

    private long _captureFrameNotBefore;

    private void RunAfterPreviewChromeHidden(Action action)
    {
        // A WPF Hide() can precede the corresponding DWM frame. This also applies
        // when a widget action hides its own chrome with WidgetHideDuringCapture off.
        bool widgetHidden = _widgetWindow is { IsVisible: false };
        if (!_previewHiddenForCapture && !widgetHidden)
        {
            action();
            return;
        }

        // Drain WPF's queued work before waiting for this process's DWM present.
        // The timestamp also prevents a cached DXGI frame from undoing the hide.
        _ = Dispatcher.BeginInvoke(new Action(async () =>
        {
            try
            {
                int result = await System.Threading.Tasks.Task.Run(Native.Dwm.DwmFlush);
                System.Runtime.InteropServices.Marshal.ThrowExceptionForHR(result);
            }
            catch (Exception ex)
            {
                AppDiagnostics.LogWarning("capture.composition-sync", ex.Message, ex);
                // Preserve the proven conservative path if composition is unavailable.
                await System.Threading.Tasks.Task.Delay(150);
            }
            // Only accept DXGI images presented after completion of the barrier.
            // Earlier images can predate the hide even when another desktop area changed.
            _captureFrameNotBefore = System.Diagnostics.Stopwatch.GetTimestamp();
            action();
        }), DispatcherPriority.ContextIdle);
    }

    /// <summary>
    /// Shows <paramref name="dialog"/> as the active capture preview.
    /// The dialog is shown non-modal via Show() so the floating widget remains responsive
    /// (ShowDialog() disabled every other top-level window through Win32, locking the peek).
    /// Follow-up captures are appended via <see cref="PresentCapturePreview"/>.
    /// </summary>
    internal void ShowCapturePreviewDialog(UI.CapturePreviewDialog dialog)
    {
        if (!Dispatcher.CheckAccess())
        {
            _ = Dispatcher.BeginInvoke(() => ShowCapturePreviewDialog(dialog));
            return;
        }

        _activePreviewDialog = dialog;
        dialog.Closed += (_, _) =>
        {
            if (ReferenceEquals(_activePreviewDialog, dialog))
                _activePreviewDialog = null;
        };

        dialog.Show();
        dialog.Activate();
    }

    public void RefreshHistoryWindowIfOpen()
    {
        if (!Dispatcher.CheckAccess())
        {
            _ = Dispatcher.BeginInvoke(RefreshHistoryWindowIfOpen);
            return;
        }
        _historyWindow?.RequestRefresh();
    }

    /// <summary>Records a file path as most-recently-opened in the Editor (newest first, max 6),
    /// persisting it to settings so the burger menu's "Open recent" submenu stays current.</summary>
    public void PersistRecentFile(string path)
    {
        if (_settingsService is null || string.IsNullOrWhiteSpace(path)) return;
        var list = _settingsService.Settings.RecentFilePaths;
        // De-dupe case-insensitively, insert newest first, cap at 6.
        list.RemoveAll(p => string.Equals(p, path, StringComparison.OrdinalIgnoreCase));
        list.Insert(0, path);
        if (list.Count > 6)
            list.RemoveRange(6, list.Count - 6);
        try { _settingsService.Save(); }
        catch (Exception ex) { AppDiagnostics.LogError("editor.persist-recent-file", ex); }
    }

    /// <summary>Records a color as most-recently-selected in the editor,
    /// persisting it to settings so the color picker's "Recent colors" list stays current.</summary>
    public void PersistRecentColor(string hex)
    {
        if (_settingsService is null || string.IsNullOrWhiteSpace(hex)) return;
        var list = _settingsService.Settings.RecentColors;
        list.RemoveAll(c => string.Equals(c, hex, StringComparison.OrdinalIgnoreCase));
        list.Insert(0, hex);
        if (list.Count > 12)
            list.RemoveRange(12, list.Count - 12);
        try { _settingsService.Save(); }
        catch (Exception ex) { AppDiagnostics.LogError("editor.persist-recent-color", ex); }
    }

    /// <summary>Clears the editor's recent-files list and persists the empty state.</summary>
    public void ClearRecentFiles()
    {
        if (_settingsService is null) return;
        _settingsService.Settings.RecentFilePaths.Clear();
        try { _settingsService.Save(); }
        catch (Exception ex) { AppDiagnostics.LogError("editor.clear-recent-files", ex); }
    }

    /// <summary>Persists the annotation editor's "auto-fit vs real size on open" preference.</summary>
    public void PersistEditorFitPreference(bool fitToWindow)
    {
        if (_settingsService is null) return;
        if (_settingsService.Settings.EditorFitToWindowOnOpen == fitToWindow) return;
        _settingsService.Settings.EditorFitToWindowOnOpen = fitToWindow;
        try { _settingsService.Save(); }
        catch (Exception ex) { AppDiagnostics.LogError("editor.persist-fit-pref", ex); }
    }

    /// <summary>Persists the annotation editor's "lock objects in pan mode" preference.</summary>
    public void PersistEditorPanModeLockObjects(bool lockObjects)
    {
        if (_settingsService is null) return;
        if (_settingsService.Settings.EditorPanModeLockObjects == lockObjects) return;
        _settingsService.Settings.EditorPanModeLockObjects = lockObjects;
        try { _settingsService.Save(); }
        catch (Exception ex) { AppDiagnostics.LogError("editor.persist-pan-lock-pref", ex); }
    }

    /// <summary>Persists the annotation editor's "show banners" preference.</summary>
    public void PersistEditorShowBanners(bool showBanners)
    {
        if (_settingsService is null) return;
        if (_settingsService.Settings.EditorShowBanners == showBanners) return;
        _settingsService.Settings.EditorShowBanners = showBanners;
        try { _settingsService.Save(); }
        catch (Exception ex) { AppDiagnostics.LogError("editor.persist-banners-pref", ex); }
    }

    /// <summary>Persists the annotation editor's blank-canvas welcome banner preference.</summary>
    public void PersistEditorShowWelcomeBanner(bool showWelcomeBanner)
    {
        if (_settingsService is null) return;
        if (_settingsService.Settings.EditorShowWelcomeBanner == showWelcomeBanner) return;
        _settingsService.Settings.EditorShowWelcomeBanner = showWelcomeBanner;
        try { _settingsService.Save(); }
        catch (Exception ex) { AppDiagnostics.LogError("editor.persist-welcome-banner-pref", ex); }
    }

    /// <summary>Persists the annotation editor's "auto crop controls" preference.</summary>
    public void PersistEditorAutoCropControls(bool autoCropControls)
    {
        if (_settingsService is null) return;
        if (_settingsService.Settings.EditorAutoCropControls == autoCropControls) return;
        _settingsService.Settings.EditorAutoCropControls = autoCropControls;
        try { _settingsService.Save(); }
        catch (Exception ex) { AppDiagnostics.LogError("editor.persist-autocrop-pref", ex); }
    }

    /// <summary>Persists the annotation editor's "show resize handles" preference.</summary>
    public void PersistEditorShowResizeHandles(bool show)
    {
        if (_settingsService is null) return;
        if (_settingsService.Settings.EditorShowResizeHandles == show) return;
        _settingsService.Settings.EditorShowResizeHandles = show;
        try { _settingsService.Save(); }
        catch (Exception ex) { AppDiagnostics.LogError("editor.persist-resize-handles", ex); }
    }

    /// <summary>Persists whether dragging the resize handles scales content or extends the canvas.</summary>
    public void PersistEditorResizeHandlesScaleContent(bool scaleContent)
    {
        if (_settingsService is null) return;
        if (_settingsService.Settings.EditorResizeHandlesScaleContent == scaleContent) return;
        _settingsService.Settings.EditorResizeHandlesScaleContent = scaleContent;
        try { _settingsService.Save(); }
        catch (Exception ex) { AppDiagnostics.LogError("editor.persist-resize-scale", ex); }
    }

    /// <summary>Persists the resize dialog's lock-aspect preference.</summary>
    public void PersistEditorResizeDialogLockAspect(bool lockAspect)
    {
        if (_settingsService is null) return;
        if (_settingsService.Settings.EditorResizeDialogLockAspect == lockAspect) return;
        _settingsService.Settings.EditorResizeDialogLockAspect = lockAspect;
        try { _settingsService.Save(); }
        catch (Exception ex) { AppDiagnostics.LogError("editor.persist-resize-dialog-lock-aspect", ex); }
    }

    /// <summary>Persists the resize dialog's scale-content preference.</summary>
    public void PersistEditorResizeDialogScaleContent(bool scaleContent)
    {
        if (_settingsService is null) return;
        if (_settingsService.Settings.EditorResizeDialogScaleContent == scaleContent) return;
        _settingsService.Settings.EditorResizeDialogScaleContent = scaleContent;
        try { _settingsService.Save(); }
        catch (Exception ex) { AppDiagnostics.LogError("editor.persist-resize-dialog-scale-content", ex); }
    }

    /// <summary>Persists whether the handle-drag resize confirmation dialog was suppressed.</summary>
    public void PersistEditorSuppressResizeConfirm(bool suppress)
    {
        if (_settingsService is null) return;
        if (_settingsService.Settings.EditorSuppressResizeConfirm == suppress) return;
        _settingsService.Settings.EditorSuppressResizeConfirm = suppress;
        try { _settingsService.Save(); }
        catch (Exception ex) { AppDiagnostics.LogError("editor.persist-suppress-resize-confirm", ex); }
    }

    /// <summary>Persists whether the paste-replace confirmation dialog was suppressed.</summary>
    public void PersistEditorSuppressPasteConfirm(bool suppress)
    {
        if (_settingsService is null) return;
        if (_settingsService.Settings.EditorSuppressPasteConfirm == suppress) return;
        _settingsService.Settings.EditorSuppressPasteConfirm = suppress;
        try { _settingsService.Save(); }
        catch (Exception ex) { AppDiagnostics.LogError("editor.persist-suppress-paste-confirm", ex); }
    }

    /// <summary>Persists whether the rotate/flip flatten confirmation dialog was suppressed.</summary>
    public void PersistEditorSuppressTransformFlattenConfirm(bool suppress)
    {
        if (_settingsService is null) return;
        if (_settingsService.Settings.EditorSuppressTransformFlattenConfirm == suppress) return;
        _settingsService.Settings.EditorSuppressTransformFlattenConfirm = suppress;
        try { _settingsService.Save(); }
        catch (Exception ex) { AppDiagnostics.LogError("editor.persist-suppress-transform-flatten-confirm", ex); }
    }

    /// <summary>Persists whether the third-party share/upload confirmation was suppressed.</summary>
    public void PersistUploadSuppressThirdPartyConfirm(bool suppress)
    {
        if (_settingsService is null) return;
        if (_settingsService.Settings.UploadSuppressThirdPartyConfirm == suppress) return;
        _settingsService.Settings.UploadSuppressThirdPartyConfirm = suppress;
        try { _settingsService.Save(); }
        catch (Exception ex) { AppDiagnostics.LogError("upload.persist-suppress-third-party-confirm", ex); }
    }

    /// <summary>Persists whether the stacked-preview close confirmation was suppressed.</summary>
    public void PersistPreviewSuppressCloseAllConfirm(bool suppress)
    {
        if (_settingsService is null) return;
        if (_settingsService.Settings.PreviewSuppressCloseAllConfirm == suppress) return;
        _settingsService.Settings.PreviewSuppressCloseAllConfirm = suppress;
        try { _settingsService.Save(); }
        catch (Exception ex) { AppDiagnostics.LogError("preview.persist-suppress-close-all-confirm", ex); }
    }

    /// <summary>Persists whether recording selection should confirm before opening settings.</summary>
    public void PersistRecordingSuppressSettingsExitConfirm(bool suppress)
    {
        if (_settingsService is null) return;
        if (_settingsService.Settings.RecordingSuppressSettingsExitConfirm == suppress) return;
        _settingsService.Settings.RecordingSuppressSettingsExitConfirm = suppress;
        try { _settingsService.Save(); }
        catch (Exception ex) { AppDiagnostics.LogError("recording.persist-suppress-settings-exit-confirm", ex); }
    }

    /// <summary>Persists the video trimmer preview volume and export-mute preference.</summary>
    public void PersistVideoTrimmerAudio(double volume, bool exportMuted)
    {
        if (_settingsService is null) return;

        volume = Math.Clamp(volume, 0.0, 1.0);
        var settings = _settingsService.Settings;
        if (Math.Abs(settings.VideoTrimmerVolume - volume) < 0.001
            && settings.VideoTrimmerExportMuted == exportMuted)
            return;

        settings.VideoTrimmerVolume = volume;
        settings.VideoTrimmerExportMuted = exportMuted;
        try { _settingsService.Save(); }
        catch (Exception ex) { AppDiagnostics.LogError("trimmer.persist-audio", ex); }
    }

    /// <summary>Persists the video trimmer precise-cut preference.</summary>
    public void PersistVideoTrimmerPreciseCut(bool enabled)
    {
        if (_settingsService is null) return;

        var settings = _settingsService.Settings;
        if (settings.VideoTrimmerPreciseCut == enabled)
            return;

        settings.VideoTrimmerPreciseCut = enabled;
        try { _settingsService.Save(); }
        catch (Exception ex) { AppDiagnostics.LogError("trimmer.persist-precise-cut", ex); }
    }

    /// <summary>Persists the video trimmer loop and time-display preferences.</summary>
    public void PersistVideoTrimmerView(bool loopEnabled, bool detailedTimeDisplay)
    {
        if (_settingsService is null) return;

        var settings = _settingsService.Settings;
        if (settings.VideoTrimmerLoopEnabled == loopEnabled
            && settings.VideoTrimmerDetailedTimeDisplay == detailedTimeDisplay)
            return;

        settings.VideoTrimmerLoopEnabled = loopEnabled;
        settings.VideoTrimmerDetailedTimeDisplay = detailedTimeDisplay;
        try { _settingsService.Save(); }
        catch (Exception ex) { AppDiagnostics.LogError("trimmer.persist-view", ex); }
    }

    /// <summary>
    /// Persists Send-to-Trimmer for video or GIF on the live App settings instance
    /// (recording-bar toggles must not write through a detached SettingsService).
    /// </summary>
    public void PersistOpenTrimmerAfterCapture(bool forGif, bool enabled)
    {
        if (_settingsService is null) return;

        var settings = _settingsService.Settings;
        if (forGif)
        {
            if (settings.OpenGifTrimmerAfterCapture == enabled) return;
            settings.OpenGifTrimmerAfterCapture = enabled;
        }
        else
        {
            if (settings.OpenVideoTrimmerAfterCapture == enabled) return;
            settings.OpenVideoTrimmerAfterCapture = enabled;
        }

        try { _settingsService.Save(); }
        catch (Exception ex) { AppDiagnostics.LogError("capture.persist-open-trimmer", ex); }
    }

    /// <summary>
    /// Persists the recording-bar FPS for video or GIF on the live App settings
    /// instance (bar picks must not write through a detached SettingsService,
    /// whose file write the live copy would later clobber).
    /// </summary>
    public void PersistRecordingFps(Models.RecordingFormat format, int fps)
    {
        if (_settingsService is null) return;

        var settings = _settingsService.Settings;
        if (format == Models.RecordingFormat.GIF)
        {
            if (settings.GifFps == fps) return;
            settings.GifFps = fps;
        }
        else
        {
            if (settings.RecordingFps == fps) return;
            settings.RecordingFps = fps;
        }

        try { _settingsService.Save(); }
        catch (Exception ex) { AppDiagnostics.LogError("capture.persist-recording-fps", ex); }
    }

    /// <summary>Persists the editor undo limit (clamped 1–200).</summary>
    public void PersistEditorUndoLimit(int limit)
    {
        if (_settingsService is null) return;
        var clamped = Math.Clamp(limit, 1, 200);
        if (_settingsService.Settings.EditorUndoLimit == clamped) return;
        _settingsService.Settings.EditorUndoLimit = clamped;
        try { _settingsService.Save(); }
        catch (Exception ex) { AppDiagnostics.LogError("editor.persist-undo-limit", ex); }
    }

    /// <summary>Persists the annotation editor's "show rulers" preference.</summary>
    public void PersistEditorShowRulers(bool showRulers)
    {
        if (_settingsService is null) return;
        if (_settingsService.Settings.EditorShowRulers == showRulers) return;
        _settingsService.Settings.EditorShowRulers = showRulers;
        try { _settingsService.Save(); }
        catch (Exception ex) { AppDiagnostics.LogError("editor.persist-rulers-pref", ex); }
    }

    /// <summary>Persists the annotation editor's "show frame/border" preference.</summary>
    public void PersistEditorShowFrame(bool showFrame)
    {
        if (_settingsService is null) return;
        if (_settingsService.Settings.EditorShowFrame == showFrame) return;
        _settingsService.Settings.EditorShowFrame = showFrame;
        try { _settingsService.Save(); }
        catch (Exception ex) { AppDiagnostics.LogError("editor.persist-frame-pref", ex); }
    }

    /// <summary>Persists the annotation editor's "show hints" preference.</summary>
    public void PersistEditorShowHints(bool showHints)
    {
        if (_settingsService is null) return;
        if (_settingsService.Settings.EditorShowHints == showHints) return;
        _settingsService.Settings.EditorShowHints = showHints;
        try { _settingsService.Save(); }
        catch (Exception ex) { AppDiagnostics.LogError("editor.persist-hints-pref", ex); }
    }

    /// <summary>Persists the annotation editor's "show coordinates" preference.</summary>
    public void PersistEditorShowCoordinates(bool showCoordinates)
    {
        if (_settingsService is null) return;
        if (_settingsService.Settings.EditorShowCoordinates == showCoordinates) return;
        _settingsService.Settings.EditorShowCoordinates = showCoordinates;
        try { _settingsService.Save(); }
        catch (Exception ex) { AppDiagnostics.LogError("editor.persist-coordinates-pref", ex); }
    }

    /// <summary>Persists the annotation editor's "show tooltips" preference.</summary>
    public void PersistEditorShowTooltips(bool showTooltips)
    {
        if (_settingsService is null) return;
        if (_settingsService.Settings.EditorShowTooltips == showTooltips) return;
        _settingsService.Settings.EditorShowTooltips = showTooltips;
        try { _settingsService.Save(); }
        catch (Exception ex) { AppDiagnostics.LogError("editor.persist-tooltips-pref", ex); }
    }

    /// <summary>Persists the annotation editor's "always show scrollbars" preference.</summary>
    public void PersistEditorShowScrollbars(bool show)
    {
        if (_settingsService is null) return;
        if (_settingsService.Settings.EditorShowScrollbars == show) return;
        _settingsService.Settings.EditorShowScrollbars = show;
        try { _settingsService.Save(); }
        catch (Exception ex) { AppDiagnostics.LogError("editor.persist-scrollbars-pref", ex); }
    }

    /// <summary>Persists the color last chosen for shapes/annotations in the editor.</summary>
    public void PersistEditorToolColor(int argb)
    {
        if (_settingsService is null) return;
        if (_settingsService.Settings.EditorToolColorArgb == argb) return;
        _settingsService.Settings.EditorToolColorArgb = argb;
        try { _settingsService.Save(); }
        catch (Exception ex) { AppDiagnostics.LogError("editor.persist-tool-color", ex); }
    }

    /// <summary>Persists the custom color configured in the editor color palette.</summary>
    public void PersistEditorCustomColor(int argb)
    {
        if (_settingsService is null) return;
        if (_settingsService.Settings.EditorCustomColorArgb == argb) return;
        _settingsService.Settings.EditorCustomColorArgb = argb;
        try { _settingsService.Save(); }
        catch (Exception ex) { AppDiagnostics.LogError("editor.persist-custom-color", ex); }
    }

    /// <summary>Persists the stroke width last chosen in the editor (shared with the capture overlay).</summary>
    public void PersistEditorStrokeWidth(float width)
    {
        if (_settingsService is null) return;
        if (Math.Abs(_settingsService.Settings.StrokeWidth - width) < 0.01f) return;
        _settingsService.Settings.StrokeWidth = width;
        try { _settingsService.Save(); }
        catch (Exception ex) { AppDiagnostics.LogError("editor.persist-stroke-width", ex); }
    }

    /// <summary>Persists the last emoji glyph chosen in the editor or capture overlay.</summary>
    public void PersistLastEmoji(string emoji)
    {
        if (_settingsService is null) return;
        if (string.IsNullOrEmpty(emoji)) return;
        if (string.Equals(_settingsService.Settings.LastEmoji, emoji, StringComparison.Ordinal)) return;
        _settingsService.Settings.LastEmoji = emoji;
        try { _settingsService.Save(); }
        catch (Exception ex) { AppDiagnostics.LogError("editor.persist-last-emoji", ex); }
    }

    /// <summary>Persists the Text tool font size last chosen in the editor.</summary>
    public void PersistEditorTextFontSize(float size)
    {
        if (_settingsService is null) return;
        if (Math.Abs(_settingsService.Settings.EditorTextFontSize - size) < 0.01f) return;
        _settingsService.Settings.EditorTextFontSize = size;
        try { _settingsService.Save(); }
        catch (Exception ex) { AppDiagnostics.LogError("editor.persist-text-font-size", ex); }
    }

    /// <summary>Persists the Text tool wrap width last chosen in the editor (0 = Auto).</summary>
    public void PersistEditorTextMaxWidth(float maxWidth)
    {
        if (_settingsService is null) return;
        if (Math.Abs(_settingsService.Settings.EditorTextMaxWidth - maxWidth) < 0.01f) return;
        _settingsService.Settings.EditorTextMaxWidth = maxWidth;
        try { _settingsService.Save(); }
        catch (Exception ex) { AppDiagnostics.LogError("editor.persist-text-max-width", ex); }
    }

    /// <summary>Persists the full Text-tool style last chosen in the editor (or capture).</summary>
    public void PersistEditorTextStyle(
        float size, string fontFamily, bool bold, bool italic,
        bool stroke, bool shadow, bool background, int alignment)
    {
        if (_settingsService is null) return;
        var s = _settingsService.Settings;
        bool changed = false;
        if (Math.Abs(s.EditorTextFontSize - size) >= 0.01f) { s.EditorTextFontSize = size; changed = true; }
        if (!string.Equals(s.EditorTextFontFamily, fontFamily, StringComparison.Ordinal))
        { s.EditorTextFontFamily = fontFamily; changed = true; }
        if (s.EditorTextBold != bold) { s.EditorTextBold = bold; changed = true; }
        if (s.EditorTextItalic != italic) { s.EditorTextItalic = italic; changed = true; }
        if (s.EditorTextStroke != stroke) { s.EditorTextStroke = stroke; changed = true; }
        if (s.EditorTextShadow != shadow) { s.EditorTextShadow = shadow; changed = true; }
        if (s.EditorTextBackground != background) { s.EditorTextBackground = background; changed = true; }
        if (s.EditorTextAlignment != alignment) { s.EditorTextAlignment = alignment; changed = true; }

        // Keep the chosen family at the front of the recent-fonts list.
        if (!string.IsNullOrWhiteSpace(fontFamily))
        {
            var recents = Helpers.TextAnnotationPainter.ParseRecentFonts(s.EditorTextRecentFonts);
            var updated = Helpers.TextAnnotationPainter.PushRecentFont(recents, fontFamily);
            var serialized = Helpers.TextAnnotationPainter.SerializeRecentFonts(updated);
            if (!string.Equals(s.EditorTextRecentFonts, serialized, StringComparison.Ordinal))
            {
                s.EditorTextRecentFonts = serialized;
                changed = true;
            }
        }

        if (!changed) return;
        try { _settingsService.Save(); }
        catch (Exception ex) { AppDiagnostics.LogError("editor.persist-text-style", ex); }
    }

    /// <summary>Persists the favorite-fonts list for the Text tool.</summary>
    public void PersistEditorTextFavoriteFonts(string serialized)
    {
        if (_settingsService is null) return;
        serialized ??= "";
        if (string.Equals(_settingsService.Settings.EditorTextFavoriteFonts, serialized, StringComparison.Ordinal))
            return;
        _settingsService.Settings.EditorTextFavoriteFonts = serialized;
        try { _settingsService.Save(); }
        catch (Exception ex) { AppDiagnostics.LogError("editor.persist-text-favorites", ex); }
    }

    /// <summary>Persists the canvas background color last chosen in the New Canvas dialog (0 = checkerboard).</summary>
    public void PersistEditorNewCanvasBackgroundColor(int argb)
    {
        if (_settingsService is null) return;
        if (_settingsService.Settings.EditorNewCanvasBackgroundColorArgb == argb) return;
        _settingsService.Settings.EditorNewCanvasBackgroundColorArgb = argb;
        try { _settingsService.Save(); }
        catch (Exception ex) { AppDiagnostics.LogError("editor.persist-new-canvas-bg-color", ex); }
    }

    public void EnsureWidgetWindowCreated()
    {
        if (!Dispatcher.CheckAccess())
        {
            _ = Dispatcher.BeginInvoke(EnsureWidgetWindowCreated);
            return;
        }

        if (_settingsService?.Settings.ShowCaptureWidget == true && _widgetWindow == null)
        {
            _widgetWindow = new CaptureWidgetWindow(_settingsService);
            _widgetWindow.Show();
        }
    }

    public void CloseWidgetWindow()
    {
        if (!Dispatcher.CheckAccess())
        {
            _ = Dispatcher.BeginInvoke(CloseWidgetWindow);
            return;
        }

        if (_widgetWindow != null)
        {
            try
            {
                _widgetWindow.Close();
            }
            catch (Exception ex)
            {
                AppDiagnostics.LogWarning("widget.close", ex.Message, ex);
            }
            _widgetWindow = null;
        }
    }

    public void RefreshWidgetWindowLayout()
    {
        if (!Dispatcher.CheckAccess())
        {
            _ = Dispatcher.BeginInvoke(RefreshWidgetWindowLayout);
            return;
        }

        _widgetWindow?.RefreshLayout();
    }

    // Settings → widget: refresh cursor checkmarks in the capture submenus.
    public void SyncWidgetCaptureCursorPreferences()
    {
        if (!Dispatcher.CheckAccess())
        {
            _ = Dispatcher.BeginInvoke(SyncWidgetCaptureCursorPreferences);
            return;
        }

        _widgetWindow?.RefreshCaptureCursorPreferences();
    }

    // Settings → widget: push the AlwaysOnTop value onto the widget window.
    public void SyncWidgetAlwaysOnTop(bool alwaysOnTop)
    {
        if (!Dispatcher.CheckAccess())
        {
            _ = Dispatcher.BeginInvoke(() => SyncWidgetAlwaysOnTop(alwaysOnTop));
            return;
        }

        if (_widgetWindow != null)
        {
            _widgetWindow.Topmost = alwaysOnTop;
            if (alwaysOnTop)
                _widgetWindow.AssertWidgetTopmost();
        }
    }

    // Widget → Settings: when the widget's always on top changes, pull the Settings window's checkbox back into sync.
    public void SyncSettingsAlwaysOnTopCheck()
    {
        if (!Dispatcher.CheckAccess())
        {
            _ = Dispatcher.BeginInvoke(SyncSettingsAlwaysOnTopCheck);
            return;
        }

        _settingsWindow?.RefreshAlwaysOnTopCheck();
    }

    // Widget → Settings: reflect cursor preferences in Settings.
    public void SyncSettingsShowCursorCheck()
    {
        if (!Dispatcher.CheckAccess())
        {
            _ = Dispatcher.BeginInvoke(SyncSettingsShowCursorCheck);
            return;
        }

        _settingsWindow?.RefreshShowCursorCheck();
    }

    private void RefreshUpdateShortcuts()
    {
        if (!Dispatcher.CheckAccess())
        {
            _ = Dispatcher.BeginInvoke(RefreshUpdateShortcuts);
            return;
        }

        _widgetWindow?.RefreshUpdateBadge();
        _trayIcon?.RefreshUpdateBadge();
    }
}
