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
    private DoubleBufferedPanel _zoomIcon = null!;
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
        UiChrome.ToDrawingColor(Theme.AnnotationCyan),
        UiChrome.ToDrawingColor(Theme.AnnotationBlue),
        UiChrome.ToDrawingColor(Theme.AnnotationPurple),
        UiChrome.ToDrawingColor(Theme.AnnotationRose),
        UiChrome.ToDrawingColor(Theme.AnnotationOrange),
        UiChrome.ToDrawingColor(Theme.AnnotationYellow),
        UiChrome.ToDrawingColor(Theme.AnnotationGreen),
        UiChrome.ToDrawingColor(Theme.AnnotationWhite),
        UiChrome.ToDrawingColor(Theme.AnnotationPink),
        UiChrome.ToDrawingColor(Theme.AnnotationSlate),
        UiChrome.ToDrawingColor(Theme.AnnotationBlack),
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
        MinimumSize = new Size(Math.Min(MinimumEditorWidth, work.Width), Math.Min(MinimumEditorHeight, work.Height));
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
            Width = 206,
            Height = StatusControlHeight,
            BackColor = EditorColors.TitleBar,
            ColumnCount = 4,
            RowCount = 1,
            Margin = new Padding(0),
        };
        zoomHost.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 24));
        zoomHost.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        zoomHost.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 54));
        zoomHost.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 34));
        zoomHost.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

        _zoomIcon = new DoubleBufferedPanel
        {
            Dock = DockStyle.Fill,
            BackColor = Color.Transparent,
            Margin = new Padding(0),
        };
        _zoomIcon.Paint += (s, e) =>
        {
            int size = EditorChromeMetrics.Pixels(16, DeviceDpi);
            var rect = new RectangleF((_zoomIcon.Width - size) / 2f, (_zoomIcon.Height - size) / 2f, size, size);
            StreamlineIcons.DrawIcon(e.Graphics, "magnifier", rect, EditorColors.TextSecondary, 0f, false);
        };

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

        zoomHost.Controls.Add(_zoomIcon, 0, 0);
        zoomHost.Controls.Add(_zoomSlider, 1, 0);
        zoomHost.Controls.Add(_zoomResetButton, 2, 0);
        zoomHost.Controls.Add(_zoomViewBtn, 3, 0);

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

        Color neutralColor = EditorColors.Separator;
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
            using var pen = new Pen(EditorColors.Separator);
            e.Graphics.DrawLine(pen, 8, 4, 8, separator.Height - 4);
        };
        return separator;
    }

    private void UpdateToolButtonState()
    {
        foreach (var kv in _toolButtons)
            kv.Value.Checked = kv.Key == _canvas.ActiveTool;

        // Enabled state only: keep icon/text white like the rest of the command bar.
        // (Primary would tint them accent-colored and is reserved for hover/pressed feedback.)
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

}
