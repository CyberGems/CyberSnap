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
    private Panel _topBarPanel = null!;
    private Panel _titleBarPanel = null!;
    private Panel _statusBarPanel = null!;
    private Panel _toolbarPanel = null!;
    private Panel _toolbarHost = null!;
    private Bitmap? _brandBitmap;
    private Label _coordsLabel = null!;
    private Control _coordsPanel = null!;
    private Label _fileNameLabel = null!;
    private Label _liveStatusLabel = null!;
    private Control _hintArea = null!;
    private DoubleBufferedPanel _titleFileNameLabel = null!;
    private string _titleFileNameText = "";
    private EditorZoomBarButton _zoomResetButton = null!;
    private EditorScaleMenuButton _scaleButton = null!;
    private bool _applyingEditorScale;
    private DateTime _scaleMenuLastClosed = DateTime.MinValue;
    private EditorZoomSlider _zoomSlider = null!;
    private bool _suppressZoomSliderChange;
    private EditorCommandButton _undoButton = null!;
    private EditorCommandButton _redoButton = null!;
    private EditorCommandButton _saveButton = null!;
    private EditorCommandButton _copyButton = null!;
    private EditorCommandButton _pasteButton = null!;
    private EditorChromeButton _windowStateButton = null!;
    private EditorZoomBarButton _zoomViewBtn = null!;
    private EditorToggleSwitch _toggleFrameSwitch = null!;
    private EditorToggleSwitch _toggleFitSwitch = null!;
    private EditorToggleSwitch _togglePanLockSwitch = null!;
    private readonly Dictionary<AnnotationCanvas.CanvasTool, EditorToolButton> _toolButtons = new();
    private readonly Dictionary<AnnotationCanvas.CanvasTool, (string labelKey, string? displayKey)> _toolButtonLabels = new();
    private readonly List<(EditorToolButton Button, string LabelKey, string DisplayKey, string HotkeyId)> _transformButtons = new();
    private readonly List<(EditorCommandButton Button, string LabelKey)> _localizedCommandButtons = new();
    private EditorChromeButton? _closeButton;
    private EditorChromeButton? _minimizeButton;
    private EditorChromeButton? _menuButton;
    private Button _editorTitleButton = null!;
    private System.Windows.Threading.DispatcherTimer? _editorTitleClickTimer;
    private EditorCommandButton _galleryButton = null!;
    private EditorCommandButton _captureButton = null!;
    private EditorCommandButton _newCommandButton = null!;
    private EditorCommandButton _openCommandButton = null!;
    private EditorCommandButton _exportButton = null!;
    private EditorCommandButton _shareButton = null!;
    private EditorCommandButton _shareMenuButton = null!;
    private ContextMenuStrip? _shareMenu;
    private EditorCommandButton _exportMenuButton = null!;
    private ContextMenuStrip? _exportMenu;
    private CancellationTokenSource? _shareCts;
    private bool _shareInProgress;
    private EmojiPickerPopup? _emojiPicker;
    private readonly Dictionary<Color, EditorColorButton> _colorButtons = new();
    private EditorColorButton _customColorButton = null!;
    private readonly List<EditorStrokeWidthButton> _strokeWidthButtons = new();

    private static readonly Color[] PaletteColors =
    {
        Color.FromArgb(0, 255, 255),
        Color.FromArgb(0, 136, 255),
        Color.FromArgb(168, 85, 247),
        Color.FromArgb(255, 45, 85),
        Color.FromArgb(245, 158, 11),
        Color.FromArgb(234, 179, 8),
        Color.FromArgb(34, 197, 94),
        Color.White,
        Color.FromArgb(236, 72, 153),
        Color.FromArgb(148, 163, 184),
        Color.Black,
    };

    /// <summary>Cyan swatch — the palette chip selected when no persisted color is available.</summary>
    private static Color DefaultPaletteColor => PaletteColors[0];

    /// <summary>
    /// Maps a stored ARGB to a drawable palette color. 0 / fully transparent was previously
    /// applied as-is, so the first shape showed only the drop-shadow ("neutral") and no chip.
    /// </summary>
    private static Color ResolvePersistedToolColor(int argb)
    {
        if (argb == 0) return DefaultPaletteColor;
        var color = Color.FromArgb(argb);
        return color.A == 0 ? DefaultPaletteColor : color;
    }

    /// <summary>Compact tool-cell height so the palette does not stretch when the editor is maximized.</summary>
    private const int ToolButtonRowHeight = 66;
    internal const int StatusControlHeight = 38;
    private const int TitleStatusIndicatorSize = 14;
    private const int TitleStatusIndicatorGap = 8;

    private void ShowColorPickerPopup(EditorColorButton button)
    {
        double dpiScaleX = button.DeviceDpi / 96.0;
        double dpiScaleY = button.DeviceDpi / 96.0;

        double physicalWidth = 280 * dpiScaleX;
        double physicalHeight = 360 * dpiScaleY;

        if (!Native.User32.GetWindowRect(button.Handle, out var rect))
        {
            return;
        }

        var hMonitor = Native.User32.MonitorFromWindow(button.Handle, 2); // MONITOR_DEFAULTTONEAREST = 2
        var monitorInfo = new Native.User32.MONITORINFO();
        monitorInfo.cbSize = System.Runtime.InteropServices.Marshal.SizeOf(monitorInfo);
        Native.User32.GetMonitorInfo(hMonitor, ref monitorInfo);
        var monitorRect = monitorInfo.rcWork;

        double physicalLeft = rect.Right + (8 * dpiScaleX);
        if (physicalLeft + physicalWidth > monitorRect.Right)
        {
            physicalLeft = rect.Left - physicalWidth - (8 * dpiScaleX);
        }

        double physicalTop = rect.Top - (100 * dpiScaleY);
        if (physicalTop + physicalHeight > monitorRect.Bottom)
        {
            physicalTop = monitorRect.Bottom - physicalHeight - (8 * dpiScaleY);
        }
        if (physicalTop < monitorRect.Top)
        {
            physicalTop = monitorRect.Top + (8 * dpiScaleY);
        }

        System.Windows.Media.Color? initialWpfColor = null;
        if (button.HasCustomColor)
        {
            var c = button.SwatchColor;
            initialWpfColor = System.Windows.Media.Color.FromRgb(c.R, c.G, c.B);
        }

        var flyout = new ColorPickerFlyoutWindow((int)physicalLeft, (int)physicalTop, wpfColor =>
        {
            var app = System.Windows.Application.Current as CyberSnap.App;
            if (wpfColor is { } c)
            {
                var newColor = Color.FromArgb(c.A, c.R, c.G, c.B);
                button.SwatchColor = newColor;
                button.HasCustomColor = true;
                _canvas.ToolColor = newColor;
                button.Invalidate();
                UpdateColorSwatch();

                if (app != null)
                {
                    app.PersistEditorToolColor(newColor.ToArgb());
                    app.PersistEditorCustomColor(newColor.ToArgb());
                }
            }
            else
            {
                button.HasCustomColor = false;
                button.SwatchColor = Color.Empty;
                button.Invalidate();

                if (app != null)
                {
                    app.PersistEditorCustomColor(0);
                }

                if (button.Checked)
                {
                    var defaultColor = PaletteColors[0];
                    _canvas.ToolColor = defaultColor;
                    if (app != null)
                    {
                        app.PersistEditorToolColor(defaultColor.ToArgb());
                    }
                }
                UpdateColorSwatch();
            }
        }, initialWpfColor);

        flyout.Show();
        flyout.Activate();
        flyout.Focus();
    }

    private float _appliedChromeScale = 1f;
    private EditorToolViewport _toolViewport = null!;
    private TableLayoutPanel _toolSection = null!;
    private Control _colorSection = null!;
    private Panel _commandViewport = null!;
    private FlowLayoutPanel _commandActions = null!;
    private HScrollBar _commandScroll = null!;
    private bool _layingOutCommands;
    private bool _commandLayoutPending;

    private void ApplyChromeDpi()
    {
        if (IsDisposed || Disposing) return;
        float scale = EditorChromeMetrics.Scale(DeviceDpi);
        if (Math.Abs(scale - _appliedChromeScale) > 0.001f)
        {
            float ratio = scale / _appliedChromeScale;
            _appliedChromeScale = scale;
            var factor = new SizeF(ratio, ratio);
            SuspendLayout();
            try
            {
                _topBarPanel.Scale(factor);
                _toolbarHost.Scale(factor);
                _statusBarPanel.Scale(factor);
            }
            finally { ResumeLayout(performLayout: true); }
        }
        UpdateEditorTitleLayout();
        // WinForms scales the minimum form size separately from the chrome.
        // Keep the original resize limits usable on the destination work area.
        var work = Screen.FromControl(this).WorkingArea;
        MinimumSize = new Size(Math.Min(DefaultEditorWidth, work.Width), Math.Min(DefaultEditorHeight, work.Height));
        if (Width > work.Width || Height > work.Height)
            Bounds = NormalizeRestoredBounds(Bounds, work, MinimumSize);
        _coordsLabel.Height = Math.Max(EditorChromeMetrics.Pixels(16, DeviceDpi), _coordsLabel.Font.Height);
        int coordsInset = Math.Max(0, (EditorChromeMetrics.Pixels(StatusControlHeight, DeviceDpi) - _coordsLabel.Height) / 2);
        _coordsLabel.Margin = new Padding(0, coordsInset, 0, coordsInset);
        foreach (var (button, _) in _localizedCommandButtons)
            button.RecalculateWidth();
        _shareMenuButton.Height = _shareButton.Height;
        _exportMenuButton.Height = _exportButton.Height;
        UpdateCommandViewport();
        UpdateToolbarViewport();
        ApplyRulerAndTabLayout();
        Invalidate(invalidateChildren: true);
    }

    private void UpdateCommandViewport()
    {
        if (IsDisposed || Disposing || _layingOutCommands || _commandActions is null) return;
        _layingOutCommands = true;
        try
        {
            int rowWidth = 0;
            int rowHeight = 0;
            foreach (Control control in _commandActions.Controls)
            {
                rowWidth += control.Width + control.Margin.Horizontal;
                rowHeight = Math.Max(rowHeight, control.Height + control.Margin.Vertical);
            }

            int padding = EditorChromeMetrics.Pixels(2, DeviceDpi);
            int availableWidth = _topBarPanel.ClientSize.Width;
            bool needsScroll = rowWidth > availableWidth;
            int scrollHeight = needsScroll
                ? Native.User32.GetSystemMetricsForDpi(Native.User32.SM_CYHSCROLL, (uint)DeviceDpi) : 0;
            int viewportHeight = rowHeight + padding + scrollHeight;
            _topBarPanel.Height = _titleBarPanel.Height + viewportHeight;
            _commandViewport.Bounds = new Rectangle(0, _titleBarPanel.Height, availableWidth, viewportHeight);
            _commandScroll.Height = scrollHeight;
            _commandScroll.Maximum = Math.Max(0, rowWidth - 1);
            _commandScroll.LargeChange = Math.Max(1, availableWidth);
            _commandScroll.SmallChange = EditorChromeMetrics.Pixels(32, DeviceDpi);
            _commandScroll.Value = Math.Min(_commandScroll.Value, Math.Max(0, rowWidth - availableWidth));
            _commandScroll.Visible = needsScroll;
            _commandActions.Size = new Size(rowWidth, rowHeight);
            int inset = Math.Max(0, (availableWidth - rowWidth) / 2);
            _commandActions.Location = new Point(inset - _commandScroll.Value, padding / 2);
        }
        finally { _layingOutCommands = false; }
    }

    private void QueueCommandLayout()
    {
        if (_layingOutCommands || _commandLayoutPending || !IsHandleCreated || IsDisposed || Disposing) return;
        _commandLayoutPending = true;
        BeginInvoke(new Action(() =>
        {
            _commandLayoutPending = false;
            UpdateCommandViewport();
        }));
    }

    private void RevealCommand(Control command)
    {
        if (!_commandScroll.Visible) return;
        int left = _commandScroll.Value;
        int right = left + _commandViewport.ClientSize.Width;
        if (command.Left < left)
            _commandScroll.Value = command.Left;
        else if (command.Right > right)
            _commandScroll.Value = Math.Min(command.Right - _commandViewport.ClientSize.Width,
                _commandScroll.Maximum - _commandScroll.LargeChange + 1);
    }

    private void UpdateToolbarViewport()
    {
        if (IsDisposed || Disposing || _toolViewport is null) return;

        Rectangle area = _toolbarPanel.DisplayRectangle;
        var proposed = new Size(Math.Max(1, area.Width), 0);
        int paletteHeight = _colorSection.GetPreferredSize(proposed).Height;
        int toolSpace = Math.Max(0, area.Height - paletteHeight);
        var groups = _toolSection.Controls.OfType<TableLayoutPanel>();
        var rows = groups.SelectMany(group => group.RowStyles.Cast<RowStyle>().Select((style, index) =>
            (Style: style, Margin: group.GetControlFromPosition(0, index)!.Margin.Vertical))).ToArray();
        int rowSpacing = _toolSection.Padding.Vertical + groups.Sum(group => group.Margin.Vertical)
            + rows.Sum(row => row.Margin);
        var buttons = _toolButtons.Values.Concat(_transformButtons.Select(entry => entry.Button));
        int captionHeight = buttons.Max(button => button.Font.Height);
        int minimumRowHeight = captionHeight + EditorChromeMetrics.Pixels(20, DeviceDpi);
        int preferredRowHeight = Math.Max(minimumRowHeight, EditorChromeMetrics.Pixels(ToolButtonRowHeight, DeviceDpi));
        int rowHeight = Math.Min((toolSpace - rowSpacing) / rows.Length, preferredRowHeight);
        if (rowHeight < minimumRowHeight)
        {
            // When the grid must scroll, keep more room for the icons.
            rowHeight = Math.Min(preferredRowHeight, captionHeight + EditorChromeMetrics.Pixels(30, DeviceDpi));
        }

        foreach (var row in rows)
            row.Style.Height = rowHeight + row.Margin;

        int toolHeight = rows.Length * rowHeight + rowSpacing;
        int viewportHeight = Math.Min(toolSpace, toolHeight);
        _toolViewport.Bounds = new Rectangle(area.Left, area.Top,
            area.Width + _toolViewport.ScrollGutter, viewportHeight);
        _toolViewport.LayoutContent(area.Width, toolHeight);
        // Share any spare space above and below the palette in taller windows.
        int paletteTop = area.Top + viewportHeight + (toolSpace - viewportHeight) / 2;
        _colorSection.Bounds = new Rectangle(area.Left, paletteTop, area.Width, paletteHeight);
    }

    private void BuildToolbar()
    {
        _topBarPanel = BuildTopBar();

        _toolbarPanel = new DoubleBufferedPanel
        {
            Dock = DockStyle.Fill,
            BackColor = EditorColors.BgSecondary,
            Padding = new Padding(20, 10, 20, 8),
        };
        _toolbarPanel.Paint += (_, e) =>
        {
            using var pen = new Pen(EditorColors.BorderSubtle);
            e.Graphics.DrawLine(pen, _toolbarPanel.Width - 1, 0, _toolbarPanel.Width - 1, _toolbarPanel.Height);
        };

        // Same vertical chrome as EditorCanvasFrame so the palette top/bottom line up with the canvas card.
        _toolbarHost = new DoubleBufferedPanel
        {
            Dock = DockStyle.Left,
            Width = 332,
            BackColor = EditorColors.BgPrimary,
            Padding = new Padding(0, EditorCanvasFrame.ChromeInset, 0, EditorCanvasFrame.ChromeInset),
        };
        _toolbarHost.Controls.Add(_toolbarPanel);

        _toolSection = BuildToolSection();
        _colorSection = BuildColorSection();
        _toolSection.Dock = _colorSection.Dock = DockStyle.None;
        _toolSection.AutoSize = _colorSection.AutoSize = false;
        _toolViewport = new EditorToolViewport(_toolSection);
        foreach (var button in _toolButtons.Values.Concat(_transformButtons.Select(entry => entry.Button)))
            button.Enter += (_, _) => _toolViewport.Reveal(button);
        _toolbarPanel.Controls.Add(_toolViewport);
        _toolbarPanel.Controls.Add(_colorSection);
        _toolbarPanel.ClientSizeChanged += (_, _) => UpdateToolbarViewport();
    }

    private void BuildStatusBar()
    {
        _statusBarPanel = new DoubleBufferedPanel
        {
            Dock = DockStyle.Bottom,
            Height = 50,
            BackColor = EditorColors.TitleBar,
            Padding = new Padding(16, 6, 16, 6),
        };
        // Seamless status bar matching Settings window (no top border)

        // BORDER switch (off-screen, instantiated for burger menu synchronization)
        _toggleFrameSwitch = new EditorToggleSwitch
        {
            LabelText = LocalizationService.Translate("Outline"),
            Checked = _canvas.ShowCaptureFrame,
            Height = StatusControlHeight,
            Margin = new Padding(0),
        };
        EditorFonts.Bind(_toggleFrameSwitch, dpi => EditorFonts.Fixed("Segoe UI", 9.5f, FontStyle.Bold, dpi));
        _toggleFrameSwitch.CheckedChanged += (_, _) =>
        {
            _canvas.ShowCaptureFrame = _toggleFrameSwitch.Checked;
            _canvas.Invalidate();
        };

        // Coords: Icon + Label (now sits just left of the zoom controls). Fixed-width label so
        // the adjacent zoom slider doesn't shift horizontally as the coordinate digits change.
        var coordsPanel = new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            AutoSize = true,
            BackColor = Color.Transparent,
            Margin = new Padding(0, 0, 9, 0),
            Visible = SettingsService.LoadStatic()?.EditorShowCoordinates ?? true,
        };
        var coordsIcon = new DoubleBufferedPanel { Width = 16, Height = 16, Margin = new Padding(0, 11, 5, 11) };
        coordsIcon.Paint += (s, e) => StreamlineIcons.DrawIcon(e.Graphics, "select", coordsIcon.ClientRectangle, EditorColors.Accent, 0f, false);
        _coordsLabel = new DoubleBufferedLabel
        {
            AutoSize = false,
            SingleLine = true,
            Width = 114,
            Height = 16,
            MinimumSize = new Size(114, 0),
            Text = "0, 0",
            ForeColor = EditorColors.TextPrimary,
            TextAlign = ContentAlignment.MiddleLeft,
            Margin = new Padding(0, 11, 0, 11),
        };
        EditorFonts.Bind(_coordsLabel, dpi => EditorFonts.Fixed("Consolas", 9f, FontStyle.Bold, dpi));
        coordsPanel.Controls.Add(coordsIcon);
        coordsPanel.Controls.Add(_coordsLabel);
        _coordsPanel = coordsPanel;

        // Dimensions info has been moved to the top bar title (filename layout) to maximize space for hints.



        // One zoom-view toggle (CyberPaste-style): the button offers the *other* mode.
        // Fitted → original 100%; otherwise → fit to window. Hotkeys 0 / 9 stay available.
        _zoomViewBtn = new EditorZoomBarButton
        {
            IconId = "zoomFit",
            Dock = DockStyle.Fill,
            Margin = new Padding(0),
        };
        _zoomViewBtn.Click += (_, _) =>
        {
            if (IsZoomFitted())
                _canvas.ZoomReset();
            else
                _canvas.ZoomFit();
        };

        // AUTO-FIT switch: fit the image to the canvas on load, or show it at real 100% size.
        _toggleFitSwitch = new EditorToggleSwitch
        {
            LabelText = "",
            Checked = _canvas.FitToWindowOnLoad,
            Height = StatusControlHeight,
            Margin = new Padding(8, 0, 0, 0),
        };
        EditorFonts.Bind(_toggleFitSwitch, dpi => EditorFonts.Fixed("Segoe UI", 9.5f, FontStyle.Bold, dpi));
        _toggleFitSwitch.CheckedChanged += (_, _) =>
        {
            _canvas.FitToWindowOnLoad = _toggleFitSwitch.Checked;
            if (System.Windows.Application.Current is CyberSnap.App app)
                app.PersistEditorFitPreference(_toggleFitSwitch.Checked);
        };

        _togglePanLockSwitch = new EditorToggleSwitch
        {
            LabelText = "",
            Checked = _canvas.PanModeLockObjects,
            Height = StatusControlHeight,
            Margin = new Padding(8, 0, 0, 0),
        };
        EditorFonts.Bind(_togglePanLockSwitch, dpi => EditorFonts.Fixed("Segoe UI", 9.5f, FontStyle.Bold, dpi));
        _togglePanLockSwitch.CheckedChanged += (_, _) =>
        {
            _canvas.PanModeLockObjects = _togglePanLockSwitch.Checked;
            if (System.Windows.Application.Current is CyberSnap.App app)
                app.PersistEditorPanModeLockObjects(_togglePanLockSwitch.Checked);
        };

        var zoomHost = new EditorZoomHostPanel
        {
            Width = 182,
            Height = StatusControlHeight,
            BackColor = EditorColors.TitleBar,
            ColumnCount = 3,
            RowCount = 1,
            Margin = new Padding(0),
        };
        zoomHost.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        zoomHost.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 54));
        zoomHost.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 34));
        zoomHost.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

        _zoomResetButton = new EditorZoomBarButton
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(0),
            Text = "100%",
            AccessibleName = LocalizationService.Translate("Reset zoom to 100%"),
        };
        _zoomResetButton.Click += (_, _) => _canvas.ZoomReset();

        _zoomSlider = new EditorZoomSlider
        {
            Dock = DockStyle.Fill,
            BackColor = Color.Transparent,
            AccessibleName = LocalizationService.Translate("Zoom"),
            Minimum = AnnotationCanvas.MinZoomPercent,
            Maximum = AnnotationCanvas.MaxZoomPercent,
            Value = 100,
            Margin = new Padding(0),
        };
        _zoomSlider.ValueChanged += (_, _) =>
        {
            if (_suppressZoomSliderChange) return;
            _canvas.ZoomToPercent(_zoomSlider.Value);
        };

        zoomHost.Controls.Add(_zoomSlider, 0, 0);
        zoomHost.Controls.Add(_zoomResetButton, 1, 0);
        zoomHost.Controls.Add(_zoomViewBtn, 2, 0);

        // Right-side controls grouped in a single FlowLayoutPanel
        var rightControlsFlow = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            AutoSize = true,
            BackColor = Color.Transparent,
            Margin = new Padding(0),
            Padding = new Padding(0),
        };
        // Scale changes the document's pixels. Zoom, just to its right, only changes the view.
        var scaleHost = BuildScaleHost();
        rightControlsFlow.Controls.Add(scaleHost);
        rightControlsFlow.Controls.Add(coordsPanel);
        rightControlsFlow.Controls.Add(zoomHost);
        rightControlsFlow.Controls.Add(_toggleFitSwitch);
        rightControlsFlow.Controls.Add(_togglePanLockSwitch);

        _liveStatusLabel = new DoubleBufferedLabel
        {
            Dock = DockStyle.Fill,
            AutoSize = false,
            SingleLine = true, // one line + ellipsis instead of wrapping to a second row
            ForeColor = EditorColors.TextSecondary,
            TextAlign = ContentAlignment.MiddleLeft,
            Text = "",
        };
        EditorFonts.Bind(_liveStatusLabel, dpi => EditorFonts.Fixed("Segoe UI", 9f, FontStyle.Bold, dpi));

        // Hint area: a lightbulb glyph leads the live hint text. Two-column table keeps the icon
        // pinned left while the label fills (and ellipsizes within) the remaining width.
        var hintIcon = new DoubleBufferedPanel
        {
            Width = 19,
            Height = 19,
            Margin = new Padding(0, 0, 7, 0),
            Anchor = AnchorStyles.None,
            BackColor = Color.Transparent,
        };
        hintIcon.Paint += (s, e) =>
            StreamlineIcons.DrawIcon(e.Graphics, "lightbulb", hintIcon.ClientRectangle, EditorColors.Accent, 0f, false);

        var hintLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            BackColor = Color.Transparent,
            ColumnCount = 2,
            RowCount = 1,
            Margin = new Padding(0),
            Padding = new Padding(0),
        };
        EnableDoubleBuffering(hintLayout);
        hintLayout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        hintLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        hintLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        hintLayout.Controls.Add(hintIcon, 0, 0);
        hintLayout.Controls.Add(_liveStatusLabel, 1, 0);
        _hintArea = hintLayout;

        // Two-column layout: left-aligned dynamic hint | right zoom controls (coords + slider)
        var statusLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            BackColor = Color.Transparent,
            ColumnCount = 2,
            RowCount = 1,
            Margin = new Padding(0),
            Padding = new Padding(0),
        };
        EnableDoubleBuffering(statusLayout);
        statusLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        statusLayout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        statusLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        statusLayout.Controls.Add(_hintArea, 0, 0);
        statusLayout.Controls.Add(rightControlsFlow, 1, 0);
        _statusBarPanel.Controls.Add(statusLayout);

        // CyberSnap-styled hover hints for the bottom bar, matching the capture toolbar.
        // The bar sits at the bottom of the window, so the bubbles open upward (above: true).
        // RegisterHoverTooltip(_toggleFrameSwitch, "Show a frame around the capture");
        RegisterHoverTooltip(_toggleFitSwitch, "Fit the image to the window when the editor opens.");
        RegisterHoverTooltip(_togglePanLockSwitch, "Lock object editing in Pan mode");
        RegisterHoverTooltip(_coordsPanel, "Cursor position over the image (X, Y)");

        RegisterHoverTooltip(_zoomViewBtn, () =>
        {
            if (IsZoomFitted())
                return WithShortcut("Original size", EditorToolHotkeyHelper.GetViewHotkeyLabel("editorZoomReset") ?? "0");
            return WithShortcut("Fit to window", EditorToolHotkeyHelper.GetViewHotkeyLabel("editorZoomFit") ?? "9");
        });
        RegisterHoverTooltip(_zoomSlider, () => WithShortcut("Drag to zoom in or out", $"{EditorToolHotkeyHelper.GetViewHotkeyLabel("editorZoomIn") ?? "8"} / {EditorToolHotkeyHelper.GetViewHotkeyLabel("editorZoomOut") ?? "7"}"));
        RegisterHoverTooltip(_zoomResetButton, () => WithShortcut("Reset zoom to 100%", EditorToolHotkeyHelper.GetViewHotkeyLabel("editorZoomReset") ?? "0"));
        RegisterHoverTooltip(_scaleButton, "Change the image size in pixels. Zoom only changes the view.");

        RegisterHoverTooltip(_liveStatusLabel, () =>
        {
            var measured = TextRenderer.MeasureText(
                _liveStatusLabel.Text,
                _liveStatusLabel.Font,
                new Size(int.MaxValue, _liveStatusLabel.Height),
                TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
            return measured.Width > _liveStatusLabel.ClientSize.Width
                ? _liveStatusLabel.Text
                : null;
        });
    }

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

        // Load logo bitmap from Editor.ico (high-res for scaling)
        if (_brandBitmap == null)
        {
            try
            {
                using var ico = WindowIcons.WinForms(WindowIconKind.Editor, 64);
                _brandBitmap = ico.ToBitmap();
            }
            catch { }
        }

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

    private TableLayoutPanel BuildToolSection()
    {
        // Three groups, 7 rows total, same 3-column grid:
        //   • Nav — 1 row
        //   • Drawing — 4 rows
        //   • Cut / crop / transform — 2 rows, below a separator after the last draw row
        var host = new TableLayoutPanel
        {
            BackColor = Color.Transparent,
            ColumnCount = 1,
            RowCount = 3,
            Padding = new Padding(3, 5, 3, 7),
            GrowStyle = TableLayoutPanelGrowStyle.FixedSize,
        };
        EnableDoubleBuffering(host);
        host.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        host.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        host.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        host.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var nav = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            BackColor = Color.Transparent,
            Margin = new Padding(3, 0, 3, 0),
            ColumnCount = 3,
            RowCount = 1,
            GrowStyle = TableLayoutPanelGrowStyle.FixedSize,
        };
        for (int c = 0; c < 3; c++)
            nav.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.33f));
        nav.RowStyles.Add(new RowStyle(SizeType.Absolute, ToolButtonRowHeight));

        AddToolButton(nav, 0, 0, AnnotationCanvas.CanvasTool.Pan, "pan", "Pan", bottomMargin: 5);
        AddToolButton(nav, 1, 0, AnnotationCanvas.CanvasTool.Move, "select", "Pick", displayKey: "Sel", bottomMargin: 5);
        AddToolButton(nav, 2, 0, AnnotationCanvas.CanvasTool.Eraser, "eraser", "Eraser", bottomMargin: 5);

        var draw = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            BackColor = Color.Transparent,
            Margin = new Padding(3, 0, 3, 0),
            ColumnCount = 3,
            RowCount = 4,
            GrowStyle = TableLayoutPanelGrowStyle.FixedSize,
        };
        for (int c = 0; c < 3; c++)
            draw.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.33f));
        for (int r = 0; r < 4; r++)
            draw.RowStyles.Add(new RowStyle(SizeType.Absolute, ToolButtonRowHeight));

        AddToolButton(draw, 0, 0, AnnotationCanvas.CanvasTool.Draw, "draw", "Draw", topMargin: 5);
        AddToolButton(draw, 1, 0, AnnotationCanvas.CanvasTool.Rect, "rectShape", "Rectangle", displayKey: "Box", topMargin: 5);
        AddToolButton(draw, 2, 0, AnnotationCanvas.CanvasTool.Circle, "circleShape", "Circle", topMargin: 5);
        AddToolButton(draw, 0, 1, AnnotationCanvas.CanvasTool.Line, "line", "Line", bottomMargin: 5);
        AddToolButton(draw, 1, 1, AnnotationCanvas.CanvasTool.Arrow, "arrow", "Arrow", bottomMargin: 5);
        AddToolButton(draw, 2, 1, AnnotationCanvas.CanvasTool.CurvedArrow, "curvedArrow", "Curved", bottomMargin: 5);
        AddToolButton(draw, 0, 2, AnnotationCanvas.CanvasTool.Text, "text", "Text Tool", topMargin: 5);
        AddToolButton(draw, 1, 2, AnnotationCanvas.CanvasTool.Highlight, "highlight", "Highlight", topMargin: 5);
        AddToolButton(draw, 2, 2, AnnotationCanvas.CanvasTool.Blur, "blur", "Blur", displayKey: "Desenf.", topMargin: 5);
        AddToolButton(draw, 0, 3, AnnotationCanvas.CanvasTool.StepNumber, "step", "Step", bottomMargin: 5);
        AddToolButton(draw, 1, 3, AnnotationCanvas.CanvasTool.Magnifier, "magnifier", "Magnify", bottomMargin: 5);
        AddToolButton(draw, 2, 3, AnnotationCanvas.CanvasTool.Emoji, "emoji", "Emoji", bottomMargin: 5);

        var transform = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            BackColor = Color.Transparent,
            Margin = new Padding(3, 0, 3, 0),
            ColumnCount = 3,
            RowCount = 2,
            GrowStyle = TableLayoutPanelGrowStyle.FixedSize,
        };
        for (int c = 0; c < 3; c++)
            transform.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.33f));
        transform.RowStyles.Add(new RowStyle(SizeType.Absolute, ToolButtonRowHeight));
        transform.RowStyles.Add(new RowStyle(SizeType.Absolute, ToolButtonRowHeight));

        AddToolButton(transform, 0, 0, AnnotationCanvas.CanvasTool.CutOut, "cutOut", "Cut Out", displayKey: "Cut", topMargin: 5);
        AddToolButton(transform, 1, 0, AnnotationCanvas.CanvasTool.Crop, "rect", "Crop", topMargin: 5);
        AddTransformButton(transform, 2, 0, "rotateCw", "editorRotateCw", "Rotate 90° clockwise", "90° →",
            Models.Commands.CanvasTransformKind.Rotate90Clockwise, topMargin: 5);
        AddTransformButton(transform, 0, 1, "flipVertical", "editorFlipV", "Flip vertical", "Flip V",
            Models.Commands.CanvasTransformKind.FlipVertical);
        AddTransformButton(transform, 1, 1, "flipHorizontal", "editorFlipH", "Flip horizontal", "Flip H",
            Models.Commands.CanvasTransformKind.FlipHorizontal);
        AddTransformButton(transform, 2, 1, "rotateCcw", "editorRotateCcw", "Rotate 90° counter-clockwise", "90° ←",
            Models.Commands.CanvasTransformKind.Rotate90CounterClockwise);

        // Divider inside the drawing group: between the line/shape row (1) and the
        // text/highlight/blur row (2). Painted in the existing button-margin gap.
        draw.Paint += (_, e) =>
        {
            var heights = draw.GetRowHeights();
            if (heights.Length < 2) return;
            int y = draw.Padding.Top + heights[0] + heights[1];
            DrawToolGroupDivider(e.Graphics, draw.ClientRectangle.Width, y);
        };

        // Group dividers: nav | draw, and draw | transform (after the last draw row).
        host.Paint += (_, e) =>
        {
            var heights = host.GetRowHeights();
            if (heights.Length < 2) return;
            int y0 = host.Padding.Top + heights[0];
            DrawToolGroupDivider(e.Graphics, host.ClientRectangle.Width, y0);
            int y1 = y0 + heights[1];
            DrawToolGroupDivider(e.Graphics, host.ClientRectangle.Width, y1);
        };

        host.Controls.Add(nav, 0, 0);
        host.Controls.Add(draw, 0, 1);
        host.Controls.Add(transform, 0, 2);

        return host;
    }

    // Subtle, low-contrast neutral hairline fading out toward both ends so it reads as an
    // elegant group separator rather than a hard rule, without calling too much attention.
    private static void DrawToolGroupDivider(Graphics g, int width, int y)
    {
        if (width <= 0) return;
        g.SmoothingMode = SmoothingMode.AntiAlias;

        Color neutralColor = EditorColors.IsDark ? Color.FromArgb(24, Color.White) : Color.FromArgb(24, Color.Black);
        var area = new Rectangle(0, y, width, 1);
        using var brush = new LinearGradientBrush(area, Color.Empty, Color.Empty, LinearGradientMode.Horizontal)
        {
            InterpolationColors = new ColorBlend(3)
            {
                Colors = new[]
                {
                    Color.FromArgb(0, neutralColor),
                    neutralColor,
                    Color.FromArgb(0, neutralColor),
                },
                Positions = new[] { 0f, 0.5f, 1f },
            },
        };
        using var pen = new Pen(brush, 1f);
        g.DrawLine(pen, 0, y, width, y);
    }



    private Control BuildColorSection()
    {
        var section = MakeAutoSizeSection();
        section.Padding = new Padding(0, 6, 0, 2);

        int swatchSize = SwatchButtonSize;
        int strokeSize = StrokeButtonSize;

        // Palette (6 columns) stacked over the stroke-width row (5 columns). Both are grids that
        // stretch to the full toolbar content width, so their right edge lines up with the Tools
        // grid above and the swatches stay evenly distributed.
        var outer = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            BackColor = Color.Transparent,
            ColumnCount = 1,
            RowCount = 2,
            GrowStyle = TableLayoutPanelGrowStyle.FixedSize,
        };
        EnableDoubleBuffering(outer);
        outer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        int paletteHeight = (swatchSize + 8) * 2;
        int strokeHeight = strokeSize + 8;
        outer.RowStyles.Add(new RowStyle(SizeType.Absolute, paletteHeight));
        outer.RowStyles.Add(new RowStyle(SizeType.Absolute, strokeHeight));
        outer.MinimumSize = new Size(0, paletteHeight + strokeHeight);
        section.MinimumSize = new Size(0, paletteHeight + strokeHeight + section.Padding.Vertical);

        const int paletteColumns = 6;
        var palette = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            BackColor = Color.Transparent,
            ColumnCount = paletteColumns,
            RowCount = 2,
        };
        EnableDoubleBuffering(palette);
        for (int c = 0; c < paletteColumns; c++)
            palette.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / paletteColumns));
        palette.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
        palette.RowStyles.Add(new RowStyle(SizeType.Percent, 50));

        string[] colorNames =
        {
            "Cyan",
            "Blue",
            "Purple",
            "Red",
            "Orange",
            "Yellow",
            "Green",
            "White",
            "Pink",
            "Gray",
            "Black"
        };

        int index = 0;
        foreach (var color in PaletteColors)
        {
            var swatch = new EditorColorButton
            {
                SwatchColor = color,
                Width = swatchSize,
                Height = swatchSize,
                Anchor = AnchorStyles.None, // center within the cell
                Margin = new Padding(0),
            };
            swatch.Click += (_, _) =>
            {
                if (!EnsureDrawingToolForPalette())
                    return;
                _canvas.ToolColor = color;
                UpdateColorSwatch();
                if (System.Windows.Application.Current is CyberSnap.App app)
                    app.PersistEditorToolColor(color.ToArgb());
            };
            _colorButtons[color] = swatch;
            RegisterHoverTooltip(swatch, colorNames[index]);
            palette.Controls.Add(swatch, index % paletteColumns, index / paletteColumns);
            index++;
        }

        // 12th button: Custom Color
        _customColorButton = new EditorColorButton
        {
            IsCustomButton = true,
            Width = swatchSize,
            Height = swatchSize,
            Anchor = AnchorStyles.None,
            Margin = new Padding(0),
        };

        var settings = SettingsService.LoadStatic();
        if (settings != null && settings.EditorCustomColorArgb != 0)
        {
            _customColorButton.SwatchColor = Color.FromArgb(settings.EditorCustomColorArgb);
            _customColorButton.HasCustomColor = true;
        }

        _customColorButton.Click += (_, _) =>
        {
            if (!EnsureDrawingToolForPalette())
                return;
            if (!_customColorButton.HasCustomColor || _customColorButton.Checked || _canvas.ToolColor.ToArgb() == _customColorButton.SwatchColor.ToArgb())
            {
                ShowColorPickerPopup(_customColorButton);
            }
            else
            {
                _canvas.ToolColor = _customColorButton.SwatchColor;
                UpdateColorSwatch();
                if (System.Windows.Application.Current is CyberSnap.App app)
                    app.PersistEditorToolColor(_customColorButton.SwatchColor.ToArgb());
            }
        };

        RegisterHoverTooltip(_customColorButton, LocalizationService.Translate("Custom Color"));
        palette.Controls.Add(_customColorButton, index % paletteColumns, index / paletteColumns);

        var strokeWidths = new[] { 2f, 3f, 4f, 6f, 10f };
        var widthRow = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            BackColor = Color.Transparent,
            ColumnCount = strokeWidths.Length,
            RowCount = 1,
        };
        EnableDoubleBuffering(widthRow);
        for (int c = 0; c < strokeWidths.Length; c++)
            widthRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / strokeWidths.Length));

        int wIndex = 0;
        foreach (var w in strokeWidths)
        {
            var btn = new EditorStrokeWidthButton
            {
                StrokeWidth = w,
                Width = strokeSize,
                Height = strokeSize,
                Anchor = AnchorStyles.None,
                Margin = new Padding(0),
            };
            btn.Click += (_, _) =>
            {
                if (!EnsureDrawingToolForStroke())
                    return;
                _canvas.StrokeWidth = w;
                UpdateStrokeWidthButtons();
                if (System.Windows.Application.Current is CyberSnap.App app)
                    app.PersistEditorStrokeWidth(w);
            };
            _strokeWidthButtons.Add(btn);
            float currentWidth = w;
            RegisterHoverTooltip(btn, () => string.Format(LocalizationService.Translate("Width: {0} points"), currentWidth));
            widthRow.Controls.Add(btn, wIndex, 0);
            wIndex++;
        }

        outer.Controls.Add(palette, 0, 0);
        outer.Controls.Add(widthRow, 0, 1);
        section.Controls.Add(outer, 0, 0);
        return section;
    }

    private static TableLayoutPanel MakeAutoSizeSection()
    {
        var panel = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            BackColor = Color.Transparent,
            Padding = new Padding(0, 0, 0, 4),
            ColumnCount = 1,
            RowCount = 1,
            GrowStyle = TableLayoutPanelGrowStyle.FixedSize,
        };
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        return panel;
    }

    private static int SwatchButtonSize => (int)Math.Round(28 * 1.35);
    private static int StrokeButtonSize => (int)Math.Round(32 * 1.35);

    private void AddToolButton(
        TableLayoutPanel parent,
        int column,
        int row,
        AnnotationCanvas.CanvasTool tool,
        string iconId,
        string labelKey,
        string? displayKey = null,
        int topMargin = 2,
        int bottomMargin = 2)
    {
        // The visible button text can be a shorter label (displayKey) to avoid truncation in the
        // narrow grid; the hover tooltip below still uses the full labelKey.
        var label = LocalizationService.Translate(displayKey ?? labelKey);
        // Even gutters between buttons; outer edges flush so the grid fills the column.
        int cols = parent.ColumnCount;
        int left = column == 0 ? 0 : 4;
        int right = column == cols - 1 ? 0 : 4;
        var button = new EditorToolButton
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(left, topMargin, right, bottomMargin),
            IconId = iconId,
            Text = label,
        };
        button.Click += (_, _) =>
        {
            if (tool == AnnotationCanvas.CanvasTool.Emoji)
            {
                // Do not Focus the canvas first: that deactivates an open picker and the
                // deferred Close + reopen looked like the button needed a double-click.
                _canvas.ActiveTool = tool;
                OpenEmojiPicker(button);
                return;
            }
            _canvas.ActiveTool = tool;
            _canvas.Focus();
        };
        if (tool == AnnotationCanvas.CanvasTool.Move)
        {
            button.DoubleClickAction = () =>
            {
                _canvas.ActiveTool = AnnotationCanvas.CanvasTool.Move;
                _canvas.Focus();
                _canvas.SelectAllFromDoubleClick();
            };
        }
        _toolButtons[tool] = button;
        _toolButtonLabels[tool] = (labelKey, displayKey);

        RegisterHoverTooltip(button, () => FormatToolTooltip(tool, labelKey));

        parent.Controls.Add(button, column, row);
    }

    private void AddTransformButton(
        TableLayoutPanel parent,
        int column,
        int row,
        string iconId,
        string hotkeyId,
        string labelKey,
        string displayKey,
        Models.Commands.CanvasTransformKind kind,
        int topMargin = 2,
        int bottomMargin = 2)
    {
        int cols = parent.ColumnCount;
        int left = column == 0 ? 0 : 4;
        int right = column == cols - 1 ? 0 : 4;
        var button = new EditorToolButton
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(left, topMargin, right, bottomMargin),
            IconId = iconId,
            Text = LocalizationService.Translate(displayKey),
        };
        button.Click += (_, _) =>
        {
            DoTransformCanvas(kind);
            _canvas.Focus();
        };
        _transformButtons.Add((button, labelKey, displayKey, hotkeyId));
        RegisterHoverTooltip(button, () =>
        {
            var text = LocalizationService.Translate(labelKey);
            var hotkey = EditorToolHotkeyHelper.GetActionHotkeyLabel(hotkeyId);
            return hotkey is null ? text : $"{text}  ({hotkey})";
        });
        parent.Controls.Add(button, column, row);
    }

    private static string FormatPanToolTooltip()
    {
        // Space always enables temporary pan from other tools; when Space is also Pan's
        // hotkey, a short tap activates Pan permanently instead of restoring the prior tool.
        var text = LocalizationService.Translate("Pan")
            + $"  ·  {LocalizationService.Translate("Drag to pan · Hold Space from any tool for temporary pan")}";
        if (EditorToolHotkeyHelper.IsSpaceAssignedAsPanHotkey())
            text += $"  ·  {LocalizationService.Translate("Tap Space to activate Pan")}";
        var hotkey = EditorToolHotkeyHelper.GetHotkeyLabel(AnnotationCanvas.CanvasTool.Pan);
        return hotkey is not null ? $"{text}  ({hotkey})" : text;
    }

    private static string FormatToolTooltip(AnnotationCanvas.CanvasTool tool, string labelKey)
    {
        if (tool == AnnotationCanvas.CanvasTool.Pan)
            return FormatPanToolTooltip();

        var text = LocalizationService.Translate(labelKey);
        if (tool == AnnotationCanvas.CanvasTool.Move)
        {
            // Inject the localized tool name ("Pick" → "Seleccionar") — never leave English "Pick" in ES UI.
            text += $"  ·  {string.Format(
                LocalizationService.Translate("Double-click {0} to select all"),
                LocalizationService.Translate("Pick"))}";
        }
        if (tool == AnnotationCanvas.CanvasTool.Emoji)
            text += $"  ·  {LocalizationService.Translate("Scroll or [ ] to resize")}";
        var hotkey = EditorToolHotkeyHelper.GetHotkeyLabel(tool);
        return hotkey is not null ? $"{text}  ({hotkey})" : text;
    }

    private EditorCommandButton RegisterLocalizedCommand(string iconId, string labelKey, bool primary)
    {
        var button = MakeCommandButton(iconId, LocalizationService.Translate(labelKey), primary);
        _localizedCommandButtons.Add((button, labelKey));
        return button;
    }

    private static EditorCommandButton MakeCommandButton(string iconId, string text, bool primary)
        => new()
        {
            IconId = iconId,
            Text = text,
            Primary = primary,
            Margin = new Padding(2, 0, 2, 0),
        };

    private EditorChromeButton MakeChromeButton(string iconId, string tooltip, string? shortcut = null)
    {
        var button = new EditorChromeButton
        {
            IconId = iconId,
            Width = 42,
            Height = 44,
            Margin = new Padding(4, 0, 0, 0),
            AccessibleName = tooltip,
            Tag = shortcut,
        };
        // Top-bar chrome: open the CyberSnap-styled hint downward (below: above = false).
        // Reading AccessibleName/Tag keeps the text in sync for buttons whose label or
        // gesture changes at runtime (e.g. Maximize <-> Restore).
        RegisterHoverTooltip(button, () => ComposeChromeTooltip(button), above: false);
        return button;
    }

    /// <summary>Title-bar hint: the localized label followed by the gesture the button mirrors.</summary>
    private static string ComposeChromeTooltip(EditorChromeButton button)
    {
        string label = button.AccessibleName ?? string.Empty;
        string? shortcut = button.Tag as string;
        return string.IsNullOrWhiteSpace(shortcut) ? label : $"{label}  ({shortcut})";
    }

    /// <summary>Configurable rotate/flip gestures, routed before tool hotkeys.</summary>
    private bool TryHandleEditorActionHotkey(Keys keyData)
    {
        if (EditorToolHotkeyHelper.FindActionHotkey(keyData) is not { } kind)
            return false;
        DoTransformCanvas(kind);
        _canvas.Focus();
        return true;
    }

    /// <summary>Opens the title-bar More menu, shared by the button and the Alt+M gesture.</summary>
    private void ShowBurgerMenuFromButton()
    {
        if (DateTime.UtcNow - _burgerMenuLastClosed < TimeSpan.FromMilliseconds(200))
            return;

        var menu = _burgerMenu ??= BuildBurgerMenu();
        if (_menuButton is not { } menuButton)
            return;
        // Use absolute screen coordinates so the menu stays on the correct monitor
        // even when the button is near the edge (maximized window on multi-monitor).
        var screenPt = menuButton.PointToScreen(new Point(0, menuButton.Height));
        var scr = Screen.FromPoint(screenPt);
        bool nearRight = screenPt.X > scr.Bounds.Left + scr.Bounds.Width * 0.65;
        _burgerMenuNearRight = nearRight;
        menu.Show(screenPt, nearRight
            ? ToolStripDropDownDirection.BelowLeft
            : ToolStripDropDownDirection.BelowRight);
    }

    private Control MakeSeparator()
    {
        var separator = new Panel
        {
            Width = 17,
            Height = 32,
            Margin = new Padding(2, 6, 2, 6),
            BackColor = Color.Transparent,
        };
        separator.Paint += (s, e) =>
        {
            using var pen = new Pen(Color.FromArgb(40, 255, 255, 255));
            e.Graphics.DrawLine(pen, 8, 4, 8, separator.Height - 4);
        };
        return separator;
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

    private void UpdateToolButtonState()
    {
        foreach (var kv in _toolButtons)
            kv.Value.Checked = kv.Key == _canvas.ActiveTool;

        // Enabled state only: keep icon/text white like the rest of the command bar.
        // (Primary would tint them cyan and is reserved for hover/pressed feedback.)
        _undoButton.Enabled = _canvas.CanUndo;
        _redoButton.Enabled = _canvas.CanRedo;
        _saveButton.Enabled = _canvas.IsDirty && !_canvas.IsDefaultBlank;
        _pasteButton.Enabled = Clipboard.ContainsImage();
        UpdateColorSwatch();
        UpdateStrokeWidthButtons();
    }

    // Turns on double buffering for panels that get repainted every animation frame
    // (TableLayoutPanel ignores the public API, so it must be set via the protected member).
    private static void EnableDoubleBuffering(Control control)
    {
        typeof(Control)
            .GetProperty("DoubleBuffered", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
            ?.SetValue(control, true);
    }

    private Control BuildScaleHost()
    {
        _scaleButton = new EditorScaleMenuButton
        {
            Height = StatusControlHeight,
            Margin = new Padding(0, 0, 10, 0),
        };
        _scaleButton.Click += (_, _) => ShowScaleMenu();
        UpdateScaleControls();
        return _scaleButton;
    }

    private void ShowScaleMenu()
    {
        if (_scaleButton is null || _scaleButton.MenuOpen || _activeDocument is null || _canvas.IsDisposed)
            return;
        if (DateTime.UtcNow - _scaleMenuLastClosed < TimeSpan.FromMilliseconds(200))
            return;

        DismissVisibleHoverTooltips();
        SyncScaleBaseline(_activeDocument);
        var doc = _activeDocument;

        var menu = WindowsMenuRenderer.Create(showImages: false, minWidth: 220);
        menu.ShowItemToolTips = true;
        foreach (int factor in new[] { 1, 2, 4 })
        {
            bool available = factor == 1 || ImageScaleService.IsFactorAvailable(doc.ScaleBaseWidth, doc.ScaleBaseHeight, factor);
            long width = (long)doc.ScaleBaseWidth * factor;
            long height = (long)doc.ScaleBaseHeight * factor;
            string size = width <= int.MaxValue && height <= int.MaxValue ? $"{width} × {height}" : "";
            var item = WindowsMenuRenderer.Item($"{factor}×", shortcut: size, active: doc.ScaleFactor == factor);
            item.Enabled = available;
            if (!available)
            {
                string key = factor == 2
                    ? "Scaling to 2× would exceed limit ({0}px / {1} MP)"
                    : "Scaling to 4× would exceed limit ({0}px / {1} MP)";
                item.ToolTipText = string.Format(
                    LocalizationService.Translate(key),
                    ImageScaleService.MaxDimension,
                    ImageScaleService.MaxPixels / 1_000_000);
            }

            int chosen = factor;
            item.Click += (_, _) => ApplyEditorScale(chosen);
            menu.Items.Add(item);
        }

        WindowsMenuRenderer.NormalizeItemWidths(menu, 220);
        _scaleButton.MenuOpen = true;
        menu.Closed += (_, _) =>
        {
            _scaleMenuLastClosed = DateTime.UtcNow;
            if (_scaleButton is { IsDisposed: false })
                _scaleButton.MenuOpen = false;

            // The modal menu filter still calls SetVisibleCore after Closed.
            // Disposing here makes that call touch a dead ContextMenuStrip and kills the process.
            if (!IsHandleCreated || IsDisposed)
                return;
            try
            {
                BeginInvoke(() =>
                {
                    if (!menu.IsDisposed)
                        menu.Dispose();
                });
            }
            catch (InvalidOperationException)
            {
                if (!menu.IsDisposed)
                    menu.Dispose();
            }
        };
        menu.Show(_scaleButton.PointToScreen(Point.Empty), ToolStripDropDownDirection.AboveRight);
    }

    private void ApplyEditorScale(int factor)
    {
        if (_applyingEditorScale || _activeDocument is null || _canvas.IsDisposed)
            return;
        if (factor is not (1 or 2 or 4))
            return;

        var doc = _activeDocument;
        SyncScaleBaseline(doc);
        if (doc.ScaleFactor == factor)
            return;

        if (factor != 1 && !ImageScaleService.TryGetScaledSize(doc.ScaleBaseWidth, doc.ScaleBaseHeight, factor, out _, out _, out string? err))
        {
            string detail = err == "Scale exceeds max dimension"
                ? string.Format(LocalizationService.Translate("Scaling to {0}× would exceed {1}px limit"), factor, ImageScaleService.MaxDimension)
                : string.Format(LocalizationService.Translate("Scaling to {0}× would exceed pixel limit"), factor);
            ToastWindow.ShowError(LocalizationService.Translate("Scaling not available"), detail);
            UpdateScaleControls();
            return;
        }

        int targetW = doc.ScaleBaseWidth * factor;
        int targetH = doc.ScaleBaseHeight * factor;
        try
        {
            _applyingEditorScale = true;
            doc.ScaleFactor = factor;
            _canvas.ResizeCanvas(targetW, targetH, scaleContent: true, Models.Commands.AnchorPosition.Center);
            if (factor == 1)
                _canvas.ApplyInitialView();
            else
                _canvas.ZoomReset();
        }
        catch (OutOfMemoryException)
        {
            doc.SyncScaleFactorFromSize();
            ToastWindow.ShowError(
                LocalizationService.Translate("Scaling failed"),
                LocalizationService.Translate("Not enough memory to scale this image"));
        }
        catch (Exception ex)
        {
            doc.SyncScaleFactorFromSize();
            ToastWindow.ShowError(LocalizationService.Translate("Scaling failed"), ex.Message);
        }
        finally
        {
            _applyingEditorScale = false;
            UpdateScaleControls();
        }
    }

    private void UpdateScaleControls()
    {
        if (_scaleButton is null || _activeDocument is null || _canvas.IsDisposed)
            return;

        if (!_applyingEditorScale)
            SyncScaleBaseline(_activeDocument);

        _scaleButton.SetCaption($"{LocalizationService.Translate("Scale")}  {_activeDocument.ScaleFactor}×");
    }

    private static void SyncScaleBaseline(EditorDocument doc)
    {
        if (doc.Canvas.IsDisposed)
            return;
        doc.SyncScaleFactorFromSize();
    }

    private void UpdateZoomStatus()
    {
        var percent = (int)Math.Round(_canvas.Zoom * 100);
        var zoomText = $"{percent}%";
        if (_zoomResetButton.Text != zoomText)
            _zoomResetButton.Text = zoomText;

        bool fitted = IsZoomFitted();
        if (_zoomViewBtn is not null)
            _zoomViewBtn.IconId = fitted ? "fullscreen" : "zoomFit";

        if (_zoomSlider is null) return;

        var sliderValue = Math.Clamp(
            percent,
            AnnotationCanvas.MinZoomPercent,
            AnnotationCanvas.MaxZoomPercent);

        if (_zoomSlider.Value == sliderValue) return;
        _suppressZoomSliderChange = true;
        try
        {
            _zoomSlider.Value = sliderValue;
        }
        finally
        {
            _suppressZoomSliderChange = false;
        }
    }

    private bool IsZoomFitted()
    {
        var canvas = _canvas;
        var clientW = canvas.ClientSize.Width;
        var clientH = canvas.ClientSize.Height;
        if (clientW <= 0 || clientH <= 0) return false;
        var bmp = canvas.BaseBitmap;
        double sx = (double)clientW / bmp.Width;
        double sy = (double)clientH / bmp.Height;
        double fitZoom = Math.Clamp(Math.Min(sx, sy) * 0.95, 0.1, 8.0);
        return Math.Abs(canvas.Zoom - fitZoom) < 0.01;
    }

    private void UpdateColorSwatch()
    {
        bool apply = ToolUsesColor(_canvas.ActiveTool);
        bool matchedAny = false;
        foreach (var kv in _colorButtons)
        {
            bool match = apply && kv.Key.ToArgb() == _canvas.ToolColor.ToArgb();
            kv.Value.Checked = match;
            if (match) matchedAny = true;
        }

        if (_customColorButton != null)
        {
            if (apply && _customColorButton.HasCustomColor && !matchedAny)
            {
                _customColorButton.Checked = _customColorButton.SwatchColor.ToArgb() == _canvas.ToolColor.ToArgb();
            }
            else
            {
                _customColorButton.Checked = false;
            }
        }
    }

    private void UpdateStrokeWidthButtons()
    {
        bool apply = ToolUsesStroke(_canvas.ActiveTool);
        foreach (var btn in _strokeWidthButtons)
            btn.Checked = apply && Math.Abs(btn.StrokeWidth - _canvas.StrokeWidth) < 0.01f;
    }

    private static bool ToolUsesColor(AnnotationCanvas.CanvasTool tool) => tool is
        AnnotationCanvas.CanvasTool.Pan or AnnotationCanvas.CanvasTool.Move
        or AnnotationCanvas.CanvasTool.Draw or AnnotationCanvas.CanvasTool.Arrow
        or AnnotationCanvas.CanvasTool.CurvedArrow or AnnotationCanvas.CanvasTool.Line
        or AnnotationCanvas.CanvasTool.Rect or AnnotationCanvas.CanvasTool.Circle
        or AnnotationCanvas.CanvasTool.Highlight or AnnotationCanvas.CanvasTool.Text
        or AnnotationCanvas.CanvasTool.StepNumber;

    private static bool ToolUsesStroke(AnnotationCanvas.CanvasTool tool) => tool is
        AnnotationCanvas.CanvasTool.Pan or AnnotationCanvas.CanvasTool.Move
        or AnnotationCanvas.CanvasTool.Draw or AnnotationCanvas.CanvasTool.Arrow
        or AnnotationCanvas.CanvasTool.CurvedArrow or AnnotationCanvas.CanvasTool.Line
        or AnnotationCanvas.CanvasTool.Rect or AnnotationCanvas.CanvasTool.Circle;

    private bool EnsureDrawingToolForPalette()
    {
        if (ToolUsesColor(_canvas.ActiveTool))
            return true;
        _canvas.ShowToolBanner(LocalizationService.Translate("Select a drawing tool"));
        return false;
    }

    private bool EnsureDrawingToolForStroke()
    {
        if (ToolUsesStroke(_canvas.ActiveTool))
            return true;
        _canvas.ShowToolBanner(LocalizationService.Translate("Select a drawing tool"));
        return false;
    }

    private void UpdateCaptureCaption()
    {
        var bitmap = _canvas.BaseBitmap;
        if (bitmap is null) return;

        int width;
        int height;
        try
        {
            width = bitmap.Width;
            height = bitmap.Height;
        }
        catch (ArgumentException)
        {
            // BaseBitmap can still be referenced after the canvas disposes it during close.
            return;
        }

        var fileName = string.IsNullOrWhiteSpace(_savedFilePath)
            ? LocalizationService.Translate("Untitled")
            : Path.GetFileName(_savedFilePath);
        
        var titleText = $"{fileName} ({width} x {height} px)";

        if (_titleFileNameLabel != null)
        {
            if (_titleFileNameText != titleText)
            {
                _titleFileNameText = titleText;
            }
            _titleFileNameLabel.Invalidate();
        }
    }

    // Title vs actions: large bullet after the tool name; middle dots (·) between action segments.
    private const string HintTitleSeparator = "  ●  ";

    private void UpdateLiveStatusText()
    {
        if (_liveStatusLabel is null) return;

        // While dragging a canvas resize handle, take over the hint with the live size + mode.
        if (_canvas.IsResizingCanvas)
        {
            var sz = _canvas.ResizePreviewSize;
            string mode = _canvas.ResizeHandlesScaleContent
                ? LocalizationService.Translate("scaling content")
                : LocalizationService.Translate("extending area");
            // Reuse existing "{0} × {1} px · {2}" string; promote the last · to the title bullet.
            string raw = string.Format(
                LocalizationService.Translate("Resizing canvas: {0} × {1} px · {2}"),
                sz.Width, sz.Height, mode);
            int sep = raw.LastIndexOf(" · ", StringComparison.Ordinal);
            string resizeHint = sep >= 0
                ? raw[..sep] + HintTitleSeparator + raw[(sep + 3)..]
                : raw;
            if (_liveStatusLabel.Text != resizeHint)
                _liveStatusLabel.Text = resizeHint;
            return;
        }

        string hint;

        if (_canvas.IsEditingText)
        {
            // Live editing: show confirm / newline / cancel shortcuts only.
            hint = FormatToolHint(
                LocalizationService.Translate("Text"),
                LocalizationService.Translate("Enter to confirm · Shift+Enter for new line · Esc to cancel"));
        }
        else
        {
            hint = FormatToolHint(
                LocalizationService.Translate(GetToolStatusLabelKey(_canvas.ActiveTool)),
                GetToolActionHint(_canvas.ActiveTool));
        }

        if (_liveStatusLabel.Text != hint)
            _liveStatusLabel.Text = hint;
    }

    /// <summary>
    /// Builds status text as <c>Title ● action · action · action</c> so the tool name
    /// reads as a header and the smaller middle dots separate individual tips.
    /// </summary>
    private static string FormatToolHint(string title, string? actionSegments)
    {
        if (string.IsNullOrEmpty(actionSegments))
            return title;
        return title + HintTitleSeparator + actionSegments;
    }

    /// <summary>
    /// Per-tool status-bar guidance, including contextual overrides (selection, Space-pan, emoji).
    /// </summary>
    private string GetToolActionHint(AnnotationCanvas.CanvasTool tool)
    {
        // Holding Space for temporary pan — highest priority over the underlying tool.
        if (_canvas.IsTemporarySpacePan)
            return LocalizationService.Translate("Drag to pan · Release Space to restore previous tool");

        // Pick with an active selection: show edit shortcuts for the current selection.
        if (tool == AnnotationCanvas.CanvasTool.Move && _canvas.SelectedCount > 0)
        {
            if (_canvas.IsRotateMode)
                return LocalizationService.Translate("Drag a rotation handle to rotate · Click the selected object to exit rotation · Esc cancels");

            return _canvas.SelectedCount > 1
                ? LocalizationService.Translate("Drag to move group · Del deletes · Ctrl+D duplicates · Esc deselects")
                : LocalizationService.Translate("Drag to move · Resize with handles · Click again for rotation · Del deletes · Ctrl+D duplicates · Esc deselects");
        }

        return tool switch
        {
            AnnotationCanvas.CanvasTool.Move =>
                LocalizationService.Translate("Click to select · Drag to move · Ctrl+click multi-select · Click selected again for rotation · Double-click text to edit · Double-click empty to select all"),

            AnnotationCanvas.CanvasTool.Text =>
                LocalizationService.Translate("Click to place · Click text to re-edit · Enter confirms · Shift+Enter new line"),

            AnnotationCanvas.CanvasTool.Pan =>
                EditorToolHotkeyHelper.IsSpaceAssignedAsPanHotkey()
                    ? LocalizationService.Translate("Drag to pan · Scroll to zoom · Hold Space from other tools for temporary pan · Tap Space to activate")
                    : LocalizationService.Translate("Drag to pan · Scroll to zoom · Hold Space from other tools for temporary pan"),

            // Crop always arms a full-image rect on enter; one hint covers select, adjust, confirm.
            AnnotationCanvas.CanvasTool.Crop =>
                LocalizationService.Translate("Drag to select or adjust crop · Enter to apply · Esc to cancel"),

            AnnotationCanvas.CanvasTool.CutOut =>
                LocalizationService.Translate("Drag a strip to remove · Shift locks axis · Enter to apply · Esc to cancel"),

            AnnotationCanvas.CanvasTool.Draw =>
                LocalizationService.Translate("Drag freehand to draw · Hold Space to pan"),

            AnnotationCanvas.CanvasTool.Arrow =>
                LocalizationService.Translate("Drag to draw arrow · Shift snaps to 45° · Hold Space to pan"),

            AnnotationCanvas.CanvasTool.CurvedArrow =>
                LocalizationService.Translate("Drag freehand to draw curved arrow · Hold Space to pan"),

            AnnotationCanvas.CanvasTool.Line =>
                LocalizationService.Translate("Drag to draw line · Shift snaps to 45° · Hold Space to pan"),

            AnnotationCanvas.CanvasTool.Rect =>
                LocalizationService.Translate("Drag to draw rectangle · Shift for square · Hold Space to pan"),

            AnnotationCanvas.CanvasTool.Circle =>
                LocalizationService.Translate("Drag to draw ellipse · Shift for circle · Hold Space to pan"),

            AnnotationCanvas.CanvasTool.Eraser =>
                LocalizationService.Translate("Click or drag over objects to erase · Hold Space to pan"),

            AnnotationCanvas.CanvasTool.Highlight =>
                LocalizationService.Translate("Drag to highlight an area · Hold Space to pan"),

            AnnotationCanvas.CanvasTool.Blur =>
                LocalizationService.Translate("Drag to blur an area · Hold Space to pan"),

            AnnotationCanvas.CanvasTool.StepNumber =>
                LocalizationService.Translate("Click to place the next step number · Hold Space to pan"),

            AnnotationCanvas.CanvasTool.Magnifier =>
                LocalizationService.Translate("Click to place a magnifier · Hold Space to pan"),

            AnnotationCanvas.CanvasTool.Emoji =>
                string.IsNullOrEmpty(_canvas.SelectedEmoji)
                    ? LocalizationService.Translate("Click to choose an emoji · Scroll or [ ] to resize after picking")
                    : LocalizationService.Translate("Click to place emoji · Scroll or [ ] to resize · Hold Space to pan"),

            _ => LocalizationService.Translate("Hold Space to pan"),
        };
    }

    private static string GetToolStatusLabelKey(AnnotationCanvas.CanvasTool tool) => tool switch
    {
        AnnotationCanvas.CanvasTool.Pan => "Pan",
        AnnotationCanvas.CanvasTool.Move => "Pick",
        AnnotationCanvas.CanvasTool.Crop => "Crop",
        AnnotationCanvas.CanvasTool.CutOut => "Cut Out",
        AnnotationCanvas.CanvasTool.Text => "Text Tool",
        AnnotationCanvas.CanvasTool.Draw => "Draw",
        AnnotationCanvas.CanvasTool.Arrow => "Arrow",
        AnnotationCanvas.CanvasTool.CurvedArrow => "Curved",
        AnnotationCanvas.CanvasTool.Line => "Line",
        AnnotationCanvas.CanvasTool.Rect => "Rectangle",
        AnnotationCanvas.CanvasTool.Circle => "Circle",
        AnnotationCanvas.CanvasTool.Eraser => "Eraser",
        AnnotationCanvas.CanvasTool.Highlight => "Highlight",
        AnnotationCanvas.CanvasTool.Blur => "Blur",
        AnnotationCanvas.CanvasTool.StepNumber => "Step",
        AnnotationCanvas.CanvasTool.Magnifier => "Magnify",
        AnnotationCanvas.CanvasTool.Emoji => "Emoji",
        _ => "Ready",
    };

    private string GetCurrentHint()
    {
        return LocalizationService.Translate(GetToolStatusLabelKey(_canvas.ActiveTool));
    }

    private static GraphicsPath RoundedRect(Rectangle rect, int radius)
    {
        return EditorPaint.RoundedRect(rect, radius);
    }

    private QuickStartGuide? _editorQuickStartGuide;

    private void ShowShortcutsSheet()
    {
        DismissVisibleHoverTooltips();
        if (System.Windows.Application.Current is CyberSnap.App app)
            app.ShowShortcuts(ownerHandle: Handle);
    }

    private void ShowEditorQuickStartGuide()
    {
        if (_editorQuickStartGuide != null && _editorQuickStartGuide.Visible)
        {
            _editorQuickStartGuide.Close();
            return;
        }

        _editorQuickStartGuide ??= new QuickStartGuide();

        // Anchor to the right edge of the vertical annotation toolbar
        var anchor = _toolbarHost;
        if (anchor == null || anchor.Width <= 0 || !anchor.IsHandleCreated)
            return;

        var screenBounds = anchor.RectangleToScreen(anchor.ClientRectangle);

        _editorQuickStartGuide.ShowNear(this, screenBounds, QuickStartGuide.TailDirection.Left, mode: QuickStartGuide.GuideMode.Annotation);
        _editorQuickStartGuide.FormClosed -= OnEditorQuickStartGuideClosed;
        _editorQuickStartGuide.FormClosed += OnEditorQuickStartGuideClosed;
    }

    private void OnEditorQuickStartGuideClosed(object? sender, FormClosedEventArgs e)
    {
        if (_editorQuickStartGuide != null)
        {
            _editorQuickStartGuide.FormClosed -= OnEditorQuickStartGuideClosed;
            _editorQuickStartGuide = null;
        }
    }

    private ContextMenuStrip BuildBurgerMenu()
    {
        var menu = WindowsMenuRenderer.Create(showImages: true, minWidth: 260);
        menu.Closed += (s, e) =>
        {
            _burgerMenuLastClosed = DateTime.UtcNow;
            if (_menuButton is not null)
            {
                _menuButton.HoverOverride = false;
                _menuButton.PressedOverride = false;
            }
        };

        var donateItem = WindowsMenuRenderer.Item("Donate", iconId: "heart", customColor: Color.FromArgb(244, 63, 94));
        donateItem.Click += (_, _) => DonationLinks.Open();
        menu.Items.Add(donateItem);
        menu.Items.Add(new ToolStripSeparator());

        // ── "New" submenu ──
        var newSubmenu = WindowsMenuRenderer.Submenu(LocalizationService.Translate("New"), showImages: true, iconId: "document");

        var newCanvasItem = WindowsMenuRenderer.Item(LocalizationService.Translate("New canvas..."), shortcut: "Ctrl+N", iconId: "document");
        newCanvasItem.Click += (_, _) => DoNewCanvas();

        var newCaptureItem = WindowsMenuRenderer.Item(LocalizationService.Translate("New capture..."), iconId: "captureRect");
        newCaptureItem.Click += (_, _) =>
        {
            if (System.Windows.Application.Current is CyberSnap.App app)
                app.OnHotkeyPressedProxy();
        };

        var newFromClipboardItem = WindowsMenuRenderer.Item(LocalizationService.Translate("New from clipboard"), iconId: "paste");
        newFromClipboardItem.Click += (_, _) =>
        {
            if (!Clipboard.ContainsImage()) return;
            if (_canvas.IsDefaultBlank)
                _canvas.DismissWelcomeOverlay();
            using (var img = Clipboard.GetImage())
            {
                if (img != null)
                {
                    var bmp = new Bitmap(img);
                    var eval = ImageOpenPolicy.EvaluateBitmap(bmp, ImageOpenSource.Clipboard);
                    if (!eval.IsAllowed)
                    {
                        bmp.Dispose();
                        ThemedConfirmDialog.Alert(Handle, eval.ErrorTitle, eval.FormatErrorMessage(), error: true);
                        return;
                    }
                    OpenDocumentInTab(bmp, null, autoMaximize: true, performanceWarning: eval.ShouldWarn, ImageOpenSource.Clipboard);
                    bmp.Dispose();
                    _canvas.ZoomFit();
                    _canvas.IsDefaultBlank = false;
                    RefreshUi();
                }
            }
        };

        newSubmenu.DropDownItems.Add(newCanvasItem);
        newSubmenu.DropDownItems.Add(newCaptureItem);
        newSubmenu.DropDownItems.Add(newFromClipboardItem);
        WindowsMenuRenderer.NormalizeDropDownWidths(newSubmenu, minWidth: 200);

        var openItem = WindowsMenuRenderer.Item(LocalizationService.Translate("Open..."), shortcut: "Ctrl+O", iconId: "folder");
        openItem.Click += (_, _) => DoOpen();

        var openRecentItem = WindowsMenuRenderer.Submenu(LocalizationService.Translate("Open recent"), showImages: true, iconId: "history");

        var saveItem = WindowsMenuRenderer.Item(LocalizationService.Translate("Save"), shortcut: "Ctrl+S", iconId: "save");
        saveItem.Click += (_, _) => DoSave();

        var saveProjectAsItem = WindowsMenuRenderer.Item(LocalizationService.Translate("Save project as..."), iconId: "save");
        saveProjectAsItem.Click += (_, _) => DoSaveProjectAs();

        // Single submenu per family (no redundant top-level Export / Share rows).
        var exportAsItem = WindowsMenuRenderer.Submenu(LocalizationService.Translate("Export as…"), showImages: true, iconId: "export");

        var shareToItem = WindowsMenuRenderer.Submenu(LocalizationService.Translate("Share to…"), showImages: true, iconId: "share");

        var sendToItem = WindowsMenuRenderer.Submenu(LocalizationService.Translate("Open with…"), showImages: true);

        var resizeCanvasItem = WindowsMenuRenderer.Item(LocalizationService.Translate("Resize canvas..."), iconId: "maximize");
        resizeCanvasItem.Click += (_, _) => DoResizeCanvas();

        // ── Transform (rotate / flip; always flattens annotations) ──
        var transformSubmenu = BuildTransformSubmenu();

        var closeDocumentItem = WindowsMenuRenderer.Item(
            LocalizationService.Translate("Close document"), shortcut: "Ctrl+W", iconId: "documentClose");
        closeDocumentItem.Click += (_, _) => DoCloseDocument();

        // ── Standard edit actions ──
        var copySubmenu = BuildCopySubmenu();
        copySubmenu.DropDownOpening += (_, _) => UpdateCopySubmenuVisibility(copySubmenu);

        var pasteItem = WindowsMenuRenderer.Item(LocalizationService.Translate("Paste"), shortcut: "Ctrl+V", iconId: "paste");
        pasteItem.Click += (_, _) => DoPaste();

        var duplicateItem = WindowsMenuRenderer.Item(LocalizationService.Translate("Duplicate"), shortcut: "Ctrl+D", iconId: "copy");
        duplicateItem.Click += (_, _) => _canvas.DuplicateSelectionInternal();

        var deleteItem = WindowsMenuRenderer.Item(LocalizationService.Translate("Delete"), shortcut: "Del", iconId: "trash", danger: true);
        deleteItem.Click += (_, _) =>
        {
            if (_canvas.MultiSelectedIndicesInternal.Count > 1)
            {
                _canvas.DeleteMultiSelectedAnnotationsInternal();
            }
            else if (_canvas.SelectedAnnotationIndexInternal >= 0)
            {
                _canvas.DeleteAnnotationAtInternal(_canvas.SelectedAnnotationIndexInternal);
            }
        };

        var objectSubmenu = WindowsMenuRenderer.Submenu(LocalizationService.Translate("Object"), showImages: true, iconId: "select");
        objectSubmenu.DropDownItems.Add(deleteItem);
        objectSubmenu.DropDownItems.Add(new ToolStripSeparator());
        objectSubmenu.DropDownItems.Add(duplicateItem);

        // ── "View" submenu: all toggles ──
        var viewItem = WindowsMenuRenderer.Submenu(LocalizationService.Translate("View"), showImages: true);

        var borderItem = WindowsMenuRenderer.Item(LocalizationService.Translate("Show canvas outline"), iconId: null);
        borderItem.ToolTipText = LocalizationService.Translate("Draws a thin outline around the image in the editor. It is not included when you export.");
        var fitItem = WindowsMenuRenderer.Item(LocalizationService.Translate("Auto-fit image to window"), iconId: null);
        fitItem.ToolTipText = LocalizationService.Translate("Fit the image to the window when the editor opens.");
        var lockObjectsItem = WindowsMenuRenderer.Item(LocalizationService.Translate("Lock object editing in Pan mode"), iconId: null);
        lockObjectsItem.ToolTipText = LocalizationService.Translate("Prevent moving or resizing annotations while the Pan tool is active.");
        var cropHandlesItem = WindowsMenuRenderer.Item(LocalizationService.Translate("Auto-show crop handles"), iconId: null);
        cropHandlesItem.ToolTipText = LocalizationService.Translate("Automatically show crop handles when the crop tool is active.");
        var resizeHandlesItem = WindowsMenuRenderer.Item(LocalizationService.Translate("Show resize handles"), iconId: null);
        resizeHandlesItem.ToolTipText = LocalizationService.Translate("Show the cyan handles on the canvas edge to resize it inward or outward.");
        var resizeScaleItem = WindowsMenuRenderer.Item(LocalizationService.Translate("Resize stretches content"), iconId: null);
        resizeScaleItem.ToolTipText = LocalizationService.Translate("When on, dragging the handles stretches the image. When off, it extends or trims the canvas area only.");
        var bannersItem = WindowsMenuRenderer.Item(LocalizationService.Translate("Show instruction banners"), iconId: null);
        bannersItem.ToolTipText = LocalizationService.Translate("Display tool instruction banners in the editor.");
        var welcomeBannerItem = WindowsMenuRenderer.Item(LocalizationService.Translate("Show welcome banner"), iconId: null);
        welcomeBannerItem.ToolTipText = LocalizationService.Translate("Show the welcome banner on a blank canvas in the editor.");
        var rulersItem = WindowsMenuRenderer.Item(LocalizationService.Translate("Show measurement rulers"), iconId: null);
        rulersItem.ToolTipText = LocalizationService.Translate("Display measurement rulers in the editor canvas.");
        var hintsItem = WindowsMenuRenderer.Item(LocalizationService.Translate("Show hints"), iconId: null);
        hintsItem.ToolTipText = LocalizationService.Translate("Display tool hints and shortcuts in the editor status bar.");
        var coordinatesItem = WindowsMenuRenderer.Item(LocalizationService.Translate("Show coordinates"), iconId: null);
        coordinatesItem.ToolTipText = LocalizationService.Translate("Show cursor X, Y coordinates in the editor status bar.");
        var tooltipsItem = WindowsMenuRenderer.Item(LocalizationService.Translate("Show tooltips"), iconId: null);
        tooltipsItem.ToolTipText = LocalizationService.Translate("Show hover tooltips on toolbar and status-bar controls.");
        var scrollbarsItem = WindowsMenuRenderer.Item(LocalizationService.Translate("Always show scrollbars"), iconId: null);
        scrollbarsItem.ToolTipText = LocalizationService.Translate("Keep the scroll position indicators visible at all times.");
        var settingsItem = WindowsMenuRenderer.Item(LocalizationService.Translate("Configuration..."), iconId: "gear");
        var achievementsItem = WindowsMenuRenderer.Item(LocalizationService.Translate("Achievements..."), iconId: "trophy");

        // ── Help submenu: wiki / homepage / updates / about ──
        var helpSubmenu = WindowsMenuRenderer.Submenu(LocalizationService.Translate("Help"), showImages: true, iconId: "question");
        var starItem = WindowsMenuRenderer.Item(LocalizationService.Translate("Star on GitHub"), iconId: "star");
        starItem.Click += async (_, _) => await GitHubStarService.StarAsync();
        helpSubmenu.DropDownItems.Add(starItem);
        helpSubmenu.DropDownItems.Add(new ToolStripSeparator());

        var shortcutsItem = WindowsMenuRenderer.Item(
            LocalizationService.Translate("Keyboard shortcuts"), iconId: "menu");
        shortcutsItem.ToolTipText = LocalizationService.Translate("Open the keyboard shortcuts sheet");
        shortcutsItem.Click += (_, _) => ShowShortcutsSheet();
        helpSubmenu.DropDownItems.Add(shortcutsItem);

        var quickStartItem = WindowsMenuRenderer.Item(
            LocalizationService.Translate("Editor Quick Start..."), iconId: "question");
        quickStartItem.ToolTipText = LocalizationService.Translate("Editor Quick Start");
        quickStartItem.Click += (_, _) => ShowEditorQuickStartGuide();

        var wikiItem = WindowsMenuRenderer.Item(
            LocalizationService.Translate("Wiki: Annotation Editor..."), iconId: "question");
        wikiItem.ToolTipText = LocalizationService.Translate("Open the Annotation Editor page in the CyberSnap wiki.");
        wikiItem.Click += (_, _) => WikiLinks.Open(WikiLinks.AnnotationEditorPage);

        var homepageItem = WindowsMenuRenderer.Item(LocalizationService.Translate("CyberGems Website..."), iconId: "home");
        homepageItem.ToolTipText = LocalizationService.Translate("Visit CyberGems website");
        homepageItem.Click += (_, _) => WikiLinks.OpenUrl(WikiLinks.HomepageUrl);

        var updatesItem = WindowsMenuRenderer.Item(LocalizationService.Translate("Check for Updates..."), iconId: "redo");
        updatesItem.ToolTipText = LocalizationService.Translate("Check for the latest version");
        updatesItem.Click += (_, _) =>
        {
            if (System.Windows.Application.Current is CyberSnap.App app)
                app.ShowAboutAndCheckForUpdates();
        };

        var aboutItem = WindowsMenuRenderer.Item(LocalizationService.Translate("About CyberSnap..."), iconId: "info");
        aboutItem.Click += OpenEditorAbout;

        helpSubmenu.DropDownItems.Add(quickStartItem);
        helpSubmenu.DropDownItems.Add(wikiItem);
        helpSubmenu.DropDownItems.Add(homepageItem);
        helpSubmenu.DropDownItems.Add(updatesItem);
        helpSubmenu.DropDownItems.Add(aboutItem);
        WindowsMenuRenderer.NormalizeDropDownWidths(helpSubmenu);

        var exitItem = WindowsMenuRenderer.Item(LocalizationService.Translate("Close window"), iconId: "close", danger: true, dangerIconOnly: true);
        settingsItem.Click += (_, _) =>
        {
            if (System.Windows.Application.Current is CyberSnap.App app)
                app.ShowSettings("editor");
        };
        achievementsItem.Click += (_, _) =>
        {
            if (System.Windows.Application.Current is CyberSnap.App app)
                app.ShowAchievements();
        };
        exitItem.Click += (_, _) => Close();

        // Toggle handlers
        borderItem.Click += (_, _) =>
        {
            _toggleFrameSwitch.Checked = !_toggleFrameSwitch.Checked;
            if (System.Windows.Application.Current is CyberSnap.App app)
            {
                app.PersistEditorShowFrame(_toggleFrameSwitch.Checked);
            }
        };
        fitItem.Click += (_, _) =>
        {
            _toggleFitSwitch.Checked = !_toggleFitSwitch.Checked;
        };
        lockObjectsItem.Click += (_, _) =>
        {
            _togglePanLockSwitch.Checked = !_togglePanLockSwitch.Checked;
        };
        cropHandlesItem.Click += (_, _) =>
        {
            _canvas.EditorAutoCropControls = !_canvas.EditorAutoCropControls;
            if (System.Windows.Application.Current is CyberSnap.App app)
            {
                app.PersistEditorAutoCropControls(_canvas.EditorAutoCropControls);
            }
        };
        resizeHandlesItem.Click += (_, _) =>
        {
            _canvas.EditorShowResizeHandles = !_canvas.EditorShowResizeHandles;
            if (System.Windows.Application.Current is CyberSnap.App app)
            {
                app.PersistEditorShowResizeHandles(_canvas.EditorShowResizeHandles);
            }
        };
        resizeScaleItem.Click += (_, _) =>
        {
            _canvas.ResizeHandlesScaleContent = !_canvas.ResizeHandlesScaleContent;
            if (System.Windows.Application.Current is CyberSnap.App app)
            {
                app.PersistEditorResizeHandlesScaleContent(_canvas.ResizeHandlesScaleContent);
            }
        };
        bannersItem.Click += (_, _) =>
        {
            _canvas.ShowBanners = !_canvas.ShowBanners;
            if (System.Windows.Application.Current is CyberSnap.App app)
            {
                app.PersistEditorShowBanners(_canvas.ShowBanners);
            }
        };
        welcomeBannerItem.Click += (_, _) =>
        {
            _canvas.ShowWelcomeBanner = !_canvas.ShowWelcomeBanner;
            _canvas.Invalidate();
            if (System.Windows.Application.Current is CyberSnap.App app)
            {
                app.PersistEditorShowWelcomeBanner(_canvas.ShowWelcomeBanner);
            }
        };
        rulersItem.Click += (_, _) =>
        {
            bool nextState = !_rulersEnabled;
            ToggleRulers(nextState);
            if (System.Windows.Application.Current is CyberSnap.App app)
            {
                app.PersistEditorShowRulers(nextState);
            }
        };
        hintsItem.Click += (_, _) =>
        {
            _canvas.ShowHints = !_canvas.ShowHints;
            if (System.Windows.Application.Current is CyberSnap.App app)
            {
                app.PersistEditorShowHints(_canvas.ShowHints);
            }
            if (_hintArea != null)
                _hintArea.Visible = _canvas.ShowHints && ClientSize.Width >= 950;
        };
        coordinatesItem.Click += (_, _) =>
        {
            SetShowCoordinates(!_coordsPanel.Visible);
            if (System.Windows.Application.Current is CyberSnap.App app)
            {
                app.PersistEditorShowCoordinates(_coordsPanel.Visible);
            }
        };
        tooltipsItem.Click += (_, _) =>
        {
            SetShowTooltips(!_showTooltips);
            if (System.Windows.Application.Current is CyberSnap.App app)
            {
                app.PersistEditorShowTooltips(_showTooltips);
            }
        };
        scrollbarsItem.Click += (_, _) =>
        {
            _canvas.ShowScrollbarsAlways = !_canvas.ShowScrollbarsAlways;
            if (System.Windows.Application.Current is CyberSnap.App app)
            {
                app.PersistEditorShowScrollbars(_canvas.ShowScrollbarsAlways);
            }
        };

        // View submenu: behavior toggles, then all "show …" visibility toggles, then canvas resize mode.
        viewItem.DropDownItems.Add(fitItem);
        viewItem.DropDownItems.Add(lockObjectsItem);
        viewItem.DropDownItems.Add(new ToolStripSeparator());
        viewItem.DropDownItems.Add(borderItem);
        viewItem.DropDownItems.Add(rulersItem);
        viewItem.DropDownItems.Add(resizeHandlesItem);
        viewItem.DropDownItems.Add(cropHandlesItem);
        viewItem.DropDownItems.Add(scrollbarsItem);
        viewItem.DropDownItems.Add(bannersItem);
        viewItem.DropDownItems.Add(welcomeBannerItem);
        viewItem.DropDownItems.Add(hintsItem);
        viewItem.DropDownItems.Add(coordinatesItem);
        viewItem.DropDownItems.Add(tooltipsItem);
        viewItem.DropDownItems.Add(new ToolStripSeparator());
        viewItem.DropDownItems.Add(resizeScaleItem);

        // Main menu layout — object actions stay together, with View immediately above
        // the separator that leads into the application-level commands.
        menu.Items.Add(newSubmenu);
        menu.Items.Add(openItem);
        menu.Items.Add(openRecentItem);
        menu.Items.Add(saveItem);
        menu.Items.Add(saveProjectAsItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(closeDocumentItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(exportAsItem);
        menu.Items.Add(shareToItem);
        menu.Items.Add(sendToItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(copySubmenu);
        menu.Items.Add(pasteItem);
        menu.Items.Add(resizeCanvasItem);
        menu.Items.Add(transformSubmenu);
        menu.Items.Add(objectSubmenu);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(viewItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(settingsItem);
        menu.Items.Add(achievementsItem);
        menu.Items.Add(helpSubmenu);
        menu.Items.Add(exitItem);

        menu.Opened += (_, _) =>
        {
            if (_menuButton is not null)
            {
                _menuButton.HoverOverride = true;
                _menuButton.PressedOverride = true;
            }

            RebuildExportAsSubmenu(exportAsItem);
            RebuildShareToSubmenu(shareToItem);
            RebuildSendToSubmenu(sendToItem);
            UpdateBurgerCheckmarks(borderItem, fitItem, lockObjectsItem, cropHandlesItem, resizeHandlesItem, resizeScaleItem, bannersItem, welcomeBannerItem, rulersItem, hintsItem, coordinatesItem, tooltipsItem, scrollbarsItem);
            bool hasSelection = _canvas.SelectedAnnotationIndexInternal >= 0 || _canvas.MultiSelectedIndicesInternal.Count > 0;
            bool multi = _canvas.MultiSelectedIndicesInternal.Count > 1;
            pasteItem.Enabled = Clipboard.ContainsImage();
            duplicateItem.Enabled = hasSelection;
            deleteItem.Enabled = hasSelection;
            if (multi)
            {
                deleteItem.Text = LocalizationService.Translate("Delete selection");
                duplicateItem.Text = LocalizationService.Translate("Duplicate selection");
            }
            else
            {
                deleteItem.Text = LocalizationService.Translate("Delete");
                duplicateItem.Text = LocalizationService.Translate("Duplicate");
            }

            // Rebuild the "Open recent" submenu from the persisted list each time the burger
            // opens (paths change as the user opens/saves files in this or another session).
            RebuildOpenRecentSubMenu(openRecentItem);

            // Normalize widths of submenus to prevent truncation and layout gaps (crucial when aligned Left)
            WindowsMenuRenderer.NormalizeDropDownWidths(viewItem);
            WindowsMenuRenderer.NormalizeDropDownWidths(openRecentItem);

            // Save reflects the current document's save-ability: disabled for a pristine
            // blank canvas, enabled when there's something to save.
            saveItem.Enabled = !(_canvas.IsDefaultBlank && !_canvas.IsDirty);

            // Close is a no-op on the pristine welcome canvas unless another tab is open.
            closeDocumentItem.Enabled = _documents.Count > 1 || !(_canvas.IsDefaultBlank && !_canvas.IsDirty);

            WindowsMenuRenderer.NormalizeDropDownWidths(transformSubmenu);
            WindowsMenuRenderer.NormalizeDropDownWidths(objectSubmenu);
            WindowsMenuRenderer.NormalizeDropDownWidths(exportAsItem);

            // Keep the submenus on the same monitor as the burger menu: when the burger button
            // is near the right edge of its screen (same condition that opens the menu with
            // BelowLeft), drop the submenus to the LEFT so they don't spill onto the adjacent
            // monitor. Uses the same coordinate signal as the burger's own open direction
            // (robust under mixed-DPI multi-monitor).
            var dir = _burgerMenuNearRight
                ? ToolStripDropDownDirection.Left
                : ToolStripDropDownDirection.Right;
            viewItem.DropDownDirection = dir;
            openRecentItem.DropDownDirection = dir;
            WindowsMenuRenderer.SetPhysicalIconScale(menu, DeviceDpi / 96.0 * UiChrome.UiScale);
        };

        WindowsMenuRenderer.NormalizeItemWidths(menu);
        return menu;
    }

    /// <summary>Repopulates the "Open recent" submenu from <see cref="SettingsService"/>. Shows up
    /// to 6 entries (full path as tooltip, file name as label); if none, a disabled placeholder.</summary>
    private void RebuildOpenRecentSubMenu(ToolStripMenuItem openRecentItem)
    {
        openRecentItem.DropDownItems.Clear();

        var recents = SettingsService.LoadStatic()?.RecentFilePaths
            ?.Where(p => !string.IsNullOrWhiteSpace(p))
            .Take(6)
            .ToList();

        bool any = recents is { Count: > 0 };
        openRecentItem.Enabled = any;

        if (!any)
        {
            var placeholder = WindowsMenuRenderer.Item(LocalizationService.Translate("No recent files"));
            placeholder.Enabled = false;
            openRecentItem.DropDownItems.Add(placeholder);
            return;
        }

        foreach (var path in recents!)
        {
            var item = WindowsMenuRenderer.Item(
                Path.GetFileName(path),
                iconId: Path.GetExtension(path).Equals(".csnp", StringComparison.OrdinalIgnoreCase) ? "save" : null);
            item.ToolTipText = path;
            var capturedPath = path;
            item.Click += (_, _) => ShowEditorFromFile(capturedPath);
            openRecentItem.DropDownItems.Add(item);
        }

        // "Clear recent" at the end, behind a separator; empties the list and rebuilds.
        openRecentItem.DropDownItems.Add(new ToolStripSeparator());
        var clearItem = WindowsMenuRenderer.Item(LocalizationService.Translate("Clear recent"), iconId: "trash", danger: true);
        clearItem.Click += (_, _) =>
        {
            if (System.Windows.Application.Current is App app)
                app.ClearRecentFiles();
            openRecentItem.DropDownItems.Clear();
            openRecentItem.Enabled = false;
            var placeholder = WindowsMenuRenderer.Item(LocalizationService.Translate("No recent files"));
            placeholder.Enabled = false;
            openRecentItem.DropDownItems.Add(placeholder);
        };
        openRecentItem.DropDownItems.Add(clearItem);
    }

    private void UpdateBurgerCheckmarks(ToolStripMenuItem borderItem, ToolStripMenuItem fitItem, ToolStripMenuItem lockObjectsItem, ToolStripMenuItem cropHandlesItem, ToolStripMenuItem resizeHandlesItem, ToolStripMenuItem resizeScaleItem, ToolStripMenuItem bannersItem, ToolStripMenuItem welcomeBannerItem, ToolStripMenuItem rulersItem, ToolStripMenuItem hintsItem, ToolStripMenuItem coordinatesItem, ToolStripMenuItem tooltipsItem, ToolStripMenuItem scrollbarsItem)
    {
        WindowsMenuRenderer.SetMenuCheckmark(borderItem, _toggleFrameSwitch.Checked);
        WindowsMenuRenderer.SetMenuCheckmark(fitItem, _toggleFitSwitch.Checked);
        WindowsMenuRenderer.SetMenuCheckmark(lockObjectsItem, _togglePanLockSwitch.Checked);
        WindowsMenuRenderer.SetMenuCheckmark(cropHandlesItem, _canvas.EditorAutoCropControls);
        WindowsMenuRenderer.SetMenuCheckmark(resizeScaleItem, _canvas.ResizeHandlesScaleContent);
        WindowsMenuRenderer.SetMenuCheckmark(resizeHandlesItem, _canvas.EditorShowResizeHandles);
        WindowsMenuRenderer.SetMenuCheckmark(bannersItem, _canvas.ShowBanners);
        WindowsMenuRenderer.SetMenuCheckmark(welcomeBannerItem, _canvas.ShowWelcomeBanner);
        WindowsMenuRenderer.SetMenuCheckmark(rulersItem, _rulersEnabled);
        WindowsMenuRenderer.SetMenuCheckmark(hintsItem, _canvas.ShowHints);
        WindowsMenuRenderer.SetMenuCheckmark(coordinatesItem, _coordsPanel.Visible);
        WindowsMenuRenderer.SetMenuCheckmark(tooltipsItem, _showTooltips);
        WindowsMenuRenderer.SetMenuCheckmark(scrollbarsItem, _canvas.ShowScrollbarsAlways);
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

internal static class EditorColors
{
    public static bool IsDark => CyberSnap.UI.Theme.IsDark;
    public static bool IsGray => CyberSnap.UI.Theme.IsGray;

    // Sober silver accent for the grayscale theme (mirrors Theme.GraySilver).
    private static Color GraySilver => Color.FromArgb(184, 190, 198);
    private static Color P(Color gray, Color dark, Color light) => IsGray ? gray : (IsDark ? dark : light);

    public static Color BgPrimary => P(Color.FromArgb(22, 24, 27), Color.FromArgb(13, 15, 23), Color.FromArgb(223, 226, 234));
    public static Color BgSecondary => P(Color.FromArgb(29, 32, 35), Color.FromArgb(18, 20, 31), Color.FromArgb(230, 233, 241));
    public static Color BgCard => P(Color.FromArgb(36, 39, 43), Color.FromArgb(23, 26, 40), Color.FromArgb(232, 238, 247));
    public static Color BgHover => P(Color.FromArgb(46, 50, 55), Color.FromArgb(33, 38, 58), Color.FromArgb(214, 218, 229));
    public static Color CanvasBg => P(Color.FromArgb(16, 17, 20), Color.FromArgb(8, 10, 16), Color.FromArgb(240, 242, 248));
    public static Color TitleBar => BgPrimary;
    public static Color TextPrimary => P(Color.FromArgb(232, 234, 236), Color.FromArgb(230, 240, 255), Color.FromArgb(26, 26, 26));
    public static Color TextSecondary => P(Color.FromArgb(166, 171, 178), Color.FromArgb(160, 180, 210), Color.FromArgb(96, 96, 96));
    public static Color TextMuted => P(Color.FromArgb(110, 116, 124), Color.FromArgb(110, 130, 160), Color.FromArgb(128, 128, 128));
    public static Color Accent => P(GraySilver, Color.FromArgb(0, 255, 255), Color.FromArgb(13, 107, 123));
    public static Color AccentPressed => P(Color.FromArgb(150, 156, 164), Color.FromArgb(0, 210, 230), Color.FromArgb(0, 100, 190));
    public static Color Border => P(Color.FromArgb(76, 184, 190, 198), Color.FromArgb(76, 0, 255, 255), Color.FromArgb(22, 0, 0, 0));
    public static Color BorderSubtle => P(Color.FromArgb(34, 184, 190, 198), Color.FromArgb(34, 0, 255, 255), Color.FromArgb(14, 0, 0, 0));
    public static Color WindowBorder => P(Color.FromArgb(75, 184, 190, 198), Color.FromArgb(75, 0, 255, 255), Color.FromArgb(20, 0, 0, 0));

    public static void DrawStatusLed(Graphics g, float left, float centerY, bool dirty, bool hasSavedPath, float coreSize = 8f, float auraSize = 14f)
    {
        Color core;
        Color aura;
        if (dirty)
        {
            core = Color.FromArgb(245, 158, 11);
            aura = Color.FromArgb(50, 245, 158, 11);
        }
        else if (!hasSavedPath)
        {
            core = Color.FromArgb(14, 165, 233);
            aura = Color.FromArgb(50, 14, 165, 233);
        }
        else
        {
            core = Color.FromArgb(34, 197, 94);
            aura = Color.FromArgb(50, 34, 197, 94);
        }

        float ledX = left + (auraSize - coreSize) / 2f;
        float ledY = centerY - coreSize / 2f;
        using (var auraBrush = new SolidBrush(aura))
            g.FillEllipse(auraBrush, left, centerY - auraSize / 2f, auraSize, auraSize);
        using (var coreBrush = new SolidBrush(core))
            g.FillEllipse(coreBrush, ledX, ledY, coreSize, coreSize);
        using (var spec = new SolidBrush(Color.FromArgb(200, 255, 255, 255)))
            g.FillEllipse(spec, ledX + coreSize * 0.25f, ledY + coreSize * 0.25f, coreSize * 0.31f, coreSize * 0.31f);
    }
}

internal sealed class EditorWindowFrame : DoubleBufferedPanel
{
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);

        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        // Inset uniformly so the cyan frame stays concentric with the radius-12 window clip
        // (inner radius = outer radius - inset), running parallel to the rounded edge.
        int inset = EditorPaint.WindowFrameInset;
        var rect = new Rectangle(inset, inset, Width - 2 * inset, Height - 2 * inset);
        if (rect.Width <= 0 || rect.Height <= 0)
            return;

        using var border = new Pen(EditorColors.WindowBorder, 1.0f);
        using var path = EditorPaint.RoundedRect(rect, EditorPaint.WindowCornerRadius - inset);
        e.Graphics.DrawPath(border, path);
    }

    private const int WM_NCHITTEST = 0x0084;
    private const int HTTRANSPARENT = -1;

    protected override void WndProc(ref Message m)
    {
        // This panel (Dock.Fill, Padding = ResizeHitSize) owns the outer resize ring, so no inner
        // child sits there. Hand any hit-test inside that ring back to the parent EditorForm by
        // returning HTTRANSPARENT; the form's WndProc then maps it to HTLEFT/HTTOP/... and Windows
        // shows the resize cursors and runs the native resize loop.
        if (m.Msg == WM_NCHITTEST)
        {
            var p = PointToClient(Cursor.Position);
            int edge = EditorPaint.ResizeHitSize;
            bool inResizeRing = p.X < edge || p.X >= Width - edge || p.Y < edge || p.Y >= Height - edge;
            if (inResizeRing)
            {
                m.Result = (IntPtr)HTTRANSPARENT;
                return;
            }
        }

        base.WndProc(ref m);
    }
}

internal sealed class EditorCanvasFrame : Panel
{
    public const int ContentPadding = 18;
    /// <summary>Y inset of the painted rounded chrome (padding minus the 8px overhang).</summary>
    public static int ChromeInset => Math.Max(6, ContentPadding - 8);

    public EditorCanvasFrame()
    {
        DoubleBuffered = true;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);

        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        var rect = new Rectangle(
            Math.Max(6, Padding.Left - 8),
            Math.Max(6, Padding.Top - 8),
            Math.Max(1, Width - Padding.Horizontal + 16),
            Math.Max(1, Height - Padding.Vertical + 16));

        using var glow = new Pen(Color.FromArgb(28, EditorColors.Accent), 1.15f);
        using var border = new Pen(EditorColors.Border);
        using var path = EditorPaint.RoundedRect(rect, 8);
        e.Graphics.DrawPath(glow, path);
        e.Graphics.DrawPath(border, path);
    }
}

internal class DoubleBufferedPanel : Panel
{
    public DoubleBufferedPanel()
    {
        DoubleBuffered = true;
        SetStyle(ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.ResizeRedraw, true);
    }
}

internal sealed class EditorToolViewport : DoubleBufferedPanel
{
    private readonly Control _content;
    private int _dragOffset;
    private bool _hoveringScroll;

    public EditorToolViewport(Control content)
    {
        _content = content;
        BackColor = Color.Transparent;
        Controls.Add(content);
    }

    public int ScrollGutter => EditorChromeMetrics.Pixels(14, DeviceDpi);
    private int MaxOffset => Math.Max(0, _content.Height - ClientSize.Height);
    private int Offset => -_content.Top;

    private Rectangle ScrollThumb
    {
        get
        {
            if (MaxOffset == 0 || ClientSize.Height <= 1) return Rectangle.Empty;
            int width = EditorChromeMetrics.Pixels(4, DeviceDpi);
            int height = Math.Clamp((int)((long)ClientSize.Height * ClientSize.Height / _content.Height),
                Math.Min(ClientSize.Height - 1, EditorChromeMetrics.Pixels(20, DeviceDpi)), ClientSize.Height - 1);
            int top = (int)((long)(ClientSize.Height - height) * Offset / MaxOffset);
            return new Rectangle(Width - (ScrollGutter + width) / 2, top, width, height);
        }
    }

    public void LayoutContent(int width, int height)
    {
        _content.Size = new Size(width, height);
        ScrollTo(Offset);
    }

    public void Reveal(Control tool)
    {
        if (MaxOffset == 0) return;
        var bounds = RectangleToClient(tool.RectangleToScreen(tool.ClientRectangle));
        if (bounds.Top < 0) ScrollTo(Offset + bounds.Top);
        else if (bounds.Bottom > Height) ScrollTo(Offset + bounds.Bottom - Height);
    }

    private void ScrollTo(int offset)
    {
        _content.Top = -Math.Clamp(offset, 0, MaxOffset);
        Invalidate();
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        if (MaxOffset == 0)
        {
            base.OnMouseWheel(e);
            return;
        }
        if (e is HandledMouseEventArgs args) args.Handled = true;
        ScrollTo(Offset - e.Delta * EditorChromeMetrics.Pixels(48, DeviceDpi) / SystemInformation.MouseWheelScrollDelta);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        var thumb = ScrollThumb;
        if (e.Button != MouseButtons.Left || thumb.IsEmpty || e.X < _content.Right) return;
        _dragOffset = e.Y >= thumb.Top && e.Y < thumb.Bottom ? e.Y - thumb.Top : thumb.Height / 2;
        Capture = true;
        DragThumb(e.Y, thumb.Height);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        _hoveringScroll = e.X >= _content.Right;
        if (Capture && !ScrollThumb.IsEmpty) DragThumb(e.Y, ScrollThumb.Height);
        Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        _hoveringScroll = false;
        Invalidate();
    }

    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        base.OnMouseCaptureChanged(e);
        Invalidate();
    }

    private void DragThumb(int y, int thumbHeight)
        => ScrollTo((int)((long)(y - _dragOffset) * MaxOffset / (Height - thumbHeight)));

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var thumb = ScrollThumb;
        if (thumb.IsEmpty) return;
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using var path = EditorPaint.RoundedRect(thumb, thumb.Width / 2);
        using var brush = new SolidBrush(Color.FromArgb(_hoveringScroll || Capture ? 255 : 72, EditorColors.TextSecondary));
        e.Graphics.FillPath(brush, path);
    }
}

internal sealed class DoubleBufferedLabel : Label
{
    public DoubleBufferedLabel()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.UserPaint |
                 ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.ResizeRedraw |
                 ControlStyles.SupportsTransparentBackColor, true);
    }

    /// <summary>
    /// When true, the text is laid out on a single line (ellipsized if it overflows) instead of
    /// word-wrapping. Lets a non-AutoSize label keep a stable one-line height in the status bar.
    /// </summary>
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool SingleLine { get; set; }

    public override Size GetPreferredSize(Size proposedSize)
    {
        var flags = TextFormatFlags.NoPrefix;
        if (AutoSize || SingleLine)
        {
            flags |= TextFormatFlags.SingleLine;
        }
        else
        {
            flags |= TextFormatFlags.WordBreak;
        }

        var size = TextRenderer.MeasureText(
            Text,
            Font,
            proposedSize,
            flags);

        size.Width += Padding.Horizontal;
        size.Height += Padding.Vertical;
        return size;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var backColor = BackColor;
        if (backColor == Color.Transparent)
        {
            Control? p = Parent;
            while (p != null && p.BackColor == Color.Transparent)
            {
                p = p.Parent;
            }
            if (p != null)
            {
                backColor = p.BackColor;
            }
        }
        if (backColor == Color.Transparent)
        {
            backColor = EditorColors.BgSecondary;
        }

        using (var brush = new SolidBrush(backColor))
        {
            e.Graphics.FillRectangle(brush, ClientRectangle);
        }

        e.Graphics.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

        TextFormatFlags flags = TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix;

        switch (TextAlign)
        {
            case ContentAlignment.TopLeft: flags |= TextFormatFlags.Top | TextFormatFlags.Left; break;
            case ContentAlignment.TopCenter: flags |= TextFormatFlags.Top | TextFormatFlags.HorizontalCenter; break;
            case ContentAlignment.TopRight: flags |= TextFormatFlags.Top | TextFormatFlags.Right; break;
            case ContentAlignment.MiddleLeft: flags |= TextFormatFlags.VerticalCenter | TextFormatFlags.Left; break;
            case ContentAlignment.MiddleCenter: flags |= TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter; break;
            case ContentAlignment.MiddleRight: flags |= TextFormatFlags.VerticalCenter | TextFormatFlags.Right; break;
            case ContentAlignment.BottomLeft: flags |= TextFormatFlags.Bottom | TextFormatFlags.Left; break;
            case ContentAlignment.BottomCenter: flags |= TextFormatFlags.Bottom | TextFormatFlags.HorizontalCenter; break;
            case ContentAlignment.BottomRight: flags |= TextFormatFlags.Bottom | TextFormatFlags.Right; break;
        }

        if (AutoSize || SingleLine)
        {
            flags |= TextFormatFlags.SingleLine;
        }
        else
        {
            flags |= TextFormatFlags.WordBreak;
        }

        TextRenderer.DrawText(
            e.Graphics,
            Text,
            Font,
            ClientRectangle,
            ForeColor,
            flags);
    }
}

internal sealed class EditorZoomHostPanel : TableLayoutPanel
{
    public EditorZoomHostPanel()
    {
        DoubleBuffered = true;
        SetStyle(ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.ResizeRedraw, true);
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        using var fill = new SolidBrush(EditorColors.TitleBar);
        e.Graphics.FillRectangle(fill, ClientRectangle);
    }
}

internal sealed class EditorTitleButton : Button
{
    private bool _pointerFocus;
    private bool _handlingMouseUp;

    protected override bool ShowFocusCues => !_pointerFocus && base.ShowFocusCues;

    public override void NotifyDefault(bool value) => base.NotifyDefault(false);

    protected override void WndProc(ref Message m)
    {
        if (m.Msg is 0x0201 or 0x0203) // WM_LBUTTONDOWN / WM_LBUTTONDBLCLK
        {
            _pointerFocus = true;
            Invalidate();
        }
        if (m.Msg != 0x0202) // WM_LBUTTONUP
        {
            base.WndProc(ref m);
            return;
        }

        _handlingMouseUp = true;
        try { base.WndProc(ref m); }
        finally { _handlingMouseUp = false; }
    }

    protected override void OnClick(EventArgs e)
    {
        // The mouse has its own handler so keyboard and automation clicks remain immediate.
        if (!_handlingMouseUp)
            base.OnClick(e);
    }

    protected override void OnLostFocus(EventArgs e)
    {
        _pointerFocus = false;
        base.OnLostFocus(e);
    }
}

internal sealed class EditorToolButton : EditorButtonBase
{
    private int _lastClickTick;
    private Point _lastClickLocation;

    public EditorToolButton()
    {
        EditorFonts.Bind(this, dpi => EditorFonts.Chrome(7.5f, FontStyle.Bold, dpi));
    }

    /// <summary>Invoked on double-click (WinForms DoubleClick is unreliable on UserPaint buttons).</summary>
    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Action? DoubleClickAction { get; set; }

    // Slightly-elevated graphite resting fill so the tool buttons lift off the darker
    // panel instead of blending into it, and read well against their cyan borders.
    protected override Color IdleFill => EditorColors.IsDark ? Color.Transparent : Color.FromArgb(250, 251, 255);

    protected override Color ResolveBorder(bool active)
        => Enabled && IsSelected ? base.ResolveBorder(active) : Color.Transparent;

    protected override Color ResolveFill(bool active)
        => Enabled && !IsSelected && (IsPressedActive || IsHoverActive)
            ? Color.FromArgb(IsPressedActive ? 36 : 20, EditorColors.Accent)
            : base.ResolveFill(active);

    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool Checked
    {
        get => IsSelected;
        set => IsSelected = value;
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left && DoubleClickAction is not null)
        {
            int now = Environment.TickCount;
            var slop = SystemInformation.DoubleClickSize;
            bool isDoubleClick = e.Clicks >= 2
                || (_lastClickTick != 0
                    && unchecked(now - _lastClickTick) <= SystemInformation.DoubleClickTime
                    && Math.Abs(e.Location.X - _lastClickLocation.X) <= slop.Width
                    && Math.Abs(e.Location.Y - _lastClickLocation.Y) <= slop.Height);

            _lastClickTick = now;
            _lastClickLocation = e.Location;

            if (isDoubleClick)
                DoubleClickAction();
        }

        base.OnMouseDown(e);
    }

    protected override void PaintContent(Graphics g, Rectangle rect, Color contentColor, bool active)
    {
        int textHeight = Font.Height;
        int textGap = EditorChromeMetrics.Pixels(1, DeviceDpi);
        int inset = EditorChromeMetrics.Pixels(2, DeviceDpi);
        int iconSize = Math.Clamp(rect.Height - textHeight - textGap - 2 * inset,
            1, EditorChromeMetrics.Pixels(32, DeviceDpi));
        int iconTop = Math.Max(inset, (rect.Height - iconSize - textGap - textHeight) / 2);

        var iconRect = new RectangleF(
            rect.Left + (rect.Width - iconSize) / 2f,
            rect.Top + iconTop,
            iconSize,
            iconSize);
        StreamlineIcons.DrawIcon(g, IconId, iconRect, contentColor, 0f, active: false);

        int textTop = rect.Top + iconTop + iconSize + textGap;
        var textRect = new Rectangle(rect.Left + 2, textTop, rect.Width - 4, textHeight);
        TextRenderer.DrawText(
            g,
            Text,
            Font,
            textRect,
            contentColor,
            TextFormatFlags.HorizontalCenter |
            TextFormatFlags.Top |
            TextFormatFlags.NoPadding |
            TextFormatFlags.EndEllipsis |
            TextFormatFlags.NoPrefix);
    }
}


internal sealed class EditorCommandButton : Button
{
    internal const int DesignHeight = 54;
    private bool _hover;
    private bool _pressed;
    private bool _primary;
    private string _iconId = "";

    private bool _hoverOverride;
    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool HoverOverride
    {
        get => _hoverOverride;
        set
        {
            if (_hoverOverride == value) return;
            _hoverOverride = value;
            Invalidate();
        }
    }

    private bool _pressedOverride;
    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool PressedOverride
    {
        get => _pressedOverride;
        set
        {
            if (_pressedOverride == value) return;
            _pressedOverride = value;
            Invalidate();
        }
    }

    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool RoundLeftOnly { get; set; }

    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool RoundRightOnly { get; set; }

    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool Primary
    {
        get => _primary;
        set
        {
            if (_primary == value) return;
            _primary = value;
            Invalidate();
        }
    }

    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string IconId
    {
        get => _iconId;
        set
        {
            if (_iconId == value) return;
            _iconId = value;
            Invalidate();
        }
    }

    public EditorCommandButton()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.UserPaint |
                 ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.ResizeRedraw |
                 ControlStyles.Selectable, true);
        // Rapid undo/redo clicks must not synthesize DoubleClick; when the last step
        // disables the button, a leftover DBLCLK on the parent bar would maximize the window.
        SetStyle(ControlStyles.StandardDoubleClick, false);
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        BackColor = Color.Transparent;
        Cursor = Cursors.Hand;
        EditorFonts.Bind(this, dpi => EditorFonts.Chrome(7.5f, FontStyle.Bold, dpi));
        TabStop = true;
    }

    public void RecalculateWidth()
    {
        if (string.IsNullOrEmpty(Text)) return;
        try
        {
            using var g = CreateGraphics();
            var size = TextRenderer.MeasureText(g, Text, Font);
            Width = Math.Max(EditorChromeMetrics.Pixels(64, DeviceDpi),
                size.Width + EditorChromeMetrics.Pixels(14, DeviceDpi));
            Height = Math.Max(EditorChromeMetrics.Pixels(DesignHeight, DeviceDpi),
                CaptionTop + size.Height + EditorChromeMetrics.Pixels(2, DeviceDpi) + 1);
        }
        catch { }
    }

    protected override void OnTextChanged(EventArgs e)
    {
        base.OnTextChanged(e);
        RecalculateWidth();
    }

    private int CaptionTop => EditorChromeMetrics.Pixels(32, DeviceDpi);

    internal Rectangle CaptionBounds => new(2, CaptionTop, Width - 5, Math.Max(1, Height - 1 - CaptionTop));

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

        var parentBackColor = Parent?.BackColor ?? EditorColors.TitleBar;
        if (parentBackColor == Color.Transparent)
        {
            Control? p = Parent;
            while (p != null && p.BackColor == Color.Transparent)
            {
                p = p.Parent;
            }
            if (p != null)
            {
                parentBackColor = p.BackColor;
            }
        }
        if (parentBackColor == Color.Transparent)
        {
            parentBackColor = EditorColors.TitleBar;
        }
        g.Clear(parentBackColor);

        var rect = new Rectangle(0, 0, Width - 1, Height - 1);
        if (rect.Width <= 0 || rect.Height <= 0) return;

        Color fill = Color.Transparent;
        Color contentColor = Enabled ? EditorColors.TextPrimary : Color.FromArgb(88, 105, 128);

        bool activeHover = _hover || _hoverOverride;
        bool activePressed = _pressed || _pressedOverride;

        if (Enabled)
        {
            if (activePressed)
            {
                fill = Color.FromArgb(36, EditorColors.Accent);
                contentColor = EditorColors.Accent;
            }
            else if (activeHover)
            {
                fill = Color.FromArgb(20, EditorColors.Accent);
                contentColor = EditorColors.Accent;
            }
            else if (Primary)
            {
                contentColor = EditorColors.Accent;
            }
        }

        if (fill != Color.Transparent)
        {
            bool roundLeft = !RoundRightOnly;
            bool roundRight = !RoundLeftOnly;
            using (var path = EditorPaint.RoundedRect(rect, 6, roundLeft, roundRight))
            using (var brush = new SolidBrush(fill))
            {
                g.FillPath(brush, path);
            }

            // Draw a subtle vertical separator line on the right edge of the left button
            if (RoundLeftOnly)
            {
                Color sepColor = EditorColors.IsDark ? Color.FromArgb(40, EditorColors.Accent) : Color.FromArgb(30, EditorColors.Accent);
                using (var pen = new Pen(sepColor, 1f))
                {
                    g.DrawLine(pen, rect.Right, rect.Top + 8, rect.Right, rect.Bottom - 8);
                }
            }
        }

        if (Enabled && activePressed)
        {
            using var underlineBrush = new SolidBrush(EditorColors.Accent);
            int startX = RoundLeftOnly ? 12 : 4;
            int endX = RoundRightOnly ? 12 : 4;
            int underlineWidth = rect.Width - startX - endX;
            if (underlineWidth > 0)
            {
                g.FillRectangle(underlineBrush, rect.Left + startX, rect.Bottom - 1, underlineWidth, 2);
            }
        }

        int iconSize = EditorChromeMetrics.Pixels(28, DeviceDpi);
        var iconRect = new RectangleF(
            rect.Left + (rect.Width - iconSize) / 2f,
            rect.Top + EditorChromeMetrics.Pixels(3, DeviceDpi),
            iconSize,
            iconSize);
        StreamlineIcons.DrawIcon(g, IconId, iconRect, contentColor, 0f, active: false);

        TextRenderer.DrawText(
            g,
            Text,
            Font,
            CaptionBounds,
            contentColor,
            TextFormatFlags.HorizontalCenter |
            TextFormatFlags.VerticalCenter |
            TextFormatFlags.EndEllipsis |
            TextFormatFlags.NoPrefix);
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        _hover = true;
        Invalidate();
        base.OnMouseEnter(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        _hover = false;
        _pressed = false;
        Invalidate();
        base.OnMouseLeave(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left)
        {
            _pressed = true;
            Invalidate();
        }
        base.OnMouseDown(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        _pressed = false;
        Invalidate();
        base.OnMouseUp(e);
    }

    protected override void OnEnabledChanged(EventArgs e)
    {
        base.OnEnabledChanged(e);
        Cursor = Enabled ? Cursors.Hand : Cursors.Default;
        Invalidate();
    }
}


internal sealed class EditorChromeButton : EditorButtonBase
{
    public EditorChromeButton()
    {
        // Title-bar chrome has no double-click action; suppress StandardDoubleClick so WinForms
        // does not synthesize extra click pairs on the maximize/restore control.
        SetStyle(ControlStyles.StandardDoubleClick, false);
    }

    private bool IsClose => string.Equals(IconId, "close", StringComparison.Ordinal);

    protected override Color DefaultTransparentBackColor => EditorColors.TitleBar;

    protected override Color IdleFill => Color.Transparent;

    protected override Color ResolveFill(bool active)
    {
        // Match WPF CyberSnapTitleBar close hover (Theme.DangerHover).
        if (Enabled && IsClose && (IsHoverActive || IsPressedActive))
        {
            var danger = Theme.DangerHover;
            var a = IsPressedActive ? (byte)Math.Min(255, danger.A + 30) : danger.A;
            return Color.FromArgb(a, danger.R, danger.G, danger.B);
        }

        return base.ResolveFill(active);
    }

    protected override Color ResolveBorder(bool active)
    {
        // Keep title-bar hover consistent with the WPF chrome: the fill and icon
        // provide the feedback, without an extra outline around the button.
        return Color.Transparent;
    }

    protected override Color ResolveContent(bool active)
    {
        // White X on the red wash — same contrast fix as the WPF title bar.
        if (Enabled && IsClose && (IsHoverActive || IsPressedActive))
            return Color.White;
        return base.ResolveContent(active);
    }

    protected override void PaintContent(Graphics g, Rectangle rect, Color contentColor, bool active)
    {
        int iconSize = Math.Min(EditorChromeMetrics.Pixels(24, DeviceDpi),
            Math.Max(EditorChromeMetrics.Pixels(20, DeviceDpi), rect.Height - EditorChromeMetrics.Pixels(18, DeviceDpi)));
        var iconRect = new RectangleF(
            rect.Left + (rect.Width - iconSize) / 2f,
            rect.Top + (rect.Height - iconSize) / 2f,
            iconSize,
            iconSize);
        StreamlineIcons.DrawIcon(g, IconId, iconRect, contentColor, 0f, active: false);
    }
}

internal abstract class EditorButtonBase : Button
{
    protected bool _hover;
    protected bool _pressed;
    private bool _selected;
    private string _iconId = "";
    private bool _hoverOverride;
    private bool _pressedOverride;

    protected EditorButtonBase()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.UserPaint |
                 ControlStyles.StandardClick |
                 ControlStyles.StandardDoubleClick |
                 ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.ResizeRedraw, true);
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        BackColor = Color.Transparent;
        ForeColor = EditorColors.TextPrimary;
        Cursor = Cursors.Hand;
        EditorFonts.Bind(this, dpi => EditorFonts.Chrome(8.5f, FontStyle.Bold, dpi));
        TabStop = true;
    }

    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string IconId
    {
        get => _iconId;
        set
        {
            if (_iconId == value) return;
            _iconId = value;
            Invalidate();
        }
    }

    protected bool IsSelected
    {
        get => _selected;
        set
        {
            if (_selected == value) return;
            _selected = value;
            Invalidate();
        }
    }

    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool HoverOverride
    {
        get => _hoverOverride;
        set
        {
            if (_hoverOverride == value) return;
            _hoverOverride = value;
            Invalidate();
        }
    }

    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool PressedOverride
    {
        get => _pressedOverride;
        set
        {
            if (_pressedOverride == value) return;
            _pressedOverride = value;
            Invalidate();
        }
    }

    protected bool IsHoverActive => _hover || _hoverOverride;
    protected bool IsPressedActive => _pressed || _pressedOverride;

    protected virtual bool UsePrimaryFill => false;

    protected virtual Color DefaultTransparentBackColor => EditorColors.BgSecondary;

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var parentBackColor = Parent?.BackColor ?? EditorColors.BgSecondary;
        g.Clear(parentBackColor == Color.Transparent ? DefaultTransparentBackColor : parentBackColor);

        var rect = new Rectangle(0, 0, Width - 1, Height - 1);
        if (rect.Width <= 0 || rect.Height <= 0) return;

        bool active = Enabled && (IsSelected || UsePrimaryFill || IsHoverActive || IsPressedActive);
        var fill = ResolveFill(active);
        var border = ResolveBorder(active);
        var content = ResolveContent(active);

        using (var path = EditorPaint.RoundedRect(rect, 8))
        using (var brush = new SolidBrush(fill))
        using (var pen = new Pen(border, active ? 1.4f : 1f))
        {
            g.FillPath(brush, path);
            g.DrawPath(pen, path);
        }

        // No accent side-strip here: the button's own border + content tint already mark it active.
        // Drawing an extra bar snapped at x=5 made the chrome feel noisy for little signal.

        PaintContent(g, rect, content, active);
    }

    protected abstract void PaintContent(Graphics g, Rectangle rect, Color contentColor, bool active);

    protected override void OnMouseEnter(EventArgs e)
    {
        _hover = true;
        Invalidate();
        base.OnMouseEnter(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        _hover = false;
        _pressed = false;
        Invalidate();
        base.OnMouseLeave(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left)
        {
            _pressed = true;
            Invalidate();
        }
        base.OnMouseDown(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        _pressed = false;
        Invalidate();
        base.OnMouseUp(e);
    }

    protected override void OnEnabledChanged(EventArgs e)
    {
        base.OnEnabledChanged(e);
        Cursor = Enabled ? Cursors.Hand : Cursors.Default;
        Invalidate();
    }

    protected virtual Color ResolveFill(bool active)
    {
        if (!Enabled)
            return EditorColors.IsDark ? Color.FromArgb(16, 18, 28) : Color.FromArgb(235, 237, 244);
        if (UsePrimaryFill)
            return IsPressedActive ? EditorColors.AccentPressed : EditorColors.Accent;
        if (IsSelected)
            return IsPressedActive
                ? Color.FromArgb(42, EditorColors.Accent.R, EditorColors.Accent.G, EditorColors.Accent.B)
                : Color.FromArgb(30, EditorColors.Accent.R, EditorColors.Accent.G, EditorColors.Accent.B);
        if (IsPressedActive)
            return EditorColors.IsDark ? Color.FromArgb(44, 50, 74) : Color.FromArgb(200, 206, 218);
        if (IsHoverActive)
            return EditorColors.BgHover;
        return IdleFill;
    }

    // Background fill in the resting state (enabled, not selected/hover/pressed).
    // Exposed as virtual so individual button kinds can override just their idle look.
    protected virtual Color IdleFill =>
        ResolveEffectiveParentBackColor() == EditorColors.TitleBar
            ? Color.FromArgb(18, EditorColors.Accent.R, EditorColors.Accent.G, EditorColors.Accent.B)
            : EditorColors.BgCard;

    private Color ResolveEffectiveParentBackColor()
    {
        var parentBackColor = Parent?.BackColor ?? EditorColors.BgSecondary;
        return parentBackColor == Color.Transparent ? DefaultTransparentBackColor : parentBackColor;
    }

    protected virtual Color ResolveBorder(bool active)
    {
        if (!Enabled)
            return EditorColors.IsDark ? Color.FromArgb(26, 255, 255, 255) : Color.FromArgb(20, 0, 0, 0);
        if (active || IsHoverActive)
            return Color.FromArgb(150, EditorColors.Accent.R, EditorColors.Accent.G, EditorColors.Accent.B);
        return EditorColors.IsDark ? EditorColors.BorderSubtle : Color.FromArgb(180, 204, 214, 226);
    }

    protected virtual Color ResolveContent(bool active)
    {
        if (!Enabled)
            return EditorColors.IsDark ? Color.FromArgb(88, 105, 128) : Color.FromArgb(160, 168, 180);
        if (UsePrimaryFill)
            return EditorColors.IsDark ? Color.FromArgb(4, 20, 26) : Color.FromArgb(250, 250, 250);
        if (active || IsHoverActive)
            return EditorColors.Accent;
        return EditorColors.TextPrimary;
    }
}

/// <summary>
/// Fast accent-border fade for palette chips so the selection ring can ease out
/// when the current tool does not use color/stroke, then ease back in.
/// </summary>
internal sealed class PaletteAccentGlow : IDisposable
{
    private readonly Control _host;
    private System.Windows.Forms.Timer? _timer;
    private bool _armed;
    private bool _selected;
    private float _glow;

    public PaletteAccentGlow(Control host) => _host = host;

    public float Value => _glow;

    public void SetSelected(bool selected)
    {
        if (_selected == selected && _armed)
            return;
        _selected = selected;
        if (!_armed)
        {
            _armed = true;
            _glow = selected ? 1f : 0f;
            _host.Invalidate();
            return;
        }

        _timer ??= new System.Windows.Forms.Timer { Interval = 16 };
        _timer.Tick -= OnTick;
        _timer.Tick += OnTick;
        _timer.Start();
    }

    private void OnTick(object? sender, EventArgs e)
    {
        float target = _selected ? 1f : 0f;
        // ~4 frames (~65ms) — snappy enough to read as a fade, not a delay.
        _glow += (target - _glow) * 0.45f;
        if (Math.Abs(_glow - target) < 0.04f)
        {
            _glow = target;
            _timer?.Stop();
        }
        _host.Invalidate();
    }

    public static Color Lerp(Color from, Color to, float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        return Color.FromArgb(
            (int)(from.A + (to.A - from.A) * t),
            (int)(from.R + (to.R - from.R) * t),
            (int)(from.G + (to.G - from.G) * t),
            (int)(from.B + (to.B - from.B) * t));
    }

    public void Dispose()
    {
        if (_timer is null) return;
        _timer.Stop();
        _timer.Tick -= OnTick;
        _timer.Dispose();
        _timer = null;
    }
}

internal sealed class EditorColorButton : Button
{
    private bool _hover;
    private bool _checked;
    private readonly PaletteAccentGlow _glow;

    public EditorColorButton()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.UserPaint |
                 ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.ResizeRedraw, true);
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        Cursor = Cursors.Hand;
        TabStop = true;
        _glow = new PaletteAccentGlow(this);
    }

    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color SwatchColor { get; set; } = EditorColors.Accent;

    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool Checked
    {
        get => _checked;
        set
        {
            if (_checked == value) return;
            _checked = value;
            _glow.SetSelected(value);
        }
    }

    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool IsCustomButton { get; set; }

    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool HasCustomColor { get; set; }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var backColor = Parent?.BackColor ?? EditorColors.BgSecondary;
        if (backColor == Color.Transparent)
        {
            Control? p = Parent;
            while (p != null && p.BackColor == Color.Transparent)
            {
                p = p.Parent;
            }
            if (p != null)
            {
                backColor = p.BackColor;
            }
        }
        if (backColor == Color.Transparent)
        {
            backColor = EditorColors.BgSecondary;
        }
        g.Clear(backColor);

        var outer = new Rectangle(0, 0, Width - 1, Height - 1);
        float glow = _glow.Value;
        using (var outerPath = EditorPaint.RoundedRect(outer, 7))
        using (var outerFill = new SolidBrush(_hover || glow > 0.35f ? EditorColors.BgHover : EditorColors.BgCard))
        using (var outerPen = new Pen(PaletteAccentGlow.Lerp(EditorColors.BorderSubtle, EditorColors.Accent, glow), 1f + 0.6f * glow))
        {
            g.FillPath(outerFill, outerPath);
            g.DrawPath(outerPen, outerPath);
        }

        var inner = Rectangle.Inflate(outer, -6, -6);
        using var innerPath = EditorPaint.RoundedRect(inner, 5);
        using var swatchPen = new Pen(Color.FromArgb(140, 255, 255, 255));

        if (IsCustomButton && !HasCustomColor)
        {
            using (var brush = new LinearGradientBrush(inner, Color.Red, Color.Blue, 0f))
            {
                Color[] colors = { Color.Red, Color.Orange, Color.Yellow, Color.Green, Color.Cyan, Color.Blue, Color.Purple, Color.Red };
                float[] positions = { 0.0f, 0.14f, 0.28f, 0.42f, 0.57f, 0.71f, 0.85f, 1.0f };
                var blend = new ColorBlend();
                blend.Colors = colors;
                blend.Positions = positions;
                brush.InterpolationColors = blend;
                g.FillPath(brush, innerPath);
            }
        }
        else
        {
            using var swatch = new SolidBrush(SwatchColor);
            g.FillPath(swatch, innerPath);
        }

        if (IsCustomButton)
            PaintCustomColorChevron(g, inner, innerPath);

        // Standard border for all swatches
        g.DrawPath(swatchPen, innerPath);
    }

    private static void PaintCustomColorChevron(Graphics g, Rectangle inner, GraphicsPath innerPath)
    {
        int triSize = 14;
        using var clipRegion = new Region(innerPath);
        g.Clip = clipRegion;
        var pts = new Point[]
        {
            new Point(inner.Right - triSize, inner.Bottom),
            new Point(inner.Right, inner.Bottom - triSize),
            new Point(inner.Right, inner.Bottom)
        };
        using (var path = new GraphicsPath())
        {
            path.AddPolygon(pts);
            using var brush = new LinearGradientBrush(
                new Rectangle(inner.Right - triSize, inner.Bottom - triSize, triSize, triSize),
                Color.Red, Color.Blue, 45f);
            Color[] colors = { Color.Red, Color.Yellow, Color.Green, Color.Blue, Color.Purple };
            float[] positions = { 0.0f, 0.25f, 0.5f, 0.75f, 1.0f };
            brush.InterpolationColors = new ColorBlend { Colors = colors, Positions = positions };
            g.FillPath(brush, path);
        }
        using (var sepPen = new Pen(Color.FromArgb(100, 255, 255, 255), 1f))
            g.DrawLine(sepPen, inner.Right - triSize, inner.Bottom, inner.Right, inner.Bottom - triSize);
        g.ResetClip();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            _glow.Dispose();
        base.Dispose(disposing);
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        _hover = true;
        Invalidate();
        base.OnMouseEnter(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        _hover = false;
        Invalidate();
        base.OnMouseLeave(e);
    }
}

internal sealed class EditorStrokeWidthButton : Button
{
    private bool _hover;
    private bool _checked;
    private readonly PaletteAccentGlow _glow;

    public EditorStrokeWidthButton()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.UserPaint |
                 ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.ResizeRedraw, true);
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        Cursor = Cursors.Hand;
        TabStop = true;
        _glow = new PaletteAccentGlow(this);
    }

    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public float StrokeWidth { get; set; } = 4f;

    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool Checked
    {
        get => _checked;
        set
        {
            if (_checked == value) return;
            _checked = value;
            _glow.SetSelected(value);
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var backColor = Parent?.BackColor ?? EditorColors.BgSecondary;
        if (backColor == Color.Transparent)
        {
            Control? p = Parent;
            while (p != null && p.BackColor == Color.Transparent)
            {
                p = p.Parent;
            }
            if (p != null)
            {
                backColor = p.BackColor;
            }
        }
        if (backColor == Color.Transparent)
        {
            backColor = EditorColors.BgSecondary;
        }
        g.Clear(backColor);

        var outer = new Rectangle(0, 0, Width - 1, Height - 1);
        float glow = _glow.Value;
        using (var outerPath = EditorPaint.RoundedRect(outer, 7))
        using (var outerFill = new SolidBrush(_hover || glow > 0.35f ? EditorColors.BgHover : EditorColors.BgCard))
        using (var outerPen = new Pen(PaletteAccentGlow.Lerp(EditorColors.BorderSubtle, EditorColors.Accent, glow), 1f + 0.6f * glow))
        {
            g.FillPath(outerFill, outerPath);
            g.DrawPath(outerPen, outerPath);
        }

        float lineY = outer.Y + outer.Height / 2f;
        float margin = 8f;
        float lineX1 = outer.X + margin;
        float lineX2 = outer.Right - margin;
        using (var pen = new Pen(EditorColors.TextPrimary, StrokeWidth))
        {
            pen.StartCap = LineCap.Round;
            pen.EndCap = LineCap.Round;
            g.DrawLine(pen, lineX1, lineY, lineX2, lineY);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            _glow.Dispose();
        base.Dispose(disposing);
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        _hover = true;
        Invalidate();
        base.OnMouseEnter(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        _hover = false;
        Invalidate();
        base.OnMouseLeave(e);
    }
}

internal sealed class EditorZoomSlider : Control
{
    private const int ThumbDiameter = 12;
    private const int ThumbHalo = 3;
    private bool _hover;
    private bool _dragging;
    private int _minimum = 10;
    private int _maximum = 800;
    private int _value = 100;

    public EditorZoomSlider()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.UserPaint |
                 ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.ResizeRedraw |
                 ControlStyles.SupportsTransparentBackColor |
                 ControlStyles.Selectable, true);
        Cursor = Cursors.Hand;
        TabStop = true;
        Height = 34;
    }

    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int Minimum
    {
        get => _minimum;
        set
        {
            _minimum = value;
            if (_maximum < _minimum) _maximum = _minimum;
            Value = Math.Clamp(_value, _minimum, _maximum);
            Invalidate();
        }
    }

    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int Maximum
    {
        get => _maximum;
        set
        {
            _maximum = value;
            if (_minimum > _maximum) _minimum = _maximum;
            Value = Math.Clamp(_value, _minimum, _maximum);
            Invalidate();
        }
    }

    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int Value
    {
        get => _value;
        set
        {
            var clamped = Math.Clamp(value, Minimum, Maximum);
            if (_value == clamped) return;
            _value = clamped;
            Invalidate();
            ValueChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public event EventHandler? ValueChanged;

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(EditorColors.TitleBar);

        var track = GetTrackRect();
        float centerY = track.Top + track.Height / 2f;
        int thumbX = track.Left + (int)Math.Round(track.Width * ValueToFraction(Value));
        using var rail = new Pen(Color.FromArgb(90, EditorColors.TextSecondary), track.Height)
            { StartCap = LineCap.Round, EndCap = LineCap.Round };
        using var progress = new Pen(Color.FromArgb(180, EditorColors.Accent), track.Height)
            { StartCap = LineCap.Round, EndCap = LineCap.Round };
        g.DrawLine(rail, track.Left, centerY, track.Right, centerY);
        if (thumbX > track.Left)
            g.DrawLine(progress, track.Left, centerY, thumbX, centerY);

        int diameter = EditorChromeMetrics.Pixels(ThumbDiameter, DeviceDpi);
        int halo = EditorChromeMetrics.Pixels(ThumbHalo, DeviceDpi);
        var thumb = new RectangleF(thumbX - diameter / 2f, centerY - diameter / 2f, diameter, diameter);
        if (_hover || _dragging || (Focused && ShowFocusCues))
        {
            using var glow = new SolidBrush(Color.FromArgb(64, EditorColors.Accent));
            g.FillEllipse(glow, RectangleF.Inflate(thumb, halo, halo));
        }
        using var thumbFill = new SolidBrush(EditorColors.Accent);
        g.FillEllipse(thumbFill, thumb);
    }

    protected override void OnGotFocus(EventArgs e)
    {
        base.OnGotFocus(e);
        Invalidate();
    }

    protected override void OnLostFocus(EventArgs e)
    {
        base.OnLostFocus(e);
        Invalidate();
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        _hover = true;
        Invalidate();
        base.OnMouseEnter(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        _hover = false;
        if (!_dragging)
            Invalidate();
        base.OnMouseLeave(e);
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        int step = (int)Math.Max(5, Math.Round(Value * 0.1));
        if (e.Delta > 0)
        {
            Value += step;
        }
        else if (e.Delta < 0)
        {
            Value -= step;
        }
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left)
        {
            Focus();
            _dragging = true;
            Capture = true;
            SetValueFromX(e.X);
        }
        base.OnMouseDown(e);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (_dragging)
            SetValueFromX(e.X);
        base.OnMouseMove(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left)
        {
            _dragging = false;
            Capture = false;
            SetValueFromX(e.X);
            Invalidate();
        }
        base.OnMouseUp(e);
    }

    protected override bool IsInputKey(Keys keyData)
        => (keyData & ~Keys.Shift) is Keys.Left or Keys.Right or Keys.Home or Keys.End || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        switch (e.KeyCode)
        {
            case Keys.Left:
                Value -= e.Shift ? 25 : 5;
                e.Handled = true;
                break;
            case Keys.Right:
                Value += e.Shift ? 25 : 5;
                e.Handled = true;
                break;
            case Keys.Home:
                Value = Minimum;
                e.Handled = true;
                break;
            case Keys.End:
                Value = Maximum;
                e.Handled = true;
                break;
        }
        base.OnKeyDown(e);
    }

    private Rectangle GetTrackRect()
    {
        int inset = EditorChromeMetrics.Pixels(ThumbDiameter / 2 + ThumbHalo, DeviceDpi);
        int thickness = EditorChromeMetrics.Pixels(3, DeviceDpi);
        return new Rectangle(inset, (Height - thickness) / 2, Math.Max(1, Width - 2 * inset), thickness);
    }

    // Zoom is perceived multiplicatively (the wheel steps by a constant factor), so the
    // thumb is positioned on a logarithmic scale. A linear mapping crammed the whole
    // fit-to-100% range into a sliver near the left edge for large images, making the
    // thumb appear stuck at the side while zooming. Log mapping spreads equal zoom
    // factors over equal track distance and centers 100% regardless of image size.
    private double ValueToFraction(int value)
    {
        double lmin = Math.Log(Math.Max(1, Minimum));
        double lmax = Math.Log(Math.Max(1, Maximum));
        if (lmax - lmin < 1e-9) return 0.0;
        double lval = Math.Log(Math.Clamp(value, Math.Max(1, Minimum), Math.Max(1, Maximum)));
        return (lval - lmin) / (lmax - lmin);
    }

    private void SetValueFromX(int x)
    {
        var track = GetTrackRect();
        var t = Math.Clamp((x - track.Left) / (double)Math.Max(1, track.Width), 0.0, 1.0);
        double lmin = Math.Log(Math.Max(1, Minimum));
        double lmax = Math.Log(Math.Max(1, Maximum));
        Value = (int)Math.Round(Math.Exp(lmin + (lmax - lmin) * t));
    }
}

internal static class EditorPaint
{
    public const int WindowCornerRadius = 12;   // matches WPF Settings/Gallery root Border
    public const int WindowFrameInset = 2;      // uniform inset of the cyan accent frame
    public const int ResizeHitSize = 8;         // edge thickness that triggers window resize

    public static GraphicsPath RoundedRect(Rectangle rect, int radius)
    {
        var path = new GraphicsPath();
        int diameter = Math.Max(1, radius * 2);
        if (rect.Width < diameter || rect.Height < diameter)
        {
            path.AddRectangle(rect);
            return path;
        }

        path.AddArc(rect.Left, rect.Top, diameter, diameter, 180, 90);
        path.AddArc(rect.Right - diameter, rect.Top, diameter, diameter, 270, 90);
        path.AddArc(rect.Right - diameter, rect.Bottom - diameter, diameter, diameter, 0, 90);
        path.AddArc(rect.Left, rect.Bottom - diameter, diameter, diameter, 90, 90);
        path.CloseFigure();
        return path;
    }

    public static GraphicsPath RoundedRect(Rectangle rect, int radius, bool roundLeft, bool roundRight)
    {
        var path = new GraphicsPath();
        int diameter = Math.Max(1, radius * 2);
        if (rect.Width < diameter || rect.Height < diameter)
        {
            path.AddRectangle(rect);
            return path;
        }

        if (roundLeft)
            path.AddArc(rect.Left, rect.Top, diameter, diameter, 180, 90);
        else
            path.AddLine(rect.Left, rect.Top, rect.Left, rect.Top);

        if (roundRight)
            path.AddArc(rect.Right - diameter, rect.Top, diameter, diameter, 270, 90);
        else
            path.AddLine(rect.Right, rect.Top, rect.Right, rect.Top);

        if (roundRight)
            path.AddArc(rect.Right - diameter, rect.Bottom - diameter, diameter, diameter, 0, 90);
        else
            path.AddLine(rect.Right, rect.Bottom, rect.Right, rect.Bottom);

        if (roundLeft)
            path.AddArc(rect.Left, rect.Bottom - diameter, diameter, diameter, 90, 90);
        else
            path.AddLine(rect.Left, rect.Bottom, rect.Left, rect.Bottom);

        path.CloseFigure();
        return path;
    }
}

internal sealed class EditorScaleMenuButton : Button
{
    private bool _hover;
    private bool _pressed;
    private bool _menuOpen;

    public EditorScaleMenuButton()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.UserPaint |
                 ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.ResizeRedraw |
                 ControlStyles.Selectable, true);
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        BackColor = Color.Transparent;
        Cursor = Cursors.Hand;
        EditorFonts.Bind(this, dpi => EditorFonts.Chrome(8.5f, FontStyle.Bold, dpi));
        TabStop = true;
        AccessibleName = "Scale";
        Height = EditorForm.StatusControlHeight;
        Width = 118;
    }

    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool MenuOpen
    {
        get => _menuOpen;
        set
        {
            if (_menuOpen == value) return;
            _menuOpen = value;
            Invalidate();
        }
    }

    public void SetCaption(string caption)
    {
        if (Text == caption && Width > 0) return;
        Text = caption;
        AccessibleName = caption;
        int textWidth = TextRenderer.MeasureText(caption, Font).Width;
        Width = textWidth + 34;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
        var parentBack = Parent?.BackColor ?? EditorColors.TitleBar;
        g.Clear(parentBack == Color.Transparent ? EditorColors.TitleBar : parentBack);

        var rect = new Rectangle(1, 4, Width - 3, Height - 9);
        if (rect.Width <= 0 || rect.Height <= 0) return;

        bool lit = _menuOpen || _hover || _pressed;
        Color content = lit ? EditorColors.Accent : EditorColors.TextPrimary;
        if (lit)
        {
            int alpha = _menuOpen || _pressed ? 32 : 16;
            using var path = EditorPaint.RoundedRect(rect, 6);
            using var brush = new SolidBrush(Color.FromArgb(alpha, EditorColors.Accent));
            g.FillPath(brush, path);
        }

        var textRect = new Rectangle(rect.Left + 8, rect.Top, rect.Width - 26, rect.Height);
        TextRenderer.DrawText(
            g,
            Text,
            Font,
            textRect,
            content,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);

        int cx = rect.Right - 12;
        int cy = rect.Top + rect.Height / 2;
        using var pen = new Pen(content, 1.6f)
        {
            StartCap = LineCap.Round,
            EndCap = LineCap.Round,
            LineJoin = LineJoin.Round,
        };
        g.DrawLines(pen, new[]
        {
            new Point(cx - 4, cy - 1),
            new Point(cx, cy + 3),
            new Point(cx + 4, cy - 1),
        });
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        _hover = true;
        Invalidate();
        base.OnMouseEnter(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        _hover = false;
        _pressed = false;
        Invalidate();
        base.OnMouseLeave(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left)
        {
            _pressed = true;
            Invalidate();
        }
        base.OnMouseDown(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        _pressed = false;
        Invalidate();
        base.OnMouseUp(e);
    }
}

internal sealed class EditorZoomBarButton : Button
{
    private bool _hover;
    private bool _pressed;
    private string _iconId = "";

    public EditorZoomBarButton()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.UserPaint |
                 ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.ResizeRedraw |
                 ControlStyles.Selectable, true);
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        BackColor = Color.Transparent;
        Cursor = Cursors.Hand;
        EditorFonts.Bind(this, dpi => EditorFonts.Fixed("Segoe UI", 9f, FontStyle.Bold, dpi));
        TabStop = true;
    }

    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string IconId
    {
        get => _iconId;
        set
        {
            if (_iconId == value) return;
            _iconId = value;
            Invalidate();
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
        var parentBackColor = Parent?.BackColor ?? EditorColors.TitleBar;
        g.Clear(parentBackColor == Color.Transparent ? EditorColors.TitleBar : parentBackColor);

        var rect = new Rectangle(0, 0, Width - 1, Height - 1);
        if (rect.Width <= 0 || rect.Height <= 0) return;

        // Ghost-button styling that mirrors the top-bar command buttons: no chrome at rest,
        // a soft accent wash and underline when hovered, pressed or keyboard focused.
        bool showLabel = !string.IsNullOrEmpty(Text);
        bool highlighted = _hover || (Focused && ShowFocusCues);
        Color fill = Color.Transparent;
        Color contentColor = Enabled
            ? (showLabel ? EditorColors.Accent : EditorColors.TextPrimary)
            : Color.FromArgb(88, 105, 128);

        if (Enabled)
        {
            if (_pressed)
            {
                fill = Color.FromArgb(36, EditorColors.Accent);
                contentColor = EditorColors.Accent;
            }
            else if (highlighted)
            {
                fill = Color.FromArgb(20, EditorColors.Accent);
                contentColor = EditorColors.Accent;
            }
        }

        if (fill != Color.Transparent)
        {
            using var path = EditorPaint.RoundedRect(rect, 6);
            using var brush = new SolidBrush(fill);
            g.FillPath(brush, path);
        }

        if (Enabled && (highlighted || _pressed))
        {
            using var underlineBrush = new SolidBrush(EditorColors.Accent);
            g.FillRectangle(underlineBrush, rect.Left + 8, rect.Bottom - 1, Math.Max(0, rect.Width - 16), 2);
        }

        if (showLabel)
        {
            TextRenderer.DrawText(
                g,
                Text,
                Font,
                ClientRectangle,
                contentColor,
                TextFormatFlags.HorizontalCenter |
                TextFormatFlags.VerticalCenter |
                TextFormatFlags.SingleLine |
                TextFormatFlags.NoPrefix);
        }
        else
        {
            const int iconSize = 24;
            var iconRect = new RectangleF((rect.Width - iconSize) / 2f, (rect.Height - iconSize) / 2f, iconSize, iconSize);
            StreamlineIcons.DrawIcon(g, IconId, iconRect, contentColor, 0f, active: false);
        }
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        _hover = true;
        Invalidate();
        base.OnMouseEnter(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        _hover = false;
        _pressed = false;
        Invalidate();
        base.OnMouseLeave(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left)
        {
            _pressed = true;
            Invalidate();
        }
        base.OnMouseDown(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        _pressed = false;
        Invalidate();
        base.OnMouseUp(e);
    }

    protected override void OnEnabledChanged(EventArgs e)
    {
        base.OnEnabledChanged(e);
        Cursor = Enabled ? Cursors.Hand : Cursors.Default;
        Invalidate();
    }
}

internal sealed class EditorToggleSwitch : Control
{
    private bool _checked;
    private float _animPercent = 0f;
    private System.Windows.Forms.Timer? _animTimer;

    public event EventHandler? CheckedChanged;

    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool Checked
    {
        get => _checked;
        set
        {
            if (_checked == value) return;
            _checked = value;
            StartAnimation();
            CheckedChanged?.Invoke(this, EventArgs.Empty);
            Invalidate();
        }
    }

    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string LabelText { get; set; } = string.Empty;

    // Pill geometry, shared by layout (GetPreferredSize) and painting.
    private const int PillWidth = 36;
    private const int PillHeight = 19;
    private const int LabelPillGap = 8;
    private const TextFormatFlags LabelFlags =
        TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding;

    public EditorToggleSwitch()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.UserPaint |
                 ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.ResizeRedraw |
                 ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent;
        Cursor = Cursors.Hand;
        AutoSize = true;
    }

    private Font LabelFont => Font ?? EditorFonts.Chrome(9f, FontStyle.Bold, DeviceDpi);

    public override Size GetPreferredSize(Size proposedSize)
    {
        int labelWidth = TextRenderer.MeasureText(LabelText, LabelFont, new Size(int.MaxValue, PillHeight), LabelFlags).Width;
        return new Size(labelWidth + LabelPillGap + PillWidth + 2,
            EditorChromeMetrics.Pixels(EditorForm.StatusControlHeight, DeviceDpi));
    }

    private void StartAnimation()
    {
        _animTimer?.Stop();
        _animTimer = new System.Windows.Forms.Timer { Interval = 15 };
        _animTimer.Tick += (s, e) =>
        {
            float target = _checked ? 1f : 0f;
            if (Math.Abs(_animPercent - target) < 0.1f)
            {
                _animPercent = target;
                _animTimer?.Stop();
                _animTimer?.Dispose();
                _animTimer = null;
            }
            else
            {
                _animPercent += (_checked ? 0.15f : -0.15f);
                _animPercent = Math.Clamp(_animPercent, 0f, 1f);
            }
            Invalidate();
        };
        _animTimer.Start();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        e.Graphics.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

        // Label on the left, pill switch immediately after it (the control auto-sizes to fit both).
        var font = LabelFont;
        int labelWidth = TextRenderer.MeasureText(e.Graphics, LabelText, font, new Size(int.MaxValue, Height), LabelFlags).Width;
        TextRenderer.DrawText(e.Graphics, LabelText, font, new Rectangle(0, 0, labelWidth + 2, Height), EditorColors.TextPrimary, LabelFlags);

        const int swWidth = PillWidth;
        const int swHeight = PillHeight;
        int swX = labelWidth + LabelPillGap;
        int swY = (Height - swHeight) / 2;
        var swRect = new Rectangle(swX, swY, swWidth, swHeight);
        // Pill track: solid grey (off) -> accent (on), no outline.
        // Mirrors the global pill toggle used in the Settings window.
        using var path = EditorPaint.RoundedRect(swRect, swHeight / 2);

        var accent = EditorColors.Accent;
        var offTrack = Color.FromArgb(255, 94, 102, 114);
        using (var bgBrush = new SolidBrush(Lerp(offTrack, accent, _animPercent)))
        {
            e.Graphics.FillPath(bgBrush, path);
        }

        // Thumb: always white, sliding with margins like the config toggle.
        const int knobSize = swHeight - 6;
        const float knobMargin = 4f;
        float knobMinX = swX + knobMargin;
        float knobMaxX = swX + swWidth - knobSize - knobMargin;
        float knobX = knobMinX + _animPercent * (knobMaxX - knobMinX);
        float knobY = swY + (swHeight - knobSize) / 2f;

        var knobRect = new RectangleF(knobX, knobY, knobSize, knobSize);
        using (var knobBrush = new SolidBrush(Color.White))
        {
            e.Graphics.FillEllipse(knobBrush, knobRect);
        }

        // Dark check glyph on the thumb, fading in with the animation.
        if (_animPercent > 0.02f)
        {
            using var checkPen = new Pen(
                Color.FromArgb((int)(_animPercent * 255), 15, 20, 28),
                Math.Max(1.6f, knobSize * 0.15f))
            {
                StartCap = LineCap.Round,
                EndCap = LineCap.Round,
                LineJoin = LineJoin.Round,
            };
            float cx = knobRect.X, cy = knobRect.Y, s = knobRect.Width;
            e.Graphics.DrawLines(checkPen, new[]
            {
                new PointF(cx + s * 0.28f, cy + s * 0.54f),
                new PointF(cx + s * 0.45f, cy + s * 0.70f),
                new PointF(cx + s * 0.74f, cy + s * 0.32f),
            });
        }
    }

    protected override void OnClick(EventArgs e)
    {
        Checked = !Checked;
        base.OnClick(e);
    }

    private static Color Lerp(Color a, Color b, float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        return Color.FromArgb(
            (int)(a.A + t * (b.A - a.A)),
            (int)(a.R + t * (b.R - a.R)),
            (int)(a.G + t * (b.G - a.G)),
            (int)(a.B + t * (b.B - a.B)));
    }
}
