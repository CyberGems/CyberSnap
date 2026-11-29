using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using CyberSnap.Helpers;
using CyberSnap.Models;
using CyberSnap.Native;
using CyberSnap.Services;
using CyberSnap.UI;

namespace CyberSnap.Capture;

/// <summary>
/// Two-phase scrolling capture:
/// 1. User selects a region on a fullscreen overlay.
/// 2. Overlay hides and a floating control bar appears. User clicks Start,
///    then scrolls the content. Automatic mode captures useful stable scroll deltas;
///    manual mode captures only when the user presses the frame button.
///    User clicks Stop (or presses Escape) when done.
/// 3. Captured frames are stitched into a single tall image via overlap detection.
/// </summary>
public sealed partial class ScrollingCaptureForm : Form
{
    public event Action<Bitmap>? CaptureCompleted;
    public event Action? CaptureCancelled;
    public event Action<string>? CaptureFailed;
    public event Action<ScrollingCaptureMode>? CaptureModeChanged;

    private enum State { Selecting, Capturing, Stitching, Done }

    private static Color ScrollingAccent => Color.FromArgb(
        Theme.Accent.A,
        Theme.Accent.R,
        Theme.Accent.G,
        Theme.Accent.B);

    private Bitmap? _screenshot;
    private readonly Rectangle _virtualBounds;
    private readonly bool _showCursor;
    private ScrollingCaptureMode _captureMode;
    private readonly Rectangle? _preSelectedRegion;
    private State _state = State.Selecting;

    // Selection
    private bool _isDragging;
    private Point _dragStart;
    private Point _selectionCursor;
    private Rectangle _selection;
    /// <summary>Monitor that owns the current selection, in overlay client coords.</summary>
    private Rectangle _selectionMonitorClientBounds;

    // Center move badge (same look as the capture flow): interior drag already moves
    // the selection — the badge is purely a visual affordance.
    private bool _moveBadgeVisible;
    private bool _moveBadgeHovered;

    // Handle resize/move during ready phase (after drag-release, before START)
    private int _handleDragIndex = -1; // -1=none, 4=top, 5=left, 6=right, 7=bottom, 8=move
    private bool _isHandleDragging;
    private Point _handleDragOrigin;
    private Rectangle _handleDragStartRect;
    private static readonly int HandleSize = 10;

    // Capture
    private Rectangle _screenRegion;
    private const int CaptureIntervalMs = 100;
    private const int MatchStripHeight = 48;
    private const int MinimumAutoNewContentPixels = 24;
    private const double DuplicateThreshold = 0.985;
    private int _initialCaptureFailures;
    private string? _initialCaptureFailureMessage;
    private Bitmap? _pendingAutoFrame;
    private Bitmap? _stitchedResult;
    private Bitmap? _previousCapturedFrame;
    private int _frameCount;
    private int _consecutiveDuplicates;
    private DateTime _lastAcceptedFrameTime;
    private int _captureWorkInProgress;
    private int _stopRequested;
    private int _cancelRequested;
    private int _finishScheduled;
    private static readonly TimeSpan AutoscrollNoProgressTimeout = TimeSpan.FromSeconds(1.5);
    private static readonly TimeSpan ManualScrollNoProgressTimeout = TimeSpan.FromMinutes(2);
    private enum FrameCaptureResult { Accepted, Pending, Duplicate, Rejected, Failed }

    // Control bar
    private CaptureControlBar? _controlBar;
    private System.Windows.Forms.Timer? _captureTimer;
    private CaptureEscapeKeyHook? _escapeHook;

    // Magnifier
    private readonly bool _showMagnifier;
    private readonly CaptureMagnifierHelper? _magHelper;
    private LiveSelectionAdornerForm? _selectionAdorner;
    private BannerLayeredForm? _hintBanner;

    // Cached GDI objects for selection overlay
    private readonly Font _readoutFont = UiChrome.ChromeFont(9f, FontStyle.Bold);

    public ScrollingCaptureForm(Bitmap? screenshot, Rectangle virtualBounds, bool showCursor = false,
                                bool showMagnifier = false,
                                ScrollingCaptureMode captureMode = ScrollingCaptureMode.Automatic,
                                Rectangle? preSelectedRegion = null)
    {
        CyberSnap.UI.Theme.Refresh();
        _screenshot = screenshot;
        _virtualBounds = virtualBounds;
        _showCursor = showCursor;
        _captureMode = Enum.IsDefined(captureMode) ? captureMode : ScrollingCaptureMode.Automatic;
        _showMagnifier = showMagnifier;
        _preSelectedRegion = preSelectedRegion;
        if (_showMagnifier && screenshot is not null)
        {
            _magHelper = new CaptureMagnifierHelper();
            _magHelper.CachePixelData(screenshot);
        }

        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        Bounds = new Rectangle(virtualBounds.X, virtualBounds.Y, virtualBounds.Width, virtualBounds.Height);
        Cursor = CursorFactory.PrecisionCursor;
        BackColor = UiChrome.SurfaceWindowBackground;
        if (screenshot is null)
        {
            Opacity = 0.01;
            _selectionAdorner = new LiveSelectionAdornerForm(
                _virtualBounds,
                "Drag to select scrolling area",
                ScrollingAccent,
                UiChrome.AccentColor);
        }
        KeyPreview = true;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.Opaque, true);
    }

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= 0x80; // WS_EX_TOOLWINDOW
            return cp;
        }
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        CaptureWindowExclusion.Apply(this);
        RegisterCaptureOverlayExclusion();
        User32.SetWindowPos(Handle, User32.HWND_TOPMOST, 0, 0, 0, 0,
            User32.SWP_NOMOVE | User32.SWP_NOSIZE | User32.SWP_SHOWWINDOW);
        User32.SetForegroundWindow(Handle);
        Activate();
        Focus();
        _escapeHook = CaptureEscapeKeyHook.Install(this, HandleEscape);

        if (_preSelectedRegion.HasValue)
        {
            _selection = _preSelectedRegion.Value;
            CaptureSelectionMonitorAt(new Point(
                _selection.X + Math.Max(0, _selection.Width) / 2,
                _selection.Y + Math.Max(0, _selection.Height) / 2));
            _selection = ClampRectToSelectionMonitor(_selection);
            ShowControlBar();
        }
        else if (_screenshot is not null)
        {
            var scrollLabel = LocalizationService.Translate("Scrolling capture") + ": ";
            var scrollAction = LocalizationService.Translate("Drag to select scrolling area")
                + " · " + LocalizationService.Translate("Right-click or Esc to cancel");
            _hintBanner = new BannerLayeredForm(
                new BannerSegment[]
                {
                    new(scrollLabel, StandaloneToolBanner.LabelColor),
                    new(scrollAction, null), // theme accent
                },
                Screen.FromPoint(Cursor.Position).WorkingArea,
                persistent: true,
                iconId: "scrollCapture");
            _hintBanner.ShowFor(this);
        }
        else
        {
            _selectionAdorner?.Show(this);
        }
    }

    // â”€â”€â”€ Input â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        // Never let an external close dispose bitmaps that a background capture or final
        // stitching pass still owns. Convert it into the normal cancellation handshake.
        if (_state != State.Done && Volatile.Read(ref _captureWorkInProgress) != 0)
        {
            e.Cancel = true;
            Cancel();
            return;
        }

        base.OnFormClosing(e);
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if ((keyData & Keys.KeyCode) == Keys.Escape)
        {
            HandleEscape();
            return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Escape)
        {
            e.Handled = true;
            e.SuppressKeyPress = true;
            HandleEscape();
            return;
        }

        base.OnKeyDown(e);
    }

    private void ShowEmptyAreaContextMenu(Point clickLocation)
    {
        if (!Services.SettingsService.LoadStatic()?.ConfirmBeforeExit ?? true)
        {
            Cancel();
            return;
        }

        var menu = WindowsMenuRenderer.Create(showImages: true, minWidth: 220);
        menu.Font = UiChrome.ChromeFont(11.0f);

        // Same order as the mp4/gif menu: Continue first, destructive Cancel last.
        var continueItem = WindowsMenuRenderer.Item(
            LocalizationService.Translate("Continue"), iconId: "undo", iconSize: 24);
        continueItem.Click += (_, _) => menu.Close();
        menu.Items.Add(continueItem);

        menu.Items.Add(new ToolStripSeparator());

        var cancelItem = WindowsMenuRenderer.Item(
            LocalizationService.Translate("Cancel scroll capture"), iconId: "signOutLeave", danger: true, dangerIconOnly: true, iconSize: 24);
        cancelItem.Click += (_, _) => Cancel();
        menu.Items.Add(cancelItem);

        WindowsMenuRenderer.NormalizeItemWidths(menu, 220, itemHeight: 46);
        menu.Show(PointToScreen(clickLocation));
    }

    private void HandleEscape()
    {
        if (_state == State.Capturing && _frameCount > 1)
            StopCapturing();
        else
            Cancel();
    }

    /// <summary>Keeps the control bar above the overlay: clicking the main form
    /// activates it and can bury the bar in TopMost z-order (bar "disappears").</summary>
    private void AssertControlBarTopmost()
    {
        if (_controlBar is null || _controlBar.IsDisposed || !_controlBar.IsHandleCreated)
            return;
        Native.User32.SetWindowPos(_controlBar.Handle, Native.User32.HWND_TOPMOST,
            0, 0, 0, 0, Native.User32.SWP_NOMOVE | Native.User32.SWP_NOSIZE | Native.User32.SWP_SHOWWINDOW);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (_controlBar is not null)
            AssertControlBarTopmost();
        if (e.Button == MouseButtons.Right)
        {
            if (_state == State.Capturing && _frameCount > 1)
                StopCapturing();
            else if (_state == State.Capturing)
                ShowEmptyAreaContextMenu(e.Location);
            else
                ShowEmptyAreaContextMenu(e.Location);
            return;
        }

        // Handle resize/move during ready phase (bar visible, before START)
        if (_controlBar is not null && _state == State.Selecting && e.Button == MouseButtons.Left)
        {
            int hit = HitTestHandle(e.Location);
            if (hit >= 0)
            {
                _handleDragIndex = hit;
                _isHandleDragging = true;
                _handleDragOrigin = e.Location;
                _handleDragStartRect = _selection;
                EnsureSelectionMonitorFromRect(_selection);
                return;
            }
            if (_selection.Contains(e.Location))
            {
                _handleDragIndex = 8; // move
                _isHandleDragging = true;
                _handleDragOrigin = e.Location;
                _handleDragStartRect = _selection;
                EnsureSelectionMonitorFromRect(_selection);
                return;
            }
            return;
        }

        // Initial selection drag
        if (_state == State.Selecting && e.Button == MouseButtons.Left)
        {
            DismissHintBanner();
            _isDragging = true;
            CaptureSelectionMonitorAt(e.Location);
            _dragStart = ClampPointToSelectionMonitor(e.Location);
            _selectionCursor = _dragStart;
            _selection = Rectangle.Empty;
            Invalidate(); // start selection dim; banner fades via its own region/timer
            UpdateLiveSelectionAdorner();
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        // Handle resize/move during ready phase
        if (_isHandleDragging && _controlBar is not null)
        {
            if (_handleDragIndex == 8)
                Cursor = CursorFactory.GetGrabbingCursor(DeviceDpi);
            ApplyHandleDrag(e.Location);
            return;
        }

        // Cursor feedback during ready phase
        if (_controlBar is not null && _state == State.Selecting)
        {
            int hit = HitTestHandle(e.Location);
            if (hit >= 0)
            {
                Cursor = hit switch
                {
                    0 or 3 => Cursors.SizeNWSE,
                    1 or 2 => Cursors.SizeNESW,
                    4 or 7 => Cursors.SizeNS,
                    _ => Cursors.SizeWE
                };
            }
            else if (_selection.Contains(e.Location))
                Cursor = CursorFactory.GetGrabCursor(DeviceDpi);
            else
                Cursor = Cursors.Default;
            UpdateMoveBadgeHover(e.Location);
            return;
        }

        if (_state == State.Selecting)
        {
            if (!_isDragging)
                _hintBanner?.DismissIfHovered(PointToScreen(e.Location));

            if (_isDragging)
            {
                var current = ClampPointToSelectionMonitor(e.Location);
                _selection = ClampRectToSelectionMonitor(NormRect(_dragStart, current));
                _selectionCursor = current;
                UpdateLiveSelectionAdorner();
                Invalidate(); // full repaint for correct dim overlay
            }
            _magHelper?.Update(e.Location, this, _virtualBounds, _isDragging ? GetMagnifierAvoidBounds() : Rectangle.Empty);
            UpdateMoveBadgeHover(e.Location);
        }
    }

    /// <summary>Tracks center move badge visibility/hover (paint is purely affordance).</summary>
    private void UpdateMoveBadgeHover(Point location)
    {
        bool visible = _state == State.Selecting
            && _selection.Width > 2 && _selection.Height > 2
            && _selection.Contains(location);
        bool hovered = visible && MoveBadgeRenderer.BadgeRectFor(_selection).Contains(location);
        if (visible == _moveBadgeVisible && hovered == _moveBadgeHovered)
            return;
        var dirty = Rectangle.Empty;
        if (_moveBadgeVisible)
            dirty = MoveBadgeRenderer.BadgeRectFor(_selection);
        _moveBadgeVisible = visible;
        _moveBadgeHovered = hovered;
        if (visible)
        {
            var now = MoveBadgeRenderer.BadgeRectFor(_selection);
            dirty = dirty.IsEmpty ? now : Rectangle.Union(dirty, now);
        }
        if (!dirty.IsEmpty)
            Invalidate(Rectangle.Inflate(dirty, 10, 10));
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        // Finish handle drag
        if (_isHandleDragging)
        {
            _isHandleDragging = false;
            _handleDragIndex = -1;
            Invalidate();
            UpdateControlBarPosition();
            return;
        }

        if (_state == State.Selecting && _isDragging && e.Button == MouseButtons.Left)
        {
            _isDragging = false;
            var current = ClampPointToSelectionMonitor(e.Location);
            _selection = ClampRectToSelectionMonitor(NormRect(_dragStart, current));
            _selectionCursor = current;
            UpdateLiveSelectionAdorner();
            if (_selection.Width > 20 && _selection.Height > 20)
                ShowControlBar();
            else
            {
                // Click without meaningful selection — revive instruction banner
                _hintBanner?.Revive();
                Invalidate();
            }
        }
    }

    // â”€â”€â”€ Control bar â€” starts capturing instantly (same as recording) â”€â”€

    private static readonly Color TransKey = Color.FromArgb(1, 2, 3);

    private static void PersistScrollingCaptureMode(ScrollingCaptureMode mode)
    {
        try
        {
            using var svc = new SettingsService();
            svc.Load();
            svc.Settings.ScrollingCaptureMode = mode;
            svc.Save();
            svc.FlushPendingWrites();
        }
        catch { /* settings may be locked */ }
    }

    private void RegisterCaptureOverlayExclusion()
    {
        if (!IsHandleCreated)
            return;

        // A null provider lets the exclusion helper query the HWND bounds directly. That
        // keeps the fallback safe because capture runs on a worker thread, not this UI thread.
        CaptureWindowExclusion.SetLogicalBounds(Handle, null);
    }

    /// <summary>
    /// Repaint overlay chrome after leaving the frozen screenshot/dim ready phase.
    /// </summary>
    private void InvalidateCaptureOverlay()
    {
        if (!IsHandleCreated)
            return;

        Invalidate(true);
        Update();
    }

    private void ShowControlBar()
    {
        _magHelper?.Close();
        _selectionAdorner?.Close();
        _selectionAdorner?.Dispose();
        _selectionAdorner = null;
        _screenRegion = new Rectangle(
            _selection.X + _virtualBounds.X,
            _selection.Y + _virtualBounds.Y,
            _selection.Width, _selection.Height);

        // Switch to transparent overlay so the selection chrome remains visible
        // during the ready phase (user can still see and readjust the area).
        Opacity = 1;
        BackColor = TransKey;
        TransparencyKey = TransKey;
        Invalidate(); // repaint to show selection border

        _controlBar = new CaptureControlBar(_screenRegion, _captureMode);
        _controlBar.ModeChanged += mode =>
        {
            _captureMode = mode;
            PersistScrollingCaptureMode(mode);
            CaptureModeChanged?.Invoke(mode);
        };
        _controlBar.StartClicked += () =>
        {
            // User clicked START — begin capturing now
            _state = State.Capturing;
            Volatile.Write(ref _stopRequested, 0);
            Volatile.Write(ref _cancelRequested, 0);
            Volatile.Write(ref _finishScheduled, 0);
            ReleaseSelectionPreview(); // free screenshot memory now that capture has started
            Services.SoundService.PlayRecordStartSound();
            _controlBar?.TransitionToCapturing();
            BuildCaptureInputRegion();
            RegisterCaptureOverlayExclusion();
            InvalidateCaptureOverlay();
            FocusScrollTargetWindow();

            if (_captureMode == ScrollingCaptureMode.AssistAutoscroll)
            {
                _consecutiveDuplicates = 0;
            }

            _lastAcceptedFrameTime = DateTime.UtcNow;

            StartCaptureFrame(forceAccept: true);

            if (_captureMode == ScrollingCaptureMode.Automatic || _captureMode == ScrollingCaptureMode.AssistAutoscroll)
                StartAutomaticTimer();
        };
        _controlBar.StopClicked += () => StopCapturing();
        _controlBar.CancelClicked += () => Cancel();
        _controlBar.ManualFrameClicked += () => StartCaptureFrame(forceAccept: true);
        _controlBar.Show();
        // Ensure the bar is on top of the dimmed-screenshot background
        Native.User32.SetWindowPos(_controlBar.Handle, Native.User32.HWND_TOPMOST,
            0, 0, 0, 0, Native.User32.SWP_NOMOVE | Native.User32.SWP_NOSIZE | Native.User32.SWP_SHOWWINDOW);
    }

    private void StartAutomaticTimer()
    {
        if (_captureTimer is not null)
            return;

        int interval = CaptureIntervalMs;
        _captureTimer = new System.Windows.Forms.Timer { Interval = interval };
        _captureTimer.Tick += (_, _) => HandleTimerTick();
        _captureTimer.Start();
    }

    private void HandleTimerTick()
    {
        if (_state != State.Capturing
            || Volatile.Read(ref _stopRequested) != 0
            || Volatile.Read(ref _cancelRequested) != 0)
            return;

        if (Volatile.Read(ref _captureWorkInProgress) != 0)
            return;

        var timeout = _captureMode == ScrollingCaptureMode.AssistAutoscroll
            ? AutoscrollNoProgressTimeout
            : ManualScrollNoProgressTimeout;
        if (DateTime.UtcNow - _lastAcceptedFrameTime > timeout)
        {
            StopCapturing();
            return;
        }

        // Capture and stitching are intentionally serialized, but no longer run inside the
        // WinForms message loop. A slow BitBlt or a tall-image match must not freeze Escape,
        // the control bar, or the transparent input surface.
        StartCaptureFrame(forceAccept: false);
    }

    private void StartCaptureFrame(bool forceAccept)
    {
        if (_state != State.Capturing
            || Volatile.Read(ref _stopRequested) != 0
            || Volatile.Read(ref _cancelRequested) != 0
            || Interlocked.CompareExchange(ref _captureWorkInProgress, 1, 0) != 0)
            return;

        var region = _screenRegion;
        var mode = _captureMode;
        CaptureFrameAsync(region, mode, forceAccept);
    }

    private async void CaptureFrameAsync(
        Rectangle region,
        ScrollingCaptureMode mode,
        bool forceAccept)
    {
        Bitmap? frame = null;
        FrameCaptureResult result = FrameCaptureResult.Failed;
        Exception? failure = null;

        try
        {
            frame = await Task.Run(() =>
                ScreenCapture.CaptureRegionForScrolling(region, _showCursor));

            if (Volatile.Read(ref _cancelRequested) != 0)
                return;

            // ProcessCapturedFrame owns the bitmap from this point. It disposes rejected
            // frames and keeps accepted/pending frames in the form state.
            var captured = frame ?? throw new InvalidOperationException("The screen capture returned no frame.");
            frame = null;
            result = await Task.Run(() =>
                ProcessCapturedFrame(captured, forceAccept, mode));
        }
        catch (Exception ex)
        {
            failure = ex;
        }
        finally
        {
            frame?.Dispose();
            Interlocked.Exchange(ref _captureWorkInProgress, 0);

            if (failure is not null)
                HandleCaptureFailure(failure);
            else
                HandleCaptureFrameCompleted(result, mode);
        }
    }

    private void HandleCaptureFailure(Exception ex)
    {
        if (Volatile.Read(ref _cancelRequested) != 0)
        {
            CompleteCancelledCapture();
            return;
        }

        if (Volatile.Read(ref _stopRequested) != 0)
        {
            ScheduleFinishCapture();
            return;
        }

        // Capture can fail transiently; surface a failure only when no frame has ever
        // been captured, instead of interrupting an otherwise usable session.
        if (_frameCount == 0 && _state == State.Capturing)
        {
            _initialCaptureFailures++;
            if (string.IsNullOrWhiteSpace(_initialCaptureFailureMessage))
                _initialCaptureFailureMessage = string.IsNullOrWhiteSpace(ex.Message)
                    ? "Unable to capture this region."
                    : ex.Message;

            if (_initialCaptureFailures >= 3)
                Fail(_initialCaptureFailureMessage);
        }
    }

    private void HandleCaptureFrameCompleted(
        FrameCaptureResult result,
        ScrollingCaptureMode mode)
    {
        if (Volatile.Read(ref _cancelRequested) != 0)
        {
            CompleteCancelledCapture();
            return;
        }

        if (_state != State.Capturing)
        {
            if (Volatile.Read(ref _stopRequested) != 0)
                ScheduleFinishCapture();
            return;
        }

        if (result == FrameCaptureResult.Accepted)
        {
            _consecutiveDuplicates = 0;
            _lastAcceptedFrameTime = DateTime.UtcNow;
            _controlBar?.SetFrameCount(_frameCount);
        }
        else if (result == FrameCaptureResult.Duplicate
                 && mode == ScrollingCaptureMode.AssistAutoscroll)
        {
            _consecutiveDuplicates++;
            if (_consecutiveDuplicates >= 3)
            {
                StopCapturing();
                return;
            }
        }

        if (mode == ScrollingCaptureMode.AssistAutoscroll
            && _state == State.Capturing
            && Volatile.Read(ref _stopRequested) == 0)
        {
            // Scroll only after the corresponding frame has been captured and processed.
            // This avoids accumulating wheel events while a large frame is being stitched.
            User32.mouse_event(User32.MOUSEEVENTF_WHEEL, 0, 0, unchecked((uint)-120), 0);
        }

        if (Volatile.Read(ref _stopRequested) != 0)
            ScheduleFinishCapture();
    }

    private void FocusScrollTargetWindow()
    {
        int centerX = _screenRegion.Left + _screenRegion.Width / 2;
        int centerY = _screenRegion.Top + _screenRegion.Height / 2;
        User32.SetCursorPos(centerX, centerY);
        IntPtr targetHwnd = User32.WindowFromPoint(new User32.POINT(centerX, centerY));
        if (targetHwnd != IntPtr.Zero)
            User32.SetForegroundWindow(targetHwnd);
    }

    /// <summary>
    /// During capture, use a hollow frame so wheel/click input reaches the scrollable content below.
    /// </summary>
    private void BuildCaptureInputRegion()
    {
        if (_state != State.Capturing)
        {
            var fullRgn = Gdi32.CreateRectRgn(0, 0, Bounds.Width, Bounds.Height);
            User32.SetWindowRgn(Handle, fullRgn, true);
            Gdi32.DeleteObject(fullRgn);
            return;
        }

        const int RgnOr = 2;
        const int frameThickness = 15;
        var rgn = Gdi32.CreateRectRgn(0, 0, 0, 0);

        if (_selection.Width > 0 && _selection.Height > 0)
        {
            var topRgn = Gdi32.CreateRectRgn(
                _selection.Left - frameThickness, _selection.Top - frameThickness,
                _selection.Right + frameThickness, _selection.Top);
            var bottomRgn = Gdi32.CreateRectRgn(
                _selection.Left - frameThickness, _selection.Bottom,
                _selection.Right + frameThickness, _selection.Bottom + frameThickness);
            var leftRgn = Gdi32.CreateRectRgn(
                _selection.Left - frameThickness, _selection.Top,
                _selection.Left, _selection.Bottom);
            var rightRgn = Gdi32.CreateRectRgn(
                _selection.Right, _selection.Top,
                _selection.Right + frameThickness, _selection.Bottom);

            Gdi32.CombineRgn(rgn, rgn, topRgn, RgnOr);
            Gdi32.CombineRgn(rgn, rgn, bottomRgn, RgnOr);
            Gdi32.CombineRgn(rgn, rgn, leftRgn, RgnOr);
            Gdi32.CombineRgn(rgn, rgn, rightRgn, RgnOr);

            Gdi32.DeleteObject(topRgn);
            Gdi32.DeleteObject(bottomRgn);
            Gdi32.DeleteObject(leftRgn);
            Gdi32.DeleteObject(rightRgn);
        }

        User32.SetWindowRgn(Handle, rgn, true);
    }

    private void StopAutomaticTimer()
    {
        _captureTimer?.Stop();
        _captureTimer?.Dispose();
        _captureTimer = null;
    }

    private FrameCaptureResult ProcessCapturedFrame(
        Bitmap frame,
        bool forceAccept,
        ScrollingCaptureMode mode)
    {
        try
        {
            if (forceAccept || mode == ScrollingCaptureMode.Manual)
            {
                ClearPendingAutoFrame();
                return TryAcceptFrame(frame, forceAccept, mode);
            }

            return ProcessAutomaticFrame(frame, mode);
        }
        catch
        {
            // If processing fails after ownership was transferred, do not leak the frame.
            // Accepted frames are fully committed before TryAcceptFrame returns.
            try { frame.Dispose(); } catch { }
            throw;
        }
    }

    private FrameCaptureResult ProcessAutomaticFrame(Bitmap frame, ScrollingCaptureMode mode)
    {
        if (_previousCapturedFrame is not null && AreFramesDuplicate(_previousCapturedFrame, frame))
        {
            ClearPendingAutoFrame();
            frame.Dispose();
            return FrameCaptureResult.Duplicate;
        }

        if (_stitchedResult is null)
        {
            ClearPendingAutoFrame();
            return TryAcceptFrame(frame, forceAccept: false, mode: mode);
        }

        // Compute overlap once. The previous implementation searched here and then searched
        // again in TryAcceptFrame, which was especially expensive for tall selections.
        var match = TryFindScrollingAppend(_stitchedResult, frame);
        int minimumNewContent = Math.Max(MinimumAutoNewContentPixels, frame.Height / 20);
        if (match.Success && match.NewContentHeight >= minimumNewContent)
        {
            ClearPendingAutoFrame();
            return TryAcceptFrame(
                frame,
                forceAccept: false,
                mode: mode,
                knownMatch: match);
        }

        _pendingAutoFrame?.Dispose();
        _pendingAutoFrame = frame;
        return FrameCaptureResult.Pending;
    }

    private FrameCaptureResult TryAcceptFrame(
        Bitmap frame,
        bool forceAccept,
        ScrollingCaptureMode mode,
        ScrollAppendMatch? knownMatch = null)
    {
        if (_stitchedResult is null)
        {
            AcceptFirstFrame(frame);
            return FrameCaptureResult.Accepted;
        }

        if (knownMatch is null
            && _previousCapturedFrame is not null
            && AreFramesDuplicate(_previousCapturedFrame, frame))
        {
            frame.Dispose();
            return FrameCaptureResult.Duplicate;
        }

        var match = knownMatch ?? TryFindScrollingAppend(_stitchedResult, frame);
        if (!match.Success)
        {
            frame.Dispose();
            return FrameCaptureResult.Rejected;
        }

        int minimumNewContent = forceAccept || mode == ScrollingCaptureMode.Manual
            ? 1
            : Math.Max(MinimumAutoNewContentPixels, frame.Height / 20);
        if (match.NewContentHeight < minimumNewContent)
        {
            match.Image?.Dispose();
            frame.Dispose();
            return FrameCaptureResult.Rejected;
        }

        var stitched = TryAppendScrollingFrame(_stitchedResult, frame, match);
        if (!stitched.Success || stitched.Image is null)
        {
            frame.Dispose();
            return FrameCaptureResult.Rejected;
        }

        _stitchedResult.Dispose();
        _stitchedResult = stitched.Image;
        ReplacePreviousCapturedFrame(frame);
        _frameCount++;
        return FrameCaptureResult.Accepted;
    }

    private void AcceptFirstFrame(Bitmap frame)
    {
        _stitchedResult = (Bitmap)frame.Clone();
        ReplacePreviousCapturedFrame(frame);
        _frameCount = 1;
    }

    private void ReplacePreviousCapturedFrame(Bitmap frame)
    {
        _previousCapturedFrame?.Dispose();
        _previousCapturedFrame = frame;
    }

    private void StopCapturing()
    {
        if (_state != State.Capturing || Interlocked.Exchange(ref _stopRequested, 1) != 0)
            return;

        StopAutomaticTimer();
        Services.SoundService.PlayRecordStopSound();

        _state = State.Stitching;
        _controlBar?.SetStatus(LocalizationService.Translate("Scroll capture stitching"));

        // If a frame is still being captured or stitched, let it finish first. The final
        // pending candidate is then evaluated off the UI thread before the result is closed.
        if (Volatile.Read(ref _captureWorkInProgress) == 0)
            ScheduleFinishCapture();
    }

    private void ScheduleFinishCapture()
    {
        if (Interlocked.CompareExchange(ref _finishScheduled, 1, 0) != 0)
            return;

        FinishCaptureAsync();
    }

    private async void FinishCaptureAsync()
    {
        // Reuse the work flag while the last pending candidate is evaluated. This keeps
        // Cancel from releasing the stitched bitmap underneath this final background pass.
        Interlocked.Exchange(ref _captureWorkInProgress, 1);
        try
        {
            await Task.Run(TryAcceptPendingAutoFrame);

            if (Volatile.Read(ref _cancelRequested) != 0)
            {
                CompleteCancelledCapture();
                return;
            }

            FinishCapture();
        }
        catch (Exception ex)
        {
            Fail(string.IsNullOrWhiteSpace(ex.Message)
                ? LocalizationService.Translate("Scrolling capture failed.")
                : ex.Message);
        }
        finally
        {
            Interlocked.Exchange(ref _captureWorkInProgress, 0);
        }
    }

    private void FinishCapture()
    {
        _controlBar?.Close();
        _controlBar?.Dispose();
        _controlBar = null;

        if (_stitchedResult is null)
        {
            Fail(_initialCaptureFailureMessage ?? "No frames captured.");
            return;
        }

        if (_frameCount <= 1)
        {
            var singleFrame = _stitchedResult;
            _stitchedResult = null;
            ReleaseCaptureBitmaps();
            _state = State.Done;
            CaptureCompleted?.Invoke(singleFrame);
            Close();
            return;
        }

        var stitched = _stitchedResult;
        _stitchedResult = null;
        ReleaseCaptureBitmaps();
        _state = State.Done;

        if (stitched != null)
        {
            CaptureCompleted?.Invoke(stitched);
        }
        else
        {
            CaptureCancelled?.Invoke();
        }
        _state = State.Done;
        Close();
    }

    private void Fail(string message)
    {
        if (_state == State.Done) return;

        try
        {
            StopAutomaticTimer();
            ClearPendingAutoFrame();
        }
        catch { }

        try
        {
            _controlBar?.SetStatus("Capture failed");
        }
        catch { }

        try { _controlBar?.Close(); } catch { }
        try { _controlBar?.Dispose(); } catch { }
        _controlBar = null;

        ReleaseCaptureBitmaps();

        try { CaptureFailed?.Invoke(message); } catch { }
        try { CaptureCancelled?.Invoke(); } catch { }
        _state = State.Done;
        try { Close(); } catch { }
    }

    private void Cancel()
    {
        if (_state == State.Done || Interlocked.Exchange(ref _cancelRequested, 1) != 0)
            return;

        StopAutomaticTimer();
        _controlBar?.Close();
        _controlBar?.Dispose();
        _controlBar = null;
        _state = State.Stitching;

        // Do not release bitmaps while a background frame operation still owns them.
        if (Volatile.Read(ref _captureWorkInProgress) == 0)
            CompleteCancelledCapture();
    }

    private void CompleteCancelledCapture()
    {
        if (_state == State.Done)
            return;

        StopAutomaticTimer();
        ClearPendingAutoFrame();
        ReleaseCaptureBitmaps();
        _state = State.Done;
        try { CaptureCancelled?.Invoke(); } catch { }
        try { Close(); } catch { }
    }

    // â”€â”€â”€ Paint â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€

    protected override void OnPaint(PaintEventArgs e)
    {
        if (_state == State.Selecting && _controlBar is null)
            PaintSelectionPhase(e.Graphics);
        else if (_state == State.Selecting || _state == State.Capturing)
            PaintReadyOrCapturingPhase(e.Graphics);
    }

    /// <summary>
    /// Paints the dimmed screenshot background with selection border and handles.
    /// During ready phase, uses the screenshot so every pixel captures mouse
    /// input (no click-through). During capturing, uses TransKey transparency.
    /// </summary>
    private void PaintReadyOrCapturingPhase(Graphics g)
    {
        if (_state == State.Selecting && _screenshot is not null)
        {
            // Ready phase: draw screenshot at full brightness
            g.DrawImage(_screenshot, ClientRectangle,
                new Rectangle(0, 0, _screenshot.Width, _screenshot.Height),
                GraphicsUnit.Pixel);

            // Dim everything EXCEPT the selection area (same technique as RegionOverlayForm)
            if (_selection.Width > 2 && _selection.Height > 2)
            {
                var state = g.Save();
                g.ExcludeClip(_selection);
                using var dimBrush = new SolidBrush(Color.FromArgb(80, 0, 0, 0));
                g.FillRectangle(dimBrush, ClientRectangle);
                g.Restore(state);
            }
        }
        else
        {
            // Capturing phase: live desktop shows through; only draw the frame chrome.
            g.CompositingMode = CompositingMode.SourceCopy;
            g.Clear(TransKey);
            g.CompositingMode = CompositingMode.SourceOver;
        }

        if (_selection.Width > 2 && _selection.Height > 2)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var borderRect = Rectangle.Inflate(_selection, 2, 2);
            var clipState = g.Save();
            g.SetClip(SelectionLayoutBounds, CombineMode.Intersect);
            if (_state == State.Capturing)
                PaintCapturingFrame(g, borderRect);
            else
                SelectionFrameRenderer.DrawRectangle(
                    g,
                    borderRect,
                    fill: false,
                    accentOverride: ScrollingAccent,
                    bracketAccentOverride: UiChrome.AccentColor);

            // Draw only round mid-edge resize handles; the corner brackets are part of the frame.
            if (_state == State.Selecting && _controlBar is not null)
                SelectionFrameRenderer.DrawConfirmHandles(g, GetHandleRects(borderRect));
            g.Restore(clipState);

            if (_state == State.Selecting && _controlBar is not null && _moveBadgeVisible)
            {
                var badgeSmoothing = g.SmoothingMode;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                MoveBadgeRenderer.Paint(g, MoveBadgeRenderer.BadgeRectFor(_selection), _moveBadgeHovered);
                g.SmoothingMode = badgeSmoothing;
            }
        }
    }

    /// <summary>
    /// Shared Scrolling frame chrome during capture and ready phases.
    /// </summary>
    private static void PaintCapturingFrame(Graphics g, Rectangle borderRect)
    {
        SelectionFrameRenderer.DrawRectangle(
            g,
            borderRect,
            fill: false,
            accentOverride: ScrollingAccent,
            bracketAccentOverride: UiChrome.AccentColor);
    }

    // ── Handle resize/move helpers ──

    private static int HandleSizeScaled => UiChrome.ScaleInt(HandleSize);

    private Rectangle[] GetHandleRects(Rectangle frameRect)
    {
        int hs = HandleSizeScaled;
        int h2 = hs / 2;
        var r = frameRect;
        int midX = r.Left + r.Width / 2;
        int midY = r.Top + r.Height / 2;
        return new[]
        {
            new Rectangle(r.Left - h2, r.Top - h2, hs, hs),      // 0 TL
            new Rectangle(r.Right - h2, r.Top - h2, hs, hs),     // 1 TR
            new Rectangle(r.Left - h2, r.Bottom - h2, hs, hs),   // 2 BL
            new Rectangle(r.Right - h2, r.Bottom - h2, hs, hs), // 3 BR
            new Rectangle(midX - h2, r.Top - h2, hs, hs),       // 4 Top
            new Rectangle(r.Left - h2, midY - h2, hs, hs),       // 5 Left
            new Rectangle(r.Right - h2, midY - h2, hs, hs),     // 6 Right
            new Rectangle(midX - h2, r.Bottom - h2, hs, hs),    // 7 Bottom
        };
    }

    private int HitTestHandle(Point p)
    {
        var handles = GetHandleRects(Rectangle.Inflate(_selection, 2, 2));
        for (int i = 0; i < handles.Length; i++)
        {
            var hr = handles[i];
            hr.Inflate((WindowsHandleRenderer.HitSize - hr.Width) / 2,
                        (WindowsHandleRenderer.HitSize - hr.Height) / 2);
            if (hr.Contains(p)) return i;
        }
        return -1;
    }

    private void CaptureSelectionMonitorAt(Point clientPt)
        => _selectionMonitorClientBounds = SelectionMonitorClamp.GetMonitorClientBounds(_virtualBounds, clientPt);

    private void EnsureSelectionMonitorFromRect(Rectangle rect)
    {
        if (!_selectionMonitorClientBounds.IsEmpty)
            return;
        var anchor = rect.Width > 0 && rect.Height > 0
            ? new Point(rect.X + rect.Width / 2, rect.Y + rect.Height / 2)
            : Point.Empty;
        CaptureSelectionMonitorAt(anchor);
    }

    private Point ClampPointToSelectionMonitor(Point p)
        => SelectionMonitorClamp.ClampPoint(p, _selectionMonitorClientBounds);

    private Rectangle ClampRectToSelectionMonitor(Rectangle rect)
        => SelectionMonitorClamp.ClampRect(rect, _selectionMonitorClientBounds);

    private Rectangle SelectionLayoutBounds
        => SelectionMonitorClamp.LayoutBounds(_selectionMonitorClientBounds, ClientRectangle);

    private void ApplyHandleDrag(Point current)
    {
        int dx = current.X - _handleDragOrigin.X;
        int dy = current.Y - _handleDragOrigin.Y;
        var r = _handleDragStartRect;

        Rectangle next = _handleDragIndex switch
        {
            0 => Rectangle.FromLTRB(
                Math.Min(r.Right - 20, r.Left + dx),
                Math.Min(r.Bottom - 20, r.Top + dy),
                r.Right,
                r.Bottom),
            1 => Rectangle.FromLTRB(
                r.Left,
                Math.Min(r.Bottom - 20, r.Top + dy),
                Math.Max(r.Left + 20, r.Right + dx),
                r.Bottom),
            2 => Rectangle.FromLTRB(
                Math.Min(r.Right - 20, r.Left + dx),
                r.Top,
                r.Right,
                Math.Max(r.Top + 20, r.Bottom + dy)),
            3 => Rectangle.FromLTRB(
                r.Left,
                r.Top,
                Math.Max(r.Left + 20, r.Right + dx),
                Math.Max(r.Top + 20, r.Bottom + dy)),
            4 => Rectangle.FromLTRB(r.Left, Math.Min(r.Bottom - 20, r.Top + dy), r.Right, r.Bottom),
            5 => Rectangle.FromLTRB(Math.Min(r.Right - 20, r.Left + dx), r.Top, r.Right, r.Bottom),
            6 => Rectangle.FromLTRB(r.Left, r.Top, Math.Max(r.Left + 20, r.Right + dx), r.Bottom),
            7 => Rectangle.FromLTRB(r.Left, r.Top, r.Right, Math.Max(r.Top + 20, r.Bottom + dy)),
            8 => new Rectangle(r.Left + dx, r.Top + dy, r.Width, r.Height), // move
            _ => r
        };

        // Enforce minimum size
        if (next.Width < 20) next.Width = 20;
        if (next.Height < 20) next.Height = 20;

        EnsureSelectionMonitorFromRect(_handleDragStartRect);
        next = _handleDragIndex == 8
            ? SelectionMonitorClamp.ClampRectKeepSize(next, _selectionMonitorClientBounds)
            : ClampRectToSelectionMonitor(next);

        if (next == _selection) return;

        var old = _selection;
        _selection = next;
        Invalidate(Rectangle.Union(
            InflateForRepaint(old, 16).IsEmpty ? old : Rectangle.Union(InflateForRepaint(old, 16), old),
            InflateForRepaint(next, 16).IsEmpty ? next : Rectangle.Union(InflateForRepaint(next, 16), next)));
    }

    private void UpdateControlBarPosition()
    {
        if (_controlBar is null || _controlBar.IsDisposed) return;
        _screenRegion = new Rectangle(
            _selection.X + _virtualBounds.X,
            _selection.Y + _virtualBounds.Y,
            _selection.Width, _selection.Height);
        _controlBar.Reposition(_screenRegion);
        // Bring the control bar back to front — clicking the main form to drag
        // a handle activates it and puts it above the bar in TopMost z-order.
        Native.User32.SetWindowPos(_controlBar.Handle, Native.User32.HWND_TOPMOST,
            0, 0, 0, 0, Native.User32.SWP_NOMOVE | Native.User32.SWP_NOSIZE | Native.User32.SWP_SHOWWINDOW);
    }

    private void PaintSelectionPhase(Graphics g)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.CompositingMode = CompositingMode.SourceOver;
        g.CompositingQuality = CompositingQuality.AssumeLinear;
        g.InterpolationMode = InterpolationMode.NearestNeighbor;
        g.PixelOffsetMode = PixelOffsetMode.None;
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

        if (_screenshot is null)
            g.Clear(UiChrome.SurfaceWindowBackground);
        else
            g.DrawImage(_screenshot, ClientRectangle,
                new Rectangle(0, 0, _screenshot.Width, _screenshot.Height),
                GraphicsUnit.Pixel);

        if (_selection.Width > 2 && _selection.Height > 2)
        {
            var clipState = g.Save();
            g.SetClip(SelectionLayoutBounds, CombineMode.Intersect);
            SelectionFrameRenderer.DrawRectangle(
                g,
                _selection,
                accentOverride: ScrollingAccent,
                bracketAccentOverride: UiChrome.AccentColor);
            g.Restore(clipState);

            if (_moveBadgeVisible)
            {
                var badgeSmoothing = g.SmoothingMode;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                MoveBadgeRenderer.Paint(g, MoveBadgeRenderer.BadgeRectFor(_selection), _moveBadgeHovered);
                g.SmoothingMode = badgeSmoothing;
            }
        }

        // Keep painting while fading out (Dismiss keeps the instance; opacity gates visibility).
        // The hint is rendered by its independent layered window; the host only paints capture chrome.
    }

    private void DismissHintBanner()
    {
        // Soft dismiss — keep the reference so the short fade can paint and so Revive()
        // still works after an aborted click/drag that never became a selection.
        _hintBanner?.Dismiss();
    }

    private void UpdateLiveSelectionAdorner()
    {
        if (_selectionAdorner is null)
            return;

        _selectionAdorner.SetSelection(_selection, PointToClient(Cursor.Position), _selectionMonitorClientBounds);
    }

    private Rectangle GetMagnifierAvoidBounds()
    {
        if (_selection.Width <= 2 || _selection.Height <= 2)
            return Rectangle.Empty;

        var readoutBounds = SelectionSizeReadout.GetBounds(
            PointToClient(Cursor.Position),
            _selection,
            _readoutFont,
            SelectionLayoutBounds);
        return readoutBounds.IsEmpty
            ? _selection
            : Rectangle.Union(_selection, InflateForRepaint(readoutBounds, 8));
    }

    private void InvalidateSelectionChrome(Rectangle oldSelection, Point oldCursor, Rectangle newSelection, Point newCursor)
    {
        var oldDirty = GetSelectionChromeBounds(oldSelection, oldCursor);
        var newDirty = GetSelectionChromeBounds(newSelection, newCursor);

        if (oldSelection.Width > 2) oldDirty = oldDirty.IsEmpty ? oldSelection : Rectangle.Union(oldDirty, oldSelection);
        if (newSelection.Width > 2) newDirty = newDirty.IsEmpty ? newSelection : Rectangle.Union(newDirty, newSelection);

        if (!oldDirty.IsEmpty && !newDirty.IsEmpty)
            Invalidate(Rectangle.Union(oldDirty, newDirty));
        else if (!oldDirty.IsEmpty)
            Invalidate(oldDirty);
        else if (!newDirty.IsEmpty)
            Invalidate(newDirty);
    }

    private Rectangle GetSelectionChromeBounds(Rectangle selection, Point cursor)
    {
        if (selection.Width <= 2 || selection.Height <= 2)
            return Rectangle.Empty;

        var dirty = InflateForRepaint(selection, 16);
        var readoutBounds = SelectionSizeReadout.GetBounds(
            cursor,
            selection,
            _readoutFont,
            SelectionLayoutBounds);
        if (!readoutBounds.IsEmpty)
            dirty = Rectangle.Union(dirty, InflateForRepaint(readoutBounds, 10));

        return dirty;
    }

    private static Rectangle NormRect(Point a, Point b)
    {
        int x = Math.Min(a.X, b.X), y = Math.Min(a.Y, b.Y);
        return new Rectangle(x, y, Math.Abs(a.X - b.X), Math.Abs(a.Y - b.Y));
    }

    private static Rectangle InflateForRepaint(Rectangle rect, int pad = 8)
    {
        if (rect.Width <= 0 || rect.Height <= 0) return Rectangle.Empty;
        rect.Inflate(pad, pad);
        return rect;
    }

    private void ReleaseCaptureBitmaps()
    {
        _stitchedResult?.Dispose();
        _stitchedResult = null;
        _previousCapturedFrame?.Dispose();
        _previousCapturedFrame = null;
        _frameCount = 0;
    }

    private void ClearPendingAutoFrame()
    {
        _pendingAutoFrame?.Dispose();
        _pendingAutoFrame = null;
    }

    private void TryAcceptPendingAutoFrame()
    {
        if (_pendingAutoFrame is null)
            return;

        var frame = _pendingAutoFrame;
        _pendingAutoFrame = null;
        TryAcceptFrame(frame, forceAccept: false, mode: _captureMode);
    }

    private void ReleaseSelectionPreview()
    {
        _screenshot?.Dispose();
        _screenshot = null;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _magHelper?.Dispose();
            _escapeHook?.Dispose();
            _escapeHook = null;
            _hintBanner?.Dispose();
            _hintBanner = null;
            _selectionAdorner?.Dispose();
            _selectionAdorner = null;
            _captureTimer?.Stop();
            _captureTimer?.Dispose();
            _controlBar?.Dispose();
            ClearPendingAutoFrame();
            ReleaseCaptureBitmaps();
            ReleaseSelectionPreview();
            _readoutFont.Dispose();
            if (IsHandleCreated)
                CaptureWindowExclusion.Unregister(Handle);
        }
        base.Dispose(disposing);
    }

    // â•â•â•â•â•â•â•â•â•â•â•â•â•â•â•â•â•â•â•â•â•â•â•â•â•â•â•â•â•â•â•â•â•â•â•â•â•â•â•â•â•â•â•â•â•â•â•â•â•â•â•â•â•â•â•â•â•â•â•â•â•â•â•â•â•â•â•
    // Floating control bar that appears near the selected region
    // â•â•â•â•â•â•â•â•â•â•â•â•â•â•â•â•â•â•â•â•â•â•â•â•â•â•â•â•â•â•â•â•â•â•â•â•â•â•â•â•â•â•â•â•â•â•â•â•â•â•â•â•â•â•â•â•â•â•â•â•â•â•â•â•â•â•â•

    /// <summary>
    /// Floating control bar (reference design for MP4/GIF recording bars)
    /// with a teal accent tint. Two-phase: Ready (START) and Capturing (STOP).
    /// Positions centered above the capture region.
    /// </summary>
    private sealed class CaptureControlBar : Form
    {
        public event Action? StartClicked;
        public event Action? StopClicked;
        public event Action? CancelClicked;
        public event Action? ManualFrameClicked;
        public event Action<ScrollingCaptureMode>? ModeChanged;

        // Keep Scrolling on the original MP4 accent: CyberSnap default uses cyan.
        private static Color ScrollAccent => ScrollingCaptureForm.ScrollingAccent;
        private static Color ScrollAccentHover => Color.FromArgb(
            255,
            Math.Min(255, ScrollAccent.R + 28),
            Math.Min(255, ScrollAccent.G + 28),
            Math.Min(255, ScrollAccent.B + 28));
        private static Color DoneAccent =>
            UiChrome.IsGray
                ? ScrollAccent
                : Color.FromArgb(255, 0xBD, 0x70, 0x11);
        private static Color DoneAccentHover =>
            UiChrome.IsGray
                ? ScrollAccentHover
                : Color.FromArgb(255, 0xD4, 0x82, 0x18);
        private const float BarShineThicknessScale = 1f;

        private static int BarHeight => UiChrome.ScaleInt(58);
        private static int SecondaryBtnSize => UiChrome.ScaleInt(38);
        private static int PrimaryBtnWidth => UiChrome.ScaleInt(76);
        private static int GripWidth => UiChrome.ScaleInt(22);
        private static int GripHeight => UiChrome.ScaleInt(40);
        private static int HelpSize => UiChrome.ScaleInt(28);
        private static int StartPillWidth => UiChrome.ScaleInt(64);
        private static int StartPillHeight => UiChrome.ScaleInt(40);
        private static int ModeComboWidth => UiChrome.ScaleInt(88);
        private static int ModeComboHeight => UiChrome.ScaleInt(30);
        private static float CornerR => UiChrome.ScaledToolbarCornerRadius;

        private ScrollingCaptureMode _mode;
        private readonly Rectangle _captureRegion;
        private int _frameCount;
        private string? _statusOverride;
        private bool _isCapturing;
        private bool _modeComboHovered;
        private ContextMenuStrip? _modeMenu;

        private Rectangle _gripRect;
        private Rectangle _centerRect;
        private Rectangle _stopBtnRect;
        private Rectangle _helpBtnRect;
        private Rectangle _cancelBtnRect;
        private Rectangle _manualFrameBtnRect;
        private Rectangle _modeComboRect;
        private Rectangle _statusRect;
        private Rectangle? _hoveredRect;
        /// <summary>User-scrolls mode (combo "Manual"). AssistAutoscroll ends alone.</summary>
        private bool IsUserScrollMode => _mode != ScrollingCaptureMode.AssistAutoscroll;
        private bool _isDraggingBar;
        private bool _barDragMoved;
        private Point? _customLocation;
        private Point _barDragOffset;
        private float _startAppear;

        private readonly Font _statusFont = UiChrome.ChromeFont(10f, FontStyle.Bold);
        private readonly Font _counterFont = UiChrome.ChromeFont(15f, FontStyle.Bold);
        private readonly Font _comboFont = UiChrome.ChromeFont(9f, FontStyle.Bold);
        private WindowsToolTip? _chromeToolTip;
        private Rectangle? _tooltipAnchor;
        private readonly System.Windows.Forms.Timer _barShineTimer;
        private float _barShinePhase;

        private static readonly StringFormat _singleLineFmt = new()
        {
            LineAlignment = StringAlignment.Center,
            Alignment = StringAlignment.Near,
            Trimming = StringTrimming.EllipsisCharacter,
            FormatFlags = StringFormatFlags.NoWrap,
        };

        private static readonly StringFormat _centerFmt = new()
        {
            Alignment = StringAlignment.Center,
            LineAlignment = StringAlignment.Center,
            Trimming = StringTrimming.EllipsisCharacter,
            FormatFlags = StringFormatFlags.NoWrap,
        };

        public CaptureControlBar(Rectangle captureRegion, ScrollingCaptureMode mode)
        {
            _mode = mode;
            _captureRegion = captureRegion;

            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            BackColor = Color.FromArgb(1, 2, 3);
            TransparencyKey = BackColor;
            KeyPreview = true;
            DoubleBuffered = true;
            Cursor = Cursors.Default;

            CalcLayout();
            PositionAboveRegion(captureRegion);

            _barShineTimer = new System.Windows.Forms.Timer { Interval = UiChrome.FrameIntervalMs };
            _barShineTimer.Tick += (_, _) => BarShineTick();
        }

        private void ApplyRoundedChromeRegion()
        {
            if (Width <= 0 || Height <= 0)
                return;

            Region?.Dispose();
            using var path = WindowsDockRenderer.RoundedRect(new RectangleF(0, 0, Width, Height), CornerR);
            Region = new Region(path);
        }

        private void PositionAboveRegion(Rectangle captureRegion)
        {
            var screen = Screen.FromRectangle(captureRegion);
            int w = Math.Max(1, Width);
            int tx = captureRegion.X + captureRegion.Width / 2 - w / 2;
            int ty = captureRegion.Y - BarHeight - UiChrome.ScaleInt(14);
            var edge = UiChrome.ScaleInt(4);
            if (ty < screen.Bounds.Top + edge)
                ty = captureRegion.Bottom + UiChrome.ScaleInt(14);
            if (tx < screen.Bounds.Left + edge) tx = screen.Bounds.Left + edge;
            if (tx + w > screen.Bounds.Right - edge) tx = screen.Bounds.Right - edge - w;
            Location = new Point(tx, ty);
        }

        /// <summary>
        /// Hug-content layout (like the recording bar): grip, help, mode combo, optional
        /// status, center Start pill / frame counter, then Stop/manual/close. The bar width
        /// follows the content so there is never a wide empty stretch.
        /// </summary>
        private void CalcLayout()
        {
            int btnGap = WindowsDockRenderer.ButtonSpacing;
            int gap = UiChrome.ScaleInt(8);
            int pad = UiChrome.ScaleInt(12);

            int x = pad;
            int gripY = (BarHeight - GripHeight) / 2;
            _gripRect = new Rectangle(x, gripY, GripWidth, GripHeight);
            x += GripWidth + gap;
            int helpY = (BarHeight - HelpSize) / 2;
            _helpBtnRect = new Rectangle(x, helpY, HelpSize, HelpSize);
            x += HelpSize + gap;
            int comboY = (BarHeight - ModeComboHeight) / 2;
            _modeComboRect = new Rectangle(x, comboY, ModeComboWidth, ModeComboHeight);
            x += ModeComboWidth + gap;

            string status = StatusDisplayText();
            if (!string.IsNullOrEmpty(status))
            {
                int statusW = MeasureStatusWidth(status);
                _statusRect = new Rectangle(x, 0, statusW, BarHeight);
                x += statusW + gap;
            }
            else
            {
                _statusRect = Rectangle.Empty;
            }

            int pillY = (BarHeight - StartPillHeight) / 2;
            _centerRect = new Rectangle(x, pillY, StartPillWidth, StartPillHeight);
            x += StartPillWidth + gap;

            int secY = (BarHeight - SecondaryBtnSize) / 2;
            // Stop (finish now) lives only in the user-scrolls mode. Note the legacy
            // naming trap: the combo's "Manual" is the Automatic enum member (the Manual
            // member is dead — settings migrates it to AssistAutoscroll on load).
            bool showStop = _isCapturing && IsUserScrollMode;
            if (!showStop)
            {
                _stopBtnRect = Rectangle.Empty;
                _manualFrameBtnRect = Rectangle.Empty;
            }
            else
            {
                // Manual frame grab belongs to the legacy true-Manual flow (unreachable
                // from current UI — settings migrates it away). Kept for correctness.
                if (_mode == ScrollingCaptureMode.Manual)
                {
                    _manualFrameBtnRect = new Rectangle(x, secY, SecondaryBtnSize, SecondaryBtnSize);
                    x += SecondaryBtnSize + btnGap;
                }
                else
                {
                    _manualFrameBtnRect = Rectangle.Empty;
                }
                _stopBtnRect = new Rectangle(x, secY, SecondaryBtnSize, SecondaryBtnSize);
                x += SecondaryBtnSize + btnGap;
            }
            _cancelBtnRect = new Rectangle(x, secY, SecondaryBtnSize, SecondaryBtnSize);
            x += SecondaryBtnSize + pad;

            int totalW = Math.Max(x, pad * 2 + GripWidth + HelpSize + ModeComboWidth + StartPillWidth + SecondaryBtnSize);
            if (Width != totalW || Height != BarHeight)
            {
                Size = new Size(totalW, BarHeight);
                ApplyRoundedChromeRegion();
            }
        }

        private int MeasureStatusWidth(string text) =>
            TextRenderer.MeasureText(text, _statusFont, new Size(int.MaxValue, BarHeight),
                TextFormatFlags.NoPadding | TextFormatFlags.SingleLine).Width;

        public void TransitionToCapturing()
        {
            _isCapturing = true;
            _frameCount = 0;
            _statusOverride = null;
            _barShineTimer.Stop();
            _tipDelayTimer?.Stop();
            HideChromeToolTip();
            CalcLayout();
            RestoreCustomLocation();
            Invalidate();
        }

        private void BarShineTick()
        {
            if (UI.Motion.Disabled || _isCapturing)
            {
                _barShineTimer.Stop();
                return;
            }

            _barShinePhase += (float)(UiChrome.FrameIntervalMs / 4000.0);
            if (_barShinePhase >= 1f) _barShinePhase -= 1f;
            if (_startAppear < 1f)
                _startAppear = Math.Min(1f, _startAppear + (float)(UiChrome.FrameIntervalMs / 220.0));
            Invalidate();
        }

        public void Reposition(Rectangle captureRegion)
        {
            if (InvokeRequired) { BeginInvoke(() => Reposition(captureRegion)); return; }
            _customLocation = null;
            CalcLayout();
            PositionAboveRegion(captureRegion);
            Invalidate();
        }

        /// <summary>Restores a user-dragged position after relayout; otherwise recenters.</summary>
        private void RestoreCustomLocation()
        {
            if (_isDraggingBar)
                return;
            if (_customLocation.HasValue)
                Location = _customLocation.Value;
            else
                PositionAboveRegion(_captureRegion);
        }

        public void SetFrameCount(int count)
        {
            if (InvokeRequired) { BeginInvoke(() => SetFrameCount(count)); return; }
            _frameCount = count;
            _statusOverride = null;
            Invalidate(_centerRect);
        }

        public void SetPartialFrameCount(int count)
        {
            if (InvokeRequired) { BeginInvoke(() => SetPartialFrameCount(count)); return; }
            _frameCount = count;
            _statusOverride = FormatPartialFrameStatus(count);
            CalcLayout();
            RestoreCustomLocation();
            Invalidate();
        }

        public void SetStatus(string text)
        {
            if (InvokeRequired) { BeginInvoke(() => SetStatus(text)); return; }
            _statusOverride = text;
            CalcLayout();
            RestoreCustomLocation();
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

            var barRect = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
            var bgPath = WindowsDockRenderer.RoundedRect(barRect, CornerR);

            WindowsDockRenderer.PaintShadow(g, barRect, CornerR);

            var glowRect = barRect;
            glowRect.Inflate(3f, 3f);
            using (var glowPath = WindowsDockRenderer.RoundedRect(glowRect, CornerR))
            using (var glowBrush = new SolidBrush(Color.FromArgb(UiChrome.IsDark ? 18 : 12, ScrollAccent)))
                g.FillPath(glowBrush, glowPath);

            using (var surfaceBrush = new SolidBrush(UiChrome.SurfaceTier1))
                g.FillPath(surfaceBrush, bgPath);

            using (var bp = new Pen(UiChrome.SurfaceBorder, 1f))
                g.DrawPath(bp, bgPath);

            // Traveling beam on the bar border (never on buttons): theme-aware via
            // UiChrome.AccentColor, white-hot core only on dark docks.
            if (!UI.Motion.Disabled && !_isCapturing)
            {
                var accent = UiChrome.AccentColor;
                var core = Color.FromArgb(
                    Math.Min(255, accent.R + 80),
                    Math.Min(255, accent.G + 80),
                    Math.Min(255, accent.B + 80));
                var center = UiChrome.IsDark ? Color.White : accent;
                WindowsDockRenderer.PaintBorderShine(
                    g, barRect, CornerR, _barShinePhase, accent, core, 1f, BarShineThicknessScale, center);
            }

            DrawBarGrip(g);

            DrawModeCombo(g);

            var statusText = StatusDisplayText();
            if (!string.IsNullOrEmpty(statusText) && !_statusRect.IsEmpty)
            {
                using var statusBrush = new SolidBrush(UiChrome.SurfaceTextPrimary);
                g.DrawString(statusText, _statusFont, statusBrush, _statusRect, _singleLineFmt);
            }

            if (!_isCapturing)
            {
                DrawStartPill(g, _centerRect, _hoveredRect == _centerRect);
            }
            else
            {
                DrawFrameCounter(g, _centerRect);
            }
            if (!_stopBtnRect.IsEmpty)
            {
                DrawStopButton(g, _stopBtnRect, _hoveredRect == _stopBtnRect);
            }
            if (!_manualFrameBtnRect.IsEmpty)
                DrawIconBtn(g, _manualFrameBtnRect, "record", _hoveredRect == _manualFrameBtnRect, UiChrome.SurfaceTextPrimary);

            bool cancelHovered = _hoveredRect == _cancelBtnRect;
            var cancelColor = cancelHovered
                ? Color.FromArgb(255, 255, 80, 80)
                : UiChrome.SurfaceTextPrimary;
            DrawIconBtn(g, _cancelBtnRect, "close", cancelHovered, cancelColor);

            if (!_helpBtnRect.IsEmpty)
            {
                bool helpHovered = _hoveredRect == _helpBtnRect;
                var helpColor = helpHovered ? ScrollAccent : UiChrome.SurfaceTextSecondary;
                DrawIconBtn(g, _helpBtnRect, "question", helpHovered, helpColor);
            }
        }

        private void DrawModeCombo(Graphics g)
        {
            var rect = new RectangleF(_modeComboRect.X, _modeComboRect.Y, _modeComboRect.Width, _modeComboRect.Height);
            bool enabled = !_isCapturing;
            bool hovered = enabled && _modeComboHovered;
            WindowsDockRenderer.PaintButton(g, rect, false, hovered, CornerR - 1f, ScrollAccent);

            using (var border = new Pen(Color.FromArgb(enabled ? 90 : 50, ScrollAccent), 1f))
            using (var path = WindowsDockRenderer.RoundedRect(rect, CornerR - 1f))
                g.DrawPath(border, path);

            int alpha = enabled ? hovered ? 255 : 220 : 120;
            using (var textBrush = new SolidBrush(Color.FromArgb(alpha, UiChrome.SurfaceTextPrimary)))
            {
                var textRect = new RectangleF(rect.X + UiChrome.ScaleFloat(8f), rect.Y,
                    rect.Width - UiChrome.ScaleFloat(22f), rect.Height);
                g.DrawString(ModeComboLabel(_mode), _comboFont, textBrush, textRect, _singleLineFmt);
            }

            float chevronX = rect.Right - UiChrome.ScaleFloat(14f);
            float chevronY = rect.Y + rect.Height / 2f;
            using var chevronPen = new Pen(Color.FromArgb(enabled ? 180 : 90, ScrollAccent), UiChrome.ScaleFloat(1.4f));
            g.DrawLine(chevronPen, chevronX - 3, chevronY - 2, chevronX, chevronY + 1);
            g.DrawLine(chevronPen, chevronX, chevronY + 1, chevronX + 3, chevronY - 2);
        }

        /// <summary>Drag grip, same dots recipe as the capture/confirm docks.</summary>
        private void DrawBarGrip(Graphics g)
        {
            if (_gripRect.IsEmpty)
                return;
            bool hovered = _hoveredRect == _gripRect;
            float cx = _gripRect.X + _gripRect.Width / 2f;
            float cy = _gripRect.Y + _gripRect.Height / 2f;
            float stepX = UiChrome.ScaleFloat(4.2f);
            float stepY = UiChrome.ScaleFloat(4.2f);
            float r = UiChrome.ScaleFloat(1.35f);
            int a = hovered ? 190 : (int)((UiChrome.IsDark ? 0.22f : 0.26f) * 255);
            using var dot = new SolidBrush(Color.FromArgb(a, UiChrome.SurfaceTextPrimary));
            for (int row = -1; row <= 1; row++)
            {
                for (int col = -1; col <= 0; col++)
                {
                    float dx = (col + 0.5f) * stepX;
                    float dy = row * stepY;
                    g.FillEllipse(dot, cx + dx - r, cy + dy - r, r * 2f, r * 2f);
                }
            }
        }

        /// <summary>Label-free Start pill with a big double down-chevron. Grows in on appear.</summary>
        private void DrawStartPill(Graphics g, Rectangle rect, bool hovered)
        {
            if (rect.IsEmpty)
                return;
            float appear = UI.Motion.Disabled ? 1f : UiChrome.EaseOutCubic(Math.Clamp(_startAppear, 0f, 1f));
            if (appear <= 0.01f)
                return;
            int w = Math.Max(1, (int)(rect.Width * appear));
            var r = new Rectangle(rect.X + (rect.Width - w) / 2, rect.Y, w, rect.Height);
            var rectF = new RectangleF(r.X, r.Y, r.Width, r.Height);
            var fill = hovered ? ScrollAccentHover : ScrollAccent;
            int a = (int)(255 * appear);
            using var path = WindowsDockRenderer.RoundedRect(rectF, r.Height / 2f);
            using (var brush = new SolidBrush(Color.FromArgb(a, fill)))
                g.FillPath(brush, path);
            using (var border = new Pen(Color.FromArgb((int)((hovered ? 220 : 160) * appear), Color.White), 1f))
                g.DrawPath(border, path);

            var ink = Color.FromArgb(a, GetButtonTextColor(fill));
            float cx = r.X + r.Width / 2f;
            float cy = r.Y + r.Height / 2f;
            float half = UiChrome.ScaleFloat(9f) * appear;
            float rise = UiChrome.ScaleFloat(6f) * appear;
            float dy = UiChrome.ScaleFloat(7f) * appear;
            // Optical centering: the double glyph reads top-heavy, so nudge it down.
            float nudge = UiChrome.ScaleFloat(2.5f) * appear;
            using var pen = new Pen(ink, UiChrome.ScaleFloat(2.6f))
            {
                StartCap = LineCap.Round,
                EndCap = LineCap.Round,
                LineJoin = LineJoin.Round,
            };
            DrawDownChevron(g, pen, cx, cy - dy / 2f + nudge, half, rise);
            DrawDownChevron(g, pen, cx, cy + dy / 2f + nudge, half, rise);
        }

        private static void DrawDownChevron(Graphics g, Pen pen, float cx, float apexY, float half, float rise)
        {
            g.DrawLine(pen, cx - half, apexY - rise, cx, apexY);
            g.DrawLine(pen, cx, apexY, cx + half, apexY - rise);
        }

        /// <summary>Frame counter badge replacing the Start slot while capturing.</summary>
        private void DrawFrameCounter(Graphics g, Rectangle rect)
        {
            if (rect.IsEmpty)
                return;
            var rectF = new RectangleF(rect.X, rect.Y, rect.Width, rect.Height);
            using var path = WindowsDockRenderer.RoundedRect(rectF, rect.Height / 2f);
            using (var brush = new SolidBrush(ScrollAccent))
                g.FillPath(brush, path);
            using (var border = new Pen(Color.FromArgb(160, Color.White), 1f))
                g.DrawPath(border, path);
            using var textBrush = new SolidBrush(GetButtonTextColor(ScrollAccent));
            g.DrawString(_frameCount.ToString(System.Globalization.CultureInfo.InvariantCulture),
                _counterFont, textBrush, rectF, _centerFmt);
        }

        /// <summary>Manual-mode finish button: accent fill + white check (confirm-dock language).</summary>
        private void DrawStopButton(Graphics g, Rectangle rect, bool hovered)
        {
            var rectF = new RectangleF(rect.X, rect.Y, rect.Width, rect.Height);
            var fill = hovered ? DoneAccentHover : DoneAccent;
            using var path = WindowsDockRenderer.RoundedRect(rectF, CornerR);
            using (var brush = new SolidBrush(fill))
                g.FillPath(brush, path);
            using (var border = new Pen(Color.FromArgb(hovered ? 220 : 160, Color.White), 1f))
                g.DrawPath(border, path);

            using var pen = new Pen(GetButtonTextColor(fill), UiChrome.ScaleFloat(2.6f))
            {
                StartCap = LineCap.Round,
                EndCap = LineCap.Round,
                LineJoin = LineJoin.Round,
            };
            float x1 = rect.X + rect.Width * 0.32f;
            float y1 = rect.Y + rect.Height * 0.54f;
            float x2 = rect.X + rect.Width * 0.46f;
            float y2 = rect.Y + rect.Height * 0.67f;
            float x3 = rect.X + rect.Width * 0.70f;
            float y3 = rect.Y + rect.Height * 0.35f;
            g.DrawLine(pen, x1, y1, x2, y2);
            g.DrawLine(pen, x2, y2, x3, y3);
        }

        private static Color GetButtonTextColor(Color fill)
        {
            int luminance = (299 * fill.R + 587 * fill.G + 114 * fill.B) / 1000;
            return luminance >= 150
                ? Color.FromArgb(255, 7, 18, 28)
                : Color.White;
        }

        private void DrawIconBtn(Graphics g, Rectangle r, string iconId, bool hovered, Color iconColor)
        {
            bool filled = iconId == "stop";
            WindowsDockRenderer.PaintButton(g, r, filled, hovered);
            int alpha = filled ? 255 : hovered ? 240 : 200;
            WindowsDockRenderer.PaintIcon(g, iconId, r, Color.FromArgb(alpha, iconColor.R, iconColor.G, iconColor.B), filled);
        }

        private void ShowModeMenu()
        {
            if (_isCapturing) return;

            _modeMenu?.Close();

            var menu = WindowsMenuRenderer.Create(showImages: false, minWidth: ModeComboWidth + UiChrome.ScaleInt(24));
            _modeMenu = menu;

            var manualItem = WindowsMenuRenderer.Item("Manual", active: _mode == ScrollingCaptureMode.Automatic);
            manualItem.Click += (_, _) => QueueApplyMode(ScrollingCaptureMode.Automatic);
            var autoItem = WindowsMenuRenderer.Item("Auto", active: _mode == ScrollingCaptureMode.AssistAutoscroll);
            autoItem.Click += (_, _) => QueueApplyMode(ScrollingCaptureMode.AssistAutoscroll);
            menu.Items.Add(manualItem);
            menu.Items.Add(autoItem);
            menu.Show(this, new Point(_modeComboRect.Left, _modeComboRect.Bottom + UiChrome.ScaleInt(2)));
        }

        private void QueueApplyMode(ScrollingCaptureMode mode)
        {
            if (IsDisposed) return;
            BeginInvoke(new Action(() =>
            {
                _modeMenu?.Close();
                ApplyMode(mode);
            }));
        }

        private void ApplyMode(ScrollingCaptureMode mode)
        {
            if (_mode == mode) return;
            _mode = mode;
            ModeChanged?.Invoke(mode);
            CalcLayout();
            Invalidate();
            Invalidate(_statusRect);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left)
                return;
            if (!_gripRect.IsEmpty && _gripRect.Contains(e.Location))
            {
                _isDraggingBar = true;
                _barDragMoved = false;
                _barDragOffset = e.Location;
                try { Capture = true; } catch { }
                Cursor = CursorFactory.GetGrabbingCursor(DeviceDpi);
                HideChromeToolTip();
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (_isDraggingBar)
            {
                _isDraggingBar = false;
                if (_barDragMoved)
                    _customLocation = Location;
                try { Capture = false; } catch { }
                Cursor = Cursors.Default;
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (_isDraggingBar)
            {
                if (Math.Abs(e.X - _barDragOffset.X) + Math.Abs(e.Y - _barDragOffset.Y) > 3)
                    _barDragMoved = true;
                Location = new Point(Left + e.X - _barDragOffset.X, Top + e.Y - _barDragOffset.Y);
                // Commit continuously: MouseUp can be lost without mouse capture
                // (TransparencyKey form), which used to snap the bar back on Start.
                _customLocation = Location;
                Cursor = CursorFactory.GetGrabbingCursor(DeviceDpi);
                return;
            }

            var prev = _hoveredRect;
            bool prevCombo = _modeComboHovered;

            _hoveredRect = HitTestInteractive(e.Location);
            _modeComboHovered = !_isCapturing && _modeComboRect.Contains(e.Location);

            bool gripHovered = _hoveredRect != null && _hoveredRect.Value == _gripRect;
            Cursor = gripHovered ? CursorFactory.GetGrabCursor(DeviceDpi)
                : _hoveredRect != null || _modeComboHovered ? Cursors.Hand : Cursors.Default;

            if (_hoveredRect != prev)
            {
                if (prev.HasValue) Invalidate(prev.Value);
                if (_hoveredRect.HasValue) Invalidate(_hoveredRect.Value);
            }
            if (_modeComboHovered != prevCombo)
                Invalidate(_modeComboRect);

            // Delayed tips instead of instant-on-hover: re-arm only on target change.
            bool tipTargetChanged = _hoveredRect != prev || _modeComboHovered != prevCombo;
            if (tipTargetChanged)
            {
                HideChromeToolTip();
                if (_hoveredRect != null || _modeComboHovered)
                {
                    _tipDelayPos = e.Location;
                    RestartTipDelayTimer();
                }
                else
                {
                    _tipDelayTimer?.Stop();
                }
            }
        }

        private System.Windows.Forms.Timer? _tipDelayTimer;
        private Point _tipDelayPos;

        private void RestartTipDelayTimer()
        {
            _tipDelayTimer ??= new System.Windows.Forms.Timer { Interval = 700 };
            _tipDelayTimer.Tick -= TipDelayTick;
            _tipDelayTimer.Tick += TipDelayTick;
            _tipDelayTimer.Stop();
            _tipDelayTimer.Start();
        }

        private void TipDelayTick(object? sender, EventArgs e)
        {
            _tipDelayTimer?.Stop();
            if (IsDisposed || Disposing)
                return;
            UpdateToolTip(_tipDelayPos);
        }

        private Rectangle? HitTestInteractive(Point p)
        {
            if (!_gripRect.IsEmpty && _gripRect.Contains(p)) return _gripRect;
            if (!_isCapturing && _centerRect.Contains(p)) return _centerRect;
            if (!_stopBtnRect.IsEmpty && _stopBtnRect.Contains(p)) return _stopBtnRect;
            if (!_manualFrameBtnRect.IsEmpty && _manualFrameBtnRect.Contains(p)) return _manualFrameBtnRect;
            if (!_helpBtnRect.IsEmpty && _helpBtnRect.Contains(p)) return _helpBtnRect;
            if (_cancelBtnRect.Contains(p)) return _cancelBtnRect;
            return null;
        }

        private QuickStartGuide? _guide;

        private void ToggleHelpGuide()
        {
            if (_guide is { Visible: true })
            {
                _guide.Close();
                return;
            }
            // QuickStartGuide disposes itself on close — recreate on next open.
            if (_guide is { IsDisposed: true })
                _guide = null;
            if (_helpBtnRect.IsEmpty || IsDisposed)
                return;
            _guide ??= new QuickStartGuide();
            _guide.ShowNear(this, GetScreenBounds(_helpBtnRect),
                QuickStartGuide.TailDirection.Up, QuickStartGuide.GuideMode.Scrolling);
        }

        private void UpdateToolTip(Point location)
        {
            string? tip = null;
            Rectangle? anchor = null;

            if (!_isCapturing && _modeComboRect.Contains(location))
            {
                tip = _mode == ScrollingCaptureMode.AssistAutoscroll
                    ? LocalizationService.Translate("Automatically scroll and capture the window content.")
                    : LocalizationService.Translate("You scroll the content yourself. CyberSnap collects frames as they appear while you scroll.");
                anchor = _modeComboRect;
            }
            else if (!_isCapturing && _centerRect.Contains(location))
            {
                tip = LocalizationService.Translate("Scroll capture start tooltip");
                anchor = _centerRect;
            }
            else if (!_stopBtnRect.IsEmpty && _stopBtnRect.Contains(location))
            {
                tip = LocalizationService.Translate("Scroll capture stop tooltip");
                anchor = _stopBtnRect;
            }
            else if (!_manualFrameBtnRect.IsEmpty && _manualFrameBtnRect.Contains(location))
            {
                tip = LocalizationService.Translate("Scroll capture manual frame");
                anchor = _manualFrameBtnRect;
            }
            else if (!_helpBtnRect.IsEmpty && _helpBtnRect.Contains(location))
            {
                tip = LocalizationService.Translate("How to use scroll capture");
                anchor = _helpBtnRect;
            }
            else if (_cancelBtnRect.Contains(location))
            {
                tip = LocalizationService.Translate("Scroll capture cancel tooltip");
                anchor = _cancelBtnRect;
            }

            if (tip == null || anchor == null)
            {
                HideChromeToolTip();
                return;
            }

            if (_tooltipAnchor == anchor && _chromeToolTip?.Visible == true)
                return;

            _tooltipAnchor = anchor;
            _chromeToolTip ??= new WindowsToolTip();
            var screenAnchor = GetScreenBounds(anchor.Value);
            _chromeToolTip.ShowNear(this, tip, screenAnchor, above: true);
        }

        private Rectangle GetScreenBounds(Rectangle clientRect)
        {
            var origin = PointToScreen(Point.Empty);
            return new Rectangle(origin.X + clientRect.X, origin.Y + clientRect.Y, clientRect.Width, clientRect.Height);
        }

        private void HideChromeToolTip()
        {
            _tooltipAnchor = null;
            _chromeToolTip?.Hide();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_hoveredRect != null)
            {
                var p = _hoveredRect.Value;
                _hoveredRect = null;
                Invalidate(p);
            }
            if (_modeComboHovered)
            {
                _modeComboHovered = false;
                Invalidate(_modeComboRect);
            }
            _tipDelayTimer?.Stop();
            HideChromeToolTip();
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            // A bar drag ending over a button must not activate it. Right-clicks never act.
            if (_barDragMoved)
            {
                _barDragMoved = false;
                return;
            }
            if (e.Button != MouseButtons.Left)
                return;
            if (!_isCapturing && _modeComboRect.Contains(e.Location))
            {
                ShowModeMenu();
                return;
            }
            if (!_isCapturing && _centerRect.Contains(e.Location))
                StartClicked?.Invoke();
            else if (!_stopBtnRect.IsEmpty && _stopBtnRect.Contains(e.Location))
                StopClicked?.Invoke();
            else if (!_manualFrameBtnRect.IsEmpty && _manualFrameBtnRect.Contains(e.Location))
                ManualFrameClicked?.Invoke();
            else if (!_helpBtnRect.IsEmpty && _helpBtnRect.Contains(e.Location))
                ToggleHelpGuide();
            else if (_cancelBtnRect.Contains(e.Location))
                CancelClicked?.Invoke();
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            var key = keyData & Keys.KeyCode;
            if (key == Keys.Escape)
            {
                if (!_isCapturing || _frameCount <= 1) CancelClicked?.Invoke();
                else StopClicked?.Invoke();
                return true;
            }
            if (!_isCapturing && key == Keys.Enter)
            {
                StartClicked?.Invoke();
                return true;
            }
            if (_isCapturing && _mode == ScrollingCaptureMode.Manual && (key == Keys.Space || key == Keys.Enter))
            {
                ManualFrameClicked?.Invoke();
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        protected override CreateParams CreateParams
        {
            get { var cp = base.CreateParams; cp.ExStyle |= 0x80; return cp; }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            CaptureWindowExclusion.Apply(this);
            // WDA_EXCLUDEFROMCAPTURE is the fast path. If it is unavailable, the helper
            // queries this HWND's screen bounds and hides the bar briefly.
            CaptureWindowExclusion.SetLogicalBounds(Handle, null);
            ApplyRoundedChromeRegion();
            try
            {
                Dwm.TrySetWindowCornerPreference(Handle, Dwm.DWMWCP_ROUND);
                Dwm.TrySetImmersiveDarkMode(Handle, UiChrome.IsDark);
            }
            catch { /* optional DWM polish */ }

            if (!UI.Motion.Disabled && !_isCapturing)
                _barShineTimer.Start();
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            if (!IsHandleCreated)
                return;

            if (Visible && !UI.Motion.Disabled && !_isCapturing)
                _barShineTimer.Start();
            else
                _barShineTimer.Stop();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _barShineTimer.Stop();
                _barShineTimer.Dispose();
                _tipDelayTimer?.Stop();
                _tipDelayTimer?.Dispose();
                _tipDelayTimer = null;
                try
                {
                    if (_guide is { IsDisposed: false })
                        _guide.Close();
                }
                catch { }
                _guide = null;
                _modeMenu?.Dispose();
                _modeMenu = null;
                _chromeToolTip?.Dispose();
                _chromeToolTip = null;
                _statusFont.Dispose();
                _counterFont.Dispose();
                _comboFont.Dispose();
            }
            base.Dispose(disposing);
        }

        private string StatusDisplayText()
        {
            if (!string.IsNullOrEmpty(_statusOverride))
                return _statusOverride;
            if (_isCapturing && _frameCount > 0)
                return FormatFrameStatus(_frameCount);
            // Ready state stays clean: the mode combo already shows the mode and the
            // "?" guide covers instructions (no duplicated, clipped hint text).
            return string.Empty;
        }

        private static string ModeComboLabel(ScrollingCaptureMode mode) =>
            mode == ScrollingCaptureMode.AssistAutoscroll
                ? LocalizationService.Translate("Auto")
                : LocalizationService.Translate("Manual");

        private static string FormatFrameStatus(int count) =>
            count == 1
                ? LocalizationService.Translate("1 frame")
                : string.Format(LocalizationService.Translate("{0} frames"), count);

        private static string FormatPartialFrameStatus(int count) =>
            string.Format(LocalizationService.Translate("Scroll capture partial frames"), count);
    }
}
