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

}
