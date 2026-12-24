using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Windows.Forms;
using CyberSnap.Capture;
using CyberSnap.Helpers;
using CyberSnap.Services;
using CyberSnap.UI.Controls;

namespace CyberSnap.UI.Editor;

public sealed partial class EditorForm
{

    private Panel BuildTopBar()
    {
        // Main container panel
        _topBarPanel = new Panel
        {
            Dock = DockStyle.Top,
            Height = 108,
            BackColor = EditorColors.TitleBar,
        };
        // Seamless top bar matching Settings window (no bottom border)
        _topBarPanel.MouseDown += BeginWindowDrag;

        // Row 1: Title Bar Panel
        _titleBarPanel = new Panel
        {
            Dock = DockStyle.Top,
            Height = 44,
            BackColor = Color.Transparent,
            Padding = new Padding(0, 0, 18, 0),
        };
        _titleBarPanel.MouseDown += BeginWindowDrag;

        _editorTitleButton = new EditorTitleButton
        {
            Dock = DockStyle.Left,
            FlatStyle = FlatStyle.Flat,
            UseVisualStyleBackColor = false,
            TextAlign = ContentAlignment.MiddleLeft,
            UseMnemonic = false,
            Cursor = Cursors.Hand,
        };
        _editorTitleButton.FlatAppearance.BorderSize = 0;
        EditorFonts.Bind(_editorTitleButton, dpi => EditorFonts.Chrome(9.5f, FontStyle.Bold, dpi));
        UpdateControlTheme(_editorTitleButton);
        UpdateEditorTitleText();
        _editorTitleButton.Click += OpenEditorAbout;
        // Same chip as the shared title bars, but the editor keeps bare F1 for the Pick
        // tool, so its About gesture is Ctrl+F1.
        RegisterHoverTooltip(_editorTitleButton,
            $"{LocalizationService.Translate(WindowTitles.AboutTooltip)}  (Ctrl+F1)", above: false);

        var clickTimer = new System.Windows.Threading.DispatcherTimer(System.Windows.Threading.DispatcherPriority.Input);
        _editorTitleClickTimer = clickTimer;
        clickTimer.Tick += (_, _) =>
        {
            clickTimer.Stop();
            OpenAboutFromPointer();
        };
        void OpenAboutFromPointer()
        {
            if (_editorTitleButton.Focused)
                _canvas.Focus();
            OpenEditorAbout(_editorTitleButton, EventArgs.Empty);
        }

        Rectangle dragBounds = Rectangle.Empty;
        Rectangle doubleClickBounds = Rectangle.Empty;
        long pressedAt = 0;
        long doubleClickDeadline = 0;
        bool doubleClick = false;
        _editorTitleButton.MouseDown += (_, e) =>
        {
            if (e.Button != MouseButtons.Left) return;
            pressedAt = Environment.TickCount64;
            doubleClick = clickTimer.IsEnabled && pressedAt <= doubleClickDeadline
                && doubleClickBounds.Contains(_editorTitleButton.PointToScreen(e.Location));
            if (doubleClick)
            {
                clickTimer.Stop();
                ToggleWindowState();
                return;
            }
            Size size = SystemInformation.DragSize;
            dragBounds = new Rectangle(e.X - size.Width / 2, e.Y - size.Height / 2, size.Width, size.Height);
        };
        _editorTitleButton.MouseClick += (_, e) =>
        {
            if (e.Button != MouseButtons.Left || doubleClick) return;
            var point = _editorTitleButton.PointToScreen(e.Location);
            var size = SystemInformation.DoubleClickSize;
            doubleClickBounds = new Rectangle(point.X - size.Width / 2, point.Y - size.Height / 2, size.Width, size.Height);
            DismissVisibleHoverTooltips();
            clickTimer.Stop();
            doubleClickDeadline = pressedAt + SystemInformation.DoubleClickTime;
            long remaining = doubleClickDeadline - Environment.TickCount64;
            if (remaining <= 0)
                OpenAboutFromPointer();
            else
            {
                clickTimer.Interval = TimeSpan.FromMilliseconds(remaining);
                clickTimer.Start();
            }
        };
        _editorTitleButton.MouseMove += (_, e) =>
        {
            if (!doubleClick && e.Button == MouseButtons.Left && _editorTitleButton.Capture && !dragBounds.Contains(e.Location))
            {
                clickTimer.Stop();
                DismissVisibleHoverTooltips();
                BeginWindowDrag(_editorTitleButton, e);
                if (_editorTitleButton.Focused)
                    _canvas.Focus();
            }
        };

        RebuildBrandBitmap();

        _editorTitleButton.Paint += (_, e) =>
        {
            if (_brandBitmap is null) return;
            var g = e.Graphics;
            g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
            int iconSize = EditorTitlePixels(17);
            g.DrawImage(_brandBitmap, new Rectangle(EditorTitlePixels(14), (_editorTitleButton.Height - iconSize) / 2,
                iconSize, iconSize));
        };

        // Window controls FlowLayoutPanel (Dock Right)
        var windowActions = new FlowLayoutPanel
        {
            Dock = DockStyle.Right,
            FlowDirection = FlowDirection.RightToLeft,
            WrapContents = false,
            AutoSize = true,
            BackColor = Color.Transparent,
            Margin = new Padding(0),
            Padding = new Padding(0),
        };
        windowActions.MouseDown += BeginWindowDrag;

        _closeButton = MakeChromeButton("close", LocalizationService.Translate("Close"), "Alt+F4");
        _closeButton.Click += (_, _) => Close();
        windowActions.Controls.Add(_closeButton);

        // A frameless window is outside Aero Snap: the shell swallows Win+Up/Down before the
        // form sees the arrow (measured), so the hints advertise the gestures the editor
        // actually handles in ProcessCmdKey.
        _windowStateButton = MakeChromeButton("maximize", LocalizationService.Translate("Maximize"), "Alt+↑");
        _windowStateButton.Click += (_, _) => ToggleWindowState();
        windowActions.Controls.Add(_windowStateButton);

        _minimizeButton = MakeChromeButton("minimize", LocalizationService.Translate("Minimize"), "Alt+↓");
        _minimizeButton.Click += (_, _) =>
        {
            DismissVisibleHoverTooltips();
            WindowState = FormWindowState.Minimized;
        };
        windowActions.Controls.Add(_minimizeButton);

        windowActions.Controls.Add(MakeSeparator());
        _menuButton = MakeChromeButton("more", LocalizationService.Translate("More"), "Alt+M");
        _menuButton.Click += (_, _) => ShowBurgerMenuFromButton();
        windowActions.Controls.Add(_menuButton);

        // Filename Label in the middle
        _titleFileNameText = LocalizationService.Translate("Untitled");
        _titleFileNameLabel = new DoubleBufferedPanel
        {
            Dock = DockStyle.Fill,
            BackColor = Color.Transparent,
        };
        EditorFonts.Bind(_titleFileNameLabel, dpi => EditorFonts.Fixed("Consolas", 10.5f, FontStyle.Bold, dpi));
        _titleFileNameLabel.MouseDown += BeginWindowDrag;
        _titleFileNameLabel.Paint += (_, e) =>
        {
            var g = e.Graphics;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            bool dirty = _canvas.IsDirty;
            bool hasSavedPath = !string.IsNullOrWhiteSpace(_savedFilePath);

            var indicator = GetTitleStatusIndicatorBounds();

            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            EditorColors.DrawStatusLed(g, indicator.Left, indicator.Top + indicator.Height / 2,
                dirty, hasSavedPath, auraSize: indicator.Width);

            int textX = indicator.Right + TitleStatusIndicatorGap;
            TextRenderer.DrawText(g, _titleFileNameText, _titleFileNameLabel.Font,
                new Rectangle(textX, 0, _titleFileNameLabel.Width - textX, _titleFileNameLabel.Height),
                EditorColors.TextPrimary,
                TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        };

        RegisterHoverTooltip(
            _titleFileNameLabel,
            () => FormatDocumentStatusTooltip(_canvas.IsDirty, !string.IsNullOrWhiteSpace(_savedFilePath)),
            above: false,
            boundsProvider: () => GetTitleStatusTooltipBounds(Cursor.Position));

        _titleBarPanel.Controls.Add(_titleFileNameLabel);
        _titleBarPanel.Controls.Add(_editorTitleButton);
        _titleBarPanel.Controls.Add(windowActions);

        // Row 2: Command Bar Panel
        var commandViewport = new Panel
        {
            BackColor = Color.Transparent,
            Margin = new Padding(0),
        };
        EnableDoubleBuffering(commandViewport);
        commandViewport.MouseDown += BeginWindowDrag;

        var commandActions = new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            BackColor = Color.Transparent,
            Padding = new Padding(0),
            Margin = new Padding(0),
        };
        EnableDoubleBuffering(commandActions);
        commandActions.MouseDown += BeginWindowDrag;

        // New, Open & Save (project operations)
        _newCommandButton = RegisterLocalizedCommand("document", "New", false);
        _newCommandButton.Click += (_, _) => DoNewCanvas();
        RegisterHoverTooltip(_newCommandButton, () => WithShortcut("Start a new document", "Ctrl+N"), above: false);
        commandActions.Controls.Add(_newCommandButton);

        _openCommandButton = RegisterLocalizedCommand("folder", "Open", false);
        _openCommandButton.Click += (_, _) => DoOpen();
        RegisterHoverTooltip(_openCommandButton, () => WithShortcut(LocalizationService.Translate("Open a CyberSnap project file"), "Ctrl+O"), above: false);
        commandActions.Controls.Add(_openCommandButton);

        _saveButton = RegisterLocalizedCommand("save", "Save", false);
        _saveButton.Click += (_, _) => DoSave();
        RegisterHoverTooltip(_saveButton, () => WithShortcut(LocalizationService.Translate("Save as CyberSnap project file"), "Ctrl+S"), above: false);
        commandActions.Controls.Add(_saveButton);

        commandActions.Controls.Add(MakeSeparator());

        // Capture & Gallery
        _captureButton = RegisterLocalizedCommand("captureRect", "Capture", false);
        _captureButton.Click += (_, _) =>
        {
            if (System.Windows.Application.Current is CyberSnap.App app)
                app.OnHotkeyPressedProxy();
        };
        RegisterHoverTooltip(_captureButton, () => WithShortcut(LocalizationService.Translate("Take a new screenshot"), EditorToolHotkeyHelper.GetCaptureHotkeyLabel() ?? "Alt+Shift+A"), above: false);
        commandActions.Controls.Add(_captureButton);

        _galleryButton = RegisterLocalizedCommand("history", "Gallery", false);
        _galleryButton.Click += (_, _) => OpenHistoryWindow();
        RegisterHoverTooltip(_galleryButton, "Open Capture Gallery", above: false);
        commandActions.Controls.Add(_galleryButton);

        commandActions.Controls.Add(MakeSeparator());

        // Undo & Redo
        _undoButton = RegisterLocalizedCommand("undo", "Undo", false);
        _undoButton.Click += (_, _) => _canvas.Undo();
        RegisterHoverTooltip(_undoButton, () => WithShortcut("Undo the last change", "Ctrl+Z"), above: false);
        commandActions.Controls.Add(_undoButton);

        _redoButton = RegisterLocalizedCommand("redo", "Redo", false);
        _redoButton.Click += (_, _) => _canvas.Redo();
        RegisterHoverTooltip(_redoButton, () => WithShortcut("Redo the last undone change", "Ctrl+Y"), above: false);
        commandActions.Controls.Add(_redoButton);

        commandActions.Controls.Add(MakeSeparator());

        // Clipboard: Copy & Paste
        _copyButton = RegisterLocalizedCommand("copy", "Copy", false);
        _copyButton.Click += (_, _) => DoCopy();
        RegisterHoverTooltip(_copyButton, () => WithShortcut("Copy entire canvas to clipboard", "Ctrl+C"), above: false);
        commandActions.Controls.Add(_copyButton);

        _pasteButton = RegisterLocalizedCommand("paste", "Paste", false);
        _pasteButton.Click += (_, _) => DoPaste();
        RegisterHoverTooltip(_pasteButton, () => WithShortcut("Paste image from clipboard", "Ctrl+V"), above: false);
        commandActions.Controls.Add(_pasteButton);

        commandActions.Controls.Add(MakeSeparator());

        // Share then Export (each is a split-button: primary + chevron)
        _shareButton = RegisterLocalizedCommand("share", "Share", false);
        _shareButton.RoundLeftOnly = true;
        _shareButton.Margin = new Padding(2, 0, 0, 0);
        _shareButton.Click += (_, _) => DoShare();
        RegisterHoverTooltip(_shareButton, () => WithShortcut(LocalizationService.Translate("Upload and copy a shareable link."), "Ctrl+U"), above: false);
        commandActions.Controls.Add(_shareButton);

        _shareMenuButton = new EditorCommandButton
        {
            IconId = "chevronDown",
            Text = "",
            Primary = false,
            Width = 28,
            Height = EditorCommandButton.DesignHeight,
            RoundRightOnly = true,
            Margin = new Padding(0, 0, 2, 0),
        };
        _shareMenuButton.Click += (_, _) => ShowShareMenu();
        RegisterHoverTooltip(_shareMenuButton, LocalizationService.Translate("Choose share destination"), above: false);
        commandActions.Controls.Add(_shareMenuButton);

        _shareButton.MouseEnter += (_, _) => { _shareMenuButton.HoverOverride = true; };
        _shareButton.MouseLeave += (_, _) => { _shareMenuButton.HoverOverride = false; };
        _shareButton.MouseDown += (_, _) => { _shareMenuButton.PressedOverride = true; };
        _shareButton.MouseUp += (_, _) => { _shareMenuButton.PressedOverride = false; };

        _shareMenuButton.MouseEnter += (_, _) => { _shareButton.HoverOverride = true; };
        _shareMenuButton.MouseLeave += (_, _) => { _shareButton.HoverOverride = false; };
        _shareMenuButton.MouseDown += (_, _) => { _shareButton.PressedOverride = true; };
        _shareMenuButton.MouseUp += (_, _) => { _shareButton.PressedOverride = false; };

        _exportButton = RegisterLocalizedCommand("export", "Export", false);
        _exportButton.RoundLeftOnly = true;
        _exportButton.Margin = new Padding(2, 0, 0, 0);
        _exportButton.Click += (_, _) => DoSaveAs();
        RegisterHoverTooltip(_exportButton, () => WithShortcut(LocalizationService.Translate("Save a duplicate of the document to .png, .jpg or .pdf format"), "Ctrl+Shift+S"), above: false);
        commandActions.Controls.Add(_exportButton);

        _exportMenuButton = new EditorCommandButton
        {
            IconId = "chevronDown",
            Text = "",
            Primary = false,
            Width = 28,
            Height = EditorCommandButton.DesignHeight,
            RoundRightOnly = true,
            Margin = new Padding(0, 0, 2, 0),
        };
        _exportMenuButton.Click += (_, _) => ShowExportMenu();
        RegisterHoverTooltip(_exportMenuButton, LocalizationService.Translate("Choose export format"), above: false);
        commandActions.Controls.Add(_exportMenuButton);

        _exportButton.MouseEnter += (_, _) => { _exportMenuButton.HoverOverride = true; };
        _exportButton.MouseLeave += (_, _) => { _exportMenuButton.HoverOverride = false; };
        _exportButton.MouseDown += (_, _) => { _exportMenuButton.PressedOverride = true; };
        _exportButton.MouseUp += (_, _) => { _exportMenuButton.PressedOverride = false; };

        _exportMenuButton.MouseEnter += (_, _) => { _exportButton.HoverOverride = true; };
        _exportMenuButton.MouseLeave += (_, _) => { _exportButton.HoverOverride = false; };
        _exportMenuButton.MouseDown += (_, _) => { _exportButton.PressedOverride = true; };
        _exportMenuButton.MouseUp += (_, _) => { _exportButton.PressedOverride = false; };

        _commandViewport = commandViewport;
        _commandActions = commandActions;
        _commandScroll = new HScrollBar { Dock = DockStyle.Bottom, Visible = false, TabStop = false };
        _commandScroll.ValueChanged += (_, _) => UpdateCommandViewport();
        commandViewport.Controls.Add(commandActions);
        commandViewport.Controls.Add(_commandScroll);
        foreach (var button in commandActions.Controls.OfType<Button>())
            button.GotFocus += (_, _) => RevealCommand(button);
        _topBarPanel.ClientSizeChanged += (_, _) => QueueCommandLayout();
        commandActions.Layout += (_, _) => QueueCommandLayout();

        _topBarPanel.Controls.Add(commandViewport);
        _topBarPanel.Controls.Add(_titleBarPanel);
        UpdateCommandViewport();

        UpdateWindowStateButton();

        InitializeMenuHoverTriggers();

        return _topBarPanel;
    }

    private Rectangle GetTitleStatusIndicatorBounds()
    {
        int textWidth = TextRenderer.MeasureText(_titleFileNameText, _titleFileNameLabel.Font).Width;
        int groupWidth = TitleStatusIndicatorSize + TitleStatusIndicatorGap + textWidth;
        return new Rectangle(Math.Max(4, (_titleFileNameLabel.Width - groupWidth) / 2),
            (_titleFileNameLabel.Height - TitleStatusIndicatorSize) / 2,
            TitleStatusIndicatorSize, TitleStatusIndicatorSize);
    }

    private int EditorTitlePixels(int size)
        => Math.Max(size, (int)Math.Round(size * DeviceDpi / 96.0 * UiChrome.UiScale));

    private void UpdateEditorTitleText()
    {
        _editorTitleButton.Text = LocalizationService.Translate("Annotations Editor");
        _editorTitleButton.AccessibleDescription = LocalizationService.Translate(WindowTitles.AboutTooltip);
        UpdateEditorTitleLayout();
    }

    private void UpdateEditorTitleLayout()
    {
        _editorTitleButton.Padding = new Padding(EditorTitlePixels(14) + EditorTitlePixels(17) + EditorTitlePixels(8), 0, 16, 0);
        _editorTitleButton.Width = _editorTitleButton.GetPreferredSize(Size.Empty).Width;
    }

    private void OpenEditorAbout(object? sender, EventArgs e)
    {
        DismissVisibleHoverTooltips();
        if (System.Windows.Application.Current is not CyberSnap.App app)
            return;

        if (sender == _editorTitleButton)
            app.ShowAboutFromTitle();
        else
            app.ShowAbout();
    }

    // WinForms title-bar buttons can fire a spurious second Click after a synchronous resize
    // (the icon swaps under the still-pressed cursor). Ignore duplicate toggles briefly after.
    private const int WindowStateToggleCooldownMs = 300;

    private void ToggleWindowState()
    {
        var now = DateTime.UtcNow;
        if (_windowStateToggleInProgress || now < _windowStateToggleGuardUntilUtc)
            return;

        DismissVisibleHoverTooltips();
        _windowStateToggleInProgress = true;
        try
        {
            if (_isManualMaximized)
                RestoreManualMaximize();
            else
                ApplyManualMaximize();

            UpdateWindowStateButton();
        }
        finally
        {
            _windowStateToggleInProgress = false;
            _windowStateToggleGuardUntilUtc = DateTime.UtcNow.AddMilliseconds(WindowStateToggleCooldownMs);
        }
    }

    private void UpdateWindowStateButton()
    {
        if (_windowStateButton is null)
            return;

        _windowStateButton.IconId = _isManualMaximized ? "restore" : "maximize";
        _windowStateButton.AccessibleName =
            LocalizationService.Translate(_isManualMaximized ? "Restore" : "Maximize");
        // Alt+Up maximizes or restores; Alt+Down minimizes in both states, so neither
        // chrome button loses its hint when the window is maximized.
        _windowStateButton.Tag = "Alt+↑";
        if (_minimizeButton is not null)
            _minimizeButton.Tag = "Alt+↓";
    }

    private EditorToolButton? GetEmojiToolButton() =>
        _toolButtons.TryGetValue(AnnotationCanvas.CanvasTool.Emoji, out var b) ? b : null;

    private void OpenEmojiPicker(EditorToolButton? anchor)
    {
        // Clicking Emoji while the picker is open toggles it shut on the same click.
        if (_emojiPicker is { IsDisposed: false })
        {
            _emojiPicker.Close();
            _canvas.Focus();
            return;
        }

        _emojiPicker = new EmojiPickerPopup(_canvas);
        _emojiPicker.EmojiChosen += emoji =>
        {
            _canvas.SelectedEmoji = emoji;
            _canvas.ActiveTool = AnnotationCanvas.CanvasTool.Emoji;
            _canvas.Focus();
            // ActiveTool no-ops when already Emoji; refresh the place/resize hint explicitly.
            UpdateLiveStatusText();
        };
        _emojiPicker.FormClosed += (_, _) =>
        {
            _emojiPicker = null;
        };

        var anchorRect = anchor is not null
            ? anchor.RectangleToScreen(anchor.ClientRectangle)
            : new Rectangle(Cursor.Position, Size.Empty);
        _emojiPicker.ShowNear(anchorRect);
    }

    private static void OpenSettingsWindow()
    {
        if (System.Windows.Application.Current is not CyberSnap.App app)
            return;

        if (app.Dispatcher.CheckAccess())
        {
            app.ShowSettings();
            return;
        }

        _ = app.Dispatcher.BeginInvoke(app.ShowSettings);
    }

    private static void OpenHistoryWindow()
    {
        if (System.Windows.Application.Current is not CyberSnap.App app)
            return;

        if (app.Dispatcher.CheckAccess())
        {
            app.ShowHistory();
            return;
        }

        _ = app.Dispatcher.BeginInvoke(app.ShowHistory);
    }

    private System.Windows.Forms.Timer? _shareMenuHoverTimer;
    private System.Windows.Forms.Timer? _shareMenuOpenTimer;
    private System.Windows.Forms.Timer? _exportMenuHoverTimer;
    private System.Windows.Forms.Timer? _exportMenuOpenTimer;

    private void InitializeMenuHoverTriggers()
    {
        // Share hover trigger
        _shareMenuButton.MouseEnter += (s, e) =>
        {
            if (_shareMenu != null && _shareMenu.Visible)
                return;

            _shareMenuOpenTimer?.Stop();
            _shareMenuOpenTimer = new System.Windows.Forms.Timer { Interval = 150 };
            _shareMenuOpenTimer.Tick += (sender, args) =>
            {
                _shareMenuOpenTimer.Stop();
                var mousePos = Cursor.Position;
                var btnRect = _shareMenuButton.RectangleToScreen(_shareMenuButton.ClientRectangle);
                if (btnRect.Contains(mousePos))
                {
                    ShowShareMenu();
                    StartShareMenuHoverTimer();
                }
            };
            _shareMenuOpenTimer.Start();
        };

        _shareMenuButton.MouseLeave += (s, e) =>
        {
            _shareMenuOpenTimer?.Stop();
        };

        // Export hover trigger
        _exportMenuButton.MouseEnter += (s, e) =>
        {
            if (_exportMenu != null && _exportMenu.Visible)
                return;

            _exportMenuOpenTimer?.Stop();
            _exportMenuOpenTimer = new System.Windows.Forms.Timer { Interval = 150 };
            _exportMenuOpenTimer.Tick += (sender, args) =>
            {
                _exportMenuOpenTimer.Stop();
                var mousePos = Cursor.Position;
                var btnRect = _exportMenuButton.RectangleToScreen(_exportMenuButton.ClientRectangle);
                if (btnRect.Contains(mousePos))
                {
                    ShowExportMenu();
                    StartExportMenuHoverTimer();
                }
            };
            _exportMenuOpenTimer.Start();
        };

        _exportMenuButton.MouseLeave += (s, e) =>
        {
            _exportMenuOpenTimer?.Stop();
        };
    }

    private void StartShareMenuHoverTimer()
    {
        if (_shareMenuHoverTimer == null)
        {
            _shareMenuHoverTimer = new System.Windows.Forms.Timer { Interval = 100 };
            _shareMenuHoverTimer.Tick += ShareMenuHoverTimer_Tick;
        }
        _shareMenuHoverTimer.Start();
    }

    private void StopShareMenuHoverTimer()
    {
        _shareMenuHoverTimer?.Stop();
    }

    private void ShareMenuHoverTimer_Tick(object? sender, EventArgs e)
    {
        if (_shareMenu == null || !_shareMenu.Visible)
        {
            StopShareMenuHoverTimer();
            return;
        }

        var mousePos = Cursor.Position;
        var btnRect = _shareMenuButton.RectangleToScreen(_shareMenuButton.ClientRectangle);
        var mainBtnRect = _shareButton.RectangleToScreen(_shareButton.ClientRectangle);
        var menuRect = _shareMenu.Bounds;

        btnRect.Inflate(4, 4);
        mainBtnRect.Inflate(4, 4);
        menuRect.Inflate(4, 4);

        if (!btnRect.Contains(mousePos) && !mainBtnRect.Contains(mousePos) && !menuRect.Contains(mousePos))
        {
            _shareMenu.Close();
            StopShareMenuHoverTimer();
        }
    }

    private void StartExportMenuHoverTimer()
    {
        if (_exportMenuHoverTimer == null)
        {
            _exportMenuHoverTimer = new System.Windows.Forms.Timer { Interval = 100 };
            _exportMenuHoverTimer.Tick += ExportMenuHoverTimer_Tick;
        }
        _exportMenuHoverTimer.Start();
    }

    private void StopExportMenuHoverTimer()
    {
        _exportMenuHoverTimer?.Stop();
    }

    private void ExportMenuHoverTimer_Tick(object? sender, EventArgs e)
    {
        if (_exportMenu == null || !_exportMenu.Visible)
        {
            StopExportMenuHoverTimer();
            return;
        }

        var mousePos = Cursor.Position;
        var btnRect = _exportMenuButton.RectangleToScreen(_exportMenuButton.ClientRectangle);
        var mainBtnRect = _exportButton.RectangleToScreen(_exportButton.ClientRectangle);
        var menuRect = _exportMenu.Bounds;

        btnRect.Inflate(4, 4);
        mainBtnRect.Inflate(4, 4);
        menuRect.Inflate(4, 4);

        if (!btnRect.Contains(mousePos) && !mainBtnRect.Contains(mousePos) && !menuRect.Contains(mousePos))
        {
            _exportMenu.Close();
            StopExportMenuHoverTimer();
        }
    }

}
