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

        var fileName = _activeDocument is not null
            ? _activeDocument.TabTitle
            : LocalizationService.Translate("Untitled");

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
            app.ShowShortcuts(anchorHandle: Handle);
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

}
