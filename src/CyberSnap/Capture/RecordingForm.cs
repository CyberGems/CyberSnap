using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.Windows.Forms;
using CyberSnap.Native;
using CyberSnap.Helpers;
using CyberSnap.Services;
using CyberSnap.UI;
using CyberSnap.Models;

namespace CyberSnap.Capture;

/// <summary>
/// Two-phase form: first shows fullscreen overlay for region selection,
/// then stays fullscreen but transparent during recording to show the
/// dashed border around the capture region plus a floating toolbar.
/// </summary>
public sealed partial class RecordingForm : Form
{
    private const int RecordingWarmupDelayMs = 48;

    /// <summary>
    /// Fires with (filePath, firstFrameBitmap, openTrimmer). Caller must dispose the bitmap.
    /// <paramref name="openTrimmer"/> reflects the live recording-bar toggle.
    /// </summary>
    public event Action<string, Bitmap?, bool>? RecordingCompleted;
    public event Action<Exception>? RecordingFailed;
    public event Action? RecordingCancelled;
    /// <summary>Fired once the recorder is actually capturing (not the region-select overlay).</summary>
    public event Action? RecordingCaptureStarted;
    /// <summary>Fired when pause/resume changes. <c>true</c> means paused.</summary>
    public event Action<bool>? RecordingPauseChanged;

    /// <summary>Static reference to the current recording form for external stop control.</summary>
    public static RecordingForm? Current { get; private set; }

    private enum State { Selecting, PreRecording, Starting, Recording, Encoding }

    private Bitmap? _screenshot;
    private readonly Rectangle _virtualBounds;
    private State _state = State.Selecting;

    // Selection
    private bool _isDragging;
    private Point _dragStart;
    private Point _selectionCursor;
    private Rectangle _selection;
    /// <summary>Monitor that owns the current selection, in overlay client coords.</summary>
    private Rectangle _selectionMonitorClientBounds;

    // Handle resize/move during PreRecording (after drag-release, before START)
    // Indices: 0=TL, 1=TR, 2=BL, 3=BR, 4=Top, 5=Left, 6=Right, 7=Bottom, 8=move
    private int _handleDragIdx = -1;
    private bool _isHandleDragging;
    private bool _handleDragBarHidden;
    private Point _handleDragOrigin;
    private Rectangle _handleDragStartRect;
    private static readonly int HandleSize = 10;
    private static int HandleSizeScaled => UiChrome.ScaleInt(HandleSize);

    // Recording
    private GifRecorder? _recorder;
    private VideoRecorder? _videoRecorder;
    private int _recordingStopRequested;
    private int _fps;
    private readonly int _maxDuration;
    private readonly Models.RecordingFormat _format;
    private readonly int _maxHeight;
    private readonly bool _showCursor;
    private readonly bool _recordMic;
    private readonly string? _micDeviceId;
    private readonly bool _recordDesktop;
    private readonly string? _desktopDeviceId;
#pragma warning disable CS0414 // Field assigned but never used
    private readonly bool _showMarginBorder = true; // dummy or keep
#pragma warning restore CS0414
    private readonly bool _showMagnifier;
    private bool _openTrimmerAfterCapture;
    private readonly Action<string>? _onGifEncodedForTrimmer;
    private readonly CaptureMagnifierHelper? _magHelper;
    private LiveSelectionAdornerForm? _selectionAdorner;
    private Rectangle _autoDetectRect;
    private bool _autoDetectActive;
    private BannerLayeredForm? _banner;
    private CaptureEscapeKeyHook? _escapeHook;
    private System.Windows.Forms.Timer? _tickTimer;
    private readonly string _savePath;
    private RecordingControlBarWindow? _controlBarWpf;
    private System.Windows.Threading.DispatcherOperation<RecordingControlBarWindow>? _controlBarPreparation;
    private bool _startWhenBarReady;

    // Screen-relative selection (stays valid after phase change)
    private Rectangle _recordRegion; // in form coords, persisted

    private bool _isPaused;
    private DateTime? _pauseStartTime;
    private TimeSpan _totalPausedDuration;

    private static readonly Color RecordingLiveAccent = Color.FromArgb(239, 68, 68);
    private static readonly Color RecordingPausedAccent = Color.FromArgb(245, 158, 11);

    // TransparencyKey color - any color that won't appear in UI
    private static readonly Color TransKey = Color.FromArgb(1, 2, 3);

    // Cached GDI objects for paint
    private readonly Font _readoutFont = UiChrome.ChromeFont(9f, FontStyle.Bold);
    private Rectangle _recordingSizeChipRect = Rectangle.Empty;
    private Rectangle _recordingSettingsPillRect = Rectangle.Empty;
    private bool _hoveredRecordingSettings;
    private bool _moveBadgeVisible;
    private bool _moveBadgeHovered;
    private WindowsToolTip? _recordingChromeToolTip;
    private CancellationTokenSource? _recordingStartCts;


    public RecordingForm(Bitmap? screenshot, Rectangle virtualBounds, int fps, string savePath,
                         Models.RecordingFormat format = Models.RecordingFormat.GIF, int maxHeight = 0,
                         bool showCursor = false,
                         bool recordMic = false, string? micDeviceId = null,
                         bool recordDesktop = false, string? desktopDeviceId = null,
                         bool showMagnifier = false,
                         bool openVideoTrimmerAfterCapture = false,
                         Action<string>? onGifEncodedForTrimmer = null,
                         Rectangle? initialSelection = null)
    {
        CyberSnap.UI.Theme.Refresh();
        _screenshot = screenshot;
        _virtualBounds = virtualBounds;
        _fps = fps;
        _maxDuration = 3600; // effectively unlimited - user stops manually
        _savePath = savePath;
        _format = format;
        _maxHeight = maxHeight;
        _showCursor = showCursor;
        _recordMic = recordMic;
        _micDeviceId = micDeviceId;
        _recordDesktop = recordDesktop;
        _desktopDeviceId = desktopDeviceId;
        _showMagnifier = showMagnifier;
        _openTrimmerAfterCapture = openVideoTrimmerAfterCapture;
        _onGifEncodedForTrimmer = onGifEncodedForTrimmer;
        // An empty rectangle counts as "no selection": stay in State.Selecting
        // so the user draws the area before the control bar is shown.
        if (initialSelection.HasValue && !initialSelection.Value.IsEmpty)
        {
            _selection = initialSelection.Value;
            CaptureSelectionMonitorAt(new Point(
                _selection.X + Math.Max(0, _selection.Width) / 2,
                _selection.Y + Math.Max(0, _selection.Height) / 2));
            _selection = ClampRectToSelectionMonitor(_selection);
            _state = State.PreRecording;
        }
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
        if (screenshot is null && _state == State.Selecting)
        {
            Opacity = 0.01;
            var adornerAccent = _format == Models.RecordingFormat.GIF ? UiChrome.GifAccentColor : UiChrome.AccentColor;
            _selectionAdorner = new LiveSelectionAdornerForm(_virtualBounds, "Drag to select recording area", adornerAccent);
        }
        KeyPreview = true;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.Opaque, true);

        // ── Banner (unified style with the capture-overlay tool banners) ──
        // Theme label for "MP4/GIF Recording:" + leading record icon, then theme-accent action.
        bool isMp4 = _format == Models.RecordingFormat.MP4;
        var label = LocalizationService.Translate(isMp4 ? "MP4 Recording" : "GIF Recording") + ": ";
        var action = LocalizationService.Translate("Click & drag to select area")
            + " · " + LocalizationService.Translate("Right-click or Esc to cancel");
        var iconId = isMp4 ? "record" : "recordGif";
        var bannerSegments = new BannerSegment[]
        {
            new(label, StandaloneToolBanner.LabelColor),
            new(action, null), // null = theme accent
        };
        var bannerWorkingArea = Screen.FromPoint(Cursor.Position).WorkingArea;
        _banner = new BannerLayeredForm(
            bannerSegments,
            bannerWorkingArea,
            iconId: iconId);
    }

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= 0x80;          // WS_EX_TOOLWINDOW
            return cp;
        }
    }

    protected override void WndProc(ref Message m)
    {
        base.WndProc(ref m);
        if (m.Msg is User32.WM_WINDOWPOSCHANGED or User32.WM_ACTIVATE)
            KeepControlBarAboveOverlay();
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        CaptureWindowExclusion.Apply(this);
        User32.SetWindowPos(Handle, User32.HWND_TOPMOST, 0, 0, 0, 0,
            User32.SWP_NOMOVE | User32.SWP_NOSIZE | User32.SWP_SHOWWINDOW | User32.SWP_NOOWNERZORDER);
        User32.SetForegroundWindow(Handle);
        Activate();
        Focus();
        // Space/Enter pause or stop only while our recording chrome is the
        // foreground window. During capture the overlay is hollow and the bar
        // is WS_EX_NOACTIVATE so typing in other apps is unaffected; clicking
        // the bar claims focus and re-arms the shortcuts until focus leaves.
        _escapeHook = CaptureEscapeKeyHook.Install(
            this,
            CancelFromEscape,
            HandleRecordingHotkey,
            consumeTransportKeys: ShouldConsumeTransportKeys);
        _selectionAdorner?.Show(this);
        _banner?.ShowFor(this);

        bool isDetectEnabled = false;
        try
        {
            var settings = SettingsService.LoadStatic();
            isDetectEnabled = settings != null && settings.WindowDetection != WindowDetectionMode.Off;
        }
        catch { }

        if (isDetectEnabled)
        {
            WindowDetector.RegisterIgnoredWindow(Handle);
            if (_selectionAdorner != null)
                WindowDetector.RegisterIgnoredWindow(_selectionAdorner.Handle);

            WindowDetector.ClearSnapshot();
            Task.Run(() => WindowDetector.SnapshotWindows(new Rectangle(_virtualBounds.X, _virtualBounds.Y, _virtualBounds.Width, _virtualBounds.Height)));
        }

        if (_state == State.PreRecording)
        {
            PrepareRecording();
        }
    }

    // â”€â”€â”€ Selection phase â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        var key = keyData & Keys.KeyCode;
        if (key == Keys.Escape)
        {
            CancelFromEscape();
            return true;
        }
        if (key == Keys.Space)
        {
            HandleRecordingHotkey((int)User32.VK_SPACE);
            return true;
        }
        if (key == Keys.Enter || key == Keys.Return)
        {
            HandleRecordingHotkey((int)User32.VK_RETURN);
            return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    private bool ShouldConsumeTransportKeys()
    {
        if (_state == State.Encoding)
            return false;
        if (_state != State.Recording)
            return true;
        return IsRecordingChromeForeground();
    }

    private bool IsRecordingChromeForeground()
    {
        try
        {
            if (IsDisposed || !IsHandleCreated)
                return false;
            if (ContainsFocus || Focused)
                return true;

            IntPtr fg = User32.GetForegroundWindow();
            IntPtr focus = User32.GetFocus();
            return IsOurChromeHwnd(fg) || IsOurChromeHwnd(focus);
        }
        catch
        {
            return false;
        }
    }

    private bool IsOurChromeHwnd(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero || !IsHandleCreated)
            return false;
        if (hwnd == Handle)
            return true;
        IntPtr bar = IntPtr.Zero;
        try { bar = _controlBarWpf?.Hwnd ?? IntPtr.Zero; }
        catch { bar = IntPtr.Zero; }
        if (bar != IntPtr.Zero && hwnd == bar)
            return true;
        IntPtr root = User32.GetAncestor(hwnd, User32.GA_ROOT);
        if (root == Handle || (bar != IntPtr.Zero && root == bar))
            return true;
        IntPtr owner = User32.GetAncestor(hwnd, User32.GA_ROOTOWNER);
        return owner == Handle || (bar != IntPtr.Zero && owner == bar);
    }

    /// <summary>
    /// Put Space/Enter back on the overlay. The WPF bar is WS_EX_NOACTIVATE and
    /// never takes keyboard focus; the hollow overlay is what already works when
    /// recording is started with Enter.
    /// </summary>
    internal void ReclaimTransportHotkeys()
    {
        if (IsDisposed || Disposing || !IsHandleCreated)
            return;

        IntPtr hwnd = Handle;
        IntPtr fg = User32.GetForegroundWindow();
        uint fgThread = fg != IntPtr.Zero ? User32.GetWindowThreadProcessId(fg, out _) : 0;
        uint thisThread = Kernel32.GetCurrentThreadId();
        bool attached = false;
        try
        {
            if (fgThread != 0 && fgThread != thisThread)
                attached = User32.AttachThreadInput(fgThread, thisThread, true);
            User32.SetForegroundWindow(hwnd);
            User32.SetFocus(hwnd);
        }
        finally
        {
            if (attached)
                User32.AttachThreadInput(fgThread, thisThread, false);
        }

        _controlBarWpf?.AssertBarTopmost();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Escape)
        {
            e.Handled = true;
            e.SuppressKeyPress = true;
            CancelFromEscape();
            return;
        }
        if (e.KeyCode == Keys.Space)
        {
            e.Handled = true;
            e.SuppressKeyPress = true;
            HandleRecordingHotkey((int)User32.VK_SPACE);
            return;
        }
        if (e.KeyCode is Keys.Enter or Keys.Return)
        {
            e.Handled = true;
            e.SuppressKeyPress = true;
            HandleRecordingHotkey((int)User32.VK_RETURN);
            return;
        }

        base.OnKeyDown(e);
    }

    internal void ShowEmptyAreaContextMenuAtScreen(Point screenPoint)
        => ShowEmptyAreaContextMenu(screenPoint, locationIsScreen: true);

    private void ShowEmptyAreaContextMenu(Point clickLocation, bool locationIsScreen = false)
    {
        if (!Services.SettingsService.LoadStatic()?.ConfirmBeforeExit ?? true)
        {
            CancelFromEscape();
            return;
        }

        var menu = WindowsMenuRenderer.Create(showImages: true, minWidth: 220);
        menu.Font = UiChrome.ChromeFont(11.0f);

        bool isMp4 = _format == Models.RecordingFormat.MP4;
        var continueItem = WindowsMenuRenderer.Item(
            LocalizationService.Translate("Continue"), iconId: "undo", iconSize: 24);
        continueItem.Click += (_, _) => menu.Close();
        menu.Items.Add(continueItem);

        menu.Items.Add(new ToolStripSeparator());

        var cancelLabel = LocalizationService.Translate(
            isMp4 ? "Cancel MP4 capture" : "Cancel GIF capture");
        var cancelItem = WindowsMenuRenderer.Item(cancelLabel, iconId: "signOutLeave", danger: true, dangerIconOnly: true, iconSize: 24);
        cancelItem.Click += (_, _) => CancelFromEscape();
        menu.Items.Add(cancelItem);

        WindowsMenuRenderer.NormalizeItemWidths(menu, 220, itemHeight: 46);

        void keepBarVisible()
        {
            _controlBarWpf?.AssertBarTopmost();
            // Bar is HWND_TOPMOST; putting it above the overlay must not cover the menu.
            if (menu.IsHandleCreated)
            {
                User32.SetWindowPos(menu.Handle, User32.HWND_TOPMOST, 0, 0, 0, 0,
                    User32.SWP_NOSIZE | User32.SWP_NOMOVE | User32.SWP_NOACTIVATE);
            }
        }

        menu.Opening += (_, _) => keepBarVisible();
        menu.Opened += (_, _) => keepBarVisible();
        menu.Closed += (_, _) =>
        {
            _controlBarWpf?.AssertBarTopmost();
            _controlBarWpf?.Dispatcher.BeginInvoke(_controlBarWpf.AssertBarTopmost);
        };

        var screen = locationIsScreen ? clickLocation : PointToScreen(clickLocation);
        menu.Show(screen);
        keepBarVisible();
        _controlBarWpf?.Dispatcher.BeginInvoke(keepBarVisible);
    }

    private void CancelFromEscape()
    {
        if (_state is State.Starting or State.Recording)
        {
            DiscardRecording();
            return;
        }

        if (_state == State.Encoding)
            return;

        CloseControlBar();
        RecordingCancelled?.Invoke();
        Close();
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Right)
        {
            if (_state == State.Recording)
                StopRecording();
            else if (_state == State.Starting)
                DiscardRecording();
            else if (_state == State.PreRecording)
                ShowEmptyAreaContextMenu(e.Location);
            else
                ShowEmptyAreaContextMenu(e.Location);
            return;
        }

        if (_state == State.Selecting && e.Button == MouseButtons.Left)
        {
            _isDragging = true;
            CaptureSelectionMonitorAt(e.Location);
            _dragStart = ClampPointToSelectionMonitor(e.Location);
            _selectionCursor = _dragStart;
            if (_autoDetectActive && !_autoDetectRect.IsEmpty)
            {
                _selection = ClampRectToSelectionMonitor(_autoDetectRect);
            }
            else
            {
                _selection = Rectangle.Empty;
            }
            _banner?.Dismiss();
            UpdateLiveSelectionAdorner();
            PrepareControlBar(ClientToScreenRect(new Rectangle(_dragStart, new Size(1, 1))));
        }
        else if (_state == State.PreRecording && e.Button == MouseButtons.Left)
        {
            if (IsPointOnControlBar(e.Location))
                return;

            if (IsPointOnRecordingPills(e.Location))
            {
                if (!_recordingSettingsPillRect.IsEmpty && _recordingSettingsPillRect.Contains(e.Location))
                    OpenRecordingSettings();
                return;
            }

            int hit = HitTestHandle(e.Location);
            if (hit >= 0)
            {
                BeginHandleDrag(hit, e.Location);
                return;
            }
            if (_recordRegion.Contains(e.Location))
            {
                BeginHandleDrag(8, e.Location); // move
                return;
            }
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        // Handle resize/move during PreRecording
        if (_isHandleDragging && _state == State.PreRecording)
        {
            if (MouseButtons != MouseButtons.Left)
            {
                FinishHandleDrag();
                return;
            }

            if (!_handleDragBarHidden)
            {
                int dx = e.Location.X - _handleDragOrigin.X;
                int dy = e.Location.Y - _handleDragOrigin.Y;
                if (Math.Abs(dx) >= 3 || Math.Abs(dy) >= 3)
                {
                    _handleDragBarHidden = true;
                    _controlBarWpf?.SetDragInProgress(true);
                }
            }

            ApplyHandleDrag(e.Location);
            return;
        }

        if (_state == State.Selecting)
        {
            // Hover clears the hint so it does not block the capture surface.
            if (!_isDragging)
                _banner?.DismissIfHovered(PointToScreen(e.Location));

            if (_isDragging)
            {
                var current = ClampPointToSelectionMonitor(e.Location);
                _selection = ClampRectToSelectionMonitor(NormRect(_dragStart, current));
                _selectionCursor = current;
                UpdateLiveSelectionAdorner();
                Invalidate(); // full repaint for correct dim overlay
            }
            else
            {
                bool isDetectEnabled = false;
                try
                {
                    var settings = SettingsService.LoadStatic();
                    isDetectEnabled = settings != null && settings.WindowDetection != WindowDetectionMode.Off;
                }
                catch { }

                if (isDetectEnabled)
                {
                    var rect = WindowDetector.GetDetectionRectAtPoint(e.Location, _virtualBounds, WindowDetectionMode.WindowOnly);
                    if (rect.Width > 0 && rect.Height > 0)
                    {
                        if (rect != _autoDetectRect)
                        {
                            _autoDetectRect = rect;
                            _autoDetectActive = true;
                            Invalidate();
                        }
                    }
                    else
                    {
                        if (_autoDetectActive)
                        {
                            _autoDetectRect = Rectangle.Empty;
                            _autoDetectActive = false;
                            Invalidate();
                        }
                    }
                }
            }
            _magHelper?.Update(e.Location, this, _virtualBounds, _isDragging ? GetMagnifierAvoidBounds() : Rectangle.Empty);
            return;
        }
        if (_state == State.PreRecording)
        {
            KeepControlBarAboveOverlay();

            bool overSize = !_recordingSizeChipRect.IsEmpty
                && _recordingSizeChipRect.Contains(e.Location);
            bool settingsHover = !_recordingSettingsPillRect.IsEmpty
                && _recordingSettingsPillRect.Contains(e.Location);

            if (settingsHover != _hoveredRecordingSettings)
            {
                _hoveredRecordingSettings = settingsHover;
                Invalidate(InflateForRepaint(_recordingSettingsPillRect, UiChrome.ScaleInt(6)));
                if (settingsHover)
                    ShowRecordingSettingsTooltip();
                else
                {
                    _recordingChromeToolTip?.Hide();
                    KeepControlBarAboveOverlay();
                }
            }
            if (settingsHover || overSize)
            {
                Cursor = settingsHover ? Cursors.Hand : Cursors.Default;
                UpdateMoveBadgeHover(false, false);
                return;
            }

            UpdateMoveBadgeHover(
                _state == State.PreRecording && _recordRegion.Contains(e.Location),
                _state == State.PreRecording
                    && !_recordRegion.IsEmpty
                    && MoveBadgeRenderer.BadgeRectFor(_recordRegion).Contains(e.Location));

            int hit = HitTestHandle(e.Location);
            if (hit >= 0)
            {
                Cursor = hit switch
                {
                    0 or 3 => Cursors.SizeNWSE,       // TL, BR
                    1 or 2 => Cursors.SizeNESW,       // TR, BL
                    4 or 7 => Cursors.SizeNS,          // Top, Bottom
                    5 or 6 => Cursors.SizeWE,          // Left, Right
                    _ => Cursors.Default
                };
            }
            else if (_recordRegion.Contains(e.Location))
                Cursor = CursorFactory.GetGrabCursor(DeviceDpi);
            else
                Cursor = Cursors.Default;
        }
        else if (_hoveredRecordingSettings)
        {
            _hoveredRecordingSettings = false;
            _recordingChromeToolTip?.Hide();
            KeepControlBarAboveOverlay();
        }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        // Finish handle drag in PreRecording
        if (_isHandleDragging)
        {
            FinishHandleDrag();
            return;
        }

        if (_state == State.Selecting && _isDragging && e.Button == MouseButtons.Left)
        {
            _isDragging = false;
            var current = ClampPointToSelectionMonitor(e.Location);
            var dragSelection = ClampRectToSelectionMonitor(NormRect(_dragStart, current));
            if (dragSelection.Width > 10 && dragSelection.Height > 10)
            {
                _selection = dragSelection;
                _selectionCursor = current;
                UpdateLiveSelectionAdorner();
                PrepareRecording();
            }
            else if (_autoDetectActive && !_autoDetectRect.IsEmpty)
            {
                _selection = ClampRectToSelectionMonitor(_autoDetectRect);
                _selectionCursor = current;
                UpdateLiveSelectionAdorner();
                PrepareRecording();
            }
            else
            {
                // Click without meaningful selection — revive instruction banner
                CloseControlBar();
                _banner?.Revive();
                Invalidate();
            }
        }
    }

    // â”€â”€â”€ Paint â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;

        if (_state == State.Selecting)
        {
            PaintSelectionPhase(g);
        }
        else
        {
            PaintRecordingPhase(g);
        }
    }

    private void PaintSelectionPhase(Graphics g)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.CompositingMode = CompositingMode.SourceOver;
        g.CompositingQuality = CompositingQuality.AssumeLinear;
        g.InterpolationMode = InterpolationMode.NearestNeighbor;
        g.PixelOffsetMode = PixelOffsetMode.None;
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

        var screenshot = _screenshot;
        if (screenshot is null)
            g.Clear(UiChrome.SurfaceWindowBackground);
        else
            g.DrawImage(screenshot, ClientRectangle,
                new Rectangle(0, 0, screenshot.Width, screenshot.Height),
                GraphicsUnit.Pixel);

        if (_selection.Width > 2 && _selection.Height > 2)
        {
            // Dim everything outside the selection area (same as RegionOverlayForm)
            var state = g.Save();
            g.ExcludeClip(_selection);
            using var dimBrush = new SolidBrush(Color.FromArgb(80, 0, 0, 0));
            g.FillRectangle(dimBrush, ClientRectangle);
            g.Restore(state);

            var selAccent = _format == Models.RecordingFormat.GIF ? UiChrome.GifAccentColor : UiChrome.AccentColor;
            var layoutBounds = SelectionLayoutBounds;
            var clipState = g.Save();
            g.SetClip(layoutBounds, CombineMode.Intersect);
            DrawRecordingFrame(g, _selection, selAccent);
            SelectionSizeReadout.Draw(
                g,
                _selectionCursor,
                _selection,
                _readoutFont,
                layoutBounds,
                null,
                accentOverride: selAccent);
            g.Restore(clipState);
        }
        else if (_autoDetectActive && !_autoDetectRect.IsEmpty)
        {
            SelectionFrameRenderer.DrawAutoDetectRectangle(g, _autoDetectRect);
        }

        // Always paint last so a short dismiss-fade can finish even mid-drag.
        // The hint is rendered by its independent layered window; keep the host paint surface focused on capture chrome.
    }

    private void UpdateLiveSelectionAdorner()
    {
        if (_selectionAdorner is null)
            return;

        _selectionAdorner.SetSelection(_selection, PointToClient(Cursor.Position), _selectionMonitorClientBounds);
    }

    private void PaintRecordingPhase(Graphics g)
    {
        if (!_isHandleDragging && _state == State.PreRecording)
            RefreshRecordingChromeLayout();

        g.Clear(TransKey);

        // During PreRecording, show dimmed screenshot outside the recording region
        if (_state == State.PreRecording && _screenshot is not null)
        {
            g.DrawImage(_screenshot, ClientRectangle,
                new Rectangle(0, 0, _screenshot.Width, _screenshot.Height),
                GraphicsUnit.Pixel);
            if (_recordRegion.Width > 2 && _recordRegion.Height > 2)
            {
                var state = g.Save();
                g.ExcludeClip(_recordRegion);
                using var dimBrush = new SolidBrush(Color.FromArgb(80, 0, 0, 0));
                g.FillRectangle(dimBrush, ClientRectangle);
                g.Restore(state);
            }
        }

        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.CompositingMode = CompositingMode.SourceOver;
        g.CompositingQuality = CompositingQuality.HighQuality;
        g.InterpolationMode = InterpolationMode.NearestNeighbor;
        g.PixelOffsetMode = PixelOffsetMode.Half;
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

        var accentColor = _format == Models.RecordingFormat.GIF ? UiChrome.GifAccentColor : UiChrome.AccentColor;
        var frameAccent = _state is State.Starting or State.Recording
            ? (_isPaused ? RecordingPausedAccent : RecordingLiveAccent)
            : accentColor;

        var chromeClip = g.Save();
        g.SetClip(SelectionLayoutBounds, CombineMode.Intersect);
        DrawRecordingFrame(g, _recordRegion, frameAccent);

        // Draw circular resize handles during PreRecording (before START is clicked)
        if (_state == State.PreRecording)
        {
            DrawCircularHandles(g, _recordRegion, accentColor);
        }

        // Center move badge (same look as the capture flow): dragging still works
        // anywhere inside the region — the badge is purely a visual affordance.
        if (_moveBadgeVisible && !_recordRegion.IsEmpty)
        {
            var oldSmoothing = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            MoveBadgeRenderer.Paint(g, MoveBadgeRenderer.BadgeRectFor(_recordRegion), _moveBadgeHovered);
            g.SmoothingMode = oldSmoothing;
        }

        if (!_isHandleDragging && (!_recordingSizeChipRect.IsEmpty || !_recordingSettingsPillRect.IsEmpty))
        {
            SelectionSizeReadout.DrawConfirmDragPillCached(
                g,
                _recordingSizeChipRect,
                Rectangle.Empty,
                _recordRegion.Width,
                _recordRegion.Height,
                _readoutFont);

            SelectionSizeReadout.DrawConfirmOptions(
                g,
                _recordingSettingsPillRect,
                hovered: _hoveredRecordingSettings,
                enabled: _state == State.PreRecording);
        }
        g.Restore(chromeClip);

        if (_state == State.PreRecording && !_isHandleDragging)
            KeepControlBarAboveOverlay();
    }

    /// <summary>Tracks center move badge visibility/hover (paint is purely affordance).</summary>
    private void UpdateMoveBadgeHover(bool visible, bool hovered)
    {
        if (visible == _moveBadgeVisible && hovered == _moveBadgeHovered)
            return;
        var dirty = Rectangle.Empty;
        if (_moveBadgeVisible && !_recordRegion.IsEmpty)
            dirty = MoveBadgeRenderer.BadgeRectFor(_recordRegion);
        _moveBadgeVisible = visible;
        _moveBadgeHovered = hovered;
        if (visible && !_recordRegion.IsEmpty)
            dirty = dirty.IsEmpty
                ? MoveBadgeRenderer.BadgeRectFor(_recordRegion)
                : Rectangle.Union(dirty, MoveBadgeRenderer.BadgeRectFor(_recordRegion));
        if (!dirty.IsEmpty)
            Invalidate(Rectangle.Inflate(dirty, 10, 10));
    }

    /// <summary>
    /// Draws the recording frame: thick solid rounded-corner border with a dashed
    /// overlay and a soft outer glow — matching the reference OBS-style design.
    /// </summary>
    internal static void DrawRecordingFrame(
        Graphics g,
        Rectangle region,
        Color accent,
        Color? bracketAccentOverride = null)
    {
        float scale = Math.Max(1f, (float)UiChrome.UiScale);
        float solidWidth = 3f * scale;     // thick outer solid border
        float dashWidth = 2f * scale;      // dashed overlay on top
        float cornerRadius = 6f * scale;   // rounded corners

        // Inflated rect for the border (sits just outside the capture region)
        var frameRect = new RectangleF(
            region.X - solidWidth / 2f,
            region.Y - solidWidth / 2f,
            region.Width + solidWidth,
            region.Height + solidWidth);

        // ── Dark understroke for contrast on light backgrounds ──
        using (var underPath = CreateRoundedRectPath(frameRect, cornerRadius))
        using (var underPen = new Pen(Color.FromArgb(100, 0, 0, 0), solidWidth + 1.5f * scale))
        {
            underPen.LineJoin = LineJoin.Round;
            g.DrawPath(underPen, underPath);
        }

        // ── Thick solid accent border ──
        using (var solidPath = CreateRoundedRectPath(frameRect, cornerRadius))
        using (var solidPen = new Pen(accent, solidWidth))
        {
            solidPen.LineJoin = LineJoin.Round;
            g.DrawPath(solidPen, solidPath);
        }

        // ── White dashed overlay ──
        using (var dashPath = CreateRoundedRectPath(frameRect, cornerRadius))
        using (var dashPen = new Pen(Color.FromArgb(220, 255, 255, 255), dashWidth))
        {
            dashPen.DashStyle = DashStyle.Dash;
            dashPen.DashPattern = new[] { 6f, 4f };
            dashPen.LineJoin = LineJoin.Round;
            g.DrawPath(dashPen, dashPath);
        }

        // ── HUD L-brackets at the four corners ──
        int minSide = Math.Min(region.Width, region.Height);
        int bracketLen = Math.Clamp(
            (int)Math.Round(minSide * 0.06f),
            UiChrome.ScaleInt(14),
            UiChrome.ScaleInt(38));
        float bracketWidth = Math.Clamp(minSide * 0.009f, 4f * scale, 6f * scale); // double thickness

        // Align brackets exactly on the border path center (solidWidth/2 from region edge)
        float bOff = solidWidth / 2f;
        float x0 = region.X - bOff;
        float y0 = region.Y - bOff;
        float x1 = region.Right + bOff;
        float y1 = region.Bottom + bOff;

        var bracketAccent = bracketAccentOverride ?? accent;

        // Soft glow halo behind brackets
        using var bracketGlow = new Pen(Color.FromArgb(50, bracketAccent), bracketWidth + 3f * scale)
        {
            LineJoin = LineJoin.Miter, StartCap = LineCap.Round, EndCap = LineCap.Round
        };
        // Solid accent bracket (no white core — pure accent color)
        using var bracketPen = new Pen(bracketAccent, bracketWidth)
        {
            LineJoin = LineJoin.Miter, StartCap = LineCap.Round, EndCap = LineCap.Round
        };

        DrawCornerBracketsLocal(g, x0, y0, x1, y1, bracketLen, bracketGlow);
        DrawCornerBracketsLocal(g, x0, y0, x1, y1, bracketLen, bracketPen);
    }

    internal static void DrawCornerBracketsLocal(Graphics g, float x0, float y0, float x1, float y1, float len, Pen pen)
    {
        // Single polyline per corner so Flat/Miter pens don't leave a gap at the outer tip.
        DrawBracketLLocal(g, pen, x0 + len, y0, x0, y0, x0, y0 + len);
        DrawBracketLLocal(g, pen, x1 - len, y0, x1, y0, x1, y0 + len);
        DrawBracketLLocal(g, pen, x0 + len, y1, x0, y1, x0, y1 - len);
        DrawBracketLLocal(g, pen, x1 - len, y1, x1, y1, x1, y1 - len);
    }

    private static void DrawBracketLLocal(
        Graphics g, Pen pen,
        float armAx, float armAy,
        float cornerX, float cornerY,
        float armBx, float armBy)
    {
        using var path = new GraphicsPath();
        path.AddLines(new[]
        {
            new PointF(armAx, armAy),
            new PointF(cornerX, cornerY),
            new PointF(armBx, armBy)
        });
        g.DrawPath(pen, path);
    }

    /// <summary>
    /// Draws 4 circular dot handles at mid-edges only (corners use L-brackets).
    /// Each handle: soft glow halo → accent ring → white core.
    /// </summary>
    private static void DrawCircularHandles(Graphics g, Rectangle region, Color accent)
    {
        float scale = Math.Max(1f, (float)UiChrome.UiScale);
        float solidWidth = 3f * scale;      // Same width as in DrawRecordingFrame
        float dotRadius = 4.5f * scale;     // main dot radius
        float glowRadius = dotRadius + 3f * scale;
        float coreRadius = dotRadius - 1.5f * scale;

        // The outer solid border is drawn inflated outward by solidWidth/2. 
        // We need to shift the mid-edge dots by the same amount so they center exactly on the stroke.
        float bOff = solidWidth / 2f;
        float left = region.Left - bOff;
        float right = region.Right + bOff;
        float top = region.Top - bOff;
        float bottom = region.Bottom + bOff;
        float midX = region.Left + region.Width / 2f;
        float midY = region.Top + region.Height / 2f;

        // 4 mid-edge handle center points only (corners handled by L-brackets)
        PointF[] centers =
        {
            new(midX, top),                       // Top
            new(left, midY),                      // Left
            new(right, midY),                     // Right
            new(midX, bottom),                    // Bottom
        };

        using var glowBrush = new SolidBrush(Color.FromArgb(50, accent));
        using var ringBrush = new SolidBrush(accent);
        using var coreBrush = new SolidBrush(Color.White);

        foreach (var c in centers)
        {
            // Glow halo
            g.FillEllipse(glowBrush, c.X - glowRadius, c.Y - glowRadius, glowRadius * 2, glowRadius * 2);
            // Accent ring
            g.FillEllipse(ringBrush, c.X - dotRadius, c.Y - dotRadius, dotRadius * 2, dotRadius * 2);
            // White core
            g.FillEllipse(coreBrush, c.X - coreRadius, c.Y - coreRadius, coreRadius * 2, coreRadius * 2);
        }
    }

    /// <summary>
    /// Creates a GraphicsPath for a rounded rectangle.
    /// </summary>
    internal static GraphicsPath CreateRoundedRectPath(RectangleF rect, float radius)
    {
        var path = new GraphicsPath();
        float d = radius * 2;
        if (d > rect.Width) d = rect.Width;
        if (d > rect.Height) d = rect.Height;

        path.AddArc(rect.X, rect.Y, d, d, 180, 90);
        path.AddArc(rect.Right - d, rect.Y, d, d, 270, 90);
        path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
        path.AddArc(rect.X, rect.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    private static Rectangle NormRect(Point a, Point b)
    {
        int x = Math.Min(a.X, b.X), y = Math.Min(a.Y, b.Y);
        return new Rectangle(x, y, Math.Abs(a.X - b.X), Math.Abs(a.Y - b.Y));
    }

    private static Rectangle InflateForRepaint(Rectangle rect, int pad = 8)
    {
        if (rect.Width <= 0 || rect.Height <= 0)
            return Rectangle.Empty;

        rect.Inflate(pad, pad);
        return rect;
    }

    private string GetRecordingFormatLabel() => _format switch
    {
        Models.RecordingFormat.MP4 => "MP4",
        _ => "GIF"
    };

    private string[] GetRecordingReadoutDetails()
        => [$"{GetRecordingFormatLabel()}  {_fps} FPS"];

    private Rectangle GetMagnifierAvoidBounds()
    {
        if (_selection.Width <= 2 || _selection.Height <= 2)
            return Rectangle.Empty;

        var readoutBounds = SelectionSizeReadout.GetBounds(
            PointToClient(Cursor.Position),
            _selection,
            _readoutFont,
            SelectionLayoutBounds,
            GetRecordingReadoutDetails());
        return readoutBounds.IsEmpty
            ? _selection
            : Rectangle.Union(_selection, InflateForRepaint(readoutBounds, 8));
    }

    private void InvalidateSelectionChrome(Rectangle oldSelection, Point oldCursor, Rectangle newSelection, Point newCursor)
    {
        var oldDirty = GetSelectionChromeBounds(oldSelection, oldCursor);
        var newDirty = GetSelectionChromeBounds(newSelection, newCursor);

        // Include the full selection rects so the dim overlay (which covers
        // everything outside the selection) redraws correctly on shrink.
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
            SelectionLayoutBounds,
            GetRecordingReadoutDetails());
        if (!readoutBounds.IsEmpty)
            dirty = Rectangle.Union(dirty, InflateForRepaint(readoutBounds, 10));

        return dirty;
    }

    // ── Handle resize/move helpers (PreRecording phase) ──

    private void BeginHandleDrag(int handleIdx, Point origin)
    {
        _handleDragIdx = handleIdx;
        _isHandleDragging = true;
        _handleDragBarHidden = false;
        _handleDragOrigin = origin;
        _handleDragStartRect = _recordRegion;
        // Keep receiving MouseUp even if released over the control bar
        // (separate HWND); otherwise the bar stays hidden until the next drag.
        Capture = true;
        if (handleIdx == 8)
            Cursor = CursorFactory.GetGrabbingCursor(DeviceDpi);
    }

    private void FinishHandleDrag()
    {
        if (!_isHandleDragging)
            return;

        _isHandleDragging = false;
        _handleDragIdx = -1;
        _handleDragBarHidden = false;
        if (Capture) Capture = false;
        Cursor = _recordRegion.Contains(PointToClient(Cursor.Position))
            ? CursorFactory.GetGrabCursor(DeviceDpi)
            : Cursors.Default;
        RebuildRecordingSurface();
        _controlBarWpf?.SetDragInProgress(false);
        ScheduleRecordingChromeRelayout();
        Invalidate();
    }

    /// <summary>
    /// The WPF bar lives on another dispatcher. Hovering it can swallow the overlay
    /// MouseUp that was supposed to end a region drag, leaving the bar at opacity 0.
    /// </summary>
    internal void NotifyControlBarPointerEntered()
    {
        if (IsDisposed || Disposing)
            return;
        if (InvokeRequired)
        {
            BeginInvoke(NotifyControlBarPointerEntered);
            return;
        }

        if (_isHandleDragging && MouseButtons != MouseButtons.Left)
            FinishHandleDrag();
    }

    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        base.OnMouseCaptureChanged(e);
        if (!_isHandleDragging)
            return;
        if (MouseButtons == MouseButtons.Left)
        {
            if (!Capture)
                Capture = true;
            return;
        }
        FinishHandleDrag();
    }

    private Rectangle ScreenToClientRect(Rectangle screen)
    {
        if (screen.IsEmpty || !IsHandleCreated)
            return Rectangle.Empty;
        var topLeft = PointToClient(new Point(screen.Left, screen.Top));
        var bottomRight = PointToClient(new Point(screen.Right, screen.Bottom));
        return Rectangle.FromLTRB(topLeft.X, topLeft.Y, bottomRight.X, bottomRight.Y);
    }

    private Rectangle ClientToScreenRect(Rectangle client)
    {
        if (client.IsEmpty || !IsHandleCreated)
            return Rectangle.Empty;
        var topLeft = PointToScreen(new Point(client.Left, client.Top));
        var bottomRight = PointToScreen(new Point(client.Right, client.Bottom));
        return Rectangle.FromLTRB(topLeft.X, topLeft.Y, bottomRight.X, bottomRight.Y);
    }

    private Rectangle GetRecordRegionScreen()
    {
        var screenRegion = ClientToScreenRect(_recordRegion);
        if (!screenRegion.IsEmpty)
            return screenRegion;
        return new Rectangle(
            _recordRegion.X + _virtualBounds.X,
            _recordRegion.Y + _virtualBounds.Y,
            _recordRegion.Width,
            _recordRegion.Height);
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

    private bool IsPointOnRecordingPills(Point clientPoint)
        => (!_recordingSizeChipRect.IsEmpty && _recordingSizeChipRect.Contains(clientPoint))
           || (!_recordingSettingsPillRect.IsEmpty && _recordingSettingsPillRect.Contains(clientPoint));

    private bool IsPointOnControlBar(Point clientPoint)
    {
        if (_controlBarWpf is null || !IsHandleCreated)
            return false;
        try
        {
            return _controlBarWpf.ContainsScreenPoint(PointToScreen(clientPoint));
        }
        catch
        {
            return false;
        }
    }

    private Rectangle[] GetHandleRects()
    {
        int hs = HandleSizeScaled;
        int h2 = hs / 2;
        var r = _recordRegion;
        return new[]
        {
            new Rectangle(r.Left - h2, r.Top - h2, hs, hs),                           // 0 TL
            new Rectangle(r.Right - h2, r.Top - h2, hs, hs),                           // 1 TR
            new Rectangle(r.Left - h2, r.Bottom - h2, hs, hs),                         // 2 BL
            new Rectangle(r.Right - h2, r.Bottom - h2, hs, hs),                        // 3 BR
            new Rectangle(r.Left + r.Width / 2 - h2, r.Top - h2, hs, hs),             // 4 Top
            new Rectangle(r.Left - h2, r.Top + r.Height / 2 - h2, hs, hs),            // 5 Left
            new Rectangle(r.Right - h2, r.Top + r.Height / 2 - h2, hs, hs),           // 6 Right
            new Rectangle(r.Left + r.Width / 2 - h2, r.Bottom - h2, hs, hs),          // 7 Bottom
        };
    }

    private int HitTestHandle(Point p)
    {
        if (IsPointOnControlBar(p) || IsPointOnRecordingPills(p))
            return -1;

        var handles = GetHandleRects();
        for (int i = 0; i < handles.Length; i++)
        {
            var hr = handles[i];
            hr.Inflate((WindowsHandleRenderer.HitSize - hr.Width) / 2,
                        (WindowsHandleRenderer.HitSize - hr.Height) / 2);
            if (hr.Contains(p)) return i;
        }
        return -1;
    }

    private void ApplyHandleDrag(Point current)
    {
        int dx = current.X - _handleDragOrigin.X;
        int dy = current.Y - _handleDragOrigin.Y;
        var r = _handleDragStartRect;

        var next = _handleDragIdx switch
        {
            0 => Rectangle.FromLTRB(r.Left + dx, r.Top + dy, r.Right, r.Bottom),       // TL corner
            1 => Rectangle.FromLTRB(r.Left, r.Top + dy, r.Right + dx, r.Bottom),        // TR corner
            2 => Rectangle.FromLTRB(r.Left + dx, r.Top, r.Right, r.Bottom + dy),        // BL corner
            3 => Rectangle.FromLTRB(r.Left, r.Top, r.Right + dx, r.Bottom + dy),        // BR corner
            4 => Rectangle.FromLTRB(r.Left, r.Top + dy, r.Right, r.Bottom),             // Top edge
            5 => Rectangle.FromLTRB(r.Left + dx, r.Top, r.Right, r.Bottom),             // Left edge
            6 => Rectangle.FromLTRB(r.Left, r.Top, r.Right + dx, r.Bottom),             // Right edge
            7 => Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom + dy),             // Bottom edge
            8 => new Rectangle(r.Left + dx, r.Top + dy, r.Width, r.Height),             // Move
            _ => r
        };

        if (next.Width < 20) next.Width = 20;
        if (next.Height < 20) next.Height = 20;
        EnsureSelectionMonitorFromRect(_handleDragStartRect);
        next = _handleDragIdx == 8
            ? SelectionMonitorClamp.ClampRectKeepSize(next, _selectionMonitorClientBounds)
            : ClampRectToSelectionMonitor(next);

        if (next == _recordRegion) return;
        _recordRegion = next;
        // NOTE: no BuildHollowRegion() here. During PreRecording the window region
        // is always the full window (see its early branch), so re-applying it via
        // SetWindowRgn on every mousemove only forces DWM recomposition and lags
        // the drag. The region is (re)built on transitions and drag end.
        Invalidate();
    }

    private void RebuildRecordingSurface()
    {
        RefreshRecordingChromeLayout();
        BuildHollowRegion();
        CaptureWindowExclusion.SetLogicalBounds(Handle, GetRecordingChromeScreenBounds);
        UpdateControlBarPosition();
        Invalidate();
    }

    private void RefreshRecordingChromeLayout()
    {
        if (_recordRegion.Width <= 2 || _recordRegion.Height <= 2)
        {
            _recordingSizeChipRect = Rectangle.Empty;
            _recordingSettingsPillRect = Rectangle.Empty;
            return;
        }

        List<Rectangle>? avoid = null;
        var barScreen = _controlBarWpf?.GetScreenBounds() ?? Rectangle.Empty;
        if (!barScreen.IsEmpty)
        {
            // PointToClient maps the WPF HWND (physical pixels) into this overlay's
            // client space — subtracting _virtualBounds is wrong on mixed-DPI setups
            // (125% + 150%) and leaves the pills under the bar.
            var barClient = ScreenToClientRect(barScreen);
            if (!barClient.IsEmpty)
                avoid = new List<Rectangle> { barClient };
        }

        // Do not wait for HWND intersection to evacuate the top band: mixed-DPI
        // mapping often misses the bar, and the pills keep the outside-top slots.
        // Prefer the bar's own flip flag, then the same "no room below" rule.
        bool occupyTopBand = _controlBarWpf?.WouldAutoParkAbove(GetRecordRegionScreen()) == true;

        if (!SelectionSizeReadout.TryGetRecordingChromeLayout(
                _recordRegion,
                _readoutFont,
                SelectionLayoutBounds,
                avoid,
                out _recordingSizeChipRect,
                out _recordingSettingsPillRect,
                occupyTopBand))
        {
            _recordingSizeChipRect = Rectangle.Empty;
            _recordingSettingsPillRect = Rectangle.Empty;
            _hoveredRecordingSettings = false;
            _recordingChromeToolTip?.Hide();
        }
    }

    private void ScheduleRecordingChromeRelayout()
    {
        var bar = _controlBarWpf;
        if (bar is null)
            return;

        bar.Dispatcher.BeginInvoke(() =>
            ResolveRecordingBarPlacement(bar), System.Windows.Threading.DispatcherPriority.Loaded);
    }

    internal void ResolveRecordingBarPlacement(RecordingControlBarWindow bar, Action? afterPlacement = null)
    {
        if (IsDisposed || Disposing || !IsHandleCreated)
            return;
        if (InvokeRequired)
        {
            try { BeginInvoke(() => ResolveRecordingBarPlacement(bar, afterPlacement)); }
            catch (InvalidOperationException) when (IsDisposed || Disposing || !IsHandleCreated) { }
            return;
        }
        if (!ReferenceEquals(_controlBarWpf, bar) || _state is not (State.PreRecording or State.Starting or State.Recording))
            return;
        ResolveBarPillsCollision();
        afterPlacement?.Invoke();
    }

    /// <summary>
    /// Called from the WPF bar thread after it parks above or below the region so
    /// the size/settings pills can evacuate the top band without waiting for HWND
    /// hit-testing.
    /// </summary>
    internal void RequestRecordingChromeRelayout()
    {
        if (!IsHandleCreated || IsDisposed || Disposing)
            return;
        if (InvokeRequired)
        {
            try { BeginInvoke(RequestRecordingChromeRelayout); }
            catch { /* overlay closing */ }
            return;
        }

        if (_state is not (State.PreRecording or State.Starting or State.Recording))
            return;
        RefreshRecordingChromeLayout();
        Invalidate();
    }

    private void ShowRecordingSettingsTooltip()
    {
        if (_recordingSettingsPillRect.IsEmpty || _state != State.PreRecording)
            return;

        _recordingChromeToolTip ??= new WindowsToolTip();
        var pillScreen = RectangleToScreen(_recordingSettingsPillRect);
        var barScreen = _controlBarWpf?.GetScreenBounds() ?? Rectangle.Empty;
        var placement = ToolTipPlacement.Above;
        if (!barScreen.IsEmpty && pillScreen.Top >= barScreen.Top && pillScreen.Top <= barScreen.Bottom + UiChrome.ScaleInt(24))
            placement = pillScreen.Left >= _virtualBounds.X + _recordRegion.Left + _recordRegion.Width / 2
                ? ToolTipPlacement.Right
                : ToolTipPlacement.Left;

        _recordingChromeToolTip.ShowNear(
            this,
            LocalizationService.Translate("Recording settings"),
            pillScreen,
            placement,
            singleLine: true,
            attachToOwner: false);
        KeepControlBarAboveOverlay();
    }

    /// <summary>
    /// Showing a WinForms tooltip owned by this overlay raises the overlay above the
    /// WPF bar. Re-assert topmost so the bar does not vanish behind the dimmer.
    /// </summary>
    private void KeepControlBarAboveOverlay()
    {
        if (_isHandleDragging)
            return;
        _controlBarWpf?.AssertBarTopmost();
    }

    private void OpenRecordingSettings()
    {
        if (_state != State.PreRecording)
            return;

        var app = System.Windows.Application.Current as App;
        bool suppress = false;
        try
        {
            suppress = SettingsService.LoadStatic()?.RecordingSuppressSettingsExitConfirm == true;
        }
        catch { }

        if (!suppress)
        {
            // The topmost bar would cover the modal; suspend and resume around it.
            _controlBarWpf?.SuspendTopmost();
            bool confirmed = ThemedConfirmDialog.Confirm(
                Handle,
                LocalizationService.Translate("Open recording settings?"),
                LocalizationService.Translate("The current recording capture will close before opening Video & GIF settings."),
                out bool dontShowAgain,
                primaryText: LocalizationService.Translate("Open settings"),
                secondaryText: LocalizationService.Translate("Cancel"),
                danger: false,
                iconId: "gear");
            _controlBarWpf?.ResumeTopmost();

            if (!confirmed)
            {
                return;
            }
            if (dontShowAgain)
                app?.PersistRecordingSuppressSettingsExitConfirm(true);
        }

        _recordingChromeToolTip?.Hide();
        CloseControlBar();
        RecordingCancelled?.Invoke();
        Close();
        app?.Dispatcher.BeginInvoke(() => app.ShowSettings("recording"));
    }

    private void UpdateControlBarPosition()
    {
        if (_controlBarWpf is null)
            return;

        _controlBarWpf.Reposition(GetRecordRegionScreen());
    }

    /// <summary>
    /// The pills avoid the bar when they are laid out, but the bar can still land on
    /// them afterwards (late HWND, width change between phases, fast Record press).
    /// Re-layout pills around the settled bar and, if they still collide, lift the
    /// bar clear and lay out once more. Must run on the overlay UI thread.
    /// </summary>
    private void ResolveBarPillsCollision()
    {
        var bar = _controlBarWpf;
        if (bar is null)
            return;

        RefreshRecordingChromeLayout();

        Rectangle pills = _recordingSizeChipRect;
        if (!_recordingSettingsPillRect.IsEmpty)
            pills = pills.IsEmpty ? _recordingSettingsPillRect : Rectangle.Union(pills, _recordingSettingsPillRect);
        if (pills.IsEmpty)
            return;
        if (bar.EnsureClearOf(ClientToScreenRect(pills)))
            RefreshRecordingChromeLayout();

        Invalidate();
    }

    private void CloseControlBar()
    {
        _startWhenBarReady = false;
        if (_controlBarPreparation is { } preparation)
        {
            _controlBarPreparation = null;
            if (!preparation.Abort())
                _ = ClosePreparedControlBarAsync(preparation.Task);
        }
        if (_controlBarWpf is not null)
        {
            try { _controlBarWpf.CloseSafely(); } catch { /* ignore */ }
            _controlBarWpf = null;
        }
    }

    private void BuildHollowRegion()
    {
        // During PreRecording, use a full region so the dimmed screenshot
        // is visible and clicks are captured everywhere (handles + center-drag).
        if (_state == State.PreRecording)
        {
            var fullRgn = Native.Gdi32.CreateRectRgn(0, 0, Bounds.Width, Bounds.Height);
            Native.User32.SetWindowRgn(Handle, fullRgn, true);
            Native.Gdi32.DeleteObject(fullRgn);
            return;
        }

        // During Recording, use a hollow frame so the interior is capturable.
        // The floating control bar is a separate excluded window.
        const int RGN_OR = 2;
        const int frameThickness = 15; // covers border + glow + handles
        var rgn = Native.Gdi32.CreateRectRgn(0, 0, 0, 0);

        if (_recordRegion.Width > 0 && _recordRegion.Height > 0)
        {
            var topRgn = Native.Gdi32.CreateRectRgn(
                _recordRegion.Left - frameThickness, _recordRegion.Top - frameThickness,
                _recordRegion.Right + frameThickness, _recordRegion.Top);
            var bottomRgn = Native.Gdi32.CreateRectRgn(
                _recordRegion.Left - frameThickness, _recordRegion.Bottom,
                _recordRegion.Right + frameThickness, _recordRegion.Bottom + frameThickness);
            var leftRgn = Native.Gdi32.CreateRectRgn(
                _recordRegion.Left - frameThickness, _recordRegion.Top,
                _recordRegion.Left, _recordRegion.Bottom);
            var rightRgn = Native.Gdi32.CreateRectRgn(
                _recordRegion.Right, _recordRegion.Top,
                _recordRegion.Right + frameThickness, _recordRegion.Bottom);

            Native.Gdi32.CombineRgn(rgn, rgn, topRgn, RGN_OR);
            Native.Gdi32.CombineRgn(rgn, rgn, bottomRgn, RGN_OR);
            Native.Gdi32.CombineRgn(rgn, rgn, leftRgn, RGN_OR);
            Native.Gdi32.CombineRgn(rgn, rgn, rightRgn, RGN_OR);

            Native.Gdi32.DeleteObject(topRgn);
            Native.Gdi32.DeleteObject(bottomRgn);
            Native.Gdi32.DeleteObject(leftRgn);
            Native.Gdi32.DeleteObject(rightRgn);
        }

        // Keep recording pills visible while the rest of the overlay stays hollow.
        // Their containing HWND is excluded from screen capture, including the
        // SW_HIDE fallback used when display affinity is unavailable.
        foreach (var chromeRect in new[] { _recordingSizeChipRect, _recordingSettingsPillRect })
        {
            if (chromeRect.IsEmpty)
                continue;
            var visibleRect = Rectangle.Inflate(chromeRect, UiChrome.ScaleInt(3), UiChrome.ScaleInt(3));
            var chromeRgn = Native.Gdi32.CreateRectRgn(
                visibleRect.Left,
                visibleRect.Top,
                visibleRect.Right,
                visibleRect.Bottom);
            Native.Gdi32.CombineRgn(rgn, rgn, chromeRgn, RGN_OR);
            Native.Gdi32.DeleteObject(chromeRgn);
        }

        Native.User32.SetWindowRgn(Handle, rgn, true);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            Current = null;
            WindowDetector.UnregisterIgnoredWindow(Handle);
            if (_selectionAdorner != null)
                WindowDetector.UnregisterIgnoredWindow(_selectionAdorner.Handle);
            WindowDetector.ClearSnapshot();

            CaptureWindowExclusion.Unregister(Handle);
            CloseControlBar();
            _escapeHook?.Dispose();
            _escapeHook = null;
            _tickTimer?.Dispose();
            _recordingStartCts?.Cancel();
            _recordingStartCts?.Dispose();
            _recordingStartCts = null;
            _recorder?.Dispose();
            _videoRecorder?.Dispose();
            _magHelper?.Dispose();
            _banner?.Dispose();
            _banner = null;
            _selectionAdorner?.Dispose();
            _selectionAdorner = null;
            _screenshot?.Dispose();
            _screenshot = null;
            _readoutFont.Dispose();
            _recordingChromeToolTip?.Dispose();
            _recordingChromeToolTip = null;
        }
        base.Dispose(disposing);
    }

}
