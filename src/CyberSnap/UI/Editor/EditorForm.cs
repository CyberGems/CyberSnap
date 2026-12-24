using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using System.Windows.Media.Imaging;
using CyberSnap.Helpers;
using CyberSnap.Models;
using CyberSnap.Models.Commands;
using CyberSnap.Services;
using CyberSnap.Services.Upload;
using CyberSnap.UI.Controls;
using CyberSnap.UI.Editor;
using CyberSnap.UI.Share;

namespace CyberSnap.UI.Editor;

/// <summary>
/// Dedicated post-capture editor window. Hosts an <see cref="AnnotationCanvas"/>
/// with a left-side toolbar and a bottom status bar. The capture flow can either
/// open this directly after a screenshot (when the setting is enabled) or surface
/// it via the CapturePreviewDialog "Edit" button.
/// </summary>
public sealed partial class EditorForm : Form, IMessageFilter
{
    private const int WS_EX_COMPOSITED = 0x02000000;
    private const int WM_NCHITTEST = 0x0084;
    private const int WM_NCLBUTTONDOWN = 0x00A1;
    private const int WM_ENTERSIZEMOVE = 0x0231;
    private const int WM_EXITSIZEMOVE = 0x0232;
    private const int WM_LBUTTONDBLCLK = 0x0203;
    private const int WM_ERASEBKGND = 0x0014;
    private const int WM_SHOWWINDOW = 0x0018;
    private const int WM_WINDOWPOSCHANGING = 0x0046;
    private const int WM_WINDOWPOSCHANGED = 0x0047;
    private const int WM_SIZE = 0x0005;
    private const int WM_SYSCOMMAND = 0x0112;
    private const int SC_RESTORE = 0xF120;
    private const int WM_SETREDRAW = 0x000B;
    private const uint RDW_INVALIDATE = 0x0001;
    private const uint RDW_ERASE = 0x0004;
    private const uint RDW_ALLCHILDREN = 0x0080;
    private const uint RDW_UPDATENOW = 0x0100;
    private const uint RDW_FRAME = 0x0400;
    private const int DefaultEditorWidth = 1400;
    private const int DefaultEditorHeight = 920;
    private const int MinimumEditorWidth = 1024;
    private const int MinimumEditorHeight = 700;
    private const int RestoredWindowMargin = 80;
    private const int HTCLIENT = 1;
    private const int HTCAPTION = 2;
    private const int HTLEFT = 10;
    private const int HTRIGHT = 11;
    private const int HTTOP = 12;
    private const int HTTOPLEFT = 13;
    private const int HTTOPRIGHT = 14;
    private const int HTBOTTOM = 15;
    private const int HTBOTTOMLEFT = 16;
    private const int HTBOTTOMRIGHT = 17;

    private static EditorForm? _instance;

    public static EditorForm? ActiveInstance => _instance is { IsDisposed: false, Visible: true } ? _instance : null;

    private Panel? _topRulerContainer;
    private Panel? _tabRow;
    private Panel? _rulerRow;
    private HorizontalRuler? _topRuler;
    private VerticalRuler? _leftRuler;
    private RulerCornerBlock? _cornerBlock;
    private bool _rulersEnabled = true;

    private bool _suppressCloseConfirm;
    private bool _isManualMaximized;
    private bool _userRestoredWindow;
    private Rectangle _restoreBounds;
    private DateTime _windowStateToggleGuardUntilUtc;
    private bool _windowStateToggleInProgress;
    private FormWindowState _lastWindowState = FormWindowState.Normal;
    private bool _enableComposited = true;
    /// <summary>
    /// True while restore/maximize paints into a cloaked HWND. DWM must not present
    /// the empty form + sequential child paint that looks like a rebuild.
    /// </summary>
    private bool _silentPresentation;
    private bool _presentationCloaked;
    private bool _endPresentationPosted;
    private bool _boundsChangeInProgress;
    /// <summary>
    /// True until the first Shown layout/maximize pass finishes. The form opens at Opacity 0
    /// so toolbar/canvas composition and optional auto-maximize never flash mid-construction.
    /// </summary>
    private bool _awaitingInitialReveal = true;
    /// <summary>Optional STA-thread splash closed when the editor first becomes visible.</summary>
    private WindowStartupSplash? _startupSplash;
    private bool _messageFilterRegistered;
    private readonly System.Windows.Forms.Timer _saveStatusTimer = new() { Interval = 2200 };
    private readonly System.Windows.Forms.Timer _clipboardMonitorTimer = new() { Interval = 1000 };

    /// <summary>Opens or reuses the single editor instance.</summary>
    /// <param name="source">Origin of the image — controls size limits and soft warnings.</param>
    /// <returns>False when the image was rejected (caller still owns cleanup of other resources).</returns>
    public static bool ShowEditor(Bitmap captured, string? savedFilePath = null, ImageOpenSource source = ImageOpenSource.Capture)
    {
        if (captured is null) throw new ArgumentNullException(nameof(captured));

        var eval = ImageOpenPolicy.EvaluateBitmap(captured, source);
        if (!eval.IsAllowed)
        {
            captured.Dispose();
            ShowImageOpenError(eval);
            return false;
        }

        if (_instance is not null && !_instance.IsDisposed)
        {
            _instance.OpenDocumentInTab(captured, savedFilePath, autoMaximize: true, performanceWarning: eval.ShouldWarn, source);
            _instance.RestoreAndActivate();
            App.NotifyFirstTimeTool("editor");
            return true;
        }

        // STA-thread splash (independent message loop) + Opacity-0 reveal — no toast preloader.
        WindowStartupSplash? splash = null;
        try
        {
            splash = WindowStartupSplash.Show(
                LocalizationService.Translate("Editor"),
                WindowIconKind.Editor,
                LocalizationService.Translate("Preparing the workspace…"));
            _instance = new EditorForm(captured, savedFilePath, source);
            _instance._startupSplash = splash;
            splash = null; // ownership transferred — closed in RevealEditorWhenReady
            _instance.Show();
            if (eval.ShouldWarn)
                _instance.ShowLargeImagePerformanceBanner(eval);
            App.NotifyFirstTimeTool("editor");
            return true;
        }
        catch
        {
            splash?.Dispose();
            throw;
        }
    }

    public static void ShowEditorFromFile(string filePath)
    {
        WindowStartupSplash? splash = null;
        try
        {
            if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
                return;

            bool coldStart = _instance is null || _instance.IsDisposed;
            if (coldStart)
            {
                splash = WindowStartupSplash.Show(
                    LocalizationService.Translate("Editor"),
                    WindowIconKind.Editor,
                    LocalizationService.Translate("Preparing the workspace…"));
            }

            if (filePath.EndsWith(".csnp", StringComparison.OrdinalIgnoreCase))
            {
                var sizeEval = ImageOpenPolicy.EvaluateFileSize(filePath, ImageOpenSource.FilePath);
                if (!sizeEval.IsAllowed)
                {
                    ShowImageOpenError(sizeEval);
                    return;
                }

                var (baseBitmap, projectData) = CanvasProjectService.LoadProject(filePath);
                var dimEval = ImageOpenPolicy.EvaluateBitmap(baseBitmap, ImageOpenSource.FilePath, sizeEval.FileSizeBytes);
                if (!dimEval.IsAllowed)
                {
                    baseBitmap.Dispose();
                    ShowImageOpenError(dimEval);
                    return;
                }

                if (_instance is not null && !_instance.IsDisposed)
                {
                    _instance.OpenProjectInTab(baseBitmap, projectData, filePath, autoMaximize: true, performanceWarning: dimEval.ShouldWarn);
                    _instance.RestoreAndActivate();
                    return;
                }
                _instance = new EditorForm(baseBitmap, filePath);
                _instance._startupSplash = splash;
                splash = null;
                _instance.LoadCaptureProject(baseBitmap, projectData, filePath, performanceWarning: dimEval.ShouldWarn);
                _instance.Show();
                return;
            }

            var eval = ImageOpenPolicy.EvaluateAndLoad(
                filePath,
                ImageOpenSource.FilePath,
                LoadDecoupledBitmap,
                out var captured);
            if (!eval.IsAllowed || captured is null)
            {
                ShowImageOpenError(eval);
                return;
            }

            // Cold-start splash already up; ShowEditor would open a second one if we
            // don't pass the existing instance path — inject splash then construct.
            if (_instance is null || _instance.IsDisposed)
            {
                _instance = new EditorForm(captured, filePath);
                _instance._startupSplash = splash;
                splash = null;
                _instance.Show();
                if (eval.ShouldWarn)
                    _instance.ShowLargeImagePerformanceBanner(eval);
                App.NotifyFirstTimeTool("editor");
            }
            else
            {
                ShowEditor(captured, filePath, ImageOpenSource.FilePath);
            }
            if (_instance is not null)
                _instance.AddRecentFile(filePath);
        }
        catch (Exception ex)
        {
            ThemedConfirmDialog.Alert(
                _instance is { IsDisposed: false } ? _instance.Handle : IntPtr.Zero,
                LocalizationService.Translate("Error importing image"),
                ex.Message,
                error: true);
        }
        finally
        {
            splash?.Dispose();
        }
    }

    private static void ShowImageOpenError(ImageOpenEvaluation eval)
    {
        IntPtr owner = _instance is { IsDisposed: false } ? _instance.Handle : IntPtr.Zero;
        ThemedConfirmDialog.Alert(owner, eval.ErrorTitle, eval.FormatErrorMessage(), error: true);
    }

    private void LoadCaptureProject(Bitmap baseBitmap, ProjectData data, string filePath, bool autoMaximize = true, bool performanceWarning = false)
    {
        _savedFilePath = filePath;
        _canvas.LoadProjectState(baseBitmap, data.Annotations, data.HorizontalGuides, data.VerticalGuides);
        _suppressCloseConfirm = false;
        if (autoMaximize)
            MaybeAutoMaximizeForCapture();
        UpdateCaptureCaption();
        RefreshUi();
        AddRecentFile(filePath);
        if (performanceWarning)
            ShowLargeImagePerformanceBanner(ImageOpenPolicy.EvaluateBitmap(baseBitmap, ImageOpenSource.FilePath));
        else
            _canvas.ShowToolBanner(LocalizationService.Translate("Project opened"));
    }

    private void ShowLargeImagePerformanceBanner(ImageOpenEvaluation eval)
    {
        // Sticky so the user has time to read; the next tool/status banner replaces it.
        _canvas.ShowToolBanner(eval.FormatPerformanceBanner(), sticky: true);
    }

    /// <summary>Records a file path in the app's recent-files list (persists to settings.json
    /// via the running App instance). Silently no-ops when the editor is hosted outside the app.</summary>
    private void AddRecentFile(string? filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath)) return;
        if (System.Windows.Application.Current is App app)
            app.PersistRecentFile(filePath);
    }

    public static void ShowEditorEmptyOrPrompt()
    {
        if (_instance is not null && !_instance.IsDisposed)
        {
            _instance.RestoreAndActivate();
            return;
        }

        var blank = CreateBlankCheckerboard();
        ShowEditor(blank, source: ImageOpenSource.UserImport);
        if (_instance is not null)
        {
            _instance._canvas.IsDefaultBlank = true;
            _instance._canvas.IsBlankCanvas = true;
            _instance.RefreshUi();
            _instance._canvas.Invalidate();
        }
    }

    private static Bitmap CreateBlankCheckerboard(int width = 1024, int height = 768)
    {
        width = Math.Clamp(width, AnnotationCanvas.MinCanvasSize, AnnotationCanvas.MaxCanvasSize);
        height = Math.Clamp(height, AnnotationCanvas.MinCanvasSize, AnnotationCanvas.MaxCanvasSize);
        var blank = new Bitmap(width, height);
        using (var g = Graphics.FromImage(blank))
        {
            var (color1, color2) = UiChrome.CheckerboardColors;
            g.Clear(color1);
            using (var brush = new SolidBrush(color2))
            {
                int size = 16;
                for (int y = 0; y < blank.Height; y += size)
                {
                    for (int x = 0; x < blank.Width; x += size)
                    {
                        if (((x / size) + (y / size)) % 2 == 1)
                        {
                            g.FillRectangle(brush, x, y, size, size);
                        }
                    }
                }
            }
        }
        return blank;
    }

    private static Bitmap CreateSolidBackground(int width, int height, Color color)
    {
        width = Math.Clamp(width, AnnotationCanvas.MinCanvasSize, AnnotationCanvas.MaxCanvasSize);
        height = Math.Clamp(height, AnnotationCanvas.MinCanvasSize, AnnotationCanvas.MaxCanvasSize);
        var bmp = new Bitmap(width, height);
        using (var g = Graphics.FromImage(bmp))
        {
            g.Clear(color);
        }
        return bmp;
    }


    /// <summary>
    /// Brings an already-open editor back to the foreground for a new capture. Windows blocks a
    /// background process from stealing focus, so a brief TopMost toggle is used to reliably pop
    /// the window to the front (without keeping it pinned on top afterwards).
    /// </summary>
    private void RestoreAndActivate()
    {
        if (WindowState == FormWindowState.Minimized)
            WindowState = FormWindowState.Normal;
        if (!Visible)
            Show();

        // If restore races the first-open reveal, make sure we are not stuck at Opacity 0.
        if (_awaitingInitialReveal)
            RevealEditorWhenReady();
        else if (Opacity < 1.0)
            Opacity = 1.0;

        Activate();
        BringToFront();

        bool wasTopMost = TopMost;
        TopMost = true;
        TopMost = wasTopMost;

        Activate();
        _canvas?.Focus();
    }

    public EditorForm(Bitmap captured, string? savedFilePath = null, ImageOpenSource source = ImageOpenSource.Capture)
    {
        if (captured is null) throw new ArgumentNullException(nameof(captured));

        var initial = CreateDocument(new Bitmap(captured), savedFilePath, cloneFrom: null);
        _documents.Add(initial);
        _activeDocument = initial;

        SuspendLayout();
        try
        {
            Icon = WindowIcons.WinForms(WindowIconKind.Editor);
        }
        catch (Exception ex)
        {
            AppDiagnostics.LogWarning("editor.window-icon", $"Failed to load editor icon: {ex.Message}", ex);
            try
            {
                if (Environment.ProcessPath is { } exePath)
                    Icon = System.Drawing.Icon.ExtractAssociatedIcon(exePath);
            }
            catch
            {
            }
        }
        UpdateWindowTitle();
        FormBorderStyle = FormBorderStyle.None;
        DoubleBuffered = true;
        SetStyle(ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.ResizeRedraw, true);
        ClientSize = new Size(DefaultEditorWidth, DefaultEditorHeight);
        MinimumSize = new Size(MinimumEditorWidth, MinimumEditorHeight);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = EditorColors.BgPrimary;
        Font = EditorFonts.Chrome(9f, FontStyle.Regular, DeviceDpi);
        // The window can land on (or be dragged to) a monitor with a different scale; the
        // binding re-anchors the font there instead of letting PMV2 multiply the point size.
        EditorFonts.Bind(this, dpi => EditorFonts.Chrome(9f, FontStyle.Regular, dpi));
        KeyPreview = true;
        // Invisible until Shown finishes maximize + layout (see RevealEditorWhenReady).
        // Matches the Capture Widget pattern: never show an incomplete first frame.
        Opacity = 0;

        var settings = Services.SettingsService.LoadStatic();
        _showTooltips = settings?.EditorShowTooltips ?? true;
        AttachCanvas(_canvas);
        RegisterCanvasMessageFilter();
        _saveStatusTimer.Tick += (_, _) =>
        {
            _saveStatusTimer.Stop();
            RefreshUi();
        };
        _clipboardMonitorTimer.Tick += (_, _) =>
        {
            // Poll the clipboard only while the editor is the active window. A locked
            // clipboard owned by another app would otherwise stall this UI thread.
            if (!Visible || WindowState == FormWindowState.Minimized || Form.ActiveForm != this)
                return;
            try
            {
                if (_pasteButton != null)
                {
                    bool hasImage = Clipboard.ContainsImage();
                    if (_pasteButton.Enabled != hasImage)
                    {
                        _pasteButton.Enabled = hasImage;
                    }
                }
            }
            catch
            {
                // Clipboard might be locked by another application or thread; safely ignore
            }
        };
        _clipboardMonitorTimer.Start();

        WireTabStrip();
        BuildToolbar();
        BuildStatusBar();
        ApplyEntryTool(source);
        // Build the burger menu during initialization so opening it does not incur
        // the cost of constructing and rendering every menu item on the first click.
        _burgerMenu = BuildBurgerMenu();

        var canvasContainer = new EditorCanvasFrame
        {
            Dock = DockStyle.Fill,
            BackColor = EditorColors.BgPrimary,
            Padding = new Padding(EditorCanvasFrame.ContentPadding),
        };

        bool showRulers = settings?.EditorShowRulers ?? true;
        _rulersEnabled = showRulers;
        _canvas.EditorShowRulers = showRulers;

        _topRuler = new HorizontalRuler(_canvas)
        {
            Dock = DockStyle.Fill,
            Visible = showRulers
        };

        _cornerBlock = new RulerCornerBlock(_canvas)
        {
            Dock = DockStyle.Left,
            Width = 28,
            Visible = showRulers
        };

        _tabRow = new Panel
        {
            Dock = DockStyle.Top,
            Height = _tabStrip.PreferredHeight,
            Visible = false,
            BackColor = EditorColors.BgPrimary,
        };
        _tabStrip.Dock = DockStyle.Fill;
        _tabStrip.Visible = false;
        _tabRow.Controls.Add(_tabStrip);

        _rulerRow = new Panel
        {
            Dock = DockStyle.Top,
            Height = 28,
            Visible = showRulers,
            BackColor = EditorColors.BgPrimary,
        };
        _rulerRow.Controls.Add(_topRuler);
        _rulerRow.Controls.Add(_cornerBlock);

        _topRulerContainer = new Panel
        {
            Dock = DockStyle.Top,
            Height = 28,
            Visible = showRulers,
            BackColor = EditorColors.BgPrimary,
        };
        _topRulerContainer.Controls.Add(_rulerRow);
        _topRulerContainer.Controls.Add(_tabRow);

        _leftRuler = new VerticalRuler(_canvas)
        {
            Dock = DockStyle.Left,
            Width = 28,
            Visible = showRulers
        };

        _canvasInner = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = EditorColors.CanvasBg,
            Padding = new Padding(1),
        };
        _canvasInner.Controls.Add(_canvas);
        _canvasInner.Controls.Add(_leftRuler);
        _canvasInner.Controls.Add(_topRulerContainer);
        canvasContainer.Controls.Add(_canvasInner);

        var workArea = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = EditorColors.BgPrimary,
        };
        workArea.Controls.Add(canvasContainer);
        workArea.Controls.Add(_toolbarHost);

        var root = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = EditorColors.BgPrimary,
        };
        root.Controls.Add(workArea);
        root.Controls.Add(_topBarPanel);
        root.Controls.Add(_statusBarPanel);

        var windowFrame = new EditorWindowFrame
        {
            Dock = DockStyle.Fill,
            BackColor = EditorColors.BgPrimary,
            // Owns the outer resize ring so edge hit-tests can bubble to the form (see EditorWindowFrame.WndProc).
            Padding = new Padding(EditorPaint.ResizeHitSize),
        };
        windowFrame.Controls.Add(root);
        Controls.Add(windowFrame);

        AllowDrop = true;
        DragEnter += OnEditorDragEnter;
        DragLeave += OnEditorDragLeave;
        DragDrop += OnEditorDragDrop;

        windowFrame.AllowDrop = true;
        windowFrame.DragEnter += OnEditorDragEnter;
        windowFrame.DragLeave += OnEditorDragLeave;
        windowFrame.DragDrop += OnEditorDragDrop;

        root.AllowDrop = true;
        root.DragEnter += OnEditorDragEnter;
        root.DragLeave += OnEditorDragLeave;
        root.DragDrop += OnEditorDragDrop;

        BuildContextMenus();
        Theme.ModeChanged += OnThemeModeChanged;

        ResumeLayout(false);
        PerformLayout();

        AltF4Exit.Attach(this);
        FormClosing += OnFormClosing;
        Deactivate += (_, _) =>
        {
            _editorTitleClickTimer?.Stop();
            _clipboardMonitorTimer.Stop();
            DismissVisibleHoverTooltips();
        };
        void RefreshActivatedEditor(object? sender, EventArgs e)
        {
            if (IsDisposed || Disposing || !Visible || _canvas.IsDisposed)
                return;
            if (_silentPresentation && WindowState != FormWindowState.Minimized)
                ScheduleEndSilentPresentation();
            RefreshUi();
            _clipboardMonitorTimer.Start();
        }
        Activated += RefreshActivatedEditor;
        FormClosed += (_, _) =>
        {
            Theme.ModeChanged -= OnThemeModeChanged;
            Activated -= RefreshActivatedEditor;
            _editorTitleClickTimer?.Stop();
            _editorTitleClickTimer = null;
            _saveStatusTimer.Stop();
            _saveStatusTimer.Dispose();
            _clipboardMonitorTimer.Stop();
            _clipboardMonitorTimer.Dispose();
            _tooltipTimer?.Stop();
            _tooltipTimer?.Dispose();
            _brandBitmap?.Dispose();
            _hoverToolTip?.Dispose();
            _canvasMenu?.Dispose();
            _imageMenu?.Dispose();
            _annotationMenu?.Dispose();
            _burgerMenu?.Dispose();
            _shareMenu?.Dispose();
            try { _shareCts?.Cancel(); } catch { }
            _shareCts?.Dispose();
            try { _startupSplash?.Dispose(); } catch { }
            _startupSplash = null;
            if (_presentationCloaked && IsHandleCreated)
            {
                try { CyberSnap.Native.Dwm.TrySetCloaked(Handle, false); } catch { }
                _presentationCloaked = false;
            }
            if (ReferenceEquals(_instance, this)) _instance = null;
            UnregisterCanvasMessageFilter();
            DisposeAllDocuments();
        };
        Resize += (_, _) =>
        {
            if (WindowState == FormWindowState.Minimized
                || _lastWindowState == FormWindowState.Minimized)
            {
                DismissVisibleHoverTooltips();
            }

            UpdateWindowStateButton();
            if (!_boundsChangeInProgress)
                UpdateWindowChromeRegion();

            // Minimize/restore does not change layout. RefreshLayoutAndRedraw here is what
            // painted the empty chrome then rebuilt the UI on screen. Skip that — and skip
            // RefreshUi — while a silent (cloaked) presentation is in flight, during a
            // maximize toggle, or when coming back from the taskbar.
            bool skipVisibleRebuild = _silentPresentation
                || _windowStateToggleInProgress
                || _boundsChangeInProgress
                || _lastWindowState == FormWindowState.Minimized;

            if (WindowState != FormWindowState.Minimized
                && !skipVisibleRebuild
                && _canvas != null)
            {
                RefreshUi();
                _canvas.Invalidate();
            }
            _lastWindowState = WindowState;
            UpdateStatusBarResponsiveLayout();
        };
        Shown += OnEditorShownFirstTime;
        DpiChanged += (_, _) =>
        {
            if (IsHandleCreated && !IsDisposed && !Disposing)
                BeginInvoke(new Action(ApplyChromeDpi));
        };
    }

    /// <summary>
    /// Completes first-open layout while Opacity is still 0, then reveals the finished window.
    /// Past flash fixes (WS_EX_COMPOSITED alone) still painted the progressive build because
    /// Show() made the HWND visible before auto-maximize and nested layout finished.
    /// </summary>
    private void OnEditorShownFirstTime(object? sender, EventArgs e)
    {
        // One-shot — subsequent Show/restore must not re-enter the reveal path.
        Shown -= OnEditorShownFirstTime;

        try
        {
            RestoreSavedWindowPlacement();
            MaybeAutoMaximizeForCapture();
            ApplyChromeDpi();
            UpdateWindowChromeRegion();
            RefreshUi();
            UpdateStatusBarResponsiveLayout();

            // Force a full layout + paint pass while still invisible.
            RefreshLayoutAndRedraw();

            // Disable compositing after the initial pass — leaving it on permanently
            // corrupts layout when the window loses/regains focus (known WinForms issue).
            SetComposited(false);
            RefreshLayoutAndRedraw();
        }
        finally
        {
            // Reveal on the next UI turn so the last paint is committed before the user sees it.
            if (IsHandleCreated && !IsDisposed)
                BeginInvoke(new Action(RevealEditorWhenReady));
            else
                RevealEditorWhenReady();
        }
    }

    private void RevealEditorWhenReady()
    {
        if (IsDisposed || Disposing)
            return;

        if (_awaitingInitialReveal)
        {
            _awaitingInitialReveal = false;

            // Drop the STA splash first so it never sits on top of the revealed editor.
            var splash = _startupSplash;
            _startupSplash = null;
            try { splash?.Dispose(); } catch { /* ignore */ }

            try
            {
                if (Opacity < 1.0)
                    Opacity = 1.0;
            }
            catch (Exception ex)
            {
                AppDiagnostics.LogWarning("editor.reveal", $"Failed to set Opacity=1: {ex.Message}", ex);
                try { Opacity = 1.0; } catch { /* last resort ignored */ }
            }
        }

        if (!Visible)
            return;

        Activate();
        BringToFront();
        _canvas?.Focus();
    }

    private void UpdateStatusBarResponsiveLayout()
    {
        if (_hintArea == null) return;
        _hintArea.Visible = _canvas is { ShowHints: true } && ClientSize.Width >= 950;
    }

    private void RefreshLayoutAndRedraw()
    {
        SuspendLayout();
        PerformLayout();
        ResumeLayout(true);
        Invalidate(true);
        Update();
    }

    private void SetComposited(bool enabled)
    {
        if (_enableComposited == enabled)
            return;
        _enableComposited = enabled;
        if (IsHandleCreated && !IsDisposed)
            UpdateStyles();
    }

    /// <summary>
    /// Paint the next taskbar-restore pass off-screen (cloaked + composited).
    /// Maximize/restore of a visible window must not use this — cloaking made
    /// the HWND vanish, and toggling compositing while visible rebuilt chrome
    /// control-by-control.
    /// </summary>
    private void BeginSilentPresentation()
    {
        if (_silentPresentation || IsDisposed || Disposing || !IsHandleCreated)
            return;

        _silentPresentation = true;
        SetComposited(true);

        if (!_awaitingInitialReveal && Opacity >= 1.0)
        {
            CyberSnap.Native.Dwm.TrySetCloaked(Handle, true);
            _presentationCloaked = true;
        }
    }

    private void EndSilentPresentation()
    {
        if (!_silentPresentation)
            return;

        try
        {
            if (IsHandleCreated && !IsDisposed && WindowState != FormWindowState.Minimized)
            {
                Invalidate(true);
                Update();
            }

            SetComposited(false);

            if (_presentationCloaked && IsHandleCreated && !IsDisposed)
                Update();
        }
        finally
        {
            if (_presentationCloaked && IsHandleCreated && !IsDisposed)
                CyberSnap.Native.Dwm.TrySetCloaked(Handle, false);
            _presentationCloaked = false;
            _silentPresentation = false;
            _endPresentationPosted = false;
        }
    }

    private void ScheduleEndSilentPresentation()
    {
        if (!_silentPresentation || _endPresentationPosted || !IsHandleCreated || IsDisposed)
            return;

        _endPresentationPosted = true;
        BeginInvoke(new Action(EndSilentPresentation));
    }

    public void SetShowWelcomeBanner(bool show)
    {
        if (_canvas is null) return;
        _canvas.ShowWelcomeBanner = show;
        _canvas.Invalidate();
    }

    public void SetShowCoordinates(bool show)
    {
        if (_coordsPanel is null) return;
        if (_coordsPanel.Visible == show) return;
        _coordsPanel.Visible = show;
    }

    private void RebuildBrandBitmap()
    {
        var previous = _brandBitmap;
        _brandBitmap = BrandIconPainter.Render(
            BrandIconKind.Editor,
            64,
            Theme.IsDark,
            Theme.IsGray,
            Theme.TintId);
        previous?.Dispose();
    }

    public void ApplyTheme()
    {
        if (InvokeRequired)
        {
            Invoke(new Action(ApplyTheme));
            return;
        }

        BackColor = EditorColors.BgPrimary;
        RebuildBrandBitmap();
        foreach (var document in _documents)
        {
            var canvas = document.Canvas;
            if (canvas.IsDefaultBlank && !canvas.IsDirty)
                canvas.BaseBitmap = CreateBlankCheckerboard(canvas.BaseBitmap.Width, canvas.BaseBitmap.Height);
        }

        UpdateControlTheme(this);
        // Context menus are cached — rebuild them next time so icons/text match the new theme.
        _burgerMenu?.Dispose();
        _burgerMenu = null;
        _canvasMenu?.Dispose();
        _canvasMenu = null;
        _imageMenu?.Dispose();
        _imageMenu = null;
        _annotationMenu?.Dispose();
        _annotationMenu = null;
        RefreshLayoutAndRedraw();
    }

    private void OnThemeModeChanged()
    {
        if (IsDisposed || Disposing || !IsHandleCreated)
            return;

        void RefreshTheme()
        {
            if (IsDisposed || Disposing)
                return;
            try
            {
                ApplyTheme();
            }
            catch (Exception ex)
            {
                AppDiagnostics.LogWarning("editor.theme-refresh", $"Failed to refresh EditorForm theme: {ex.Message}", ex);
            }
        }

        if (InvokeRequired)
        {
            try { BeginInvoke(new Action(RefreshTheme)); }
            catch (InvalidOperationException) when (IsDisposed || !IsHandleCreated) { }
        }
        else
        {
            RefreshTheme();
        }
    }

    private void UpdateControlTheme(Control ctrl)
    {
        foreach (Control child in ctrl.Controls)
        {
            UpdateControlTheme(child);
        }

        if (ctrl is AnnotationCanvas canvas)
        {
            canvas.BackColor = EditorColors.CanvasBg;
            return;
        }

        if (ctrl is EditorZoomHostPanel)
        {
            ctrl.BackColor = EditorColors.TitleBar;
            return;
        }

        if (ctrl.Parent is EditorZoomHostPanel)
        {
            ctrl.BackColor = Color.Transparent;
            return;
        }

        if (ctrl == _toolbarPanel)
        {
            ctrl.BackColor = EditorColors.BgSecondary;
            return;
        }

        if (ctrl == _toolbarHost)
        {
            ctrl.BackColor = EditorColors.BgPrimary;
            return;
        }

        if (ctrl == _editorTitleButton)
        {
            _editorTitleButton.BackColor = EditorColors.TitleBar;
            _editorTitleButton.ForeColor = EditorColors.TextPrimary;
            var hover = Theme.TitleHover;
            var hoverColor = Color.FromArgb(hover.R, hover.G, hover.B);
            _editorTitleButton.FlatAppearance.MouseOverBackColor = hoverColor;
            _editorTitleButton.FlatAppearance.MouseDownBackColor = hoverColor;
            return;
        }

        if (ctrl == _statusBarPanel || ctrl == _topBarPanel)
        {
            ctrl.BackColor = EditorColors.TitleBar;
            return;
        }

        if (ctrl == _titleBarPanel)
        {
            ctrl.BackColor = Color.Transparent;
            return;
        }

        if (ctrl is HorizontalRuler or VerticalRuler or RulerCornerBlock or EditorCanvasFrame or EditorWindowFrame)
        {
            ctrl.BackColor = EditorColors.BgPrimary;
            return;
        }

        if (ctrl is Panel && ctrl.Parent is EditorCanvasFrame)
        {
            ctrl.BackColor = EditorColors.CanvasBg;
            return;
        }

        if (ctrl is FlowLayoutPanel)
        {
            ctrl.BackColor = Color.Transparent;
            return;
        }

        if (ctrl is TableLayoutPanel)
        {
            ctrl.BackColor = Color.Transparent;
            return;
        }

        if (ctrl is DoubleBufferedPanel && ctrl != _statusBarPanel)
        {
            ctrl.BackColor = Color.Transparent;
            return;
        }

        if (ctrl is Panel panel)
        {
            bool inHeaderOrFooter = false;
            var p = panel.Parent;
            while (p != null)
            {
                if (p == _topBarPanel || p == _statusBarPanel)
                {
                    inHeaderOrFooter = true;
                    break;
                }
                p = p.Parent;
            }

            if (inHeaderOrFooter)
                panel.BackColor = Color.Transparent;
            else
                panel.BackColor = EditorColors.BgPrimary;
        }
        else if (ctrl is Label label)
        {
            if (label == _coordsLabel || label == _fileNameLabel || label == _liveStatusLabel)
                label.ForeColor = EditorColors.TextSecondary;
            else
                label.ForeColor = EditorColors.TextPrimary;
        }
    }

    private void LoadCapture(
        Bitmap captured,
        string? savedFilePath,
        bool autoMaximize = true,
        bool showOpenedBanner = true,
        bool performanceWarning = false)
    {
        _savedFilePath = savedFilePath;
        EnsureUntitledNumber(_activeDocument);
        _canvas.ResetState(new Bitmap(captured));
        _activeDocument.ResetScaleBaseline();
        _suppressCloseConfirm = false;
        // Auto-maximize is desirable for real captures/opened files (show the whole image),
        // but not for the blank "New" document — the user didn't ask to resize the window.
        if (autoMaximize)
            MaybeAutoMaximizeForCapture();
        UpdateCaptureCaption();
        RefreshUi();
        if (performanceWarning)
        {
            ShowLargeImagePerformanceBanner(ImageOpenPolicy.EvaluateBitmap(captured, ImageOpenSource.Capture));
        }
        else if (!string.IsNullOrEmpty(savedFilePath) && showOpenedBanner)
        {
            _canvas.ShowToolBanner(LocalizationService.Translate("Image opened"));
        }
    }

    private void OnCanvasMouseMove(object? sender, MouseEventArgs e)
    {
        if (_coordsPanel is not { Visible: true }) return;
        var img = _canvas.PointFromScreenToImage(e.Location);
        var text = $"{img.X}, {img.Y}";
        if (_coordsLabel.Text != text)
            _coordsLabel.Text = text;
    }

    private void OnCanvasStateChanged(object? sender, EventArgs e)
    {
        // If the user switched away from Emoji, close the picker immediately so the
        // next click on a tool button is never consumed by picker deactivation.
        if (_canvas.ActiveTool != AnnotationCanvas.CanvasTool.Emoji
            && _emojiPicker is { IsDisposed: false })
        {
            _emojiPicker.Close();
        }
        RefreshUi();
    }

    private void UpdateWindowTitle()
    {
        if (IsDisposed) return;
        var document = _activeDocument;
        var fileName = string.IsNullOrWhiteSpace(document?.SavedFilePath)
            ? null
            : Path.GetFileName(document.SavedFilePath);
        Text = WindowTitles.EditorTitle(fileName, document?.IsDirty == true);
    }

    private void RefreshUi()
    {
        if (IsDisposed || Disposing || _canvas.IsDisposed)
            return;

        UpdateWindowTitle();
        UpdateZoomStatus();
        UpdateScaleControls();
        UpdateToolButtonState();
        UpdateCaptureCaption();
        UpdateLiveStatusText();
        RefreshTabStrip();
    }

    private void OnFormClosing(object? sender, FormClosingEventArgs e)
    {
        if (_emojiPicker is { IsDisposed: false })
            _emojiPicker.Close();
        if (_canvas is { IsDisposed: false })
            _canvas.CommitPendingText();
        if (_suppressCloseConfirm)
        {
            SaveWindowPlacement();
            return;
        }
        if (!PromptSaveAllDirtyDocuments())
        {
            e.Cancel = true;
            return;
        }
        SaveWindowPlacement();
    }

    /// <summary>
    /// Persists the window placement so reopening restores the user's size and
    /// manual-maximize state instead of defaults + auto-maximize. The editor uses a
    /// manual maximize (bounds set to the work area, FormWindowState stays Normal),
    /// so the flag and the pre-maximize bounds are what get stored.
    /// </summary>
    private void SaveWindowPlacement()
    {
        try
        {
            bool minimized = WindowState == FormWindowState.Minimized;
            bool maximized = _isManualMaximized;
            var bounds = minimized ? RestoreBounds : Bounds;
            if (maximized && _restoreBounds.Width > 0 && _restoreBounds.Height > 0)
                bounds = _restoreBounds;
            if (bounds.Width <= 0 || bounds.Height <= 0)
                return;
            SettingsService.SaveEditorWindowPlacement(
                bounds.X, bounds.Y, bounds.Width, bounds.Height, maximized && !minimized);
        }
        catch { }
    }

    /// <summary>
    /// Restores the persisted placement before first reveal (window still at Opacity 0).
    /// A restored size counts as user-sized, so the capture auto-maximize leaves it alone.
    /// </summary>
    private void RestoreSavedWindowPlacement()
    {
        try
        {
            var saved = SettingsService.LoadStatic();
            if (saved is null || saved.EditorWindowWidth <= 0 || saved.EditorWindowHeight <= 0)
                return;
            var rect = new Rectangle(
                (int)saved.EditorWindowLeft,
                (int)saved.EditorWindowTop,
                (int)saved.EditorWindowWidth,
                (int)saved.EditorWindowHeight);

            Screen? target = null;
            foreach (var screen in Screen.AllScreens)
            {
                if (screen.WorkingArea.IntersectsWith(rect))
                {
                    target = screen;
                    break;
                }
            }
            if (target is null)
                return;

            var bounds = NormalizeRestoredBounds(rect, target.WorkingArea, MinimumSize);
            StartPosition = FormStartPosition.Manual;
            Bounds = bounds;
            _restoreBounds = bounds;
            _userRestoredWindow = true;
            if (saved.EditorWindowMaximized)
                ApplyManualMaximize(userInitiated: false);
        }
        catch { }
    }

    /// <summary>
    /// Shows a 3-button "Save changes to {document}?" dialog.
    /// Returns true when the caller should proceed (user saved or chose Don't Save),
    /// false when the user cancelled.
    /// </summary>
    private bool PromptSaveChanges(string? customTitle = null, string? customMessage = null)
    {
        if (WindowState == FormWindowState.Minimized)
            WindowState = FormWindowState.Normal;

        var docName = string.IsNullOrWhiteSpace(_savedFilePath)
            ? LocalizationService.Translate("Untitled")
            : TruncateDocName(Path.GetFileName(_savedFilePath), 36);
        
        var title = customTitle ?? LocalizationService.Translate("Unsaved changes");
        var message = customMessage ?? string.Format(
            LocalizationService.Translate("Save changes to {0}?"), docName);

        var result = ThemedConfirmDialog.SavePrompt(
            Handle,
            title,
            message);

        switch (result)
        {
            case SavePromptResult.Save:
                return DoSave();
            case SavePromptResult.DontSave:
                return true;
            default: // Cancel
                return false;
        }
    }

    private static string TruncateDocName(string name, int maxLength)
    {
        if (name.Length <= maxLength) return name;
        var ext = Path.GetExtension(name);
        var stem = Path.GetFileNameWithoutExtension(name);
        int keepLen = maxLength - ext.Length - 1; // 1 for the ellipsis char
        if (keepLen < 4) keepLen = 4;
        return stem[..keepLen] + "\u2026" + ext;
    }

    // ── Actions invoked by the toolbar ─────────────────────────────────────

    private bool DoSave()
    {
        _canvas.CommitPendingText();
        if (!_canvas.IsDirty || _canvas.IsDefaultBlank) return true;
        try
        {
            if (!string.IsNullOrWhiteSpace(_savedFilePath) && _savedFilePath.EndsWith(".csnp", StringComparison.OrdinalIgnoreCase))
            {
                return DoSaveProject(_savedFilePath);
            }

            return DoSaveProjectAs();
        }
        catch (Exception ex)
        {
            ThemedConfirmDialog.Alert(Handle, LocalizationService.Translate("Save failed"), ex.Message, error: true);
            return false;
        }
    }

    private bool DoSaveProject(string filePath)
    {
        _canvas.CommitPendingText();
        try
        {
            CanvasProjectService.SaveProject(
                filePath,
                _canvas.BaseBitmap,
                _canvas.Annotations,
                _canvas.HorizontalGuides,
                _canvas.VerticalGuides);

            _savedFilePath = filePath;
            _canvas.AcceptSavedProjectState();
            NotifyHistoryEditedCaptureSaved(filePath, _canvas.BaseBitmap.Width, _canvas.BaseBitmap.Height);
            UpdateCaptureCaption();
            RefreshUi();
            ShowSaveStatus(filePath);
            AddRecentFile(filePath);

            var fileName = Path.GetFileName(filePath);
            var toastTitle = filePath.EndsWith(".csnp", StringComparison.OrdinalIgnoreCase)
                ? LocalizationService.Translate("Project saved")
                : LocalizationService.Translate("Image saved");
            var toastBody = string.Format(LocalizationService.Translate("Saved: {0}"), fileName);
            ToastWindow.Show(toastTitle, toastBody, filePath);
            _canvas.ShowToolBanner(toastTitle);
            return true;
        }
        catch (Exception ex)
        {
            ThemedConfirmDialog.Alert(Handle, LocalizationService.Translate("Save failed"), ex.Message, error: true);
            return false;
        }
    }

    private bool DoSaveProjectAs()
    {
        _canvas.CommitPendingText();
        using var dlg = new SaveFileDialog
        {
            Title = LocalizationService.Translate("Save project as..."),
            Filter = $"{LocalizationService.Translate("CyberSnap Project")} (*.csnp)|*.csnp",
            FileName = string.IsNullOrWhiteSpace(_savedFilePath)
                ? $"CyberSnap_Editor_{DateTime.Now:yyyyMMdd_HHmmss}.csnp"
                : Path.ChangeExtension(Path.GetFileName(_savedFilePath), ".csnp"),
            DefaultExt = ".csnp",
        };
        if (dlg.ShowDialog(this) != DialogResult.OK) return false;
        return DoSaveProject(dlg.FileName);
    }

    private void DoSaveAs()
    {
        var s = Services.SettingsService.LoadStatic();
        bool prefJpg = s?.EditorExportFormat == 1;
        bool prefPdf = s?.EditorExportFormat == 2;
        string ext = prefPdf ? ".pdf" : (prefJpg ? ".jpg" : ".png");
        DoSaveAsWithExtension(ext);
    }

    private void ExportAsPdfFlow(Bitmap output)
    {
        var options = ThemedPdfExportDialog.Show(Handle, output);
        if (options == null) return; // Cancelled by user

        string filter = ExportFilter("Portable Document Format", "PNG", "JPEG");
        string defaultName = string.IsNullOrWhiteSpace(_savedFilePath)
            ? $"CyberSnap_PDF_{DateTime.Now:yyyyMMdd_HHmmss}.pdf"
            : Path.GetFileNameWithoutExtension(_savedFilePath) + ".pdf";

        using var dlg = new SaveFileDialog
        {
            Title = LocalizationService.Translate("Export canvas as..."),
            Filter = filter,
            FileName = defaultName,
            DefaultExt = ".pdf",
        };
        if (dlg.ShowDialog(this) != DialogResult.OK) return;

        if (dlg.FileName.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase))
        {
            SaveAsPdf(output, dlg.FileName, options);
        }
        else
        {
            try
            {
                SaveRenderedBitmap(output, dlg.FileName);
                FinishSuccessfulSave(output, dlg.FileName);
            }
            catch (Exception ex)
            {
                ThemedConfirmDialog.Alert(Handle, LocalizationService.Translate("Save failed"), ex.Message, error: true);
            }
        }
    }

    private void DoSaveAsWithExtension(string ext)
    {
        bool isPdf = ext.Equals(".pdf", StringComparison.OrdinalIgnoreCase);
        if (isPdf)
        {
            try
            {
                using var output = _canvas.RenderFinal();
                ExportAsPdfFlow(output);
            }
            catch (Exception ex)
            {
                ThemedConfirmDialog.Alert(Handle, LocalizationService.Translate("Save failed"), ex.Message, error: true);
            }
            return;
        }

        bool isJpg = ext.Equals(".jpg", StringComparison.OrdinalIgnoreCase) || ext.Equals(".jpeg", StringComparison.OrdinalIgnoreCase);

        string filter = isJpg
            ? ExportFilter("JPEG", "PNG", "Portable Document Format")
            : ExportFilter("PNG", "JPEG", "Portable Document Format");

        string prefix = isJpg ? "JPG" : "PNG";
        string defaultName;
        if (string.IsNullOrWhiteSpace(_savedFilePath))
        {
            defaultName = $"CyberSnap_{prefix}_{DateTime.Now:yyyyMMdd_HHmmss}{ext}";
        }
        else
        {
            defaultName = Path.GetFileNameWithoutExtension(_savedFilePath) + $"_edited{ext}";
        }

        using var dlg = new SaveFileDialog
        {
            Title = LocalizationService.Translate("Export canvas as..."),
            Filter = filter,
            FileName = defaultName,
            DefaultExt = ext,
        };
        if (dlg.ShowDialog(this) != DialogResult.OK) return;

        try
        {
            using var output = _canvas.RenderFinal();
            if (dlg.FileName.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase))
            {
                SaveAsPdf(output, dlg.FileName);
            }
            else
            {
                SaveRenderedBitmap(output, dlg.FileName);
                FinishSuccessfulSave(output, dlg.FileName);
            }
        }
        catch (Exception ex)
        {
            ThemedConfirmDialog.Alert(Handle, LocalizationService.Translate("Save failed"), ex.Message, error: true);
        }
    }

    private void DoSaveAs(Bitmap output)
    {
        var s = Services.SettingsService.LoadStatic();
        bool prefJpg = s?.EditorExportFormat == 1;
        bool prefPdf = s?.EditorExportFormat == 2;
        string ext = prefPdf ? ".pdf" : (prefJpg ? ".jpg" : ".png");
        string filter = prefPdf
            ? ExportFilter("Portable Document Format", "PNG", "JPEG")
            : (prefJpg
                ? ExportFilter("JPEG", "PNG", "Portable Document Format")
                : ExportFilter("PNG", "JPEG", "Portable Document Format"));

        string prefix = prefPdf ? "PDF" : (prefJpg ? "JPG" : "PNG");
        string defaultName;
        if (string.IsNullOrWhiteSpace(_savedFilePath))
        {
            defaultName = $"CyberSnap_{prefix}_{DateTime.Now:yyyyMMdd_HHmmss}{ext}";
        }
        else
        {
            defaultName = prefPdf && !_savedFilePath.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase)
                ? Path.GetFileNameWithoutExtension(_savedFilePath) + ".pdf"
                : Path.GetFileNameWithoutExtension(_savedFilePath) + $"_edited{ext}";
        }

        using var dlg = new SaveFileDialog
        {
            Title = LocalizationService.Translate("Export canvas as..."),
            Filter = filter,
            FileName = defaultName,
            DefaultExt = ext,
        };
        if (dlg.ShowDialog(this) != DialogResult.OK) return;

        try
        {
            if (dlg.FileName.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase))
            {
                SaveAsPdf(output, dlg.FileName);
            }
            else
            {
                SaveRenderedBitmap(output, dlg.FileName);
                FinishSuccessfulSave(output, dlg.FileName);
            }
        }
        catch (Exception ex)
        {
            ThemedConfirmDialog.Alert(Handle, LocalizationService.Translate("Save failed"), ex.Message, error: true);
        }
    }

    private static string ExportFilter(string first, string second, string third)
    {
        static string Describe(string key) => key == "Portable Document Format"
            ? $"{LocalizationService.Translate(key)} (*.pdf)"
            : LocalizationService.Translate(key);
        static string Extension(string key) => key switch
        {
            "Portable Document Format" => "pdf",
            "JPEG" => "jpg",
            _ => "png",
        };
        return $"{Describe(first)}|*.{Extension(first)}|{Describe(second)}|*.{Extension(second)}|{Describe(third)}|*.{Extension(third)}";
    }

    private void SaveAsPdf(Bitmap bitmap, string filePath)
    {
        var options = ThemedPdfExportDialog.Show(Handle, bitmap);
        if (options == null) return; // Cancelled by user
        SaveAsPdf(bitmap, filePath, options);
    }

    private void SaveAsPdf(Bitmap bitmap, string filePath, PdfExportOptions options)
    {
        try
        {
            using (var document = new PdfSharp.Pdf.PdfDocument())
            {
                document.Info.Title = options.Title;
                document.Info.Author = options.Author;
                document.Info.Keywords = options.Tags;

                var page = document.AddPage();

                // Determine size & orientation
                if (options.PageSize == "Fit")
                {
                    double imgWPoints = bitmap.Width * 0.75;
                    double imgHPoints = bitmap.Height * 0.75;
                    page.Width = PdfSharp.Drawing.XUnit.FromPoint(imgWPoints);
                    page.Height = PdfSharp.Drawing.XUnit.FromPoint(imgHPoints);
                }
                else
                {
                    if (options.PageSize == "A4")
                        page.Size = PdfSharp.PageSize.A4;
                    else if (options.PageSize == "Legal")
                        page.Size = PdfSharp.PageSize.Legal;
                    else if (options.PageSize == "A3")
                        page.Size = PdfSharp.PageSize.A3;
                    else
                        page.Size = PdfSharp.PageSize.Letter;

                    page.Orientation = options.Orientation == "Landscape"
                        ? PdfSharp.PageOrientation.Landscape
                        : PdfSharp.PageOrientation.Portrait;
                }

                // Margins in points (1 cm = 28.346 pt)
                double leftMargin = options.PageSize == "Fit" ? 0 : options.MarginLeft * 28.346;
                double rightMargin = options.PageSize == "Fit" ? 0 : options.MarginRight * 28.346;
                double topMargin = options.PageSize == "Fit" ? 0 : options.MarginTop * 28.346;
                double bottomMargin = options.PageSize == "Fit" ? 0 : options.MarginBottom * 28.346;

                double printableW = page.Width.Point - leftMargin - rightMargin;
                double printableH = page.Height.Point - topMargin - bottomMargin;

                if (printableW <= 0) printableW = 10;
                if (printableH <= 0) printableH = 10;

                using (var ms = new MemoryStream())
                {
                    bitmap.Save(ms, System.Drawing.Imaging.ImageFormat.Png);
                    ms.Position = 0;
                    using (var xImage = PdfSharp.Drawing.XImage.FromStream(ms))
                    {
                        double imgWPoints = bitmap.Width * 0.75;
                        double imgHPoints = bitmap.Height * 0.75;

                        bool shouldSpan = options.PageSize != "Fit" && options.ImageLayout == "Span" && 
                            (options.FitToPage ? (imgHPoints * (printableW / imgWPoints) > printableH) : (imgHPoints > printableH));

                        if (shouldSpan)
                        {
                            // Slice vertically across pages
                            double scale = options.FitToPage ? (printableW / imgWPoints) : 1.0;
                            double yOffset = 0;
                            bool firstPage = true;

                            while (yOffset < imgHPoints)
                            {
                                if (!firstPage)
                                    page = PdfExportPages.AddLikeFirstPage(document);
                                firstPage = false;

                                var gfx = PdfSharp.Drawing.XGraphics.FromPdfPage(page);
                                double maxSliceHImage = printableH / scale;
                                double currentSliceHImage = Math.Min(imgHPoints - yOffset, maxSliceHImage);

                                double destW = options.FitToPage ? printableW : imgWPoints;
                                double destH = currentSliceHImage * scale;

                                gfx.DrawImage(xImage,
                                    new PdfSharp.Drawing.XRect(leftMargin, topMargin, destW, destH),
                                    new PdfSharp.Drawing.XRect(0, yOffset / 0.75, bitmap.Width, currentSliceHImage / 0.75),
                                    PdfSharp.Drawing.XGraphicsUnit.Point);

                                yOffset += currentSliceHImage;
                            }
                        }
                        else
                        {
                            // Fit/Draw on page
                            var gfx = PdfSharp.Drawing.XGraphics.FromPdfPage(page);
                            double drawW = imgWPoints;
                            double drawH = imgHPoints;

                            if (options.PageSize != "Fit" && options.FitToPage)
                            {
                                double scale = Math.Min(printableW / imgWPoints, printableH / imgHPoints);
                                drawW *= scale;
                                drawH *= scale;
                            }

                            double destX = leftMargin + (printableW - drawW) / 2;
                            double destY = topMargin + (printableH - drawH) / 2;

                            gfx.DrawImage(xImage, destX, destY, drawW, drawH);
                        }
                    }
                }

                document.Save(filePath);
            }

            FinishSuccessfulSave(bitmap, filePath);
        }
        catch (Exception ex)
        {
            ThemedConfirmDialog.Alert(Handle, LocalizationService.Translate("PDF Export failed"), ex.Message, error: true);
        }
    }

    private static void SaveRenderedBitmap(Bitmap output, string filePath)
    {
        if (filePath.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase) ||
            filePath.EndsWith(".jpeg", StringComparison.OrdinalIgnoreCase))
        {
            output.Save(filePath, ImageFormat.Jpeg);
            return;
        }

        CaptureOutputService.SavePng(output, filePath);
    }

    /// <summary>
    /// Finishes an export copy (PNG/JPG/PDF). The rendered file is written, but the
    /// working document keeps its vector annotations, undo history, dirty state and
    /// project path so exporting never flattens or rebinds the open project.
    /// </summary>
    private void FinishSuccessfulSave(Bitmap output, string filePath)
    {
        bool isPdf = filePath.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase);
        if (!isPdf)
        {
            NotifyHistoryEditedCaptureSaved(filePath, output.Width, output.Height);
        }

        UpdateCaptureCaption();
        RefreshUi();
        ShowSaveStatus(filePath);

        var fileName = Path.GetFileName(filePath);
        var toastTitle = isPdf
            ? LocalizationService.Translate("PDF exported")
            : LocalizationService.Translate("Image exported");
        var toastBody = string.Format(LocalizationService.Translate("Saved: {0}"), fileName);
        bool isPngOrJpg = filePath.EndsWith(".png", StringComparison.OrdinalIgnoreCase) ||
                          filePath.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase) ||
                          filePath.EndsWith(".jpeg", StringComparison.OrdinalIgnoreCase);

        if (isPdf || isPngOrJpg)
        {
            toastBody += "\n" + LocalizationService.Translate("Click to open");
        }

        if (isPngOrJpg)
        {
            ToastWindow.Show(new ToastSpec
            {
                Title = toastTitle,
                Body = toastBody,
                FilePath = filePath,
                ClickActionUrl = filePath,
                ClickActionLabel = LocalizationService.Translate("Click to open in default viewer"),
                IsSystemMessage = true
            });
        }
        else
        {
            ToastWindow.Show(toastTitle, toastBody, filePath);
        }

        // Show native action banner
        string bannerMsg = isPdf
            ? LocalizationService.Translate("PDF exported")
            : LocalizationService.Translate("Image exported");
        _canvas.ShowToolBanner(bannerMsg);
    }

    private static void NotifyHistoryEditedCaptureSaved(string filePath, int width, int height)
    {
        if (System.Windows.Application.Current is CyberSnap.App app)
            app.NotifyEditedCaptureSaved(filePath, width, height);
    }

    private void ShowSaveStatus(string filePath)
    {
        _saveStatusTimer.Stop();
        _saveStatusTimer.Start();
    }

    private void DoNew()
    {
        _canvas.CommitPendingText();
        if (ShouldReplaceActiveDocument)
        {
            if (_canvas.IsDirty && !PromptSaveChanges())
                return;
            ResetActiveToBlank();
            return;
        }

        OpenBlankTab();
    }

    /// <summary>Closes the current document tab, or resets to a blank canvas when only one is open.</summary>
    private void DoCloseDocument() => CloseActiveTab();

    private void DoResizeCanvas()
    {
        _canvas.CommitPendingText();
        int curW = _canvas.BaseBitmap.Width;
        int curH = _canvas.BaseBitmap.Height;
        var result = ThemedResizeDialog.Show(Handle, curW, curH);
        if (result is null) return;

        // ResizeCanvas handles the blank-document case itself (regenerates the checkerboard
        // via BlankBitmapFactory), so a single call covers both blank and real images.
        _canvas.ResizeCanvas(result.Width, result.Height, result.ScaleContent, result.Anchor);
    }

    private void DoTransformCanvas(Models.Commands.CanvasTransformKind kind)
    {
        _canvas.CommitPendingText();
        // Flatten only matters when there are editable layers; skip the dialog otherwise.
        if (_canvas.Annotations.Count > 0)
        {
            var s = Services.SettingsService.LoadStatic();
            if (s?.EditorSuppressTransformFlattenConfirm != true)
            {
                var title = LocalizationService.Translate("Transform canvas");
                var message = LocalizationService.Translate(
                    "This will flatten all annotations into the image. They will no longer be editable separately. Continue?");
                bool confirmed = ThemedConfirmDialog.Confirm(
                    Handle, title, message, out bool dontShowAgain,
                    primaryText: LocalizationService.Translate("Transform"),
                    secondaryText: LocalizationService.Translate("Cancel"),
                    danger: false,
                    iconId: "warning");
                if (dontShowAgain && System.Windows.Application.Current is CyberSnap.App app)
                    app.PersistEditorSuppressTransformFlattenConfirm(true);
                if (!confirmed)
                    return;
            }
        }

        _canvas.TransformCanvas(kind);
        RefreshUi();
        _canvas.ShowToolBanner(TransformBannerText(kind));
    }

    private static string TransformBannerText(Models.Commands.CanvasTransformKind kind) => kind switch
    {
        Models.Commands.CanvasTransformKind.Rotate90Clockwise => LocalizationService.Translate("Rotated 90° →"),
        Models.Commands.CanvasTransformKind.Rotate90CounterClockwise => LocalizationService.Translate("Rotated 90° ←"),
        Models.Commands.CanvasTransformKind.Rotate180 => LocalizationService.Translate("Rotated 180°"),
        Models.Commands.CanvasTransformKind.FlipHorizontal => LocalizationService.Translate("Flipped horizontally ↔"),
        Models.Commands.CanvasTransformKind.FlipVertical => LocalizationService.Translate("Flipped vertically ↕"),
        _ => LocalizationService.Translate("Canvas transformed"),
    };

    private void DoNewCanvas()
    {
        _canvas.CommitPendingText();
        if (ShouldReplaceActiveDocument && _canvas.IsDirty)
        {
            if (!PromptSaveChanges())
                return;
        }

        var result = ThemedNewCanvasDialog.Show(Handle);
        if (result is null) return;

        var blank = result.BackgroundColor is { } bg
             ? CreateSolidBackground(result.Width, result.Height, bg)
             : CreateBlankCheckerboard(result.Width, result.Height);

        if (ShouldReplaceActiveDocument)
        {
            LoadCapture(blank, null, autoMaximize: false);
            blank.Dispose();
            _canvas.IsDefaultBlank = true;
            _canvas.IsBlankCanvas = true;
            _canvas.ZoomFit();
            _canvas.DismissWelcomeOverlay();
            _canvas.Invalidate();
            _canvas.ShowToolBanner(LocalizationService.Translate("New canvas created"));
            return;
        }

        OpenBlankTab(blank);
        _canvas.ShowToolBanner(LocalizationService.Translate("New canvas created"));
    }

    private void DoOpen()
    {
        _canvas.CommitPendingText();
        using (var dlg = new OpenFileDialog
        {
            Filter = $"{LocalizationService.Translate("All Supported Files")} (*.csnp, *.png, *.jpg...)|*.csnp;*.png;*.jpg;*.jpeg;*.bmp;*.webp|" +
                     $"{LocalizationService.Translate("CyberSnap Project")} (*.csnp)|*.csnp|" +
                     $"{LocalizationService.Translate("Image Files")}|*.png;*.jpg;*.jpeg;*.bmp;*.webp|" +
                     $"{LocalizationService.Translate("All Files")} (*.*)|*.*",
            Title = LocalizationService.Translate("Open a CyberSnap project or image")
        })
        {
            if (dlg.ShowDialog(this) == DialogResult.OK)
            {
                try
                {
                    if (dlg.FileName.EndsWith(".csnp", StringComparison.OrdinalIgnoreCase))
                    {
                        var sizeEval = ImageOpenPolicy.EvaluateFileSize(dlg.FileName, ImageOpenSource.UserImport);
                        if (!sizeEval.IsAllowed)
                        {
                            ThemedConfirmDialog.Alert(Handle, sizeEval.ErrorTitle, sizeEval.FormatErrorMessage(), error: true);
                            return;
                        }

                        var (baseBitmap, projectData) = CanvasProjectService.LoadProject(dlg.FileName);
                        var dimEval = ImageOpenPolicy.EvaluateBitmap(baseBitmap, ImageOpenSource.UserImport, sizeEval.FileSizeBytes);
                        if (!dimEval.IsAllowed)
                        {
                            baseBitmap.Dispose();
                            ThemedConfirmDialog.Alert(Handle, dimEval.ErrorTitle, dimEval.FormatErrorMessage(), error: true);
                            return;
                        }

                        OpenProjectInTab(baseBitmap, projectData, dlg.FileName, autoMaximize: true, performanceWarning: dimEval.ShouldWarn);
                    }
                    else
                    {
                        var eval = ImageOpenPolicy.EvaluateAndLoad(
                            dlg.FileName,
                            ImageOpenSource.UserImport,
                            LoadDecoupledBitmap,
                            out var captured);
                        if (!eval.IsAllowed || captured is null)
                        {
                            ThemedConfirmDialog.Alert(Handle, eval.ErrorTitle, eval.FormatErrorMessage(), error: true);
                            return;
                        }

                        OpenDocumentInTab(captured, dlg.FileName, autoMaximize: true, performanceWarning: eval.ShouldWarn, ImageOpenSource.UserImport);
                        captured.Dispose();
                        AddRecentFile(dlg.FileName);
                    }
                }
                catch (Exception ex)
                {
                    ThemedConfirmDialog.Alert(Handle, LocalizationService.Translate("Error loading image"), ex.Message, error: true);
                }
            }
        }
    }


    /// <summary>Decodes a WebP image using Windows Imaging Component (WIC),
    /// re-encodes to PNG in memory, then loads as a GDI+ Bitmap to avoid
    /// pixel-format mismatch issues.</summary>
    private static Bitmap DecodeWebP(string filePath)
    {
        using var stream = new FileStream(filePath, FileMode.Open, FileAccess.Read);
        var decoder = BitmapDecoder.Create(
            stream,
            BitmapCreateOptions.PreservePixelFormat,
            BitmapCacheOption.OnLoad);

        var frame = decoder.Frames[0];

        // Re-encode to PNG via WPF to normalize the pixel format, then load with GDI+
        var pngEncoder = new PngBitmapEncoder();
        pngEncoder.Frames.Add(BitmapFrame.Create(frame));
        var pngStream = new MemoryStream();
        pngEncoder.Save(pngStream);
        pngStream.Position = 0;
        return new Bitmap(pngStream);
    }

    private static Bitmap LoadDecoupledBitmap(string filePath)
    {
        var ext = Path.GetExtension(filePath).ToLowerInvariant();
        if (ext == ".webp")
        {
            return DecodeWebP(filePath);
        }
        else
        {
            var bytes = File.ReadAllBytes(filePath);
            var ms = new MemoryStream(bytes);
            return new Bitmap(ms);
        }
    }

    private void DoCopy()
    {
        try
        {
            using var output = _canvas.RenderFinal();
            if (!ClipboardService.CopyImageToClipboard(output))
                throw new InvalidOperationException(LocalizationService.Translate("Clipboard copy failed."));

            var toastTitle = LocalizationService.Translate("System Message");
            var toastBody = LocalizationService.Translate("Copied image to clipboard");
            ToastWindow.Show(toastTitle, toastBody, _savedFilePath);
        }
        catch (Exception ex)
        {
            ThemedConfirmDialog.Alert(Handle, LocalizationService.Translate("Copy failed"), ex.Message, error: true);
        }
    }

    private void DoCopyFile()
    {
        try
        {
            if (string.IsNullOrWhiteSpace(_savedFilePath) || !File.Exists(_savedFilePath))
            {
                ToastWindow.Show(
                    LocalizationService.Translate("System Message"),
                    LocalizationService.Translate("Save the file before copying it."));
                return;
            }

            ClipboardService.CopyFileToClipboard(_savedFilePath);

            var toastTitle = LocalizationService.Translate("System Message");
            var toastBody = LocalizationService.Translate("Copied file to clipboard");
            ToastWindow.Show(toastTitle, toastBody, _savedFilePath);
        }
        catch (Exception ex)
        {
            ThemedConfirmDialog.Alert(Handle, LocalizationService.Translate("Copy failed"), ex.Message, error: true);
        }
    }

    private void DoCopyFileName() =>
        CopyPathText(
            !string.IsNullOrWhiteSpace(_savedFilePath) ? Path.GetFileName(_savedFilePath) : null,
            "Copied file name to clipboard");

    private void DoCopyPath() => CopyPathText(_savedFilePath, "Copied path to clipboard");

    private void CopyPathText(string? text, string toastKey)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(text)
                || string.IsNullOrWhiteSpace(_savedFilePath)
                || !File.Exists(_savedFilePath))
            {
                ToastWindow.Show(
                    LocalizationService.Translate("System Message"),
                    LocalizationService.Translate("Save the file before copying it."));
                return;
            }

            ClipboardService.CopyTextToClipboard(text);
            ToastWindow.Show(
                LocalizationService.Translate("System Message"),
                LocalizationService.Translate(toastKey),
                _savedFilePath);
        }
        catch (Exception ex)
        {
            ThemedConfirmDialog.Alert(Handle, LocalizationService.Translate("Copy failed"), ex.Message, error: true);
        }
    }

    /// <summary>Shared Copy submenu (image / file / file name / path) for the image
    /// context menu and the burger menu. File-bound rows hide when unsaved.</summary>
    private ToolStripMenuItem BuildCopySubmenu()
    {
        var submenu = WindowsMenuRenderer.Submenu(LocalizationService.Translate("Copy"), showImages: true, iconId: "copy");

        var imageItem = WindowsMenuRenderer.Item(LocalizationService.Translate("Copy image"), shortcut: "Ctrl+C");
        var fileItem = WindowsMenuRenderer.Item(LocalizationService.Translate("Copy file"), shortcut: "Ctrl+Shift+C");
        var nameItem = WindowsMenuRenderer.Item(LocalizationService.Translate("Copy file name"));
        var pathItem = WindowsMenuRenderer.Item(LocalizationService.Translate("Copy path"));
        imageItem.Click += (_, _) => DoCopy();
        fileItem.Click += (_, _) => DoCopyFile();
        nameItem.Click += (_, _) => DoCopyFileName();
        pathItem.Click += (_, _) => DoCopyPath();

        submenu.DropDownItems.Add(imageItem);
        submenu.DropDownItems.Add(fileItem);
        submenu.DropDownItems.Add(nameItem);
        submenu.DropDownItems.Add(pathItem);
        submenu.Tag = new ToolStripMenuItem[] { fileItem, nameItem, pathItem };
        WindowsMenuRenderer.NormalizeDropDownWidths(submenu, minWidth: 200);
        UpdateCopySubmenuVisibility(submenu);
        return submenu;
    }

    private void UpdateCopySubmenuVisibility(ToolStripMenuItem submenu)
    {
        // Disabled, never hidden: a lone item in a submenu reads as broken,
        // while greyed rows explain themselves and justify the submenu.
        bool hasPath = !string.IsNullOrWhiteSpace(_savedFilePath) && File.Exists(_savedFilePath);
        if (submenu.Tag is ToolStripMenuItem[] fileItems)
        {
            foreach (var item in fileItems)
                item.Enabled = hasPath;
        }
    }

    private void DoShare(UploadProviderKind? providerOverride = null)
    {
        if (_shareInProgress) return;
        _canvas.CommitPendingText();
        _ = RunShareAsync(providerOverride);
    }

    private async Task RunShareAsync(UploadProviderKind? providerOverride)
    {
        var settings = SettingsService.LoadStatic() ?? new AppSettings();
        var provider = providerOverride ?? ImageUploadService.GetDefaultProvider(settings);

        if (!ImageShareFlow.ConfirmThirdPartyUploadIfNeeded(null, Handle, provider, settings))
            return;

        _shareInProgress = true;
        SetShareButtonsEnabled(false);
        _shareCts?.Cancel();
        _shareCts = new CancellationTokenSource();
        var cts = _shareCts;

        try
        {
            using var output = _canvas.RenderFinal();
            var result = await ImageShareFlow.ShareBitmapAsync(output, provider, cts.Token)
                .ConfigureAwait(true);
            ImageShareFlow.PresentResult(result, settings);
        }
        catch (OperationCanceledException)
        {
            ToastWindow.Show(
                LocalizationService.Translate("Upload cancelled"),
                "");
        }
        catch (Exception ex)
        {
            AppDiagnostics.LogError("editor.share", ex);
            ToastWindow.ShowError(
                LocalizationService.Translate("Upload failed"),
                ex.Message);
        }
        finally
        {
            _shareInProgress = false;
            SetShareButtonsEnabled(true);
        }
    }

    private void SetShareButtonsEnabled(bool enabled)
    {
        if (_shareButton is not null) _shareButton.Enabled = enabled;
        if (_shareMenuButton is not null) _shareMenuButton.Enabled = enabled;
    }

    private void ShowShareMenu()
    {
        // Chevron tooltip sits under the dropdown and steals hover / z-order — dismiss first.
        DismissVisibleHoverTooltips();
        _shareMenu?.Dispose();
        _shareMenu = BuildShareMenu();

        _shareMenuButton.PressedOverride = true;
        _shareButton.HoverOverride = true;

        _shareMenu.Closed += (s, e) =>
        {
            _shareMenuButton.PressedOverride = false;
            _shareButton.HoverOverride = false;
            _shareButton.PressedOverride = false;
            StopShareMenuHoverTimer();
        };

        var pt = _shareMenuButton.PointToScreen(new Point(0, _shareMenuButton.Height));
        _shareMenu.Show(pt);
    }

    private ContextMenuStrip BuildShareMenu()
    {
        var menu = WindowsMenuRenderer.Create();
        PopulateShareMenuItems(menu.Items);
        WindowsMenuRenderer.NormalizeItemWidths(menu);
        return menu;
    }

    private void ShowExportMenu()
    {
        DismissVisibleHoverTooltips();
        _exportMenu?.Dispose();
        _exportMenu = BuildExportMenu();

        _exportMenuButton.PressedOverride = true;
        _exportButton.HoverOverride = true;

        _exportMenu.Closed += (s, e) =>
        {
            _exportMenuButton.PressedOverride = false;
            _exportButton.HoverOverride = false;
            _exportButton.PressedOverride = false;
            StopExportMenuHoverTimer();
        };

        var pt = _exportMenuButton.PointToScreen(new Point(0, _exportMenuButton.Height));
        _exportMenu.Show(pt);
    }

    private ContextMenuStrip BuildExportMenu()
    {
        var menu = WindowsMenuRenderer.Create();

        var saveItem = WindowsMenuRenderer.Item(LocalizationService.Translate("Save"), shortcut: "Ctrl+S");
        saveItem.Click += (_, _) => DoSave();
        menu.Items.Add(saveItem);

        var saveAsItem = WindowsMenuRenderer.Item(LocalizationService.Translate("Save as..."), shortcut: "Ctrl+Shift+S");
        saveAsItem.Click += (_, _) => DoSaveAs();
        menu.Items.Add(saveAsItem);

        menu.Items.Add(new ToolStripSeparator());

        var s = Services.SettingsService.LoadStatic();
        int activeFormat = s?.EditorExportFormat ?? 0;

        var pngItem = WindowsMenuRenderer.Item(LocalizationService.Translate("Export as PNG"));
        pngItem.Click += (_, _) => {
            Services.SettingsService.SetEditorExportFormat(0);
            DoSaveAsWithExtension(".png");
        };
        if (activeFormat == 0) pngItem.Checked = true;
        menu.Items.Add(pngItem);

        var jpgItem = WindowsMenuRenderer.Item(LocalizationService.Translate("Export as JPEG"));
        jpgItem.Click += (_, _) => {
            Services.SettingsService.SetEditorExportFormat(1);
            DoSaveAsWithExtension(".jpg");
        };
        if (activeFormat == 1) jpgItem.Checked = true;
        menu.Items.Add(jpgItem);

        var pdfItem = WindowsMenuRenderer.Item(LocalizationService.Translate("Export as PDF"));
        pdfItem.Click += (_, _) => {
            Services.SettingsService.SetEditorExportFormat(2);
            DoSaveAsWithExtension(".pdf");
        };
        if (activeFormat == 2) pdfItem.Checked = true;
        menu.Items.Add(pdfItem);

        WindowsMenuRenderer.NormalizeItemWidths(menu);
        return menu;
    }

    private void RebuildShareToSubmenu(ToolStripMenuItem shareToItem)
    {
        shareToItem.DropDownItems.Clear();
        PopulateShareMenuItems(shareToItem.DropDownItems);
        WindowsMenuRenderer.NormalizeDropDownWidths(shareToItem);
    }

    /// <summary>Rebuilds the burger "Export as…" submenu (PNG / JPEG / PDF) with the active format checked.</summary>
    private void RebuildExportAsSubmenu(ToolStripMenuItem exportAsItem)
    {
        exportAsItem.DropDownItems.Clear();
        PopulateExportAsMenuItems(exportAsItem.DropDownItems);
        WindowsMenuRenderer.NormalizeDropDownWidths(exportAsItem);
    }

    private void PopulateExportAsMenuItems(ToolStripItemCollection items)
    {
        var s = SettingsService.LoadStatic();
        int activeFormat = s?.EditorExportFormat ?? 0;

        var pngItem = WindowsMenuRenderer.Item(LocalizationService.Translate("Export as PNG"), iconId: "export");
        pngItem.Click += (_, _) =>
        {
            SettingsService.SetEditorExportFormat(0);
            DoSaveAsWithExtension(".png");
        };
        if (activeFormat == 0) pngItem.Checked = true;
        items.Add(pngItem);

        var jpgItem = WindowsMenuRenderer.Item(LocalizationService.Translate("Export as JPEG"), iconId: "export");
        jpgItem.Click += (_, _) =>
        {
            SettingsService.SetEditorExportFormat(1);
            DoSaveAsWithExtension(".jpg");
        };
        if (activeFormat == 1) jpgItem.Checked = true;
        items.Add(jpgItem);

        var pdfItem = WindowsMenuRenderer.Item(LocalizationService.Translate("Export as PDF"), iconId: "export");
        pdfItem.Click += (_, _) =>
        {
            SettingsService.SetEditorExportFormat(2);
            DoSaveAsWithExtension(".pdf");
        };
        if (activeFormat == 2) pdfItem.Checked = true;
        items.Add(pdfItem);

        items.Add(new ToolStripSeparator());

        // Free-format dialog; keeps the previous top-level Export shortcut discoverable.
        var saveAsItem = WindowsMenuRenderer.Item(
            LocalizationService.Translate("Save as..."), shortcut: "Ctrl+Shift+S", iconId: "save");
        saveAsItem.Click += (_, _) => DoSaveAs();
        items.Add(saveAsItem);
    }

    /// <summary>Rotate / flip submenu shared by the burger menu and canvas context menus.</summary>
    private ToolStripMenuItem BuildTransformSubmenu()
    {
        var transformSubmenu = WindowsMenuRenderer.Submenu(LocalizationService.Translate("Transform"), showImages: true, iconId: "flipHorizontal");

        var rotate90CwItem = WindowsMenuRenderer.Item(LocalizationService.Translate("Rotate 90° clockwise"), iconId: "rotateCw");
        rotate90CwItem.Click += (_, _) => DoTransformCanvas(Models.Commands.CanvasTransformKind.Rotate90Clockwise);

        var rotate90CcwItem = WindowsMenuRenderer.Item(LocalizationService.Translate("Rotate 90° counter-clockwise"), iconId: "rotateCcw");
        rotate90CcwItem.Click += (_, _) => DoTransformCanvas(Models.Commands.CanvasTransformKind.Rotate90CounterClockwise);

        var rotate180Item = WindowsMenuRenderer.Item(LocalizationService.Translate("Rotate 180°"), iconId: "rotateCw");
        rotate180Item.Click += (_, _) => DoTransformCanvas(Models.Commands.CanvasTransformKind.Rotate180);

        var flipHItem = WindowsMenuRenderer.Item(LocalizationService.Translate("Flip horizontal"), iconId: "flipHorizontal");
        flipHItem.Click += (_, _) => DoTransformCanvas(Models.Commands.CanvasTransformKind.FlipHorizontal);

        var flipVItem = WindowsMenuRenderer.Item(LocalizationService.Translate("Flip vertical"), iconId: "flipVertical");
        flipVItem.Click += (_, _) => DoTransformCanvas(Models.Commands.CanvasTransformKind.FlipVertical);

        transformSubmenu.DropDownItems.Add(rotate90CwItem);
        transformSubmenu.DropDownItems.Add(rotate90CcwItem);
        transformSubmenu.DropDownItems.Add(rotate180Item);
        transformSubmenu.DropDownItems.Add(new ToolStripSeparator());
        transformSubmenu.DropDownItems.Add(flipHItem);
        transformSubmenu.DropDownItems.Add(flipVItem);
        WindowsMenuRenderer.NormalizeDropDownWidths(transformSubmenu, minWidth: 220);
        return transformSubmenu;
    }

    private void PopulateShareMenuItems(ToolStripItemCollection items)
    {
        var settings = SettingsService.LoadStatic() ?? new AppSettings();
        var defaultKind = ImageUploadService.GetDefaultProvider(settings);
        var providers = ImageUploadService.GetMenuProviders(settings);

        foreach (var (kind, available, label) in providers)
        {
            if (kind == UploadProviderKind.Custom)
            {
                items.Add(new ToolStripSeparator());
            }

            var display = label;
            var item = WindowsMenuRenderer.Item(display);
            item.Enabled = available || kind == UploadProviderKind.Custom;
            if (kind == defaultKind)
            {
                item.Checked = true;
            }

            if (!available)
            {
                item.Click += (_, _) =>
                {
                    if (System.Windows.Application.Current is CyberSnap.App app)
                        app.ShowSettings("uploads");
                };
            }
            else
            {
                var captured = kind;
                item.Click += (_, _) =>
                {
                    Services.SettingsService.SetUploadDefaultProvider(captured);
                    DoShare(captured);
                };
            }
            items.Add(item);
        }

        items.Add(new ToolStripSeparator());
        var settingsItem = WindowsMenuRenderer.Item(
            LocalizationService.Translate("Upload settings…"),
            iconId: "gear");
        settingsItem.Click += (_, _) =>
        {
            if (System.Windows.Application.Current is CyberSnap.App app)
                app.ShowSettings("uploads");
        };
        items.Add(settingsItem);
    }

    private void RebuildSendToSubmenu(ToolStripMenuItem sendToItem)
    {
        sendToItem.DropDownItems.Clear();
        PopulateSendToMenuItems(sendToItem.DropDownItems);
        WindowsMenuRenderer.NormalizeDropDownWidths(sendToItem);
    }

    private void PopulateSendToMenuItems(ToolStripItemCollection items)
    {
        var wordInstalled = OfficeExportService.IsTargetInstalled(OfficeExportTarget.Word);
        var pptInstalled = OfficeExportService.IsTargetInstalled(OfficeExportTarget.PowerPoint);
        var excelInstalled = OfficeExportService.IsTargetInstalled(OfficeExportTarget.Excel);

        var wordItem = WindowsMenuRenderer.Item("Word", iconId: "arrow");
        wordItem.Enabled = wordInstalled;
        wordItem.Click += (_, _) => DoSendToOffice(OfficeExportTarget.Word);

        var pptItem = WindowsMenuRenderer.Item("PowerPoint", iconId: "arrow");
        pptItem.Enabled = pptInstalled;
        pptItem.Click += (_, _) => DoSendToOffice(OfficeExportTarget.PowerPoint);

        var excelItem = WindowsMenuRenderer.Item("Excel", iconId: "arrow");
        excelItem.Enabled = excelInstalled;
        excelItem.Click += (_, _) => DoSendToOffice(OfficeExportTarget.Excel);

        items.Add(wordItem);
        items.Add(pptItem);
        items.Add(excelItem);
        items.Add(new ToolStripSeparator());

        var openWithItem = WindowsMenuRenderer.Item(LocalizationService.Translate("Others..."), iconId: "arrow");
        openWithItem.Click += (_, _) => DoOpenWithPicker();
        items.Add(openWithItem);
    }

    private void DoSendToOffice(OfficeExportTarget target)
    {
        try
        {
            using var output = _canvas.RenderFinal();
            OfficeExportService.SendBitmap(output, _savedFilePath, target);
            ToastWindow.Show(
                LocalizationService.Translate("Send to"),
                OfficeExportService.GetTargetName(target),
                _savedFilePath);
        }
        catch (Exception ex)
        {
            ThemedConfirmDialog.Alert(Handle, LocalizationService.Translate("Send to failed"), ex.Message, error: true);
        }
    }

    private void DoOpenWithPicker()
    {
        try
        {
            using var output = _canvas.RenderFinal();
            OfficeExportService.OpenWithBitmap(output, _savedFilePath);
            ToastWindow.Show(
                LocalizationService.Translate("Sent to external program"),
                LocalizationService.Translate("Choose an app from Windows."),
                _savedFilePath);
        }
        catch (Exception ex)
        {
            ThemedConfirmDialog.Alert(Handle, LocalizationService.Translate("Open with failed"), ex.Message, error: true);
        }
    }

    private void DoPaste()
    {
        _canvas.CommitPendingText();
        try
        {
            if (!Clipboard.ContainsImage())
                return;

            if (_canvas.IsDefaultBlank)
                _canvas.DismissWelcomeOverlay();

            using (var img = Clipboard.GetImage())
            {
                if (img is null)
                    return;

                var bmp = new Bitmap(img);
                var eval = ImageOpenPolicy.EvaluateBitmap(bmp, ImageOpenSource.Clipboard);
                if (!eval.IsAllowed)
                {
                    bmp.Dispose();
                    ThemedConfirmDialog.Alert(Handle, eval.ErrorTitle, eval.FormatErrorMessage(), error: true);
                    return;
                }

                if (ShouldReplaceActiveDocument)
                {
                    var command = new CyberSnap.Models.Commands.PasteImageCommand(bmp);
                    bmp.Dispose();
                    _canvas.Push(command);
                    _canvas.ZoomFit();
                    _canvas.IsDefaultBlank = false;
                    RefreshUi();
                    if (eval.ShouldWarn)
                        ShowLargeImagePerformanceBanner(eval);
                    return;
                }

                OpenDocumentInTab(bmp, null, autoMaximize: false, performanceWarning: eval.ShouldWarn, ImageOpenSource.Clipboard);
                bmp.Dispose();
            }
        }
        catch (Exception ex)
        {
            ThemedConfirmDialog.Alert(Handle, LocalizationService.Translate("Paste failed"), ex.Message, error: true);
        }
    }

    private void OnCanvasDoubleClick(object? sender, EventArgs e)
    {
        // Never open a document while editing text (double-click selects a word instead),
        // or when the click landed on an annotation / non-pristine canvas.
        // Primary blank-canvas path is SelectAllFromDoubleClick → WelcomeOpenRequested
        // (PreFilterMessage / OnMouseDoubleClick); this remains a backup if the event fires.
        if (_canvas.IsEditingText) return;
        if (!_canvas.IsDefaultBlank) return;

        DoOpen();
    }

    private void RegisterCanvasMessageFilter()
    {
        if (_messageFilterRegistered) return;
        System.Windows.Forms.Application.AddMessageFilter(this);
        _messageFilterRegistered = true;
    }

    private void UnregisterCanvasMessageFilter()
    {
        if (!_messageFilterRegistered) return;
        System.Windows.Forms.Application.RemoveMessageFilter(this);
        _messageFilterRegistered = false;
    }

    /// <summary>
    /// Intercepts canvas double-clicks before WinForms routes them through nested panels.
    /// Pick uses the same SelectAll contract as capture Move mode.
    /// </summary>
    bool IMessageFilter.PreFilterMessage(ref Message m)
    {
        if (!IsDisposed && m.Msg is 0x100 or 0x104
            && _hoverToolTip is { Visible: true, IsDisposed: false } tip)
        {
            if (m.HWnd == tip.Handle)
                return HandleKeyPressedWithTooltipVisible(ref m);
            DismissVisibleHoverTooltips();
        }

        if (m.Msg != WM_LBUTTONDBLCLK || IsDisposed || _canvas.IsDisposed) return false;
        if (m.HWnd != _canvas.Handle) return false;
        if (_canvas.ActiveTool != AnnotationCanvas.CanvasTool.Move) return false;

        _canvas.SelectAllFromDoubleClick();
        return true;
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        // Suite gesture for the title-bar More menu, matching the WPF chrome (Alt+M).
        if (keyData == (Keys.Alt | Keys.M)) { DismissVisibleHoverTooltips(); ShowBurgerMenuFromButton(); return true; }

        // Local keyboard shortcuts sheet (Ctrl+/).
        if (IsShortcutsSheetGesture(keyData))
        {
            ShowShortcutsSheet();
            return true;
        }

        // About uses Ctrl+F1 here: unlike the shared WPF title bars, the editor's bare
        // F-row belongs to its tools (F1 = Pick), so About cannot claim plain F1.
        if (keyData == (Keys.Control | Keys.F1)) { OpenEditorAbout(this, EventArgs.Empty); return true; }

        // Window state. The editor draws its own chrome (FormBorderStyle.None), which puts the
        // window outside Aero Snap: Windows swallows Win+Up/Down before the form receives the
        // arrow, and a borderless window is never maximized by the shell. Alt+Up/Down reach the
        // form as system keys, so they back the hints on the title-bar buttons.
        // Alt+Up maximizes or restores and Alt+Down always minimizes, so both chrome
        // buttons keep a stable hint whatever the window state.
        if (keyData == (Keys.Alt | Keys.Up)) { ToggleWindowState(); return true; }
        if (keyData == (Keys.Alt | Keys.Down)) { WindowState = FormWindowState.Minimized; return true; }

        bool editingText = IsEditingInlineText;
        // Configurable rotate/flip gestures run before tool hotkeys, but not while typing.
        if (!editingText && TryHandleEditorActionHotkey(keyData)) return true;
        if (!editingText && EditorToolHotkeyHelper.TryHandleLayerHotkey(_canvas, keyData)) return true;
        if (keyData == (Keys.Control | Keys.N)) { DoNewCanvas(); return true; }
        if (keyData == (Keys.Control | Keys.O)) { DoOpen(); return true; }
        if (keyData == (Keys.Control | Keys.S)) { DoSave(); return true; }
        if (keyData == (Keys.Control | Keys.Shift | Keys.S)) { DoSaveAs(); return true; }
        if (keyData == (Keys.Control | Keys.U)) { DoShare(); return true; }
        if (keyData == (Keys.Control | Keys.W)) { DoCloseDocument(); return true; }
        if (keyData == (Keys.Control | Keys.Tab)) { CycleTab(1); return true; }
        if (keyData == (Keys.Control | Keys.Shift | Keys.Tab)) { CycleTab(-1); return true; }
        // Standard text-editing chords stay with the focused inline TextBox.
        if (!editingText && keyData == (Keys.Control | Keys.C)) { DoCopy(); return true; }
        if (!editingText && keyData == (Keys.Control | Keys.Shift | Keys.C)) { DoCopyFile(); return true; }
        if (!editingText && keyData == (Keys.Control | Keys.V)) { DoPaste(); return true; }
        if (!editingText && keyData == (Keys.Control | Keys.A)) { _canvas.SelectAll(); return true; }

        // Canvas shortcuts: mirrored from AnnotationCanvas.OnKeyDown so they work
        // even when the canvas does not have keyboard focus (WPF-hosted WinForms issue).
        if (TryHandleEditorHistoryChord(keyData, editingText)) return true;
        if (!editingText && keyData == (Keys.Control | Keys.D)) { _canvas.DuplicateSelectionInternal(); return true; }
        if (keyData == Keys.Delete && !editingText)
        {
            _canvas.DeleteSelected();
            return true;
        }

        // Inline text Esc must commit/cancel directly — do not rely on SendMessage, which
        // re-enters ProcessKeyPreview and never reaches AnnotationCanvas.OnKeyDown.
        if (keyData == Keys.Escape)
        {
            _canvas.ProcessEscapeKey();
            return true;
        }

        // Ensure canvas gets focus for single-key shortcuts.
        if (!editingText && !_canvas.Focused && ((keyData == Keys.Space && !FocusedButtonUsesSpace) || keyData == Keys.Delete
            || EditorViewHotkeyHelper.IsAnyViewHotkey(keyData)))
        {
            _canvas.Focus();
        }

        return base.ProcessCmdKey(ref msg, keyData);
    }

    protected override bool ProcessKeyPreview(ref Message m)
    {
        // Space keyup must restore the previous tool even when focus is not on the canvas.
        if (TryForwardSpacePanKeyUp(ref m))
            return true;
        if (TryProcessEditorKeyPreview(ref m))
            return true;
        if (TryForwardKeyDownToCanvas(ref m))
            return true;
        return base.ProcessKeyPreview(ref m);
    }

    /// <summary>
    /// When a TopMost tooltip steals keyboard input, dismiss it and route the key on this press.
    /// </summary>
    private bool HandleKeyPressedWithTooltipVisible(ref Message m)
    {
        DismissVisibleHoverTooltips();
        Activate();
        _canvas.Focus();
        if (TryProcessEditorKeyPreview(ref m))
            return true;
        if (TryForwardKeyDownToCanvas(ref m))
            return true;
        // Tooltip owned the key target — consume so it is not lost to a hidden hwnd.
        return true;
    }

    /// <summary>
    /// Routes Space / Escape to the canvas without <c>SendMessage</c>.
    /// SendMessage re-enters <see cref="ProcessKeyPreview"/> and, because that returns true,
    /// <c>ProcessKeyEventArgs</c>/<see cref="AnnotationCanvas.OnKeyDown"/> never run — which
    /// broke hold-Space temporary pan.
    /// </summary>
    private bool TryForwardKeyDownToCanvas(ref Message m)
    {
        if (m.Msg is not (0x100 or 0x104))
            return false;

        var key = (Keys)(int)m.WParam;
        var mod = Control.ModifierKeys;
        if (mod != Keys.None)
            return false;
        if (_canvas.IsDisposed || !_canvas.IsHandleCreated)
            return false;

        if (key == Keys.Escape)
        {
            _canvas.ProcessEscapeKey();
            return true;
        }

        if (key == Keys.Space)
        {
            // Space types in the inline editor or activates the focused button.
            if (_canvas.IsEditingText || FocusedButtonUsesSpace)
                return false;

            if (!_canvas.Focused)
                _canvas.Focus();
            _canvas.HandleSpacePanKeyDown();
            return true;
        }

        // Delete is handled in TryProcessEditorKeyPreview (when not editing text).
        return false;
    }

    /// <summary>Ends temporary Space-pan on keyup when the canvas may not own focus.</summary>
    private bool TryForwardSpacePanKeyUp(ref Message m)
    {
        // WM_KEYUP / WM_SYSKEYUP
        if (m.Msg is not (0x101 or 0x105))
            return false;

        var key = (Keys)(int)m.WParam;
        if (key != Keys.Space)
            return false;
        if (_canvas.IsDisposed || !_canvas.IsHandleCreated)
            return false;
        if (_canvas.IsEditingText)
            return false;

        _canvas.HandleSpacePanKeyUp();
        return !FocusedButtonUsesSpace;
    }

    private bool FocusedButtonUsesSpace => _zoomResetButton is { Focused: true } || _editorTitleButton is { Focused: true };

    private bool IsEditingInlineText => _canvas is { IsDisposed: false, IsEditingText: true };

    /// <summary>
    /// Single undo/redo mapping shared by ProcessCmdKey and the key preview filter,
    /// so the chord is claimed by one handler site instead of two divergent branches.
    /// </summary>
    private bool TryHandleEditorHistoryChord(Keys chord, bool editingText)
    {
        if (editingText) return false;
        if (chord == (Keys.Control | Keys.Z)) { _canvas.Undo(); return true; }
        if (chord == (Keys.Control | Keys.Shift | Keys.Z) || chord == (Keys.Control | Keys.Y))
        {
            _canvas.Redo();
            return true;
        }
        return false;
    }

    private static bool IsShortcutsSheetGesture(Keys keyData) =>
        keyData == (Keys.Control | Keys.OemQuestion) || keyData == (Keys.Control | Keys.Divide);

    /// <summary>
    /// Shared editor shortcut routing for <see cref="ProcessKeyPreview"/> and
    /// <see cref="IMessageFilter.PreFilterMessage"/> (tooltip was blocking the first keypress).
    /// </summary>
    private bool TryProcessEditorKeyPreview(ref Message m)
    {
        if (m.Msg is not (0x100 or 0x104))
            return false;

        var key = (Keys)(int)m.WParam;
        var mod = Control.ModifierKeys;
        bool editingText = IsEditingInlineText;

        // About (Ctrl+F1), routed here as well so the gesture works before any tool hotkey runs.
        if (mod == Keys.Control && key is Keys.F1) { OpenEditorAbout(this, EventArgs.Empty); return true; }

        if (IsShortcutsSheetGesture(key | mod))
        {
            ShowShortcutsSheet();
            return true;
        }

        if (mod == Keys.Control && key is Keys.N) { DoNewCanvas(); return true; }
        if (mod == Keys.Control && key is Keys.O) { DoOpen(); return true; }
        if (mod == Keys.Control && key is Keys.S) { DoSave(); return true; }
        if (mod == (Keys.Control | Keys.Shift) && key is Keys.S) { DoSaveAs(); return true; }
        if (mod == Keys.Control && key is Keys.U) { DoShare(); return true; }
        if (mod == Keys.Control && key is Keys.W) { DoCloseDocument(); return true; }
        if (mod == Keys.Control && key is Keys.Tab) { CycleTab(1); return true; }
        if (mod == (Keys.Control | Keys.Shift) && key is Keys.Tab) { CycleTab(-1); return true; }
        // Standard text-editing chords and tool/view hotkeys stay with the focused
        // inline TextBox so typing never switches tools or hijacks text commands.
        if (!editingText && mod == Keys.Control && key is Keys.C) { DoCopy(); return true; }
        if (!editingText && mod == (Keys.Control | Keys.Shift) && key is Keys.C) { DoCopyFile(); return true; }
        if (!editingText && mod == Keys.Control && key is Keys.V) { DoPaste(); return true; }

        if (TryHandleEditorHistoryChord(key | mod, editingText)) return true;
        if (!editingText && mod == Keys.Control && key is Keys.D) { _canvas.DuplicateSelectionInternal(); return true; }
        if (!editingText && mod == Keys.Control && key is Keys.A) { _canvas.SelectAll(); return true; }

        if (!editingText && TryHandleEditorActionHotkey(key | mod))
            return true;
        if (!editingText && EditorToolHotkeyHelper.TryHandleLayerHotkey(_canvas, key | mod))
            return true;

        if (mod == Keys.None && key == Keys.Delete && !editingText)
        {
            _canvas.DeleteSelected();
            return true;
        }

        if (mod == Keys.None && !editingText
            && key is Keys.OemOpenBrackets or Keys.OemCloseBrackets
            && _canvas.TryNudgeEmojiPlaceSize(key == Keys.OemCloseBrackets ? 1 : -1))
            return true;

        if (!editingText && !EditorToolHotkeyHelper.IsReservedEditorChord(key | mod)
            && EditorToolHotkeyHelper.TryActivateTool(_canvas, key | mod))
        {
            if (_canvas.ActiveTool == AnnotationCanvas.CanvasTool.Emoji)
                OpenEmojiPicker(GetEmojiToolButton());
            return true;
        }

        if (!editingText && !EditorToolHotkeyHelper.IsReservedEditorChord(key | mod))
        {
            var e = new KeyEventArgs(key | mod);
            if (EditorViewHotkeyHelper.TryHandleViewHotkeys(_canvas, e))
                return true;
        }

        // Space is fully handled in TryForwardKeyDownToCanvas (direct pan API, no SendMessage).
        if ((key is Keys.Delete || EditorViewHotkeyHelper.IsAnyViewHotkey(key | mod))
            && !editingText && !_canvas.Focused)
        {
            _canvas.Focus();
        }

        return false;
    }


    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            // Composite bottom-up so the nested panels present in one pass — without this the editor
            // shows an unpainted flash on open and resizes less smoothly.
            if (_enableComposited)
            {
                cp.ExStyle |= WS_EX_COMPOSITED;
            }
            return cp;
        }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        // Matches the WPF windows (CyberSnapWindowChrome): rounded, anti-aliased corners on
        // Windows 11. No-op on Windows 10, where UpdateWindowChromeRegion clips the corners instead.
        CyberSnap.Native.Dwm.TrySetWindowCornerPreference(Handle, CyberSnap.Native.Dwm.DWMWCP_ROUND);
        // Borderless WinForms otherwise morphs an unpainted HWND from the taskbar.
        CyberSnap.Native.Dwm.TrySetTransitionsForcedDisabled(Handle, disabled: true);
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WM_ENTERSIZEMOVE)
        {
            SetComposited(true);
        }
        else if (m.Msg == WM_EXITSIZEMOVE)
        {
            SetComposited(false);
            RefreshLayoutAndRedraw();
        }
        else if (m.Msg == WM_SYSCOMMAND)
        {
            int command = unchecked((int)(long)m.WParam) & 0xFFF0;
            if (command == SC_RESTORE && WindowState == FormWindowState.Minimized)
                BeginSilentPresentation();
        }
        else if (m.Msg == WM_SHOWWINDOW
                 && m.WParam != IntPtr.Zero
                 && (WindowState == FormWindowState.Minimized
                     || _lastWindowState == FormWindowState.Minimized))
        {
            BeginSilentPresentation();
        }
        else if (m.Msg == WM_WINDOWPOSCHANGING && IsHandleCreated)
        {
            var pos = Marshal.PtrToStructure<WindowPos>(m.LParam);
            if ((pos.flags & CyberSnap.Native.User32.SWP_SHOWWINDOW) != 0
                && (WindowState == FormWindowState.Minimized
                    || _lastWindowState == FormWindowState.Minimized))
            {
                BeginSilentPresentation();
            }
        }
        else if (m.Msg == WM_ERASEBKGND && _silentPresentation)
        {
            // Parent BackColor fill is the solid empty frame in the restore video.
            m.Result = 1;
            return;
        }

        base.WndProc(ref m);

        if ((m.Msg == WM_WINDOWPOSCHANGED || m.Msg == WM_SIZE)
            && _silentPresentation
            && WindowState != FormWindowState.Minimized)
        {
            ScheduleEndSilentPresentation();
        }

        if (m.Msg != WM_NCHITTEST || _isManualMaximized || m.Result != (IntPtr)HTCLIENT)
            return;

        var point = PointToClient(GetScreenPoint(m.LParam));
        var left = point.X <= EditorPaint.ResizeHitSize;
        var right = point.X >= ClientSize.Width - EditorPaint.ResizeHitSize;
        var top = point.Y <= EditorPaint.ResizeHitSize;
        var bottom = point.Y >= ClientSize.Height - EditorPaint.ResizeHitSize;

        if (top && left) m.Result = (IntPtr)HTTOPLEFT;
        else if (top && right) m.Result = (IntPtr)HTTOPRIGHT;
        else if (bottom && left) m.Result = (IntPtr)HTBOTTOMLEFT;
        else if (bottom && right) m.Result = (IntPtr)HTBOTTOMRIGHT;
        else if (left) m.Result = (IntPtr)HTLEFT;
        else if (right) m.Result = (IntPtr)HTRIGHT;
        else if (top) m.Result = (IntPtr)HTTOP;
        else if (bottom) m.Result = (IntPtr)HTBOTTOM;
    }

    private void BeginWindowDrag(object? sender, MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left)
            return;

        // Disabled toolbar buttons (e.g. Undo after the last step) do not receive mouse
        // messages; the click lands on the title/command bar. Ignore those hits so a
        // rapid double-click does not maximize/restore the window.
        if (sender is Control host)
        {
            var hit = host.GetChildAtPoint(e.Location, GetChildAtPointSkip.Invisible);
            if (hit != null)
                return;
        }

        if (e.Clicks > 1)
        {
            ToggleWindowState();
            return;
        }

        ReleaseCapture();
        SendMessage(Handle, WM_NCLBUTTONDOWN, (IntPtr)HTCAPTION, IntPtr.Zero);
    }

    /// <summary>
    /// If the freshly loaded capture is larger than the canvas can show at the current window
    /// size, maximize the editor so the most possible is visible at first glance. Only ever
    /// grows the window (never restores), so a smaller capture — or a window the user already
    /// sized — is left untouched. No-op when already maximized or when the working area offers
    /// no extra room.
    /// </summary>
    private void MaybeAutoMaximizeForCapture()
    {
        if (_isManualMaximized || _canvas is null)
            return;

        var bmp = _canvas.BaseBitmap;
        var viewport = _canvas.ClientSize;
        if (bmp is null || viewport.Width <= 0 || viewport.Height <= 0)
            return;

        // A capture that does not even fit the default window size always earns room,
        // even when the user previously sized the window (restored placement).
        bool exceedsDefault = bmp.Width > DefaultEditorWidth || bmp.Height > DefaultEditorHeight;
        if (!exceedsDefault)
        {
            if (_userRestoredWindow)
                return;
            if (bmp.Width <= viewport.Width && bmp.Height <= viewport.Height)
                return; // the capture already fits at 100% — nothing to gain
        }

        var area = Screen.FromControl(this).WorkingArea;
        if (area.Width <= Width && area.Height <= Height)
            return; // already as big as the screen allows

        ApplyManualMaximize(userInitiated: false);
    }

    private void ApplyManualMaximize(bool userInitiated = true)
    {
        if (_isManualMaximized)
            return;

        _restoreBounds = Bounds;
        var area = Screen.FromControl(this).WorkingArea;
        _isManualMaximized = true;
        if (userInitiated)
            _userRestoredWindow = false;

        ApplyEditorBounds(area.X, area.Y, area.Width, area.Height);
    }

    private void RestoreManualMaximize()
    {
        if (!_isManualMaximized)
            return;

        var restoreArea = Screen.FromRectangle(_restoreBounds).WorkingArea;
        var restoreBounds = NormalizeRestoredBounds(_restoreBounds, restoreArea, MinimumSize);
        if (restoreBounds.Width < MinimumSize.Width || restoreBounds.Height < MinimumSize.Height)
        {
            restoreBounds = new Rectangle(
                Left + 80,
                Top + 60,
                Math.Max(MinimumSize.Width, DefaultEditorWidth),
                Math.Max(MinimumSize.Height, DefaultEditorHeight));
        }

        _isManualMaximized = false;
        _userRestoredWindow = true;

        ApplyEditorBounds(restoreBounds.X, restoreBounds.Y, restoreBounds.Width, restoreBounds.Height);
    }

    /// <summary>
    /// Visible maximize/restore: freeze painting so nested controls cannot present
    /// one-by-one, toggle compositing while frozen, then thaw into a single frame.
    /// The HWND stays on screen (no DWM cloak).
    /// </summary>
    private void ApplyEditorBounds(int x, int y, int width, int height)
    {
        bool freezePaint = IsHandleCreated && !_awaitingInitialReveal && Opacity >= 1.0;
        _boundsChangeInProgress = true;
        try
        {
            if (freezePaint)
            {
                SendMessage(Handle, WM_SETREDRAW, IntPtr.Zero, IntPtr.Zero);
                SetComposited(true);
            }

            SuspendLayout();
            try
            {
                SetBounds(x, y, width, height, BoundsSpecified.All);
            }
            finally
            {
                ResumeLayout(true);
                UpdateWindowChromeRegion();
            }
        }
        finally
        {
            if (freezePaint && IsHandleCreated && !IsDisposed)
            {
                SendMessage(Handle, WM_SETREDRAW, (IntPtr)1, IntPtr.Zero);
                RedrawWindow(
                    Handle,
                    IntPtr.Zero,
                    IntPtr.Zero,
                    RDW_INVALIDATE | RDW_ERASE | RDW_ALLCHILDREN | RDW_UPDATENOW | RDW_FRAME);
                BeginInvoke(new Action(() => SetComposited(false)));
            }

            _boundsChangeInProgress = false;
        }
    }

    private static Size GetEditorRestoredSize(Rectangle workingArea, Size minimumSize)
    {
        int width = Math.Min(DefaultEditorWidth, Math.Max(minimumSize.Width, workingArea.Width - RestoredWindowMargin));
        int height = Math.Min(DefaultEditorHeight, Math.Max(minimumSize.Height, workingArea.Height - RestoredWindowMargin));
        return new Size(width, height);
    }

    private static Rectangle NormalizeRestoredBounds(Rectangle bounds, Rectangle workingArea, Size minimumSize)
    {
        bool tooSmall = bounds.Width < minimumSize.Width || bounds.Height < minimumSize.Height;
        bool tooLarge = bounds.Width >= workingArea.Width - 8 || bounds.Height >= workingArea.Height - 8;
        bool offscreen = !workingArea.IntersectsWith(bounds);
        if (tooSmall || tooLarge || offscreen)
        {
            var size = GetEditorRestoredSize(workingArea, minimumSize);
            return new Rectangle(
                workingArea.Left + Math.Max(0, (workingArea.Width - size.Width) / 2),
                workingArea.Top + Math.Max(0, (workingArea.Height - size.Height) / 2),
                size.Width,
                size.Height);
        }

        int width = Math.Min(bounds.Width, workingArea.Width);
        int height = Math.Min(bounds.Height, workingArea.Height);
        int x = Math.Clamp(bounds.X, workingArea.Left, Math.Max(workingArea.Left, workingArea.Right - width));
        int y = Math.Clamp(bounds.Y, workingArea.Top, Math.Max(workingArea.Top, workingArea.Bottom - height));
        return new Rectangle(x, y, width, height);
    }

    private void UpdateWindowChromeRegion()
    {
        if (Width <= 0 || Height <= 0 || IsDisposed)
            return;

        Region? newRegion = null;
        if (!_isManualMaximized && !OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000))
        {
            // Match the WPF Settings/Gallery windows: DPI-scaled radius so the rounding looks the
            // same at any display scale. On Windows 11 leave the region null and let DWM round the
            // corners (anti-aliased) via the corner preference set in OnHandleCreated.
            int radius = (int)Math.Round(EditorPaint.WindowCornerRadius * (DeviceDpi / 96.0));
            using var path = EditorPaint.RoundedRect(new Rectangle(0, 0, Width, Height), radius);
            newRegion = new Region(path);
        }

        var oldRegion = Region;
        Region = newRegion;
        oldRegion?.Dispose();
    }

    private static Point GetScreenPoint(IntPtr lParam)
    {
        var value = unchecked((int)lParam.ToInt64());
        return new Point((short)(value & 0xffff), (short)((value >> 16) & 0xffff));
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WindowPos
    {
        public IntPtr hwnd;
        public IntPtr hwndInsertAfter;
        public int x;
        public int y;
        public int cx;
        public int cy;
        public uint flags;
    }

    [DllImport("user32.dll")]
    private static extern bool ReleaseCapture();

    [DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool RedrawWindow(IntPtr hWnd, IntPtr lprcUpdate, IntPtr hrgnUpdate, uint flags);

    // The "properties" verb is only honored by ShellExecuteEx when SEE_MASK_INVOKEIDLIST
    // is set; the simpler ShellExecute API cannot pass that flag and fails (SE_ERR_NOASSOC).
    private const int SEE_MASK_INVOKEIDLIST = 0x0000000C;
    private const int SW_SHOW = 5;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct SHELLEXECUTEINFO
    {
        public int cbSize;
        public int fMask;
        public IntPtr hwnd;
        public string? lpVerb;
        public string? lpFile;
        public string? lpParameters;
        public string? lpDirectory;
        public int nShow;
        public IntPtr hInstApp;
        public IntPtr lpIDList;
        public string? lpClass;
        public IntPtr hkeyClass;
        public uint dwHotKey;
        public IntPtr hIcon;
        public IntPtr hProcess;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ShellExecuteEx(ref SHELLEXECUTEINFO lpExecInfo);

    // ── Context menus ──────────────────────────────────────────────────────

    private ContextMenuStrip? _canvasMenu;
    private ContextMenuStrip? _imageMenu;
    private ContextMenuStrip? _annotationMenu;
    private ContextMenuStrip? _burgerMenu;
    private DateTime _burgerMenuLastClosed = DateTime.MinValue;
    private bool _burgerMenuNearRight;

    private void BuildContextMenus()
    {
        _canvasMenu = BuildCanvasContextMenu();
    }

    private ContextMenuStrip BuildCanvasContextMenu()
    {
        var menu = WindowsMenuRenderer.Create(showImages: true, minWidth: 260);

        var headerLabel = new ToolStripLabel($"CyberSnap  {Services.UpdateService.GetCurrentVersionLabel()}")
        {
            ForeColor = UiChrome.SurfaceTextMuted,
            Font = EditorFonts.Chrome(8.5f, FontStyle.Regular, DeviceDpi),
            Padding = new Padding(10, 4, 0, 2),
            AutoSize = true,
        };
        menu.Items.Add(headerLabel);
        menu.Items.Add(new ToolStripSeparator());

        var openItem = WindowsMenuRenderer.Item("Open image...", iconId: null);
        var pasteItem = WindowsMenuRenderer.Item(LocalizationService.Translate("Paste"), iconId: "paste");
        var saveProjectAsItem = WindowsMenuRenderer.Item(LocalizationService.Translate("Save project..."), iconId: "save");
        var resizeItem = WindowsMenuRenderer.Item(LocalizationService.Translate("Resize canvas..."), iconId: "maximize");
        var transformItem = BuildTransformSubmenu();
        var fitItem = WindowsMenuRenderer.Item("Fit to window", iconId: null);
        var resetItem = WindowsMenuRenderer.Item("Reset zoom", iconId: null);
        var undoItem = WindowsMenuRenderer.Item("Undo", iconId: null);
        var redoItem = WindowsMenuRenderer.Item("Redo", iconId: null);
        var exitItem = WindowsMenuRenderer.Item("Close window", iconId: "close", danger: true, dangerIconOnly: true);

        openItem.Click += (_, _) => DoOpen();
        pasteItem.Click += (_, _) => DoPaste();
        pasteItem.Enabled = Clipboard.ContainsImage();
        saveProjectAsItem.Click += (_, _) => DoSaveProjectAs();
        resizeItem.Click += (_, _) => DoResizeCanvas();
        fitItem.Click += (_, _) => _canvas.ZoomFit();
        resetItem.Click += (_, _) => _canvas.ZoomReset();
        undoItem.Click += (_, _) => _canvas.Undo();
        redoItem.Click += (_, _) => _canvas.Redo();
        exitItem.Click += (_, _) => Close();

        menu.Items.Add(openItem);
        menu.Items.Add(pasteItem);
        menu.Items.Add(saveProjectAsItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(resizeItem);
        menu.Items.Add(transformItem);
        menu.Items.Add(fitItem);
        menu.Items.Add(resetItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(undoItem);
        menu.Items.Add(redoItem);
        AppendDocumentChromeMenuItems(menu, includeOpenInFolder: true);
        menu.Items.Add(new ToolStripSeparator());
        AppendDocumentCloseItems(menu);
        menu.Items.Add(exitItem);

        WindowsMenuRenderer.NormalizeItemWidths(menu);
        return menu;

    }

    private ContextMenuStrip BuildImageContextMenu()
    {
        var menu = WindowsMenuRenderer.Create(showImages: true, minWidth: 260);
        var copySubmenu = BuildCopySubmenu();
        var pasteItem = WindowsMenuRenderer.Item(LocalizationService.Translate("Paste"), iconId: "paste");
        var saveItem = WindowsMenuRenderer.Item("Save", iconId: "download");
        var saveProjectAsItem = WindowsMenuRenderer.Item(LocalizationService.Translate("Save project..."), iconId: "save");
        var exportAsItem = WindowsMenuRenderer.Submenu(LocalizationService.Translate("Export as…"), showImages: true);
        exportAsItem.Image = FluentIcons.RenderBitmap("export",
            Color.FromArgb(215, EditorColors.TextSecondary.R, EditorColors.TextSecondary.G, EditorColors.TextSecondary.B),
            20, false);
        RebuildExportAsSubmenu(exportAsItem);
        var resizeItem = WindowsMenuRenderer.Item(LocalizationService.Translate("Resize canvas..."), iconId: "maximize");
        var transformItem = BuildTransformSubmenu();
        var openLocItem = WindowsMenuRenderer.Item("Open location", iconId: "folder");
        var propsItem = WindowsMenuRenderer.Item("Properties", iconId: null);
        var exitItem = WindowsMenuRenderer.Item("Close window", iconId: "close", danger: true, dangerIconOnly: true);

        copySubmenu.DropDownOpening += (_, _) => UpdateCopySubmenuVisibility(copySubmenu);
        pasteItem.Click += (_, _) => DoPaste();
        pasteItem.Enabled = Clipboard.ContainsImage();
        saveItem.Click += (_, _) => DoSave();
        saveItem.Enabled = _canvas.IsDirty && !_canvas.IsDefaultBlank;
        saveProjectAsItem.Click += (_, _) => DoSaveProjectAs();
        resizeItem.Click += (_, _) => DoResizeCanvas();
        openLocItem.Click += (_, _) => DoOpenLocation();
        propsItem.Click += (_, _) => DoShowProperties();
        exitItem.Click += (_, _) => Close();

        var shareToItem = WindowsMenuRenderer.Submenu(LocalizationService.Translate("Share to…"), showImages: true);
        shareToItem.Image = FluentIcons.RenderBitmap("share",
            Color.FromArgb(215, EditorColors.TextSecondary.R, EditorColors.TextSecondary.G, EditorColors.TextSecondary.B),
            20, false);
        RebuildShareToSubmenu(shareToItem);

        var openWithItem = WindowsMenuRenderer.Submenu(LocalizationService.Translate("Open with…"), showImages: true);
        RebuildSendToSubmenu(openWithItem);

        menu.Items.Add(copySubmenu);
        menu.Items.Add(pasteItem);
        menu.Items.Add(saveItem);
        menu.Items.Add(saveProjectAsItem);
        menu.Items.Add(exportAsItem);
        menu.Items.Add(shareToItem);
        menu.Items.Add(openWithItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(resizeItem);
        menu.Items.Add(transformItem);
        menu.Items.Add(new ToolStripSeparator());

        bool hasPath = !string.IsNullOrWhiteSpace(_savedFilePath) && File.Exists(_savedFilePath);
        UpdateCopySubmenuVisibility(copySubmenu);
        openLocItem.Visible = hasPath;
        propsItem.Visible = hasPath;
        menu.Items.Add(openLocItem);
        menu.Items.Add(propsItem);

        AppendDocumentChromeMenuItems(menu);
        menu.Items.Add(new ToolStripSeparator());
        AppendDocumentCloseItems(menu);
        menu.Items.Add(exitItem);

        WindowsMenuRenderer.NormalizeItemWidths(menu);
        return menu;
    }

    private void OnCanvasMouseUp(object? sender, MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Right) return;

        var imgPt = _canvas.PointFromScreenToImage(e.Location);
        int hit = _canvas.HitTestAnnotationInternal(imgPt);
        if (hit >= 0)
        {
            if (!_canvas.MultiSelectedIndicesInternal.Contains(hit))
            {
                _canvas.SelectedAnnotationIndexInternal = hit;
                _canvas.MultiSelectedIndicesInternal.Clear();
                _canvas.Invalidate();
            }
            ShowEditorAnnotationContextMenu(e.Location);
            return;
        }

        // Right-click escapes the active tool: it cancels any in-progress action and
        // deselects the tool instead of opening a context menu. Only when no tool is
        // active (neutral Pan state) does the canvas/image context menu appear.
        if (_canvas.TryDeselectTool())
            return;

        int hHover = _canvas.HitTestHorizontalGuide(e.Location);
        int vHover = _canvas.HitTestVerticalGuide(e.Location);
        if (hHover >= 0 || vHover >= 0)
        {
            var guideMenu = WindowsMenuRenderer.Create(showImages: true, minWidth: 180);
            var deleteItem = WindowsMenuRenderer.Item("Delete Guide", iconId: "trash", danger: true);
            var clearAllItem = WindowsMenuRenderer.Item("Clear All Guides", iconId: "trash", danger: true);

            int hIdx = hHover;
            int vIdx = vHover;

            deleteItem.Click += (s, ev) => {
                if (hIdx >= 0) _canvas.RemoveHorizontalGuideAt(hIdx);
                else if (vIdx >= 0) _canvas.RemoveVerticalGuideAt(vIdx);
                _canvas.ShowToolBanner(LocalizationService.Translate("Guide removed"));
            };

            clearAllItem.Click += (s, ev) => {
                _canvas.ClearAllGuides();
                _canvas.ShowToolBanner(LocalizationService.Translate("All Guides Cleared"));
            };

            guideMenu.Items.Add(deleteItem);
            guideMenu.Items.Add(clearAllItem);
            WindowsMenuRenderer.NormalizeItemWidths(guideMenu, 180);
            guideMenu.Show(_canvas, e.Location);
            return;
        }

        imgPt = _canvas.PointFromScreenToImage(e.Location);
        bool onImage = imgPt.X >= 0 && imgPt.Y >= 0
            && imgPt.X < _canvas.BaseBitmap.Width
            && imgPt.Y < _canvas.BaseBitmap.Height;

        if (onImage)
        {
            _imageMenu?.Dispose();
            _imageMenu = BuildImageContextMenu();
            _imageMenu.Show(_canvas, e.Location);
        }
        else
        {
            _canvasMenu ??= BuildCanvasContextMenu();
            _canvasMenu.Show(_canvas, e.Location);
        }
    }

    private void ShowEditorAnnotationContextMenu(Point clickLocation)
    {
        _annotationMenu?.Dispose();
        _annotationMenu = BuildEditorAnnotationContextMenu();
        _annotationMenu.Show(_canvas, clickLocation);
    }

    private ContextMenuStrip BuildEditorAnnotationContextMenu()
    {
        var menu = WindowsMenuRenderer.Create(showImages: true, minWidth: 180);

        bool multi = _canvas.MultiSelectedIndicesInternal.Count > 1;
        var duplicateItem = WindowsMenuRenderer.Item(
            multi ? "Duplicate selection" : "Duplicate",
            iconId: "copy");
        duplicateItem.Click += (s, e) => _canvas.DuplicateSelectionInternal();

        var deleteItem = WindowsMenuRenderer.Item(
            multi ? "Delete selection" : "Delete",
            iconId: "trash",
            danger: true);
        deleteItem.Click += (s, e) => {
            if (_canvas.MultiSelectedIndicesInternal.Count > 1)
            {
                _canvas.DeleteMultiSelectedAnnotationsInternal();
            }
            else if (_canvas.SelectedAnnotationIndexInternal >= 0)
            {
                _canvas.DeleteAnnotationAtInternal(_canvas.SelectedAnnotationIndexInternal);
            }
        };

        menu.Items.Add(duplicateItem);
        menu.Items.Add(deleteItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(BuildLayerOrderMenuItem("Bring to front", "editorLayerBringToFront", LayerOrderAction.BringToFront));
        menu.Items.Add(BuildLayerOrderMenuItem("Bring forward", "editorLayerBringForward", LayerOrderAction.BringForward));
        menu.Items.Add(BuildLayerOrderMenuItem("Send backward", "editorLayerSendBackward", LayerOrderAction.SendBackward));
        menu.Items.Add(BuildLayerOrderMenuItem("Send to back", "editorLayerSendToBack", LayerOrderAction.SendToBack));
        WindowsMenuRenderer.NormalizeItemWidths(menu, 180);
        return menu;
    }

    private ToolStripMenuItem BuildLayerOrderMenuItem(string labelKey, string hotkeyId, LayerOrderAction action)
    {
        var item = WindowsMenuRenderer.Item(labelKey,
            shortcut: EditorToolHotkeyHelper.GetActionHotkeyLabel(hotkeyId),
            iconId: "position");
        item.Enabled = _canvas.CanReorderSelection(action);
        item.Click += (_, _) => _canvas.ReorderSelection(action);
        return item;
    }

    private void DoOpenLocation()
    {
        if (string.IsNullOrWhiteSpace(_savedFilePath) || !File.Exists(_savedFilePath)) return;
        try
        {
            var psi = new ProcessStartInfo("explorer.exe", $"/select,\"{_savedFilePath}\"")
            {
                UseShellExecute = true
            };
            Process.Start(psi);
        }
        catch (Exception ex)
        {
            ThemedConfirmDialog.Alert(Handle, LocalizationService.Translate("Error"), ex.Message, error: true);
        }
    }

    private void DoShowProperties()
    {
        if (string.IsNullOrWhiteSpace(_savedFilePath) || !File.Exists(_savedFilePath)) return;
        try
        {
            var info = new SHELLEXECUTEINFO
            {
                cbSize = Marshal.SizeOf<SHELLEXECUTEINFO>(),
                fMask = SEE_MASK_INVOKEIDLIST,
                hwnd = Handle,
                lpVerb = "properties",
                lpFile = _savedFilePath,
                nShow = SW_SHOW
            };
            if (!ShellExecuteEx(ref info))
            {
                ThemedConfirmDialog.Alert(Handle, LocalizationService.Translate("Error"), LocalizationService.Translate("Could not open the file properties dialog."), error: true);
            }
        }
        catch (Exception ex)
        {
            ThemedConfirmDialog.Alert(Handle, LocalizationService.Translate("Error"), ex.Message, error: true);
        }
    }

    public void ToggleRulers(bool show)
    {
        _rulersEnabled = show;
        foreach (var doc in _documents)
            doc.Canvas.EditorShowRulers = show;
        ApplyRulerAndTabLayout();
        RefreshLayoutAndRedraw();
    }

    private void OnEditorDragEnter(object? sender, DragEventArgs e)
    {
        if (e.Data is not null && e.Data.GetDataPresent(DataFormats.FileDrop))
        {
            e.Effect = DragDropEffects.Copy;
            if (_canvas.IsWelcomeVisible)
                _canvas.WelcomeDragOver = true;
        }
        else
        {
            e.Effect = DragDropEffects.None;
            _canvas.WelcomeDragOver = false;
        }
    }

    private void OnEditorDragLeave(object? sender, EventArgs e)
    {
        _canvas.WelcomeDragOver = false;
    }

    private void OnEditorDragDrop(object? sender, DragEventArgs e)
    {
        _canvas.WelcomeDragOver = false;

        if (e.Data is null || !e.Data.GetDataPresent(DataFormats.FileDrop))
            return;

        if (_canvas.IsDefaultBlank)
            _canvas.DismissWelcomeOverlay();

        var files = (string[]?)e.Data.GetData(DataFormats.FileDrop);
        if (files is null || files.Length == 0)
            return;

        var filePath = files[0];
        if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
            return;

        try
        {
            var ext = Path.GetExtension(filePath).ToLowerInvariant();
            var isProject = ext == ".csnp";
            var supportedExtensions = new[] { ".csnp", ".png", ".jpg", ".jpeg", ".bmp", ".webp" };
            
            if (Array.IndexOf(supportedExtensions, ext) < 0)
            {
                ThemedConfirmDialog.Alert(Handle,
                    LocalizationService.Translate("Error importing image"),
                    LocalizationService.Translate("Unsupported file format. Please drop a .csnp project or a supported image (.png, .jpg, .jpeg, .bmp, .webp)."),
                    error: true);
                return;
            }

            if (isProject)
            {
                var sizeEval = ImageOpenPolicy.EvaluateFileSize(filePath, ImageOpenSource.UserImport);
                if (!sizeEval.IsAllowed)
                {
                    ThemedConfirmDialog.Alert(Handle, sizeEval.ErrorTitle, sizeEval.FormatErrorMessage(), error: true);
                    return;
                }

                var (baseBitmap, projectData) = CanvasProjectService.LoadProject(filePath);
                var dimEval = ImageOpenPolicy.EvaluateBitmap(baseBitmap, ImageOpenSource.UserImport, sizeEval.FileSizeBytes);
                if (!dimEval.IsAllowed)
                {
                    baseBitmap.Dispose();
                    ThemedConfirmDialog.Alert(Handle, dimEval.ErrorTitle, dimEval.FormatErrorMessage(), error: true);
                    return;
                }

                OpenProjectInTab(baseBitmap, projectData, filePath, autoMaximize: false, performanceWarning: dimEval.ShouldWarn);
            }
            else
            {
                var eval = ImageOpenPolicy.EvaluateAndLoad(
                    filePath,
                    ImageOpenSource.UserImport,
                    LoadDecoupledBitmap,
                    out var captured);
                if (!eval.IsAllowed || captured is null)
                {
                    ThemedConfirmDialog.Alert(Handle, eval.ErrorTitle, eval.FormatErrorMessage(), error: true);
                    return;
                }

                OpenDocumentInTab(captured, filePath, autoMaximize: false, performanceWarning: eval.ShouldWarn, ImageOpenSource.UserImport);
                captured.Dispose();
                AddRecentFile(filePath);
            }
        }
        catch (Exception ex)
        {
            ThemedConfirmDialog.Alert(Handle, LocalizationService.Translate("Error importing image"), ex.Message, error: true);
        }
    }
}
