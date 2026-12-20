using System.Globalization;
using System.Drawing;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using CyberSnap.Helpers;
using CyberSnap.Native;
using CyberSnap.Services;
using CyberSnap.UI;
using Color = System.Windows.Media.Color;
using Point = System.Windows.Point;

namespace CyberSnap.Capture;

/// <summary>
/// WPF replacement for the GDI+ RecordingControlBar. Floating recording control bar
/// with ready phase (Start + FPS + Cancel) and recording phase (Pause + Stop + Cancel).
/// </summary>
public sealed partial class RecordingControlBarWindow : Window
{
    // ── Events (match the GDI+ RecordingControlBar surface) ──
    public event Action? StartClicked;
    public event Action? StopClicked;
    public event Action? CancelClicked;
    public event Action? PauseClicked;
    public event Action<int>? FpsChanged;
    public event Action<bool>? SendToTrimmerChanged;

    // ── Accent colors ──
    private static readonly Color CancelHoverColor = Color.FromArgb(255, 255, 80, 80);
    private static readonly Color StopRed = Color.FromArgb(255, 239, 68, 68);
    private static readonly Color StopRedHot = Color.FromArgb(255, 255, 96, 100);
    private const long LowDiskWarnBytes = 200L * 1024 * 1024;

    // ── Bar dimensions (100% DPI baseline, scaled via UiScale.LayoutTransform) ──
    private const double BarWidth = 580;
    private const double BarHeight = 58;
    private const int ReadyPulseDurationMs = 520;
    private const double PrimaryHoverScale = 1.08;

    // ── State ──
    private readonly Models.RecordingFormat _format;
    private Color _accent;
    private Color _accentHover;
    private readonly bool _supportsPause;

    private int _fps;
    private bool _sendToTrimmer;
    private bool _isRecording;
    private bool _isPaused;
    private bool _isEncoding;
    private TimeSpan _elapsed;
    private bool _fullReadyPulsePlayed;
    private bool _miniReadyPulsePlayed;
    private bool _primaryHoverActive;

    // ── Output path (size · free-disk meter; polled at 1 Hz, not the pulse timer) ──
    private readonly string _outputPath;
    private readonly DriveInfo? _outputDrive;

    // ── Timers ──
    private readonly DispatcherTimer _pulseTimer;
    private readonly DispatcherTimer _storageTimer;
    private long _lastUsedBytes = -1;
    private long _lastFreeBytes = -1;

    // ── FPS menu ──
    private ContextMenu? _fpsMenu;
    private DateTime _fpsMenuOpenedAt;
    private object? _fpsComboTipBackup;

    // ── Positioning ──
    private System.Drawing.Rectangle _lastCaptureRegion;
    private bool _parkedAboveRegion;

    /// <summary>Cached HWND so overlay-thread GetWindowRect does not touch WindowInteropHelper.</summary>
    private IntPtr _nativeHwnd;

    /// <summary>The WinForms RecordingForm that owns this bar; keeps the bar above the overlay.</summary>
    public System.Windows.Forms.Form? OwnerWinFormsForm { get; set; }

    /// <summary>Native HWND, or zero before the window source exists.</summary>
    public IntPtr Hwnd
    {
        get
        {
            if (_nativeHwnd != IntPtr.Zero)
                return _nativeHwnd;
            try { return new WindowInteropHelper(this).Handle; }
            catch { return IntPtr.Zero; }
        }
    }

    /// <summary>True while the user is dragging/resizing the selection; bar hides to not obstruct.</summary>
    private bool _isDragInProgress;

    /// <summary>True while the user is dragging the bar itself.</summary>
    private bool _isBarDragging;

    /// <summary>Once the user moves the bar, auto-anchoring to the capture region stops.</summary>
    private bool _userPositioned;

    /// <summary>True once the bar became visible at its settled placement (see ctor).</summary>
    private bool _revealedAtFinalPlacement;
    private bool _awaitingSelection = true;
    private bool _closed;
    private bool _placementQueued;
    private int _placementRevision;

    private System.Drawing.Point _dragCursorStart;
    private System.Drawing.Point _dragWindowStart;

    private RecordingControlBarWindow(
        System.Drawing.Rectangle captureRegion,
        Models.RecordingFormat format,
        int fps,
        bool sendToTrimmer,
        string outputPath)
    {
        Theme.Refresh();
        _format = format;
        _fps = NormalizeFps(format, fps);
        _sendToTrimmer = sendToTrimmer;
        _supportsPause = true;
        _outputPath = outputPath ?? "";
        _outputDrive = TryGetDrive(_outputPath);

        // Accent: GIF keeps its format orange outside grayscale; MP4 follows the selection accent.
        RefreshAccent();

        InitializeComponent();

        Height = BarHeight;
        // Start on the selection monitor so WPF can measure at its DPI before docking.
        // Native placement below still determines the final position.
        var initialDpi = VisualTreeHelper.GetDpi(this);
        Left = (captureRegion.Left + captureRegion.Width / 2.0) / initialDpi.DpiScaleX;
        Top = (captureRegion.Top + captureRegion.Height / 2.0) / initialDpi.DpiScaleY;

        // ── Chrome setup ──
        ConfigureShell();
        LoadIcons();
        HookHoverEffects();
        HookClickHandlers();
        HookTooltipGuards();
        SetupMini();
        Theme.ModeChanged += OnThemeModeChanged;

        // ── Rounded corners + no-activate + owner-window for z-order ──
        CyberSnapWindowChrome.ApplyRoundedCorners(this, UiChrome.ToolbarCornerRadius);
        DpiChanged += (_, _) =>
        {
            GripBtn.Cursor = CyberSnap.Helpers.CursorFactory.GetWpfGrabCursor(this);
            if (_isMini && !_isEncoding)
                OuterShell.Cursor = CyberSnap.Helpers.CursorFactory.GetWpfGrabCursor(this);
        };
        SourceInitialized += (_, _) =>
        {
            PopupWindowHelper.ApplyNoActivateChrome(this);
            var hwnd = new WindowInteropHelper(this).Handle;
            _nativeHwnd = hwnd;
            if (hwnd != IntPtr.Zero)
            {
                CaptureWindowExclusion.Apply(hwnd);
                SetClickThrough(true);

                // Owner the WPF bar to the WinForms overlay. Must use WindowInteropHelper
                // (SetWindowLongPtr) — SetWindowLongA truncates HWNDs on 64-bit, so the
                // overlay could cover the bar whenever it restacked (tooltip show/hide).
                if (OwnerWinFormsForm?.IsHandleCreated == true)
                    new WindowInteropHelper(this).Owner = OwnerWinFormsForm.Handle;

                User32.SetWindowPos(hwnd, User32.HWND_TOPMOST, 0, 0, 0, 0,
                    User32.SWP_NOSIZE | User32.SWP_NOMOVE | User32.SWP_NOACTIVATE);
            }
        };

        // ── UI scale ──
        UiScale.ApplyToWindow(this, OuterShell, scaleWindowBounds: false);

        // ── Pulse timer for the format-badge live indicator ──
        _pulseTimer = new DispatcherTimer(DispatcherPriority.Render)
        {
            Interval = TimeSpan.FromMilliseconds(UiChrome.FrameIntervalMs)
        };
        _pulseTimer.Tick += (_, _) => UpdateFormatBadge();

        // ── Size · free-disk meter. Normal priority so the badge pulse (Render)
        //     cannot starve it; 250 ms so ffmpeg/NTFS size jumps show up quickly. ──
        _storageTimer = new DispatcherTimer(DispatcherPriority.Normal)
        {
            Interval = TimeSpan.FromMilliseconds(250)
        };
        _storageTimer.Tick += (_, _) => RefreshStorageMeter();

        // ── Initial layout ──
        _lastCaptureRegion = captureRegion;
        UpdateLayoutVisibility();
        RefreshStorageMeter();
        _storageTimer.Start();

        // Position after the HWND exists so SetWindowPos works (physical pixels,
        // correct per-monitor DPI). SourceInitialized fires before Loaded.
        SourceInitialized += (_, _) => PositionAboveRegion(captureRegion);

        // SizeChanged can fire before the HWND exists or while WPF is still resizing it.
        // Keep the bar transparent until positioning uses the measured native rectangle.
        UpdateBarVisibility();
        SizeChanged += (_, _) => QueueMeasuredPlacement();

        // Loaded gives us the native size without waiting for a transparent frame to render.
        Loaded += (_, _) => QueueMeasuredPlacement();
    }

    public int Fps => _fps;

    /// <summary>Current native bounds in physical screen pixels, used by sibling capture chrome.</summary>
    public System.Drawing.Rectangle GetScreenBounds()
    {
        // Overlay-thread callers must not touch WindowInteropHelper (STA/WPF only).
        var hwnd = _nativeHwnd;
        return hwnd != IntPtr.Zero && User32.GetWindowRect(hwnd, out var rect)
            ? rect.ToRectangle()
            : System.Drawing.Rectangle.Empty;
    }

    /// <summary>
    /// Physical bar height for placement. Uses the cached HWND when it exists so
    /// the overlay thread never constructs a WindowInteropHelper.
    /// </summary>
    internal int EstimatePhysicalHeight(System.Drawing.Rectangle captureRegion)
    {
        if (_nativeHwnd != IntPtr.Zero && User32.GetWindowRect(_nativeHwnd, out var wr))
        {
            int h = wr.Bottom - wr.Top;
            if (h > 0)
                return h;
        }

        var scale = PopupWindowHelper.GetScaleForPoint(new System.Drawing.Point(
            captureRegion.X + Math.Max(0, captureRegion.Width) / 2,
            captureRegion.Y));
        return Math.Max(1, (int)Math.Round(BarHeight * UiScale.Current * scale.Y));
    }

    /// <summary>
    /// True when this bar occupies (or auto-anchor would occupy) the strip above
    /// <paramref name="captureRegion"/>. Safe from the overlay thread.
    /// Does not treat a not-yet-positioned HWND (e.g. 0,0) as occupying the top band.
    /// </summary>
    internal bool WouldAutoParkAbove(System.Drawing.Rectangle captureRegion)
    {
        if (captureRegion.IsEmpty)
            return false;

        if (!_userPositioned && (_parkedAboveRegion || WouldParkAboveRegion(captureRegion, EstimatePhysicalHeight(captureRegion))))
            return true;

        var bounds = GetScreenBounds();
        if (bounds.IsEmpty)
            return false;
        if (bounds.Right <= captureRegion.Left || bounds.Left >= captureRegion.Right)
            return false;
        // Must actually sit in the gap above the region, not merely be higher on the screen.
        int maxGap = Math.Max(40, bounds.Height);
        return bounds.Bottom <= captureRegion.Top + 8
            && bounds.Bottom >= captureRegion.Top - maxGap;
    }

    /// <summary>
    /// Same flip rule as <see cref="PositionAboveRegion"/>: no room below the region
    /// in the monitor work area, and the above placement still fits on-screen.
    /// </summary>
    internal static bool WouldParkAboveRegion(System.Drawing.Rectangle captureRegion, int barHeightPhys)
    {
        if (captureRegion.IsEmpty || barHeightPhys <= 0)
            return false;

        var screen = System.Windows.Forms.Screen.FromRectangle(captureRegion);
        System.Drawing.Rectangle workArea;
        System.Drawing.Rectangle screenBounds;
        if (PopupWindowHelper.TryGetNativeMonitorInfo(screen, out var nativeBounds, out var nativeWork)
            && !nativeWork.IsEmpty)
        {
            workArea = nativeWork;
            screenBounds = nativeBounds.IsEmpty ? screen.Bounds : nativeBounds;
        }
        else
        {
            workArea = screen.WorkingArea;
            screenBounds = screen.Bounds;
        }

        var scale = PopupWindowHelper.GetScaleForPoint(new System.Drawing.Point(
            captureRegion.X + Math.Max(0, captureRegion.Width) / 2,
            captureRegion.Y));
        int gap = (int)Math.Round(14 * scale.Y);
        int edge = (int)Math.Round(4 * scale.Y);

        int tyBelow = captureRegion.Bottom + gap;
        if (tyBelow + barHeightPhys <= workArea.Bottom - edge)
            return false;

        int tyAbove = captureRegion.Y - barHeightPhys - gap;
        return tyAbove >= screenBounds.Top + edge;
    }

    /// <summary>
    /// Hides the bar while the user drags/resizes the capture region so it doesn't
    /// obstruct the view; repositions and re-shows when the drag ends.
    /// </summary>
    public void SetDragInProgress(bool dragging)
    {
        if (!Dispatcher.CheckAccess()) { Dispatcher.BeginInvoke(() => SetDragInProgress(dragging)); return; }
        _isDragInProgress = dragging;
        UpdateBarVisibility();
        if (!dragging)
            AssertBarTopmost();
    }

    /// <summary>
    /// Pointer is on the bar. Restore visibility if a region-drag hide was left
    /// stuck (MouseUp lost to this HWND) and keep the bar above the overlay.
    /// </summary>
    internal void RecoverVisibilityIfIdle()
    {
        if (!Dispatcher.CheckAccess()) { Dispatcher.BeginInvoke(RecoverVisibilityIfIdle); return; }
        if (_isDragInProgress)
        {
            _isDragInProgress = false;
            UpdateBarVisibility();
        }
        AssertBarTopmost();
        Dispatcher.BeginInvoke(AssertBarTopmost, DispatcherPriority.Loaded);
    }

    /// <summary>True when <paramref name="screenPoint"/> (physical pixels) is on this bar.</summary>
    public bool ContainsScreenPoint(System.Drawing.Point screenPoint)
    {
        var bounds = GetScreenBounds();
        return !bounds.IsEmpty && bounds.Contains(screenPoint);
    }

    // ══════════════════════════════════════════════════════════════
    //  Public API (mirrors GDI+ RecordingControlBar)
    // ══════════════════════════════════════════════════════════════

    public void TransitionToRecording()
    {
        if (!Dispatcher.CheckAccess()) { Dispatcher.BeginInvoke(TransitionToRecording); return; }
        _isRecording = true;
        _isPaused = false;
        _isEncoding = false;
        _elapsed = TimeSpan.Zero;
        StopPrimaryScaleAnimation(reset: true);
        if (!UI.Motion.Disabled)
            _pulseTimer.Start();
        UpdateLayoutVisibility();
        UpdateFormatBadge();
        UpdateStatusText();
        RefreshStorageMeter();
        if (_isMini)
            StartMiniShine();
    }

    public void TransitionToEncoding()
    {
        if (!Dispatcher.CheckAccess()) { Dispatcher.BeginInvoke(TransitionToEncoding); return; }
        _isEncoding = true;
        _isPaused = false;
        StopPrimaryScaleAnimation(reset: true);
        _pulseTimer.Stop();
        UpdateLayoutVisibility();
        UpdateFormatBadge();
        UpdateStatusText();
        RefreshStorageMeter();
    }

    public void SetElapsed(TimeSpan elapsed)
    {
        if (!Dispatcher.CheckAccess()) { Dispatcher.BeginInvoke(() => SetElapsed(elapsed)); return; }
        _elapsed = elapsed;
        if (_isRecording && !_isEncoding)
        {
            UpdateStatusText();
            RefreshStorageMeter();
        }
    }

    public void SetPaused(bool paused)
    {
        if (!Dispatcher.CheckAccess()) { Dispatcher.BeginInvoke(() => SetPaused(paused)); return; }
        if (_isPaused == paused) return;
        double? miniShineOffset = _isMini && MiniShineRing.Visibility == Visibility.Visible
            ? MiniShineRing.StrokeDashOffset
            : null;
        _isPaused = paused;

        if (_isPaused)
            _pulseTimer.Stop();
        else if (_isRecording && !_isEncoding && !UI.Motion.Disabled)
            _pulseTimer.Start();

        UpdateFormatBadge();
        UpdatePrimaryButtonVisual();
        UpdateStopButtonVisual();
        if (_isMini)
        {
            ApplyMiniSurface(true);
            StartMiniShine(miniShineOffset);
        }
    }

    public void Reposition(System.Drawing.Rectangle captureRegion)
    {
        if (!Dispatcher.CheckAccess()) { Dispatcher.BeginInvoke(() => Reposition(captureRegion)); return; }
        _lastCaptureRegion = captureRegion;
        if (_userPositioned || _isBarDragging || _isMini)
            return;
        PositionAboveRegion(captureRegion);
    }

    private void QueueMeasuredPlacement()
    {
        if (_awaitingSelection || !IsLoaded || _placementQueued) return;
        _placementQueued = true;
        Dispatcher.BeginInvoke(() =>
        {
            _placementQueued = false;
            var bounds = GetScreenBounds();
            if (!IsVisible || bounds.Width <= 0 || bounds.Height <= 0) return;

            Reposition(_lastCaptureRegion);
            if (_revealedAtFinalPlacement) return;

            int revision = ++_placementRevision;
            if (OwnerWinFormsForm is RecordingForm owner)
                owner.ResolveRecordingBarPlacement(this, () => RevealAtFinalPlacement(revision));
            else
                RevealAtFinalPlacement(revision);
        }, DispatcherPriority.Loaded);
    }

    private void RevealAtFinalPlacement(int revision)
    {
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.BeginInvoke(() => RevealAtFinalPlacement(revision), DispatcherPriority.Loaded);
            return;
        }
        if (_revealedAtFinalPlacement || _placementQueued || revision != _placementRevision || !IsVisible) return;
        _revealedAtFinalPlacement = true;
        SetClickThrough(false);
        UpdateBarVisibility();
        PlayReadyPulse(miniPresentation: false);
    }

    private void UpdateBarVisibility()
    {
        bool visible = _revealedAtFinalPlacement && !_isDragInProgress;
        IsHitTestVisible = visible;
        Opacity = visible ? 1 : 0;
    }

    private void SetClickThrough(bool enabled)
    {
        var hwnd = _nativeHwnd;
        if (hwnd == IntPtr.Zero) return;
        int style = User32.GetWindowLongA(hwnd, User32.GWL_EXSTYLE);
        int updated = enabled ? style | User32.WS_EX_TRANSPARENT : style & ~User32.WS_EX_TRANSPARENT;
        if (updated != style)
            User32.SetWindowLongA(hwnd, User32.GWL_EXSTYLE, updated);
    }

    // ══════════════════════════════════════════════════════════════
    //  Positioning (per-monitor DPI aware)
    // ══════════════════════════════════════════════════════════════

    /// <summary>
    /// Positions the bar centered horizontally on the capture region, BELOW its bottom
    /// edge (standardized for MP4/GIF). Uses physical pixels via SetWindowPos and
    /// re-asserts topmost so the overlay never hides the bar mid-drag.
    /// </summary>
    private void PositionAboveRegion(System.Drawing.Rectangle captureRegion)
    {
        var screen = System.Windows.Forms.Screen.FromRectangle(captureRegion);

        System.Drawing.Rectangle workArea;
        if (PopupWindowHelper.TryGetNativeMonitorInfo(screen, out _, out var nativeWork) && !nativeWork.IsEmpty)
            workArea = nativeWork;
        else
            workArea = screen.WorkingArea;

        var screenBounds = PopupWindowHelper.TryGetNativeMonitorInfo(screen, out var nativeBounds, out _)
            && !nativeBounds.IsEmpty
                ? nativeBounds
                : screen.Bounds;

        // Bar dimensions in physical pixels. Preferred: the real window rect (accounts
        // for SizeToContent + UiScale.LayoutTransform). Fallback: estimate from the
        // monitor's DPI scale when the handle isn't created yet.
        var scale = PopupWindowHelper.GetScaleForPoint(new System.Drawing.Point(
            captureRegion.X + captureRegion.Width / 2,
            captureRegion.Y));

        var hwnd = new WindowInteropHelper(this).Handle;
        int barWidthPhys, barHeightPhys;
        if (hwnd != IntPtr.Zero && User32.GetWindowRect(hwnd, out var wr) && wr.Width > 0 && wr.Height > 0)
        {
            barWidthPhys = wr.Right - wr.Left;
            barHeightPhys = wr.Bottom - wr.Top;
        }
        else
        {
            // LayoutTransform scales WPF units by BOTH UiScale.Current and the monitor
            // DPI, so physical size = logical * UiScale * dpiScale.
            barWidthPhys = (int)Math.Round(BarWidth * UiScale.Current * scale.X);
            barHeightPhys = (int)Math.Round(BarHeight * UiScale.Current * scale.Y);
        }

        int gap = (int)Math.Round(14 * scale.Y);
        int edge = (int)Math.Round(4 * scale.Y);

        // Centered horizontally on the region.
        int tx = captureRegion.X + (captureRegion.Width - barWidthPhys) / 2;

        // Default: BELOW the region's bottom edge.
        int ty = captureRegion.Bottom + gap;

        // If that goes past the working area bottom, flip ABOVE the region.
        // Pills evacuate to the sides of the frame so they are not in the path to the bar.
        bool noRoomBelow = ty + barHeightPhys > workArea.Bottom - edge;
        if (noRoomBelow)
            ty = captureRegion.Y - barHeightPhys - gap;

        // If still off the top, park at the bottom of the working area without
        // overlapping the region if possible.
        bool clampedOffTop = false;
        if (ty < screenBounds.Top + edge)
        {
            clampedOffTop = true;
            ty = workArea.Bottom - barHeightPhys - (int)Math.Round(16 * scale.Y);
            if (ty < screenBounds.Top + edge)
                ty = screenBounds.Top + edge;
        }

        // Clamp horizontally within the screen.
        if (tx < screenBounds.Left + edge) tx = screenBounds.Left + edge;
        if (tx + barWidthPhys > screenBounds.Right - edge) tx = screenBounds.Right - edge - barWidthPhys;

        _parkedAboveRegion = noRoomBelow && !clampedOffTop;
        MoveBarToPhysical(tx, ty);
        // Initial placement resolves the overlay chrome before revealing the bar.
        if (_revealedAtFinalPlacement)
            NotifyOverlayChromeRelayout();

        // If handle isn't ready, SourceInitialized re-invokes this and places it then.
    }

    private void NotifyOverlayChromeRelayout()
    {
        if (OwnerWinFormsForm is not RecordingForm form || !form.IsHandleCreated || form.IsDisposed)
            return;
        try { form.RequestRecordingChromeRelayout(); }
        catch { /* overlay may be closing */ }
    }

    private void MoveBarToPhysical(int x, int y)
    {
        var hwnd = _nativeHwnd;
        if (hwnd == IntPtr.Zero)
            return;

        // Re-assert HWND_TOPMOST without changing the window's visibility.
        User32.SetWindowPos(hwnd, User32.HWND_TOPMOST, x, y, 0, 0,
            User32.SWP_NOSIZE | User32.SWP_NOACTIVATE);
    }

    /// <summary>
    /// Lifts the bar above <paramref name="obstacleScreen"/> (physical screen pixels)
    /// when they intersect — e.g. the size/settings pills parked above the region.
    /// HWND-only, so it is safe to call from the overlay thread. Respects manual
    /// placement and clamps to the monitor top. Returns true when the bar moved.
    /// </summary>
    public bool EnsureClearOf(System.Drawing.Rectangle obstacleScreen)
    {
        if (_userPositioned || _isBarDragging || obstacleScreen.IsEmpty)
            return false;

        var bounds = GetScreenBounds();
        if (bounds.IsEmpty)
            return false;

        // Treat "flush adjacent" as a collision too — sitting in the same band
        // next to the pills is the layout the user reported.
        const int liftGap = 14;
        var padded = obstacleScreen;
        padded.Inflate(liftGap, liftGap);
        if (!bounds.IntersectsWith(padded))
            return false;
        int lift = bounds.Bottom - (obstacleScreen.Top - liftGap);
        if (lift <= 0)
            return false;

        var screen = System.Windows.Forms.Screen.FromRectangle(
            _lastCaptureRegion.IsEmpty ? bounds : _lastCaptureRegion);
        int newTop = Math.Max(bounds.Top - lift, screen.Bounds.Top + 4);
        MoveBarToPhysical(bounds.Left, newTop);

        var moved = GetScreenBounds();
        return !moved.IsEmpty && !moved.IntersectsWith(obstacleScreen);
    }

    // ══════════════════════════════════════════════════════════════
    //  Drag (chrome, not buttons — those mark MouseLeftButtonDown handled)
    // ══════════════════════════════════════════════════════════════

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        if (e.Handled || _isDragInProgress || _isBarDragging)
            return;
        if (!TryGetBarDragOrigin(out _dragCursorStart, out _dragWindowStart))
            return;

        _isBarDragging = true;
        CaptureMouse();
        Cursor = CyberSnap.Helpers.CursorFactory.GetWpfGrabbingCursor(this);
        ForceCursor = true;
        e.Handled = true;
    }

    protected override void OnMouseMove(System.Windows.Input.MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (!_isBarDragging || e.LeftButton != MouseButtonState.Pressed)
            return;
        if (!User32.GetCursorPos(out var cursor))
            return;

        int dx = cursor.X - _dragCursorStart.X;
        int dy = cursor.Y - _dragCursorStart.Y;
        if (!_userPositioned &&
            Math.Abs(dx) < SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(dy) < SystemParameters.MinimumVerticalDragDistance)
            return;

        _userPositioned = true;
        _parkedAboveRegion = false;

        var hwnd = new WindowInteropHelper(this).Handle;
        int barWidth = (int)Math.Round(BarWidth * UiScale.Current);
        int barHeight = (int)Math.Round(BarHeight * UiScale.Current);
        if (hwnd != IntPtr.Zero && User32.GetWindowRect(hwnd, out var wr))
        {
            barWidth = wr.Width;
            barHeight = wr.Height;
        }

        int tx = _dragWindowStart.X + dx;
        int ty = _dragWindowStart.Y + dy;
        ClampToVirtualScreen(ref tx, ref ty, barWidth, barHeight);
        MoveBarToPhysical(tx, ty);
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (!_isBarDragging)
            return;
        EndBarDrag();
        e.Handled = true;
    }

    protected override void OnLostMouseCapture(System.Windows.Input.MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        if (_isBarDragging)
            EndBarDrag();
    }

    private void EndBarDrag()
    {
        _isBarDragging = false;
        ForceCursor = false;
        ClearValue(CursorProperty);
        if (IsMouseCaptured)
            ReleaseMouseCapture();
        AssertBarTopmost();
    }

    /// <summary>
    /// Keep the bar above the fullscreen overlay without ShowWindow flash.
    /// HWND-only so the overlay thread can call it without waiting on the WPF
    /// dispatcher — a delayed assert loses the race to tooltip Hide() restacking.
    /// </summary>
    internal void AssertBarTopmost()
    {
        if (_topmostSuspended)
            return;
        IntPtr hwnd;
        try { hwnd = new WindowInteropHelper(this).Handle; }
        catch { return; }
        if (hwnd == IntPtr.Zero)
            return;
        User32.SetWindowPos(hwnd, User32.HWND_TOPMOST, 0, 0, 0, 0,
            User32.SWP_NOSIZE | User32.SWP_NOMOVE | User32.SWP_NOACTIVATE);
    }

    /// <summary>
    /// Temporarily drops TOPMOST so owned modal dialogs (discard confirm, settings)
    /// render above the bar instead of underneath it. HWND-only, safe from any
    /// thread. Restore with <see cref="ResumeTopmost"/>. While suspended, every
    /// AssertBarTopmost is a no-op: stray re-asserts (focus, overlay keep-above)
    /// would bury the open dialog again.
    /// </summary>
    private bool _topmostSuspended;

    internal void SuspendTopmost()
    {
        _topmostSuspended = true;
        IntPtr hwnd;
        try { hwnd = new WindowInteropHelper(this).Handle; }
        catch { return; }
        if (hwnd == IntPtr.Zero)
            return;
        User32.SetWindowPos(hwnd, User32.HWND_NOTOPMOST, 0, 0, 0, 0,
            User32.SWP_NOSIZE | User32.SWP_NOMOVE | User32.SWP_NOACTIVATE);
    }

    internal void ResumeTopmost()
    {
        _topmostSuspended = false;
        AssertBarTopmost();
    }

    private bool TryGetBarDragOrigin(out System.Drawing.Point cursor, out System.Drawing.Point window)
    {
        cursor = default;
        window = default;
        if (!User32.GetCursorPos(out var pt))
            return false;

        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero || !User32.GetWindowRect(hwnd, out var wr))
            return false;

        cursor = new System.Drawing.Point(pt.X, pt.Y);
        window = new System.Drawing.Point(wr.Left, wr.Top);
        return true;
    }

    private static void ClampToVirtualScreen(ref int x, ref int y, int width, int height)
    {
        var vs = new System.Drawing.Rectangle(
            User32.GetSystemMetrics(User32.SM_XVIRTUALSCREEN),
            User32.GetSystemMetrics(User32.SM_YVIRTUALSCREEN),
            User32.GetSystemMetrics(User32.SM_CXVIRTUALSCREEN),
            User32.GetSystemMetrics(User32.SM_CYVIRTUALSCREEN));

        const int edge = 4;
        if (width < vs.Width - edge * 2)
            x = Math.Clamp(x, vs.Left + edge, vs.Right - edge - width);
        else
            x = vs.Left + edge;

        if (height < vs.Height - edge * 2)
            y = Math.Clamp(y, vs.Top + edge, vs.Bottom - edge - height);
        else
            y = vs.Top + edge;
    }

    // ══════════════════════════════════════════════════════════════
    //  Chrome / Visual Setup
    // ══════════════════════════════════════════════════════════════

    private void RefreshAccent()
    {
        _accent = _format == Models.RecordingFormat.GIF
            ? ToMediaColor(UiChrome.GifAccentColor)
            : ToMediaColor(UiChrome.AccentColor);
        _accentHover = Color.FromArgb(
            255,
            (byte)Math.Min(255, _accent.R + 28),
            (byte)Math.Min(255, _accent.G + 28),
            (byte)Math.Min(255, _accent.B + 28));
    }

    private void OnThemeModeChanged()
    {
        if (_closed || Dispatcher.HasShutdownStarted || Dispatcher.HasShutdownFinished)
            return;
        if (!Dispatcher.CheckAccess())
        {
            _ = Dispatcher.BeginInvoke(ApplyTheme);
            return;
        }
        ApplyTheme();
    }

    private void ApplyTheme()
    {
        if (_closed)
            return;
        Theme.Refresh();
        RefreshAccent();
        ConfigureShell();
        LoadIcons();
        UpdatePrimaryButtonVisual();
        UpdateStopButtonVisual();
        UpdateStatusText();
        UpdateFpsComboVisual();
        UpdateFormatBadge();
        UpdateModeChevronVisual();
        TintGrip(GripBaseAlpha);
        ApplyMiniSurface(_isMini && !_isEncoding);
        if (_isMini && _isRecording && !_isEncoding && MiniShineRing.Visibility == Visibility.Visible)
            MiniShineRing.Stroke = Theme.Brush(MiniShineStrokeColor());
    }

    private void ConfigureShell()
    {
        // Use the same opaque surface, subtle border, and soft shadow tokens as the capture dock.
        Root.Background = Theme.Brush(ToMediaColor(UiChrome.SurfaceTier1));

        // Edge ring: quiet surface border; active accents belong to controls, not the whole shell.
        EdgeRing.Background = Theme.Brush(ToMediaColor(UiChrome.SurfaceBorder));
        EdgeRing.Padding = new Thickness(1);

        // Shadow
        ShadowPlate.Background = Theme.Brush(ToMediaColor(UiChrome.SurfaceTier1));
        ShadowPlate.Effect = new System.Windows.Media.Effects.DropShadowEffect
        {
            BlurRadius = 16,
            ShadowDepth = 3,
            Opacity = Theme.IsDark ? 0.34 : 0.16,
            Direction = 270,
            Color = Colors.Black,
            RenderingBias = System.Windows.Media.Effects.RenderingBias.Quality
        };

        // A restrained accent halo mirrors the capture dock's edge treatment.
        OuterShell.Background = Theme.Brush(ToMediaColor(
            System.Drawing.Color.FromArgb(Theme.IsDark ? 18 : 12, _accent.R, _accent.G, _accent.B)));

        UpdateFormatBadge();
        UpdateDividers();
        EnsureStorageSlotWidth();
        GripBtn.Cursor = CyberSnap.Helpers.CursorFactory.GetWpfGrabCursor(this);
    }

    private void UpdateDividers()
    {
        var c = Theme.TextMuted;
        byte mid = Theme.IsDark ? (byte)72 : (byte)88;
        var brush = new LinearGradientBrush
        {
            StartPoint = new Point(0.5, 0),
            EndPoint = new Point(0.5, 1)
        };
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(0, c.R, c.G, c.B), 0));
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(mid, c.R, c.G, c.B), 0.22));
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(mid, c.R, c.G, c.B), 0.78));
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(0, c.R, c.G, c.B), 1));
        brush.Freeze();
        StorageDivider.Background = brush;
        FpsDivider.Background = brush;
    }

    private static Color ToMediaColor(System.Drawing.Color color) =>
        Color.FromArgb(color.A, color.R, color.G, color.B);

    private static System.Drawing.Color ToDrawingColor(Color color) =>
        System.Drawing.Color.FromArgb(color.A, color.R, color.G, color.B);

    private void LoadIcons()
    {
        // Primary/Stop icons are set by UpdateLayoutVisibility() (UpdatePrimaryButtonVisual /
        // UpdateStopButtonVisual), which runs right after this in the constructor.
        UpdateTrimmerButtonIcon();
        UpdateCancelButtonIcon();
    }

    private static System.Drawing.Color IconNormal =>
        System.Drawing.Color.FromArgb(200, Theme.TextPrimary.R, Theme.TextPrimary.G, Theme.TextPrimary.B);

    private void UpdateTrimmerButtonIcon()
    {
        var active = _sendToTrimmer;
        var c = active ? _accent : Theme.TextPrimary;
        var iconColor = System.Drawing.Color.FromArgb(active ? 255 : 200, c.R, c.G, c.B);
        TrimmerIcon.Source = FluentIcons.RenderWpf("scissors", iconColor, 44, active);
        // Active ring + accent wash so the ON state is unmistakable.
        TrimmerBtn.Background = active
            ? Theme.Brush(Color.FromArgb(38, _accent.R, _accent.G, _accent.B))
            : System.Windows.Media.Brushes.Transparent;
        TrimmerBtn.BorderBrush = active ? Theme.Brush(_accent) : System.Windows.Media.Brushes.Transparent;
        TrimmerBtn.BorderThickness = active ? new Thickness(1.5) : new Thickness(0);
    }

    private void UpdateCancelButtonIcon()
    {
        CancelIcon.Source = FluentIcons.RenderWpf("close", IconNormal, 32);
    }

    // ══════════════════════════════════════════════════════════════
    //  Hover Effects
    // ══════════════════════════════════════════════════════════════

    private void HookHoverEffects()
    {
        // ── Primary transport: one restrained scale-up per pointer entry ──
        PrimaryBtn.MouseEnter += (_, _) =>
        {
            if (!PrimaryBtn.IsEnabled || _primaryHoverActive) return;
            _primaryHoverActive = true;
            AnimatePrimaryScale(PrimaryHoverScale, 100);
        };
        PrimaryBtn.MouseLeave += (_, _) =>
        {
            if (!_primaryHoverActive) return;
            _primaryHoverActive = false;
            AnimatePrimaryScale(1, 90);
        };

        // ── Stop button hover: icon brightens without adding a container ──
        StopBtn.MouseEnter += (_, _) =>
        {
            if (!StopBtn.IsEnabled)
                return;
            StopBtn.Background = System.Windows.Media.Brushes.Transparent;
            StopGlyph.Background = Theme.Brush(StopRedHot);
        };
        StopBtn.MouseLeave += (_, _) =>
        {
            if (StopBtn.IsEnabled)
                SetStopEnabled(true);
        };

        // ── Trimmer button hover ──
        TrimmerBtn.MouseEnter += (_, _) =>
        {
            // Idle hover follows the chrome ink; the active trimmer state keeps
            // its accent family (see Theme.ChromeHoverInk).
            var c = _sendToTrimmer ? _accentHover : Theme.ChromeHoverInk;
            var iconColor = System.Drawing.Color.FromArgb(240, c.R, c.G, c.B);
            TrimmerIcon.Source = FluentIcons.RenderWpf("scissors", iconColor, 44, _sendToTrimmer);
            TrimmerBtn.Background = _sendToTrimmer
                ? Theme.Brush(Color.FromArgb(50, _accent.R, _accent.G, _accent.B))
                : Theme.Brush(Theme.ChromeHoverTile);
        };
        TrimmerBtn.MouseLeave += (_, _) =>
        {
            UpdateTrimmerButtonIcon(); // also restores the active ring/wash
        };

        // ── Cancel button hover ──
        CancelBtn.MouseEnter += (_, _) =>
        {
            var iconColor = System.Drawing.Color.FromArgb(255, CancelHoverColor.R, CancelHoverColor.G, CancelHoverColor.B);
            CancelIcon.Source = FluentIcons.RenderWpf("close", iconColor, 32);
            CancelBtn.Background = Theme.Brush(Color.FromArgb(40, 255, 80, 80));
        };
        CancelBtn.MouseLeave += (_, _) =>
        {
            UpdateCancelButtonIcon();
            CancelBtn.Background = System.Windows.Media.Brushes.Transparent;
        };

        // ── FPS combo hover ──
        FpsCombo.MouseEnter += (_, _) =>
        {
            if (!FpsCombo.IsEnabled)
                return;
            FpsCombo.Background = Theme.Brush(ToMediaColor(UiChrome.SurfaceHover));
            FpsComboLabel.Foreground = Theme.Brush(Theme.TextPrimary);
        };
        FpsCombo.MouseLeave += (_, _) =>
        {
            FpsCombo.Background = Theme.Brush(ToMediaColor(UiChrome.SurfacePill));
        };
    }

    // ══════════════════════════════════════════════════════════════
    //  Click Handlers
    // ══════════════════════════════════════════════════════════════

    private void HookClickHandlers()
    {
        PrimaryBtn.MouseLeftButtonDown += (_, e) =>
        {
            e.Handled = true;
            if (_isRecording)
                PauseClicked?.Invoke();
            else
                StartClicked?.Invoke();
        };
        CancelBtn.MouseLeftButtonDown += (_, e) => { e.Handled = true; if (!_isEncoding) CancelClicked?.Invoke(); };
        FpsCombo.MouseLeftButtonDown += (_, e) =>
        {
            e.Handled = true;
            if (!FpsCombo.IsEnabled)
                return;
            // Toggle when already open; otherwise defer past the MouseUp of this
            // same click — a ContextMenu opened synchronously inside MouseDown is
            // dismissed by the ensuing MouseUp before anything can be picked.
            if (_fpsMenu?.IsOpen == true)
            {
                _fpsMenu.IsOpen = false;
                return;
            }
            Dispatcher.BeginInvoke(new Action(ShowFpsMenu), DispatcherPriority.Input);
        };

        TrimmerBtn.MouseLeftButtonDown += (_, e) =>
        {
            e.Handled = true;
            _sendToTrimmer = !_sendToTrimmer;
            SendToTrimmerChanged?.Invoke(_sendToTrimmer);
            UpdateTrimmerButtonIcon(); // updates icon + ring + wash in one place
            UpdateTrimmerTooltip();
        };

        // Real focus loss still dismisses the manually-kept FPS menu, but not the
        // spurious deactivation fired ~200ms after opening (activation moving to
        // the menu popup itself in this ShowActivated=False environment).
        Deactivated += (_, _) =>
        {
            if (_fpsMenu?.IsOpen == true
                && (DateTime.UtcNow - _fpsMenuOpenedAt).TotalMilliseconds > 500)
                _fpsMenu.IsOpen = false;
        };
    }

    // ══════════════════════════════════════════════════════════════
    //  Layout State
    // ══════════════════════════════════════════════════════════════

    private void UpdateLayoutVisibility()
    {
        // All buttons stay visible between ready and recording (sizes are fixed) — only
        // their enabled state, icon and label change. This keeps the button group at a
        // constant width so nothing shifts when starting/pausing.
        if (_isEncoding)
        {
            SetPrimaryEnabled(false);
            SetStopEnabled(false);
            SetFpsEnabled(false);
            TrimmerBtn.IsEnabled = false;
            CancelBtn.IsEnabled = false;
        }
        else if (!_isRecording)
        {
            // Ready phase: Record enabled + FPS + Trimmer + Cancel (Stop disabled).
            // Mini mode is allowed here so recording can start already compact.
            SetPrimaryEnabled(true);
            SetStopEnabled(false);
            SetFpsEnabled(true);
            TrimmerBtn.IsEnabled = true;
            CancelBtn.IsEnabled = true;
        }
        else
        {
            // Recording phase: Pause/Resume enabled (MP4 only) + Stop + Trimmer + Cancel.
            // FPS stays in the layout (disabled) so Stop/Trimmer/Cancel do not shift.
            SetPrimaryEnabled(_supportsPause);
            SetStopEnabled(true);
            SetFpsEnabled(false);
            TrimmerBtn.IsEnabled = true;
            CancelBtn.IsEnabled = true;
        }

        UpdatePrimaryButtonVisual();
        UpdateStopButtonVisual();
        UpdateStatusText();
        UpdateFpsComboVisual();
        UpdateFormatBadge();
        UpdateTooltips();
        ApplyModeChrome();
    }

    // ── Primary button: Record ⇄ Pause ⇄ Resume, icon-only with a stable hit target ──

    private void UpdatePrimaryButtonVisual()
    {
        bool mini = _isMini && !_isEncoding;
        bool ready = !_isRecording && !_isEncoding;
        string iconId = _isPaused ? "play" : "pause";

        PrimaryBtn.Background = System.Windows.Media.Brushes.Transparent;
        PrimaryBtn.Cursor = _isEncoding ? System.Windows.Input.Cursors.Arrow : System.Windows.Input.Cursors.Hand;

        var neutral = Theme.TextPrimary;
        RecordGlyph.Fill = Theme.Brush(StopRed);
        RecordGlyph.Visibility = ready ? Visibility.Visible : Visibility.Collapsed;
        PrimaryIcon.Visibility = ready ? Visibility.Collapsed : Visibility.Visible;
        if (!ready)
            UpdatePrimaryIcon(neutral, iconId);
        ApplyPrimaryIconLayout(mini);
        UpdatePrimaryTooltip();
    }

    private void UpdatePrimaryIcon(Color color, string iconId)
    {
        PrimaryIcon.Source = FluentIcons.RenderWpf(iconId, ToDrawingColor(color), 40);
    }

    private void SetPrimaryEnabled(bool enabled)
    {
        PrimaryBtn.IsEnabled = enabled;
        PrimaryBtn.Opacity = enabled ? 1.0 : 0.45;
    }

    // ── Stop button: neutral while unavailable, red throughout an active recording ──

    private void UpdateStopButtonVisual()
    {
        bool enabled = _isRecording && !_isEncoding;
        SetStopEnabled(enabled);
    }

    private void SetStopEnabled(bool enabled)
    {
        StopBtn.IsEnabled = enabled;
        StopBtn.Opacity = enabled ? 1.0 : 0.62;
        StopBtn.Background = System.Windows.Media.Brushes.Transparent;
        StopGlyph.Background = enabled
            ? Theme.Brush(StopRed)
            : Theme.Brush(Theme.TextMuted);
    }

    private void UpdateFpsComboVisual()
    {
        FpsComboLabel.Text = $"{_fps} FPS";
        FpsComboLabel.Foreground = Theme.Brush(Theme.TextPrimary);
        FpsCombo.Background = Theme.Brush(ToMediaColor(UiChrome.SurfacePill));
        FpsCombo.BorderBrush = Theme.Brush(ToMediaColor(UiChrome.SurfaceBorderSubtle));
        FpsCombo.BorderThickness = new Thickness(1);
        FpsChevron.Fill = Theme.Brush(_accent);
    }

    private void SetFpsEnabled(bool enabled)
    {
        FpsCombo.IsEnabled = enabled;
        FpsCombo.Opacity = enabled ? 1.0 : 0.45;
        FpsCombo.Cursor = enabled
            ? System.Windows.Input.Cursors.Hand
            : System.Windows.Input.Cursors.Arrow;
        FpsCombo.Visibility = Visibility.Visible;
    }

    private void UpdateFormatBadge()
    {
        FormatBadgeText.Text = FormatLabel();

        Color fill;
        Color border;
        Color text;

        if (_isEncoding)
        {
            text = _accent;
            fill = Color.FromArgb(70, _accent.R, _accent.G, _accent.B);
            border = Color.FromArgb(150, _accent.R, _accent.G, _accent.B);
        }
        else if (!_isRecording)
        {
            text = _accent;
            fill = Color.FromArgb(40, _accent.R, _accent.G, _accent.B);
            border = Color.FromArgb(90, _accent.R, _accent.G, _accent.B);
        }
        else if (_isPaused)
        {
            var muted = Theme.TextMuted;
            text = muted;
            fill = Color.FromArgb(36, muted.R, muted.G, muted.B);
            border = Color.FromArgb(80, muted.R, muted.G, muted.B);
        }
        else
        {
            double pulse = UI.Motion.Disabled ? 1 : Math.Sin(Environment.TickCount / 250.0);
            float pa = (float)((pulse + 1.0) / 2.0);
            text = _accent;
            fill = Color.FromArgb((byte)(70 + 55 * pa), _accent.R, _accent.G, _accent.B);
            border = Color.FromArgb((byte)(120 + 80 * pa), _accent.R, _accent.G, _accent.B);
        }

        FormatBadgeText.Foreground = Theme.Brush(text);
        FormatBadge.Background = Theme.Brush(fill);
        FormatBadge.BorderBrush = Theme.Brush(border);
        FormatBadge.BorderThickness = new Thickness(1);
        UpdateFormatBadgeTooltip();
    }

    private string? _lastBadgeTipKey;

    private void UpdateFormatBadgeTooltip()
    {
        string stateKey;
        string stateText;
        if (_isEncoding)
        {
            stateKey = _format == Models.RecordingFormat.GIF ? "enc-gif" : "enc";
            stateText = LocalizationService.Translate(
                _format == Models.RecordingFormat.GIF ? "Encoding GIF..." : "Saving...");
        }
        else if (!_isRecording)
        {
            stateKey = "ready";
            stateText = LocalizationService.Translate("Recording ready");
        }
        else if (_isPaused)
        {
            stateKey = "paused";
            stateText = LocalizationService.Translate("Recording paused");
        }
        else
        {
            stateKey = "active";
            stateText = LocalizationService.Translate("Recording active");
        }

        if (stateKey == _lastBadgeTipKey)
            return;
        _lastBadgeTipKey = stateKey;
        FormatBadge.ToolTip = $"{FormatLabel()} · {stateText}";
    }

    private void UpdateStatusText()
    {
        if (_isEncoding)
        {
            StatusText.Text = _format == Models.RecordingFormat.GIF
                ? LocalizationService.Translate("Encoding GIF...")
                : LocalizationService.Translate("Saving...");
            StatusText.Foreground = Theme.Brush(Theme.TextMuted);
            StatusText.FontWeight = FontWeights.Normal;
            StatusText.FontSize = 13;
        }
        else
        {
            StatusText.Text = $"{(int)_elapsed.TotalMinutes:D2}:{_elapsed.Seconds:D2}";
            StatusText.Foreground = Theme.Brush(_isRecording ? Theme.TextPrimary : Theme.TextMuted);
            StatusText.FontWeight = FontWeights.Bold;
            StatusText.FontSize = _isMini ? 15 : 18;
        }
    }

    private void RefreshStorageMeter()
    {
        EnsureStorageSlotWidth();
        long used = TryReadOutputLength();
        if (used < 0)
            used = _lastUsedBytes >= 0 ? _lastUsedBytes : 0;

        long free = -1;
        try
        {
            if (_outputDrive is { IsReady: true })
                free = _outputDrive.AvailableFreeSpace;
        }
        catch
        {
            free = _lastFreeBytes;
        }

        // Free space jitters by kilobytes; snap so the label does not flicker.
        long freeCmp = free < 0 ? -1 : free & ~((1L << 20) - 1);
        if (used == _lastUsedBytes && freeCmp == _lastFreeBytes)
            return;
        _lastUsedBytes = used;
        _lastFreeBytes = freeCmp;

        long freeDisplay = freeCmp < 0 ? -1 : freeCmp;
        long usedDisplay = Math.Max(0, used);
        StorageText.Text = freeDisplay >= 0
            ? $"{FormatBytes(usedDisplay)} · {FormatBytes(freeDisplay)}"
            : FormatBytes(usedDisplay);

        bool lowDisk = freeDisplay >= 0 && freeDisplay < LowDiskWarnBytes;
        StorageText.Foreground = Theme.Brush(lowDisk ? StopRed : Theme.TextMuted);
        StorageText.Opacity = 1.0;
    }

    /// <summary>
    /// Size of a file another process is writing. FileShare.ReadWrite + handle Length
    /// tracks the writer's EOF; FileInfo.Length can lag on an open ffmpeg output.
    /// </summary>
    private long TryReadOutputLength()
    {
        if (_outputPath.Length == 0)
            return 0;
        try
        {
            using var fs = new FileStream(
                _outputPath,
                FileMode.Open,
                FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete);
            return fs.Length;
        }
        catch (FileNotFoundException)
        {
            return 0;
        }
        catch (DirectoryNotFoundException)
        {
            return 0;
        }
        catch
        {
            try
            {
                return new FileInfo(_outputPath).Length;
            }
            catch
            {
                return -1;
            }
        }
    }

    private static DriveInfo? TryGetDrive(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return null;
        try
        {
            var root = System.IO.Path.GetPathRoot(System.IO.Path.GetFullPath(path));
            return string.IsNullOrEmpty(root) ? null : new DriveInfo(root);
        }
        catch
        {
            return null;
        }
    }

    private void EnsureStorageSlotWidth()
    {
        if (StorageText.MinWidth > 1)
            return;

        double dpi = 1;
        try { dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip; }
        catch { /* visual not connected yet */ }

        var ft = new FormattedText(
            "999.9 GB · 999.9 GB",
            CultureInfo.CurrentCulture,
            System.Windows.FlowDirection.LeftToRight,
            new Typeface(StorageText.FontFamily, StorageText.FontStyle, FontWeights.SemiBold, StorageText.FontStretch),
            12,
            Theme.Brush(Theme.TextMuted),
            dpi);
        StorageText.MinWidth = Math.Ceiling(ft.Width) + 4;
        StorageText.TextAlignment = TextAlignment.Right;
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

    // ══════════════════════════════════════════════════════════════
    //  Primary transport micro-interactions
    // ══════════════════════════════════════════════════════════════

    private void PlayReadyPulse(bool miniPresentation)
    {
        if (_isRecording || _isEncoding)
            return;

        if (miniPresentation)
        {
            if (_miniReadyPulsePlayed) return;
            _miniReadyPulsePlayed = true;
        }
        else
        {
            if (_fullReadyPulsePlayed) return;
            _fullReadyPulsePlayed = true;
        }

        if (UI.Motion.Disabled)
            return;

        _primaryHoverActive = false;
        StopPrimaryScaleAnimation(reset: true);
        var pulse = new DoubleAnimationUsingKeyFrames
        {
            Duration = TimeSpan.FromMilliseconds(ReadyPulseDurationMs),
            FillBehavior = FillBehavior.Stop
        };
        AddPulseFrame(pulse, 1.0, 0);
        AddPulseFrame(pulse, PrimaryHoverScale, 130);
        AddPulseFrame(pulse, 1.0, 260);
        AddPulseFrame(pulse, PrimaryHoverScale, 390);
        AddPulseFrame(pulse, 1.0, ReadyPulseDurationMs);
        pulse.Completed += (_, _) =>
        {
            PrimaryScale.ScaleX = _primaryHoverActive ? PrimaryHoverScale : 1;
            PrimaryScale.ScaleY = _primaryHoverActive ? PrimaryHoverScale : 1;
        };
        PrimaryScale.BeginAnimation(ScaleTransform.ScaleXProperty, pulse);
        PrimaryScale.BeginAnimation(ScaleTransform.ScaleYProperty, pulse.Clone());
    }

    private static void AddPulseFrame(DoubleAnimationUsingKeyFrames animation, double value, int milliseconds)
    {
        animation.KeyFrames.Add(new EasingDoubleKeyFrame
        {
            Value = value,
            KeyTime = KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(milliseconds)),
            EasingFunction = Motion.Ease(Motion.SmoothInOut)
        });
    }

    private void AnimatePrimaryScale(double target, int milliseconds)
    {
        double fromX = PrimaryScale.ScaleX;
        double fromY = PrimaryScale.ScaleY;
        PrimaryScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
        PrimaryScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
        if (UI.Motion.Disabled)
        {
            PrimaryScale.ScaleX = 1;
            PrimaryScale.ScaleY = 1;
            return;
        }

        PrimaryScale.ScaleX = fromX;
        PrimaryScale.ScaleY = fromY;
        var x = Motion.FromTo(fromX, target, milliseconds, Motion.SoftOut);
        var y = Motion.FromTo(fromY, target, milliseconds, Motion.SoftOut);
        x.FillBehavior = FillBehavior.Stop;
        y.FillBehavior = FillBehavior.Stop;
        x.Completed += (_, _) => PrimaryScale.ScaleX = target;
        y.Completed += (_, _) => PrimaryScale.ScaleY = target;
        PrimaryScale.BeginAnimation(ScaleTransform.ScaleXProperty, x);
        PrimaryScale.BeginAnimation(ScaleTransform.ScaleYProperty, y);
    }

    private void StopPrimaryScaleAnimation(bool reset)
    {
        PrimaryScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
        PrimaryScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
        _primaryHoverActive = false;
        if (!reset) return;
        PrimaryScale.ScaleX = 1;
        PrimaryScale.ScaleY = 1;
    }

    // ══════════════════════════════════════════════════════════════
    //  FPS Menu
    // ══════════════════════════════════════════════════════════════

    private void ShowFpsMenu()
    {
        if (_isRecording || _isEncoding) return;

        // Toggle when already open.
        if (_fpsMenu?.IsOpen == true)
        {
            _fpsMenu.IsOpen = false;
            return;
        }
        if (_fpsMenu != null)
            _fpsMenu.IsOpen = false;

        _fpsMenu = new ContextMenu
        {
            Background = Theme.Brush(Theme.BgCard),
            BorderBrush = Theme.Brush(Theme.BorderSubtle),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(4),
            HasDropShadow = true,
            PlacementTarget = FpsCombo,
            Placement = TryGetPopupPlacement(out var menuPlacement)
                ? menuPlacement
                : System.Windows.Controls.Primitives.PlacementMode.Bottom,
            // Manual lifetime: this bar is ShowActivated=False under a fullscreen
            // overlay, so the menu cannot rely on activation/capture survival —
            // the leave → deactivated dance auto-dismisses it mid-pick.
            StaysOpen = true,
        };
        // Tooltip off while open so it never paints over the options; restored
        // on close together with the overlay keyboard handoff.
        _fpsComboTipBackup = FpsCombo.ToolTip;
        FpsCombo.ToolTip = null;
        ToolTipService.SetIsEnabled(FpsCombo, false);
        _fpsMenu.Closed += (_, _) =>
        {
            ToolTipService.SetIsEnabled(FpsCombo, true);
            FpsCombo.ToolTip = _fpsComboTipBackup;
            // Hand keyboard (Space/Enter) back to the overlay now the menu is gone.
            if (OwnerWinFormsForm is RecordingForm form && !form.IsDisposed)
                form.ReclaimTransportHotkeys();
        };
        // The bar lives TOPMOST under a fullscreen overlay; a plain popup is born
        // below them in z-order and gets buried alive. Pin it topmost (no-activate
        // so focus behavior stays untouched).
        _fpsMenu.Opened += (_, _) => Dispatcher.BeginInvoke(() =>
        {
            try
            {
                if (_fpsMenu?.ItemContainerGenerator.ContainerFromIndex(0) is System.Windows.Media.Visual v
                    && PresentationSource.FromVisual(v) is HwndSource hs
                    && hs.Handle != IntPtr.Zero)
                {
                    User32.SetWindowPos(hs.Handle, User32.HWND_TOPMOST, 0, 0, 0, 0,
                        User32.SWP_NOSIZE | User32.SWP_NOMOVE | User32.SWP_NOACTIVATE | User32.SWP_SHOWWINDOW);
                }
            }
            catch { }
        }, DispatcherPriority.Loaded);
        _fpsMenuOpenedAt = DateTime.UtcNow;

        foreach (var option in GetFpsOptions(_format))
        {
            var item = new MenuItem
            {
                Header = $"{option} FPS",
                Foreground = Theme.Brush(Theme.TextPrimary),
                Background = System.Windows.Media.Brushes.Transparent,
                IsCheckable = false,
                IsChecked = _fps == option,
                FontSize = 12,
                FontWeight = _fps == option ? FontWeights.Bold : FontWeights.Normal,
                Padding = new Thickness(12, 6, 12, 6),
                MinWidth = 80,
            };

            int captured = option;
            item.Click += (_, _) =>
            {
                if (_fpsMenu != null)
                    _fpsMenu.IsOpen = false;
                ApplyFps(captured);
            };
            _fpsMenu.Items.Add(item);
        }

        _fpsMenu.IsOpen = true;
    }

    private void ApplyFps(int fps)
    {
        fps = NormalizeFps(_format, fps);
        if (_fps == fps) return;
        _fps = fps;
        FpsChanged?.Invoke(fps);
        UpdateFpsComboVisual();
    }

    /// <summary>
    /// GIF: 15 (default) / 30. Video: 15 / 24 / 30 / 60 (default 30).
    /// </summary>
    private static int[] GetFpsOptions(Models.RecordingFormat format) =>
        format == Models.RecordingFormat.GIF
            ? [15, 30]
            : [15, 24, 30, 60];

    private static int NormalizeFps(Models.RecordingFormat format, int fps)
    {
        var options = GetFpsOptions(format);
        if (Array.IndexOf(options, fps) >= 0)
            return fps;
        return format == Models.RecordingFormat.GIF ? 15 : 30;
    }

    // ══════════════════════════════════════════════════════════════
    //  Tooltips
    // ══════════════════════════════════════════════════════════════

    /// <summary>
    /// The bar itself is excluded from captures (WDA_EXCLUDEFROMCAPTURE), but WPF
    /// tooltips are separate windows without that exclusion: if they unfold over the
    /// capture region they get recorded, shadows included. Every tooltip owner gets
    /// this guard, which steers tips away from the region or suppresses them when
    /// the bar overlaps it (no safe side exists then).
    /// </summary>
    private void HookTooltipGuards()
    {
        FrameworkElement[] owners =
        [
            PrimaryBtn, StopBtn, FpsCombo, TrimmerBtn, CancelBtn,
            FormatBadge, StorageText, GripBtn, ModeBtn,
        ];
        foreach (var owner in owners)
            owner.ToolTipOpening += GuardedTooltip_Opening;
    }

    private void GuardedTooltip_Opening(object sender, ToolTipEventArgs e)
    {
        if (sender is not FrameworkElement element)
            return;

        if (!TryGetPopupPlacement(out var placement))
        {
            e.Handled = true;
            return;
        }

        ToolTipService.SetPlacement(element, placement);
        ToolTipService.SetPlacementTarget(element, element);
        ToolTipService.SetHorizontalOffset(element, 0);
        ToolTipService.SetVerticalOffset(element, placement == System.Windows.Controls.Primitives.PlacementMode.Top ? -6 : 6);
    }

    /// <returns>
    /// False when the bar overlaps the capture region (tooltips must not open);
    /// otherwise the side away from the region. Falls back to Bottom when the
    /// geometry cannot be determined.
    /// </returns>
    private bool TryGetPopupPlacement(out System.Windows.Controls.Primitives.PlacementMode placement)
    {
        placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;

        if (_lastCaptureRegion.IsEmpty)
            return true;

        Point topLeft, bottomRight;
        try
        {
            topLeft = PointToScreen(new Point(0, 0));
            bottomRight = PointToScreen(new Point(ActualWidth, ActualHeight));
        }
        catch
        {
            return true;
        }

        // PointToScreen reports physical pixels, same space as the capture region.
        if (bottomRight.Y <= _lastCaptureRegion.Top)
        {
            placement = System.Windows.Controls.Primitives.PlacementMode.Top;
            return true;
        }

        if (topLeft.Y >= _lastCaptureRegion.Bottom)
            return true;

        return false;
    }

    /// <summary>Re-reads the catalog strings after an interface language change.</summary>
    public void RefreshLocalization()
    {
        UpdateTooltips();
        UpdateStatusText();
    }

    private void UpdateTooltips()
    {
        // FPS combo
        FpsCombo.ToolTip = string.Format(
            LocalizationService.Translate("Recording fps tooltip"), _fps);

        UpdatePrimaryTooltip();

        // Stop
        StopBtn.ToolTip = LocalizationService.Translate("Recording stop tooltip");
        ToolTipService.SetShowOnDisabled(StopBtn, true);

        StorageText.ToolTip = LocalizationService.Translate("Recording storage tooltip");
        _lastBadgeTipKey = null;
        UpdateFormatBadgeTooltip();

        // Trimmer
        UpdateTrimmerTooltip();

        // Cancel
        CancelBtn.ToolTip = LocalizationService.Translate(
            _isRecording ? "Recording discard tooltip" : "Recording cancel tooltip");

        UpdateMiniTooltips();
    }

    private void UpdatePrimaryTooltip()
    {
        string key;
        if (_isEncoding)
            key = _format == Models.RecordingFormat.GIF ? "Encoding GIF..." : "Saving...";
        else if (!_isRecording)
            key = "Recording start tooltip";
        else if (!_supportsPause)
            key = "Recording gif no pause tooltip";
        else if (_isPaused)
            key = "Recording resume tooltip";
        else
            key = "Recording pause tooltip";

        var text = LocalizationService.Translate(key);
        ToolTipService.SetToolTip(PrimaryBtn, null);
        ToolTipService.SetToolTip(PrimaryBtn, text);
    }

    private void UpdateTrimmerTooltip()
    {
        var tip = LocalizationService.Translate(_sendToTrimmer
            ? "Send to Trimmer is on"
            : "Send to Trimmer is off");
        tip += "\n" + LocalizationService.Translate(
            _format == Models.RecordingFormat.GIF
                ? "Open this GIF in the Trimmer when recording finishes"
                : "Open this video in the Trimmer when recording finishes");
        TrimmerBtn.ToolTip = tip;
    }

    // ══════════════════════════════════════════════════════════════
    //  Helpers
    // ══════════════════════════════════════════════════════════════

    private string FormatLabel() => _format switch
    {
        Models.RecordingFormat.MP4 => "MP4",
        _ => "GIF"
    };

    // Realize and measure the transparent window on the WPF dispatcher while the
    // WinForms overlay continues processing the selection drag.
    internal static DispatcherOperation<RecordingControlBarWindow> PrepareAsync(
        System.Drawing.Rectangle anchor,
        Models.RecordingFormat format,
        int fps,
        bool sendToTrimmer,
        System.Windows.Forms.Form owner,
        string outputPath)
    {
        var dispatcher = System.Windows.Application.Current?.Dispatcher ?? Dispatcher.CurrentDispatcher;
        return dispatcher.InvokeAsync(() =>
        {
            var bar = new RecordingControlBarWindow(anchor, format, fps, sendToTrimmer, outputPath)
            {
                OwnerWinFormsForm = owner
            };
            try
            {
                bar.Show();
                return bar;
            }
            catch
            {
                bar.CloseSafely();
                throw;
            }
        });
    }

    internal void ShowForSelection(System.Drawing.Rectangle region)
    {
        if (!Dispatcher.CheckAccess()) { Dispatcher.BeginInvoke(() => ShowForSelection(region)); return; }
        if (_closed) return;
        _lastCaptureRegion = region;
        _awaitingSelection = false;
        QueueMeasuredPlacement();
    }

    /// <summary>Closes the bar on its owning dispatcher.</summary>
    public void CloseSafely()
    {
        if (!Dispatcher.CheckAccess()) { Dispatcher.BeginInvoke(CloseSafely); return; }
        if (!_closed) Close();
    }

    protected override void OnClosed(EventArgs e)
    {
        _closed = true;
        Theme.ModeChanged -= OnThemeModeChanged;
        StopPrimaryScaleAnimation(reset: true);
        TeardownMini();
        _pulseTimer.Stop();
        _storageTimer.Stop();
        CaptureWindowExclusion.Unregister(_nativeHwnd);
        _nativeHwnd = IntPtr.Zero;
        base.OnClosed(e);
    }
}
