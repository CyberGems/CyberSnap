using CyberSnap.Helpers;
using System.Text.Json.Serialization;

namespace CyberSnap.Models;

public enum AfterCaptureAction
{
    CopyToClipboard,
    PreviewAndCopy,
    PreviewOnly,
    None,
    OpenInSystemViewer
}

public enum ToastPosition
{
    TopLeft,
    TopRight,
    BottomLeft,
    BottomRight,
    TopCenter,
    BottomCenter,
    // Vertically centered on the left/right edge (restored from the pre-grid selector).
    // Appended so existing serialized numeric values stay stable.
    Left,
    Right
}

public enum ToastButtonSlot
{
    TopLeft,
    TopInnerLeft,
    TopInnerRight,
    TopRight,
    BottomLeft,
    BottomInnerLeft,
    BottomInnerRight,
    BottomRight
}

public enum SoundEvent
{
    Capture,
    Color,
    Text,
    Scan,
    RecordStart,
    RecordStop,
    Error,
    Startup,
    Achievement,
    /// <summary>Successful cloud share / upload (file: Assets/Sounds/upload.mp3).</summary>
    Upload,
    /// <summary>Brief system toasts (e.g. "Sent to the editor"). File: Assets/Sounds/system.mp3.</summary>
    System,
    /// <summary>Capture preview dialog opened. File: Assets/Sounds/preview.mp3.</summary>
    Preview,
}

public enum RecordingFormat
{
    GIF,
    MP4
}

public enum RecordingQuality
{
    Original,
    P1080,
    P720,
    P480
}

public enum HistoryRetentionPeriod
{
    Never,
    OneDay,
    SevenDays,
    ThirtyDays,
    NinetyDays
}

public enum CaptureImageFormat
{
    Png,
    Jpeg,
    Bmp
}

public enum WindowDetectionMode
{
    Off,
    WindowOnly
}

public enum CaptureDockSide
{
    Top,
    Bottom,
    Left,
    Right
}

public enum CenterSelectionAspectRatio
{
    Free,
    Square,
    Widescreen16x9,
    Classic4x3,
    Photo3x2,
    Portrait9x16
}

public enum ScrollingCaptureMode
{
    Automatic,
    Manual,
    AssistAutoscroll
}

[Flags]
public enum ImageSearchSourceOptions
{
    None = 0,
    FileName = 1 << 0,
    Ocr = 1 << 1,
    OcrText = Ocr,
    All = FileName | Ocr
}

public enum AppThemeMode
{
    System,
    Dark,
    Light,
    Grayscale
}

public enum HistoryClickAction
{
    OpenInEditor,
    CopyToClipboard,
    OpenInDefaultViewer
}

/// <summary>Preferred color format for the standalone color detail window auto-copy.</summary>
public enum ColorDetailCopyFormat
{
    Hex = 0,
    Rgb = 1,
    Hsl = 2,
}

/// <summary>What happens when the user left-clicks the capture preview body on a toast.</summary>
public enum ToastPreviewClickAction{
    OpenInEditor = 0,
    OpenInDefaultViewer = 1,
    CopyToClipboard = 2,
    Save = 3,
    OpenInGallery = 4,
    Close = 5
}

public enum CaptureKind
{
    Screenshot,
    Recording,
    Ocr,
    ColorPick,
    Scan,
    ScrollCapture,
}

public sealed class AppSettings
{
    public AutomaticBackupSettings AutomaticBackup { get; set; } = new();

    public sealed class ToastButtonLayoutSettings
    {
        // When true the user has opted into manual editing of each button's placement; the
        // per-button controls in the layout designer are enabled. New users start with this off
        // (a preset is in charge) until they click "Manual" or drag a button in the preview.
        public bool Manual { get; set; }

        public bool ShowClose { get; set; }
        public ToastButtonSlot CloseSlot { get; set; } = ToastButtonSlot.TopRight;
        public bool ShowPin { get; set; }
        public ToastButtonSlot PinSlot { get; set; } = ToastButtonSlot.TopLeft;
        public bool ShowSave { get; set; } = true;
        public ToastButtonSlot SaveSlot { get; set; } = ToastButtonSlot.TopLeft;
        public bool ShowCopy { get; set; } = true;
        public ToastButtonSlot CopySlot { get; set; } = ToastButtonSlot.TopInnerLeft;
        public bool ShowShare { get; set; } = true;
        public ToastButtonSlot ShareSlot { get; set; } = ToastButtonSlot.TopRight;
        public bool ShowDelete { get; set; }
        public ToastButtonSlot DeleteSlot { get; set; } = ToastButtonSlot.BottomLeft;
        public bool ShowHistory { get; set; }
        /// <summary>Default is the 5th confirm-bar slot (after Save/Copy/Edit/Share).</summary>
        public ToastButtonSlot HistorySlot { get; set; } = ToastButtonSlot.BottomLeft;
        public bool ShowEdit { get; set; } = true;
        public ToastButtonSlot EditSlot { get; set; } = ToastButtonSlot.TopInnerRight;
    }

    /// <summary>
    /// When true, confirm-mode destination pills show a short text label beside the icon.
    /// Cancel / Retry stay icon-only. Toggleable from the confirm-frame gear (options) menu.
    /// </summary>
    public bool ConfirmPillShowLabels { get; set; }

    /// <summary>
    /// When true, the confirm-mode primary action (Done or Pin) shows its short text label beside the icon.
    /// Independent of <see cref="ConfirmPillShowLabels"/>; toggleable from the confirm-frame
    /// gear (options) menu. Defaults to ON so the primary action stays self-describing.
    /// </summary>
    public bool ConfirmDoneShowLabel { get; set; } = true;

    /// <summary>Whether annotation controls are shown. Hiding them enables frame movement without changing enabled tools.</summary>
    public bool ShowAnnotationToolbar { get; set; } = true;

    /// <summary>
    /// When true, show the preview window after capture instead of executing automatic destinations directly.
    /// </summary>
    public bool ShowCapturePreview { get; set; } = true;

    /// <summary>Show the preview after a scrolling capture, independently of ordinary images.</summary>
    public bool ShowScrollCapturePreview { get; set; } = true;

    /// <summary>Show a checkerboard behind preview images instead of the theme's solid preview background.</summary>
    public bool PreviewShowCheckerboard { get; set; } = true;
    public bool PreviewOpenMaximized { get; set; }

    /// <summary>Optional solid preview colors. Dark and grayscale share a color; null follows the theme default.</summary>
    public int? PreviewBackgroundDarkColorArgb { get; set; }
    public int? PreviewBackgroundLightColorArgb { get; set; }
    public bool PreviewOutlineEnabled { get; set; }
    public int PreviewOutlineThickness { get; set; } = 2;
    public int PreviewOutlineColorArgb { get; set; } = unchecked((int)0xFF000000);
    public bool PreviewMarginEnabled { get; set; }
    public int PreviewMarginSize { get; set; } = 16;

    /// <summary>
    /// When true, the Print Screen advisory banner in Settings → Hotkeys stays hidden
    /// (reopen it anytime with the ? button next to it).
    /// </summary>
    public bool HidePrtScBanner { get; set; }

    /// <summary>
    /// When true, open the share flow after capture confirm (off by default).
    /// </summary>
    public bool AutoShareAfterCapture { get; set; }

    /// <summary>
    /// Timeout in seconds before the capture preview window auto-closes and executes the deferred action (0 = Off / no limit, 5, 10, 20, 30).
    /// </summary>
    public int CapturePreviewTimeoutSeconds { get; set; } = 20;

    /// <summary>
    /// When true, the "Don't show again" checkbox was checked on the stacked-preview
    /// close confirmation, so closing multiple captures no longer asks.
    /// </summary>
    public bool PreviewSuppressCloseAllConfirm { get; set; }

    /// <summary>
    /// When true, opening Video &amp; GIF settings from recording selection chrome
    /// closes the current capture without asking again.
    /// </summary>
    public bool RecordingSuppressSettingsExitConfirm { get; set; }

    public uint HotkeyModifiers { get; set; } = Native.User32.MOD_ALT | Native.User32.MOD_SHIFT;
    public uint HotkeyKey { get; set; } = 0x41; // Alt+Shift+A

    // OCR hotkey: unbound by default
    public uint OcrHotkeyModifiers { get; set; }
    public uint OcrHotkeyKey { get; set; }
    public string OcrLanguageTag { get; set; } = "auto";
    public int OcrModelQuality { get; set; } // 0 = Fast (~1 MB), 1 = Standard (~4 MB)
    public string OcrDefaultTranslateFrom { get; set; } = "auto";
    public string OcrDefaultTranslateTo { get; set; } = "auto";
    /// <summary>Copy recognized OCR text automatically.</summary>
    public bool OcrAutoCopyToClipboard { get; set; }

    /// <summary>Copy finished image captures automatically.</summary>
    public bool ImageAutoCopyToClipboard { get; set; } = true;

    /// <summary>Copy finished scrolling captures automatically.</summary>
    public bool ScrollAutoCopyToClipboard { get; set; } = true;

    /// <summary>Copy finished MP4 files automatically.</summary>
    public bool VideoAutoCopyToClipboard { get; set; }

    /// <summary>Copy finished GIF files automatically.</summary>
    public bool GifAutoCopyToClipboard { get; set; }

    /// <summary>Copy decoded QR and barcode content automatically.</summary>
    public bool ScanAutoCopyToClipboard { get; set; }

    /// <summary>Open the OCR result window after recognition. Independent of auto-copy.</summary>
    public bool OcrShowResultWindow { get; set; } = true;

    /// <summary>Open the QR and barcode result window after a scan. Independent of auto-copy.</summary>
    public bool ScanShowResultWindow { get; set; } = true;

    public bool OcrTranslationPanelExpanded { get; set; }
    public string? GoogleTranslateApiKey { get; set; }
    public bool TranslationRuntimeInstalled { get; set; }
    public int TranslationModel { get; set; } = 3; // 1 = Google, 3 = MyMemory (free web)
    public bool AnnotationStrokeShadow { get; set; } = true;
    public float StrokeWidth { get; set; } = 6f;
    public int ToolColorArgb { get; set; } = System.Drawing.Color.FromArgb(0, 136, 255).ToArgb(); // Default blue
    // Color picked for shapes/annotations in the post-capture Editor. Kept separate from the
    // in-capture overlay's ToolColorArgb so each remembers its own choice. Default = editor accent (cyan).
    public int EditorToolColorArgb { get; set; } = System.Drawing.Color.FromArgb(0, 255, 255).ToArgb();
    public int EditorCustomColorArgb { get; set; } = 0; // 0 means no custom color configured yet
    // Font size last chosen for the Text tool in the post-capture Editor (pixels). Editor-specific,
    // like EditorToolColorArgb. Clamped to the same 10..120 range the Text toolbar enforces.
    public float EditorTextFontSize { get; set; } = 24f;
    /// <summary>Last emoji glyph placed in the editor or capture overlay.</summary>
    public string LastEmoji { get; set; } = "";
    // Last Text-tool style (shared defaults for Editor; also seed Capture when available).
    public string EditorTextFontFamily { get; set; } = "Segoe UI";
    public bool EditorTextBold { get; set; } = true;
    public bool EditorTextItalic { get; set; }
    public bool EditorTextStroke { get; set; } = true;
    public bool EditorTextShadow { get; set; } = true;
    public bool EditorTextBackground { get; set; }
    public int EditorTextAlignment { get; set; } // TextHAlign as int
    /// <summary>Semicolon-separated recent font families for the Text tool (most recent first).</summary>
    public string EditorTextRecentFonts { get; set; } = "";
    /// <summary>Semicolon-separated favorite font families (user-pinned, most recent pin first).</summary>
    public string EditorTextFavoriteFonts { get; set; } = "";

    // Color picker hotkey: unbound by default
    public uint PickerHotkeyModifiers { get; set; }
    public uint PickerHotkeyKey { get; set; }

    // Optional custom-tool hotkeys: unbound by default
    public uint ScanHotkeyModifiers { get; set; }
    public uint ScanHotkeyKey { get; set; }
    public uint CenterHotkeyModifiers { get; set; }
    public uint CenterHotkeyKey { get; set; }
    public uint FullscreenHotkeyModifiers { get; set; }
    public uint FullscreenHotkeyKey { get; set; }
    public uint ActiveWindowHotkeyModifiers { get; set; }
    public uint ActiveWindowHotkeyKey { get; set; }
    public uint RepeatLastAreaHotkeyModifiers { get; set; }
    public uint RepeatLastAreaHotkeyKey { get; set; }
    public uint RulerHotkeyModifiers { get; set; }
    public uint RulerHotkeyKey { get; set; }

    // Toolbar Screen Recorder (MP4): unbound by default
    public uint RecordHotkeyModifiers { get; set; }
    public uint RecordHotkeyKey { get; set; }

    // Toolbar Screen Recorder (GIF): unbound by default
    public uint RecordGifHotkeyModifiers { get; set; }
    public uint RecordGifHotkeyKey { get; set; }

    // Scrolling capture hotkey: unbound by default
    public uint ScrollCaptureHotkeyModifiers { get; set; }
    public uint ScrollCaptureHotkeyKey { get; set; }

    public int GifFps { get; set; } = 15;

    // Standalone ruler hotkey: unbound by default
    // Naming convention for future standalone tools:
    //   public uint Standalone{Name}HotkeyModifiers { get; set; }
    //   public uint Standalone{Name}HotkeyKey { get; set; }
    public uint StandaloneRulerHotkeyModifiers { get; set; }
    public uint StandaloneRulerHotkeyKey { get; set; }

    /// <summary>When true, the standalone ruler's screen capture (Enter) captures all screens.
    /// When false (default), only the screen(s) the ruler occupies are captured.</summary>
    public bool RulerCaptureAllScreens { get; set; }

    /// <summary>When true (default), right-click on the standalone ruler shows a context menu.
    /// When false, right-click exits the tool immediately.</summary>
    public bool RulerContextMenuEnabled { get; set; } = true;

    // Standalone color picker hotkey: unbound by default
    public uint StandaloneColorPickerHotkeyModifiers { get; set; }
    public uint StandaloneColorPickerHotkeyKey { get; set; }

    // Standalone OCR hotkey: unbound by default
    public uint StandaloneOcrHotkeyModifiers { get; set; }
    public uint StandaloneOcrHotkeyKey { get; set; }

    // Standalone QR/Barcode scan hotkey: unbound by default
    public uint StandaloneScanHotkeyModifiers { get; set; }
    public uint StandaloneScanHotkeyKey { get; set; }

    public uint StandaloneZoomHotkeyModifiers { get; set; }
    public uint StandaloneZoomHotkeyKey { get; set; }
    public double ZoomInitialLevel { get; set; } = 2;
    public bool ZoomSmoothImage { get; set; } = true;
    public bool ZoomAnimate { get; set; } = true;
    public bool ZoomShowHelpBar { get; set; } = true;
    public double PinInitialScale { get; set; } = 1;
    public bool PinSmoothImage { get; set; } = true;
    public bool PinShowShadow { get; set; } = true;
    public bool PinShowBorder { get; set; } = true;
    public bool PinAlwaysOnTop { get; set; } = true;
    public bool PinIncludeInCaptures { get; set; }

    public AfterCaptureAction AfterCapture { get; set; } = AfterCaptureAction.CopyToClipboard;
    public bool OpenEditorAfterCapture { get; set; }
    /// <summary>
    /// When true, open the saved capture in the OS default image viewer after capture.
    /// Independent of the notification/preview destination (can stack with Preview*).
    /// Legacy: previously encoded as <see cref="AfterCaptureAction.OpenInSystemViewer"/>.
    /// </summary>
    public bool OpenInSystemViewerAfterCapture { get; set; }
    /// <summary>When true, open the trimmer after each MP4 recording.</summary>
    public bool OpenVideoTrimmerAfterCapture { get; set; } = true;

    /// <summary>When true, always show a completion toast when an MP4 recording finishes
    /// (in addition to the trimmer if it is enabled).</summary>
    public bool ShowVideoRecordingNotification { get; set; }

    /// <summary>When true, open the trimmer after each GIF recording.</summary>
    public bool OpenGifTrimmerAfterCapture { get; set; } = true;

    /// <summary>When true, always show a completion toast when a GIF recording finishes
    /// (in addition to the trimmer if it is enabled).</summary>
    public bool ShowGifRecordingNotification { get; set; }
    /// <summary>Last volume level used in the video trimmer (0.0–1.0).</summary>
    public double VideoTrimmerVolume { get; set; } = 1.0;
    /// <summary>When true, exported trimmer output excludes the audio track.</summary>
    public bool VideoTrimmerExportMuted { get; set; }
    /// <summary>When true, the trimmer re-encodes for frame-accurate cuts instead of fast keyframe cuts.</summary>
    public bool VideoTrimmerPreciseCut { get; set; }
    /// <summary>When true, the trimmer loops the preview segment.</summary>
    public bool VideoTrimmerLoopEnabled { get; set; } = true;
    /// <summary>When true, the trimmer shows detailed (tenths) timecodes.</summary>
    public bool VideoTrimmerDetailedTimeDisplay { get; set; } = true;
    // Editor: when a capture loads, auto-fit it to the canvas (true) or show it at real 100% size (false).
    public bool EditorFitToWindowOnOpen { get; set; } = false;
    public bool EditorPanModeLockObjects { get; set; } = true;
    public bool EditorShowBanners { get; set; } = true;
    /// <summary>Show the welcome overlay on a pristine blank canvas in the editor.</summary>
    public bool EditorShowWelcomeBanner { get; set; } = true;
    public bool EditorAutoCropControls { get; set; } = true;
    public bool EditorShowResizeHandles { get; set; } = true;
    // When dragging the canvas resize handles: false = extend/trim the canvas area only
    // (default), true = scale (resample) the image and annotations to the new size.
    public bool EditorResizeHandlesScaleContent { get; set; }
    /// <summary>Persists the aspect lock preference of the resize dialog (default true).</summary>
    public bool EditorResizeDialogLockAspect { get; set; } = true;
    /// <summary>Persists the content scaling preference of the resize dialog (default false).</summary>
    public bool EditorResizeDialogScaleContent { get; set; } = false;
    // When true, the "Don't show again" checkbox was checked in the handle-drag resize
    // confirmation dialog, so future handle-drag resizes apply immediately.
    public bool EditorSuppressResizeConfirm { get; set; }
    // When true, the "Don't show again" checkbox was checked in the paste-replace
    // confirmation dialog, so future pastes replace the document without asking.
    public bool EditorSuppressPasteConfirm { get; set; }
    // When true, the flatten warning for rotate/flip canvas was suppressed.
    public bool EditorSuppressTransformFlattenConfirm { get; set; }
    /// <summary>Maximum undo steps in the editor (1–200). Default 100.</summary>
    public int EditorUndoLimit { get; set; } = 100;
    /// <summary>Preferred image export format: 0 = PNG, 1 = JPEG.</summary>
    public int EditorExportFormat { get; set; } // 0 = PNG, 1 = JPEG
    public bool EditorShowRulers { get; set; } = true;
    public bool EditorShowFrame { get; set; } = true;
    public bool EditorShowHints { get; set; } = true;
    /// <summary>Show cursor X,Y coordinates in the editor status bar.</summary>
    public bool EditorShowCoordinates { get; set; } = true;
    /// <summary>Show hover tooltips on editor toolbar and status-bar controls.</summary>
    public bool EditorShowTooltips { get; set; } = true;
    public bool EditorShowScrollbars { get; set; }
    /// <summary>Last solid fill chosen in the New Canvas dialog; 0 = transparent checkerboard.</summary>
    public int EditorNewCanvasBackgroundColorArgb { get; set; }

    // ── Upload / Share (core model; Settings UI in PR 2) ──────────────────
    /// <summary>Default share host. CyberGems Share is preferred when configured; Imgur needs a user Client-ID.</summary>
    public UploadProviderKind UploadDefaultProvider { get; set; } = UploadProviderKind.CyberGems;
    /// <summary>
    /// Upload settings migration marker. 0 = pre CyberGems-as-default (legacy ImgBB default).
    /// 1 = product default is CyberGems Share.
    /// </summary>
    public int UploadSettingsSchemaVersion { get; set; }
    /// <summary>Last selected sub-tab in Settings → Uploads: general | cybergems | imgbb | imgur | custom.</summary>
    public string UploadSettingsSubTab { get; set; } = "general";
    public UploadCustomProtocol UploadCustomProtocol { get; set; } = UploadCustomProtocol.Sftp;
    public bool UploadUseCustomImgurClientId { get; set; }
    public string? UploadImgurClientId { get; set; }
    public bool UploadUseCustomImgBBApiKey { get; set; }
    public string? UploadImgBBApiKey { get; set; }
    /// <summary>When true, use <see cref="UploadCyberGemsApiKey"/> instead of the OOTB / env share key.</summary>
    public bool UploadUseCustomCyberGemsApiKey { get; set; }
    public string? UploadCyberGemsApiKey { get; set; }
    /// <summary>Public base URL for CyberGems Share (no trailing slash). Empty = default cybersnap.cybergems.org.</summary>
    public string UploadCyberGemsBaseUrl { get; set; } = "";
    public UploadImageFormatPreference UploadImageFormat { get; set; } = UploadImageFormatPreference.Png;
    public int UploadJpegQuality { get; set; } = 90;
    public int UploadMaxBytes { get; set; } = 10 * 1024 * 1024;
    public int UploadMinIntervalMs { get; set; } = 3000;
    /// <summary>Soft daily cap for OOTB (shared) credentials only; 0 = disabled. Custom keys unlimited.</summary>
    public int UploadDailyCapOotb { get; set; } = 50;
    public int UploadHttpTimeoutSeconds { get; set; } = 120;
    public bool UploadOpenUrlAfterSuccess { get; set; }
    public bool UploadSuppressThirdPartyConfirm { get; set; }
    public bool UploadOverwriteOnCollision { get; set; } = true;
    public bool UploadUniqueSuffixOnCollision { get; set; }
    public bool UploadAutoCreateRemoteDirectory { get; set; } = true;
    public string UploadCustomHost { get; set; } = "";
    public int UploadCustomPort { get; set; }
    public string UploadCustomUsername { get; set; } = "";
    public string? UploadCustomPassword { get; set; }
    public string UploadCustomRemoteDirectory { get; set; } = "";
    public string UploadCustomPublicUrlBase { get; set; } = "";
    /// <summary>Full HTTPS endpoint for custom webhook uploads (protocol = Webhook).</summary>
    public string UploadWebhookUrl { get; set; } = "";
    /// <summary>Optional Bearer token sent as Authorization header for webhooks.</summary>
    public string? UploadWebhookBearerToken { get; set; }
    public UploadWebhookBodyMode UploadWebhookBodyMode { get; set; } = UploadWebhookBodyMode.Multipart;
    /// <summary>Form field name for multipart webhooks (default image).</summary>
    public string UploadWebhookFormFieldName { get; set; } = "image";
    public bool UploadFtpPassive { get; set; } = true;
    public bool UploadFtpUseTls { get; set; } = true;
    public bool UploadFtpAllowInsecureCertificate { get; set; }
    public string? UploadSftpPrivateKeyPath { get; set; }
    public string? UploadSftpPrivateKeyPassphrase { get; set; }
    public string? UploadSftpTrustedHostKeySha256 { get; set; }
    public string UploadS3Endpoint { get; set; } = "";
    public string UploadS3Region { get; set; } = "";
    public string UploadS3Bucket { get; set; } = "";
    public string? UploadS3AccessKey { get; set; }
    public string? UploadS3SecretKey { get; set; }
    public string? UploadS3SessionToken { get; set; }
    public string UploadS3KeyPrefix { get; set; } = "";
    public bool UploadS3ForcePathStyle { get; set; }
    public bool UploadS3MakePublic { get; set; }

    /// <summary>Most recently opened files (projects and images) shown in the Editor's
    /// burger "Open recent" submenu. Newest first; capped to 6 entries.</summary>
    public List<string> RecentFilePaths { get; set; } = new();

    /// <summary>Most recently selected colors in the color picker. Hex format. Capped to 12 entries.</summary>
    public List<string> RecentColors { get; set; } = new();

    /// <summary>Show the color detail window after picking a color with the standalone picker.</summary>
    public bool ShowColorDetailWindow { get; set; } = true;

    /// <summary>Automatically copy the favorite format when a color is picked.</summary>
    public bool ColorDetailAutoCopy { get; set; } = true;

    /// <summary>Favorite format used for auto-copy and the footer quick action.</summary>
    public ColorDetailCopyFormat ColorDetailCopyFormat { get; set; } = ColorDetailCopyFormat.Hex;

    /// <summary>Include the leading "#" when copying HEX values.</summary>
    public bool ColorDetailIncludeHash { get; set; } = true;

    /// <summary>Persist image captures to the configured save folder.</summary>
    public bool SaveToFile { get; set; } = true;

    /// <summary>Persist MP4 recordings to the configured save folder.</summary>
    public bool SaveVideoToFile { get; set; } = true;

    /// <summary>Persist GIF recordings to the configured save folder.</summary>
    public bool SaveGifToFile { get; set; } = true;

    /// <summary>
    /// 0 = seed <see cref="SaveVideoToFile"/> / <see cref="SaveGifToFile"/> from <see cref="SaveToFile"/> once.
    /// </summary>
    public int SaveMediaSettingsSchemaVersion { get; set; }

    public bool AskForFileNameOnSave { get; set; }
    public string FileNameTemplate { get; set; } = Helpers.FileNameTemplate.DefaultTemplate;
    public CaptureImageFormat CaptureImageFormat { get; set; } = CaptureImageFormat.Png;
    public bool StyleScreenshots { get; set; }
    public bool AddScreenshotShadow { get; set; }
    public bool AddScreenshotStroke { get; set; }
    public int CaptureMaxLongEdge { get; set; }
    public string SaveDirectory { get; set; } = System.IO.Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "CyberSnap");
    public bool SaveInMonthlyFolders { get; set; } = true;
    public bool StartWithWindows { get; set; } = true;

    public bool AutoCheckForUpdates { get; set; } = true;

    /// <summary>When true, the About window shows other CyberGems apps. Default on.</summary>
    public bool ShowSuiteRecommendations { get; set; } = true;
    /// <summary>Release label (e.g. "v1.16.0") the user chose to skip. Skipped versions
    /// produce no toast or badge until a newer release appears or the user checks manually.</summary>
    public string SkippedUpdateVersion { get; set; } = "";
    public CaptureMode LastCaptureMode { get; set; } = CaptureMode.Rectangle;
    public bool HasLastCaptureRect { get; set; }
    public int LastCaptureRectX { get; set; }
    public int LastCaptureRectY { get; set; }
    public int LastCaptureRectWidth { get; set; }
    public int LastCaptureRectHeight { get; set; }
    public WindowDetectionMode WindowDetection { get; set; } = WindowDetectionMode.WindowOnly;
    public CaptureDockSide CaptureDockSide { get; set; } = CaptureDockSide.Bottom;
    public ScrollingCaptureMode ScrollingCaptureMode { get; set; } = ScrollingCaptureMode.AssistAutoscroll;
    public int CaptureDelaySeconds { get; set; }
    public bool SaveHistory { get; set; } = true;
    public bool SaveStandaloneToHistory { get; set; } = true;
    public bool MuteSounds { get; set; }
    public bool DisableAnimations { get; set; }
    public AppThemeMode ThemeMode { get; set; } = AppThemeMode.Dark;
    /// <summary>
    /// Accent tint id (see <c>UI.Tints</c>). Stored as a string so a settings file
    /// written by a newer or older build still loads: an unknown id falls back to
    /// the signature cyan instead of failing the whole deserialization.
    /// </summary>
    public string AccentTint { get; set; } = "cyan";
    /// <summary>Real UI LayoutTransform factor (1.0–1.4). Default 1.1 is shown as "100%" in Settings.</summary>
    public double UiScale { get; set; } = 1.1;
    public string InterfaceLanguage { get; set; } = "auto";
    public bool ShowCrosshairGuides { get; set; }
    public bool ShowToolBanners { get; set; } = true;
    public bool ConfirmBeforeExit { get; set; } = true;
    public bool HasSeenCaptureBanner { get; set; }
    /// <summary>True after the capture-mode quick-start bubble has been shown and dismissed once.</summary>
    public bool HasSeenQuickStartGuide { get; set; }
    /// <summary>True after the first-run “pin tray icon” tip has been dismissed.</summary>
    public bool HasSeenTrayPinTip { get; set; }
    /// <summary>Last Group-1 (annotation) tool id used during capture confirm, restored next time.</summary>
    public string? LastAnnotationToolId { get; set; }
    /// <summary>Whether to remember and restore the last used annotation tool upon region confirmation.</summary>
    public bool RememberAnnotationTool { get; set; } = true;

    /// <summary>Include the mouse pointer in still-image captures (screenshots).
    /// Video / GIF recordings have their own per-format flags below.</summary>
    public bool ShowCursor { get; set; }
    public bool ShowCaptureMagnifier { get; set; } = true;
    public bool ShowSelectionSize { get; set; } = true;
    public bool OverlayCaptureAllMonitors { get; set; } = true;
    public bool DetectWindows { get; set; } = true;
    public bool ConfirmRegionBeforeCapture { get; set; } = true;
    public bool CompressHistory { get; set; }
    public int JpegQuality { get; set; } = 85;
    public bool HasCompletedSetup { get; set; }
    public ToastPosition ToastPosition { get; set; } = ToastPosition.TopCenter;

    // Celebration mode: occasional milestone toasts get a flourish. Master toggle.
    public bool CelebrationsEnabled { get; set; } = true;
    [JsonIgnore]
    internal AchievementProgress AchievementProgress { get; set; } = new();

    // Keep the flat settings schema for existing profiles, backup files and older builds.
    public string? LastCelebrationDate { get => AchievementProgress.LastCelebrationDate; set => AchievementProgress.LastCelebrationDate = value; }
    public int CelebrationCaptureCount { get => AchievementProgress.CelebrationCaptureCount; set => AchievementProgress.CelebrationCaptureCount = value; }
    public DateOnly? AchievementsStartedOn { get => AchievementProgress.AchievementsStartedOn; set => AchievementProgress.AchievementsStartedOn = value; }
    public bool AchievementHistoryInitialized { get => AchievementProgress.AchievementHistoryInitialized; set => AchievementProgress.AchievementHistoryInitialized = value; }
    public int ScreenshotCount { get => AchievementProgress.ScreenshotCount; set => AchievementProgress.ScreenshotCount = value; }
    public int RecordingCount { get => AchievementProgress.RecordingCount; set => AchievementProgress.RecordingCount = value; }
    public int OcrCount { get => AchievementProgress.OcrCount; set => AchievementProgress.OcrCount = value; }
    public int ColorPickCount { get => AchievementProgress.ColorPickCount; set => AchievementProgress.ColorPickCount = value; }
    public int ScanCount { get => AchievementProgress.ScanCount; set => AchievementProgress.ScanCount = value; }
    public int ScrollCaptureCount { get => AchievementProgress.ScrollCaptureCount; set => AchievementProgress.ScrollCaptureCount = value; }
    public int LastSeenMilestone { get => AchievementProgress.LastSeenMilestone; set => AchievementProgress.LastSeenMilestone = value; }
    public int CurrentStreak { get => AchievementProgress.CurrentStreak; set => AchievementProgress.CurrentStreak = value; }
    public int LongestStreak { get => AchievementProgress.LongestStreak; set => AchievementProgress.LongestStreak = value; }
    public bool HasFirstOcr { get => AchievementProgress.HasFirstOcr; set => AchievementProgress.HasFirstOcr = value; }
    public bool HasFirstRecording { get => AchievementProgress.HasFirstRecording; set => AchievementProgress.HasFirstRecording = value; }
    public bool HasFirstScrollingCapture { get => AchievementProgress.HasFirstScrollingCapture; set => AchievementProgress.HasFirstScrollingCapture = value; }
    public bool HasFirstColorPicker { get => AchievementProgress.HasFirstColorPicker; set => AchievementProgress.HasFirstColorPicker = value; }
    public bool HasFirstScan { get => AchievementProgress.HasFirstScan; set => AchievementProgress.HasFirstScan = value; }
    public bool HasFirstRuler { get => AchievementProgress.HasFirstRuler; set => AchievementProgress.HasFirstRuler = value; }
    public bool HasFirstEditor { get => AchievementProgress.HasFirstEditor; set => AchievementProgress.HasFirstEditor = value; }
    public string? FirstOcrAt { get => AchievementProgress.FirstOcrAt; set => AchievementProgress.FirstOcrAt = value; }
    public string? FirstRecordingAt { get => AchievementProgress.FirstRecordingAt; set => AchievementProgress.FirstRecordingAt = value; }
    public string? FirstScrollCaptureAt { get => AchievementProgress.FirstScrollCaptureAt; set => AchievementProgress.FirstScrollCaptureAt = value; }
    public string? FirstColorPickerAt { get => AchievementProgress.FirstColorPickerAt; set => AchievementProgress.FirstColorPickerAt = value; }
    public string? FirstScanAt { get => AchievementProgress.FirstScanAt; set => AchievementProgress.FirstScanAt = value; }
    public string? FirstRulerAt { get => AchievementProgress.FirstRulerAt; set => AchievementProgress.FirstRulerAt = value; }
    public string? FirstEditorAt { get => AchievementProgress.FirstEditorAt; set => AchievementProgress.FirstEditorAt = value; }
    public HashSet<string> SeenAchievementIds { get => AchievementProgress.SeenAchievementIds; set => AchievementProgress.SeenAchievementIds = value; }

    public int ToastMonitorIndex { get; set; } = -1; // -1 = Auto/Follow, 0+ = fixed index
    public CaptureMode DefaultCaptureMode { get; set; } = CaptureMode.Rectangle;
    public CenterSelectionAspectRatio CenterSelectionAspectRatio { get; set; } = CenterSelectionAspectRatio.Free;
    public bool ShowToolNumberBadges { get; set; } = true;
    public HistoryRetentionPeriod HistoryRetention { get; set; } = HistoryRetentionPeriod.Never;
    public int HistoryCountLimit { get; set; } = 0;
    public bool HistoryDeleteOriginalOnPrune { get; set; }
    public ImageSearchSourceOptions ImageSearchSources { get; set; } = ImageSearchSourceOptions.All;
    public bool ShowImageSearchBar { get; set; } = true;
    /// <summary>Gallery date groups collapsed by the user, as yyyy-MM-dd keys.</summary>
    public List<string> CollapsedHistoryDates { get; set; } = new();
    public bool ShowAutoPrune { get; set; }
    public bool ImageSearchExactMatch { get; set; }
    public bool AutoIndexImages { get; set; } = false;
    public int HistoryCategoryFilter { get; set; } = 0; // 0=All (default)
    public HistoryClickAction HistoryClickAction { get; set; } = HistoryClickAction.OpenInEditor;

    public double ToastDurationSeconds { get; set; } = 2.5;
    public double SystemToastDurationSeconds { get; set; } = 4.0;
    // Master switch for all pop-up notifications. When false, no toasts are shown at all.
    public bool NotificationsEnabled { get; set; } = true;
    // Sub-toggle (only meaningful when NotificationsEnabled): controls brief text-only system
    // messages such as "Sent to the editor". Capture previews and error alerts are unaffected.
    public bool SystemNotificationsEnabled { get; set; } = true;
    /// <summary>
    /// When true, non-error toasts are suppressed between <see cref="QuietHoursStart"/> and
    /// <see cref="QuietHoursEnd"/> (local time). Error alerts still appear.
    /// </summary>
    public bool QuietHoursEnabled { get; set; }
    /// <summary>Local start time <c>HH:mm</c>. Overnight ranges (e.g. 22:00–07:00) are allowed.</summary>
    public string QuietHoursStart { get; set; } = "22:00";
    /// <summary>Local end time <c>HH:mm</c>. The window is half-open: quiet until this instant.</summary>
    public string QuietHoursEnd { get; set; } = "07:00";
    // Toasts always dismiss with a fade-out; this only controls how long that fade takes.
    public double ToastFadeOutSeconds { get; set; } = 1.0;
    public bool AutoPinPreviews { get; set; }
    /// <summary>Action when left-clicking the toast capture preview (not the action buttons).</summary>
    public ToastPreviewClickAction ToastPreviewClickAction { get; set; } = ToastPreviewClickAction.OpenInEditor;
    public ToastButtonLayoutSettings ToastButtons { get; set; } = new();
    public Dictionary<string, string> OpenWithApps { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    // Per-sound customization: null = use built-in default MP3, string = path to user's custom MP3.
    public Dictionary<SoundEvent, string?> CustomSounds { get; set; } = new();
    // Per-sound mute: true = that specific sound is silenced. Master mute is MuteSounds above.
    public Dictionary<SoundEvent, bool> MutedSounds { get; set; } = new();

    // Floating Quick-Capture Widget Settings
    public bool ShowCaptureWidget { get; set; } = true;
    public bool WidgetAlwaysOnTop { get; set; } = true;
    public bool WidgetShowCaptureModes { get; set; } = true;
    public bool WidgetShowRecording { get; set; } = true;
    public bool WidgetShowTools { get; set; } = true;
    public bool WidgetShowGalleryEditor { get; set; } = true;
    /// <summary>When true, the floating widget hides itself for the duration of any capture
    /// session (overlay, recording, standalone tool) and returns when the session ends.</summary>
    public bool WidgetHideDuringCapture { get; set; } = true;
    public CaptureDockSide WidgetDockEdge { get; set; } = CaptureDockSide.Top;
    // -1 follows the active monitor, -2 follows the cursor, 0+ selects a fixed monitor.
    public int WidgetMonitorIndex { get; set; } = -1;
    public double WidgetDockPositionOffset { get; set; } = 0.5;
    public int WidgetHoverDelayMs { get; set; } = 250;

    /// <summary>
    /// When true, the tray quick-panel hides the secondary capture-mode buttons
    /// (Fullscreen, Window, Repeat, Scrolling) and shows only the primary Area button.
    /// </summary>
    public bool QuickPanelCompact { get; set; }

    /// <summary>
    /// Quick-panel section visibility (⋯ header menu). Area, header and footer are
    /// the panel skeleton and are never hidden. Defaults to visible.
    /// </summary>
    public bool QuickPanelShowRecording { get; set; } = true;
    public bool QuickPanelShowTools { get; set; } = true;
    public bool QuickPanelShowGallery { get; set; } = true;

    // Window bounds
    public double SettingsWindowLeft { get; set; } = -1;
    public double SettingsWindowTop { get; set; } = -1;
    public double SettingsWindowWidth { get; set; } = 960;
    public double SettingsWindowHeight { get; set; } = 840;

    /// <summary>
    /// Annotation editor placement in physical pixels (-1 = never saved, use defaults).
    /// EditorWindowMaximized mirrors the editor's manual-maximize state.
    /// </summary>
    public double EditorWindowLeft { get; set; } = -1;
    public double EditorWindowTop { get; set; } = -1;
    public double EditorWindowWidth { get; set; } = -1;
    public double EditorWindowHeight { get; set; } = -1;
    public bool EditorWindowMaximized { get; set; }
    public int SettingsWindowState { get; set; } = 0; // 0 = Normal, 2 = Maximized (WPF WindowState)

    // Video recording (MP4)
    public RecordingFormat RecordingFormat { get; set; } = RecordingFormat.MP4;
    public RecordingQuality RecordingQuality { get; set; } = RecordingQuality.Original;
    public int RecordingFps { get; set; } = 30;
    /// <summary>Include the mouse pointer in MP4 recordings.</summary>
    public bool VideoShowCursor { get; set; }
    public bool RecordMicrophone { get; set; }
    public bool RecordDesktopAudio { get; set; } = true;
    public string? MicrophoneDeviceId { get; set; }
    public string? DesktopAudioDeviceId { get; set; }

    // GIF recording
    /// <summary>Include the mouse pointer in GIF recordings. Default off (cleaner loops).</summary>
    public bool GifShowCursor { get; set; }

    // Toolbar customization: which tools appear in the dock
    // null = all tools enabled (default). List of tool IDs from ToolDef.AllTools.
    public List<string>? EnabledTools { get; set; }
    /// <summary>1 introduces Zoom and 2 adds Pin, while preserving later visibility choices.</summary>
    public int CaptureToolbarSchemaVersion { get; set; } = 2;

    // Generic hotkeys for any tool by ID. Key = tool id, Value = [modifiers, virtualKey].
    // Tools with dedicated properties (rect, ocr, picker, etc.) are mapped to those properties instead.
    public Dictionary<string, uint[]>? ToolHotkeys { get; set; }

    // Editor toolbar hotkeys (Settings → Hotkeys → Annotations Editor). Key = editor tool id, Value = [mod, vk].
    public Dictionary<string, uint[]>? EditorToolHotkeys { get; set; }
    /// <summary>
    /// Retired migration marker, kept so existing profiles keep round-tripping. Version 1
    /// briefly moved Pick from F1 to V while bare F1 opened About; the editor's About
    /// gesture is Ctrl+F1, so F1 is an ordinary tool key again and no migration runs.
    /// </summary>
    public int EditorHotkeySchemaVersion { get; set; }

    // Editor view/zoom hotkeys (Settings → Hotkeys → Annotations Editor → View). Key = view id, Value = [mod, vk].
    public Dictionary<string, uint[]>? EditorViewHotkeys { get; set; }

    // Virtual key codes for in-capture annotation shortcuts: F1-F12, 1, 2, 3
    private static readonly uint[] AnnotationKeyVks =
    {
        0x70, 0x71, 0x72, 0x73, 0x74, 0x75, 0x76, 0x77, 0x78, 0x79, 0x7A, 0x7B, // F1-F12
        0x31, 0x32, 0x33 // 1, 2, 3
    };

    private Dictionary<string, (uint Mod, uint Key)> GetAnnotationDefaults()
    {
        uint none = 0;
        uint ctrl = Native.User32.MOD_CONTROL;
        var result = new Dictionary<string, (uint Mod, uint Key)>(StringComparer.OrdinalIgnoreCase)
        {
            ["select"] = (none, 0x70),      // F1 (Move & Resize)
            ["eraser"] = (none, 0x71),      // F2 (Eraser)
            ["text"] = (none, 0x72),        // F3 (Text)
            ["arrow"] = (none, 0x73),       // F4 (Arrow)
            ["line"] = (none, 0x74),        // F5 (Line)
            ["draw"] = (none, 0x75),        // F6 (FreeHand)
            ["curvedArrow"] = (none, 0x76), // F7 (Curved Arrow)
            ["circleShape"] = (none, 0x77), // F8 (Circle)
            ["rectShape"] = (none, 0x78),   // F9 (Rectangle)
            ["highlight"] = (none, 0x79),   // F10 (Highlight)
            ["step"] = (none, 0x7A),        // F11 (Step Number)
            ["magnifier"] = (none, 0x7B),   // F12 (Magnifier)
            ["blur"] = (none, 0x31),        // 1 (Blur)
            ["emoji"] = (none, 0x32),       // 2 (Emoji)
            ["undo"] = (ctrl, 0x5A),        // Ctrl+Z (Undo)
        };
        return result;
    }

    private Dictionary<string, (uint Mod, uint Key)> GetEditorToolDefaults() =>
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["editorPan"] = (0, 0x20),         // Space
            ["editorMove"] = (0, 0x70),        // F1 (Ctrl+F1 opens About)
            ["editorEraser"] = (0, 0x71),      // F2
            ["editorText"] = (0, 0x72),        // F3
            ["editorArrow"] = (0, 0x73),       // F4
            ["editorLine"] = (0, 0x74),        // F5
            ["editorDraw"] = (0, 0x75),        // F6
            ["editorCurvedArrow"] = (0, 0x76), // F7
            ["editorCircle"] = (0, 0x77),      // F8
            ["editorRect"] = (0, 0x78),        // F9
            ["editorCrop"] = (0, 0x33),        // 3
            ["editorCutOut"] = (0, 0x34),      // 4
            ["editorHighlight"] = (0, 0x79),   // F10
            ["editorStep"] = (0, 0x7A),        // F11
            ["editorMagnifier"] = (0, 0x7B),   // F12
            ["editorBlur"] = (0, 0x31),        // 1
            ["editorEmoji"] = (0, 0x32),       // 2
            // Canvas transforms. Local shortcuts keep a single modifier (suite standard);
            // the F-row and digits above already belong to the tools.
            ["editorRotateCw"] = (0x2, 0x52),        // Ctrl+R
            ["editorRotateCcw"] = (0x2, 0x4C),       // Ctrl+L
            ["editorFlipH"] = (0x1, 0x48),           // Alt+H
            ["editorFlipV"] = (0x1, 0x56),           // Alt+V
        };

    /// <summary>Get hotkey (mod, key) for an editor toolbar tool.</summary>
    public (uint mod, uint key) GetEditorToolHotkey(string toolId)
    {
        if (EditorToolHotkeys != null && EditorToolHotkeys.TryGetValue(toolId, out var v) && v.Length >= 2)
            return (v[0], v[1]);
        if (GetEditorToolDefaults().TryGetValue(toolId, out var defHotkey))
            return defHotkey;
        return (0u, 0u);
    }

    public void SetEditorToolHotkey(string toolId, uint mod, uint key)
    {
        EditorToolHotkeys ??= new();
        EditorToolHotkeys[toolId] = new[] { mod, key };
    }

    private Dictionary<string, (uint Mod, uint Key)> GetEditorViewDefaults() =>
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["editorZoomIn"] = (0, 0x38),    // 8
            ["editorZoomOut"] = (0, 0x37),   // 7
            ["editorZoomReset"] = (0, 0x30), // 0
            ["editorZoomFit"] = (0, 0x39),   // 9
        };

    public (uint mod, uint key) GetEditorViewHotkey(string viewId)
    {
        if (EditorViewHotkeys != null && EditorViewHotkeys.TryGetValue(viewId, out var v) && v.Length >= 2)
            return (v[0], v[1]);
        if (GetEditorViewDefaults().TryGetValue(viewId, out var defHotkey))
            return defHotkey;
        return (0u, 0u);
    }

    public void SetEditorViewHotkey(string viewId, uint mod, uint key)
    {
        EditorViewHotkeys ??= new();
        EditorViewHotkeys[viewId] = new[] { mod, key };
    }

    public string? FindEditorToolId(uint mod, uint key)
    {
        if (key == 0)
            return null;

        foreach (var (id, _, _) in EditorToolHotkeyDef.Tools)
        {
            var hotkey = GetEditorToolHotkey(id);
            if (hotkey.mod == mod && hotkey.key == key)
                return id;
        }

        return null;
    }

    /// <summary>Resolve toolbar aliases to their single global assignment.</summary>
    public static string CanonicalHotkeyId(string toolId) => toolId switch
    {
        "ocr" => "_standaloneOcr",
        "picker" => "_standaloneColorPicker",
        "scan" => "_standaloneScan",
        "ruler" => "_standaloneRuler",
        "zoom" => "_standaloneZoom",
        "pin" => "_standalonePin",
        "scroll" => "_scrollCapture",
        _ => toolId,
    };

    // Keep the persisted property names for compatibility. Every launcher and toolbar
    // alias resolves to the same global binding; annotation bindings remain local.
    public (uint mod, uint key) GetToolHotkey(string toolId) => CanonicalHotkeyId(toolId) switch
    {
        "rect" => (HotkeyModifiers, HotkeyKey),
        "center" => (CenterHotkeyModifiers, CenterHotkeyKey),
        "record" => (RecordHotkeyModifiers, RecordHotkeyKey),
        "recordGif" => (RecordGifHotkeyModifiers, RecordGifHotkeyKey),
        "_fullscreen" => (FullscreenHotkeyModifiers, FullscreenHotkeyKey),
        "_activeWindow" => (ActiveWindowHotkeyModifiers, ActiveWindowHotkeyKey),
        "_repeatLastArea" => (RepeatLastAreaHotkeyModifiers, RepeatLastAreaHotkeyKey),
        "_scrollCapture" => (ScrollCaptureHotkeyModifiers, ScrollCaptureHotkeyKey),
        // Standalone tools use the convention: "_standalone{Name}" → Standalone{Name}HotkeyModifiers/Key
        "_standaloneRuler" => (StandaloneRulerHotkeyModifiers, StandaloneRulerHotkeyKey),
        "_standaloneColorPicker" => (StandaloneColorPickerHotkeyModifiers, StandaloneColorPickerHotkeyKey),
        "_standaloneOcr" => (StandaloneOcrHotkeyModifiers, StandaloneOcrHotkeyKey),
        "_standaloneScan" => (StandaloneScanHotkeyModifiers, StandaloneScanHotkeyKey),
        "_standaloneZoom" => (StandaloneZoomHotkeyModifiers, StandaloneZoomHotkeyKey),
        var id => GetGenericToolHotkey(id),
    };

    private (uint mod, uint key) GetGenericToolHotkey(string toolId)
    {
        // Check user-customized value first (including explicit clears stored as [0,0])
        if (ToolHotkeys != null && ToolHotkeys.TryGetValue(toolId, out var v) && v.Length >= 2)
            return (v[0], v[1]);
        if (ToolDef.AllTools.Any(t => t.Id == toolId && t.Group == 1) &&
            EnabledTools is { Count: > 0 } &&
            !EnabledTools.Contains(toolId))
            return (0u, 0u);
        // Fall back to stable annotation tool defaults (always full stable order, not filtered by enabled tools).
        var defaults = GetAnnotationDefaults();
        if (defaults.TryGetValue(toolId, out var defHotkey))
            return defHotkey;
        return (0u, 0u);
    }

    /// <summary>Set hotkey (mod, key) for a tool ID.</summary>
    public void SetToolHotkey(string toolId, uint mod, uint key)
    {
        switch (CanonicalHotkeyId(toolId))
        {
            case "rect": HotkeyModifiers = mod; HotkeyKey = key; break;
            case "center": CenterHotkeyModifiers = mod; CenterHotkeyKey = key; break;
            case "record": RecordHotkeyModifiers = mod; RecordHotkeyKey = key; break;
            case "recordGif": RecordGifHotkeyModifiers = mod; RecordGifHotkeyKey = key; break;
            case "_fullscreen": FullscreenHotkeyModifiers = mod; FullscreenHotkeyKey = key; break;
            case "_activeWindow": ActiveWindowHotkeyModifiers = mod; ActiveWindowHotkeyKey = key; break;
            case "_repeatLastArea": RepeatLastAreaHotkeyModifiers = mod; RepeatLastAreaHotkeyKey = key; break;
            case "_scrollCapture": ScrollCaptureHotkeyModifiers = mod; ScrollCaptureHotkeyKey = key; break;
            // Standalone tools: "_standalone{Name}" → Standalone{Name}HotkeyModifiers/Key
            case "_standaloneRuler": StandaloneRulerHotkeyModifiers = mod; StandaloneRulerHotkeyKey = key; break;
            case "_standaloneColorPicker": StandaloneColorPickerHotkeyModifiers = mod; StandaloneColorPickerHotkeyKey = key; break;
            case "_standaloneOcr": StandaloneOcrHotkeyModifiers = mod; StandaloneOcrHotkeyKey = key; break;
            case "_standaloneScan": StandaloneScanHotkeyModifiers = mod; StandaloneScanHotkeyKey = key; break;
            case "_standaloneZoom": StandaloneZoomHotkeyModifiers = mod; StandaloneZoomHotkeyKey = key; break;
            default:
                ToolHotkeys ??= new();
                ToolHotkeys[CanonicalHotkeyId(toolId)] = new[] { mod, key };
                break;
        }
    }

    public string? FindAnnotationToolId(uint mod, uint key, IEnumerable<string>? visibleToolIds = null)
    {
        if (key == 0)
            return null;

        HashSet<string>? visible = visibleToolIds != null
            ? new HashSet<string>(visibleToolIds, StringComparer.OrdinalIgnoreCase)
            : null;

        foreach (var tool in ToolDef.AllTools.Where(t => t.Group == 1))
        {
            if (visible != null && !visible.Contains(tool.Id))
                continue;

            var hotkey = GetToolHotkey(tool.Id);
            if (hotkey.mod == mod && hotkey.key == key)
                return tool.Id;
        }

        return null;
    }

    public void ResetToDefaultHotkeys()
    {
        HotkeyModifiers = Native.User32.MOD_ALT | Native.User32.MOD_SHIFT;
        HotkeyKey = 0x41;
        // Overlay utility hotkeys are retired (standalone flow owns OCR/color/QR/ruler now):
        // reset leaves them unassigned instead of writing phantom O/C/Q/R bindings.
        OcrHotkeyModifiers = 0;
        OcrHotkeyKey = 0;
        PickerHotkeyModifiers = 0;
        PickerHotkeyKey = 0;
        ScanHotkeyModifiers = 0;
        ScanHotkeyKey = 0;
        CenterHotkeyModifiers = 0;
        CenterHotkeyKey = 0;
        FullscreenHotkeyModifiers = 0;
        FullscreenHotkeyKey = 0;
        ActiveWindowHotkeyModifiers = 0;
        ActiveWindowHotkeyKey = 0;
        RepeatLastAreaHotkeyModifiers = 0;
        RepeatLastAreaHotkeyKey = 0;
        RulerHotkeyModifiers = 0;
        RulerHotkeyKey = 0;
        RecordHotkeyModifiers = 0;
        RecordHotkeyKey = 0;
        RecordGifHotkeyModifiers = 0;
        RecordGifHotkeyKey = 0;
        ScrollCaptureHotkeyModifiers = 0;
        ScrollCaptureHotkeyKey = 0;
        StandaloneRulerHotkeyModifiers = 0;
        StandaloneRulerHotkeyKey = 0;
        StandaloneColorPickerHotkeyModifiers = 0;
        StandaloneColorPickerHotkeyKey = 0;
        StandaloneOcrHotkeyModifiers = 0;
        StandaloneOcrHotkeyKey = 0;
        StandaloneScanHotkeyModifiers = 0;
        StandaloneScanHotkeyKey = 0;
        StandaloneZoomHotkeyModifiers = 0;
        StandaloneZoomHotkeyKey = 0;
        ToolHotkeys = null;
        EditorToolHotkeys = null;
        EditorViewHotkeys = null;
    }
}

/// <summary>Definition of a toolbar tool with id, label, icon, mode, and group.</summary>
public sealed record ToolDef(string Id, string Label, char Icon, CaptureMode? Mode, int Group)
{
    /// <summary>All available tools in display order. Group 0=capture, 1=annotation.</summary>
    public static readonly ToolDef[] AllTools =
    {
        new("rect",        "Area Capture", '\uE257', CaptureMode.Rectangle, 0), // scan-line
        new("center",      "From Center",    '\uE257', CaptureMode.Center,    0),
        new("scroll",      "Scroll Capture",   '\uE7F0', CaptureMode.ScrollCapture, 0),
        new("record",      "Screen Recorder (MP4)", '\uE7C8', CaptureMode.Record,      0), // video
        new("recordGif",   "Screen Recorder (GIF)", '\uE790', CaptureMode.RecordGif,   0), // gif
        new("ocr",         "OCR",          '\uE53C', CaptureMode.Ocr,         0), // scan-text
        new("scan",        "QR & Barcodes",   '\uE1DE', CaptureMode.Scan,        0), // qr-code
        new("picker",      "Color Picker", '\uE2B1', CaptureMode.ColorPicker, 0), // eyedropper
        new("ruler",       "Ruler",        '\uE14E', CaptureMode.Ruler,       0), // ruler (annotation, but kept in capture row)
        new("zoom",        "Zoom",         '\uE8A3', CaptureMode.Zoom,        0),
        new("pin",         "Pin to screen", '\uE718', CaptureMode.Pin,       0),
        new("undo",        "Undo",         '\uE7A7', null,                    1),
        new("select",      "Pick",         '\uE1E3', CaptureMode.Move,        1),
        new("eraser",      "Eraser",       '\uE28E', CaptureMode.Eraser,      1),
        new("text",        "Text",         '\uE197', CaptureMode.Text,        1),
        new("highlight",   "Highlight",    '\uE0F7', CaptureMode.Highlight,   1),
        new("blur",        "Blur",         '\uE5A0', CaptureMode.Blur,        1),
        new("arrow",       "Arrow",        '\uE051', CaptureMode.Arrow,       1),
        new("line",        "Line",         '\uE11F', CaptureMode.Line,        1),
        new("draw",        "FreeHand",     '\uE70F', CaptureMode.Draw,        1),
        new("curvedArrow", "Curved Arrow", '\uE146', CaptureMode.CurvedArrow, 1),
        new("circleShape", "Circle",       '\uE07A', CaptureMode.CircleShape, 1),
        new("rectShape",   "Rectangle",    '\uE16A', CaptureMode.RectShape,   1),
        new("step",        "Steps",       '\uE1D0', CaptureMode.StepNumber,  1),
        new("magnifier",   "Magnifier",    '\uE721', CaptureMode.Magnifier,   1),
        new("emoji",       "Emoji",        '\uE167', CaptureMode.Emoji,       1),
    };

    public static bool IsCaptureTool(CaptureMode mode) =>
        AllTools.Any(t => t.Mode == mode && t.Group == 0);

    public static bool IsAnnotationTool(CaptureMode mode) =>
        AllTools.Any(t => t.Mode == mode && t.Group == 1);

    public static List<string> DefaultEnabledIds() =>
        AllTools.Select(t => t.Id).ToList();

    /// <summary>All Group 1 (annotation) tool IDs — these go in the flyout panel.</summary>
    public static HashSet<string> FlyoutToolIds() =>
        new(AllTools.Where(t => t.Group == 1).Select(t => t.Id), StringComparer.OrdinalIgnoreCase);
}
