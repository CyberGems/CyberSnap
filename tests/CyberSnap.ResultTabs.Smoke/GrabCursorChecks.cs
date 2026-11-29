using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using CyberSnap.Capture;
using CyberSnap.Helpers;
using CyberSnap.Services;
using CyberSnap.UI;
using CyberSnap.UI.Controls;
using Forms = System.Windows.Forms;
using WpfImage = System.Windows.Controls.Image;

internal static partial class Program
{
    private static void CheckGrabCursors(SettingsService settings, string temp)
    {
        CheckEditorGrabCursors();
        CheckPreviewGrabCursors(temp);
        CheckTrimmerGrabCursors(temp);
        CheckPinAndWidgetGrabCursors(settings, temp);
    }

    private static void CheckEditorGrabCursors()
    {
        using var bmp = new Bitmap(400, 300);
        using var host = new Forms.Form
        {
            ShowInTaskbar = false,
            StartPosition = Forms.FormStartPosition.Manual,
            Location = new System.Drawing.Point(-4000, -4000),
            Size = new System.Drawing.Size(600, 420),
        };
        using var canvas = new AnnotationCanvas((Bitmap)bmp.Clone())
        {
            Dock = Forms.DockStyle.Fill,
        };
        host.Controls.Add(canvas);
        host.Show();
        try
        {
            Pump();

            int dpi = canvas.DeviceDpi;
            var expectedOpen = CursorFactory.GetGrabCursor(dpi);
            var expectedClosed = CursorFactory.GetGrabbingCursor(dpi);
            using var _ = CursorFactory.RenderGrabBitmap(closed: false, dpi, out var openSpot);

            canvas.ActiveTool = AnnotationCanvas.CanvasTool.Pan;
            Assert(ReferenceEquals(canvas.Cursor, expectedOpen) && !ReferenceEquals(canvas.Cursor, Forms.Cursors.SizeAll),
                "Editor Pan tool shows the DPI-aware open grab hand instead of SizeAll");
            Assert(canvas.Cursor.HotSpot == openSpot,
                "Editor Pan cursor honors its rendered Win32 palm hotspot");

            var onMouseDown = typeof(AnnotationCanvas).GetMethod("OnMouseDown", BindingFlags.Instance | BindingFlags.NonPublic)!;
            var onMouseUp = typeof(AnnotationCanvas).GetMethod("OnMouseUp", BindingFlags.Instance | BindingFlags.NonPublic)!;

            onMouseDown.Invoke(canvas, [new Forms.MouseEventArgs(Forms.MouseButtons.Left, 1, 120, 120, 0)]);
            Assert(GetField<bool>(canvas, "_isPanning")
                && ReferenceEquals(canvas.Cursor, expectedClosed)
                && !ReferenceEquals(canvas.Cursor, expectedOpen),
                "Editor Pan switches to the closed fist cursor while left-dragging");

            onMouseUp.Invoke(canvas, [new Forms.MouseEventArgs(Forms.MouseButtons.Left, 1, 140, 130, 0)]);
            Assert(!GetField<bool>(canvas, "_isPanning") && ReferenceEquals(canvas.Cursor, expectedOpen),
                "Editor Pan restores the open hand cursor on mouse release");

            canvas.ActiveTool = AnnotationCanvas.CanvasTool.Move;
            Assert(ReferenceEquals(canvas.Cursor, Forms.Cursors.Default),
                "Editor Move tool uses the default pointer cursor over empty canvas");

            onMouseDown.Invoke(canvas, [new Forms.MouseEventArgs(Forms.MouseButtons.Middle, 1, 120, 120, 0)]);
            Assert(GetField<bool>(canvas, "_isPanning") && ReferenceEquals(canvas.Cursor, expectedClosed),
                "Middle-mouse pan in Editor switches to the closed fist cursor");

            onMouseUp.Invoke(canvas, [new Forms.MouseEventArgs(Forms.MouseButtons.Middle, 1, 140, 130, 0)]);
            Assert(!GetField<bool>(canvas, "_isPanning") && ReferenceEquals(canvas.Cursor, Forms.Cursors.Default),
                "Releasing middle-mouse pan restores the Move tool cursor");
        }
        finally
        {
            host.Close();
            Pump();
        }
    }

    private static void CheckPreviewGrabCursors(string temp)
    {
        using var previewSettings = new SettingsService(Path.Combine(temp, "grab-preview-settings.json"));
        previewSettings.Settings.InterfaceLanguage = "en";
        previewSettings.Settings.DisableAnimations = true;
        previewSettings.Settings.CapturePreviewTimeoutSeconds = 0;
        previewSettings.Settings.SaveToFile = false;
        previewSettings.Save();
        previewSettings.FlushPendingWrites();

        using var source = new Bitmap(600, 400);
        var preview = new CapturePreviewDialog((Bitmap)source.Clone(), previewSettings, clipboardAlreadyCopied: true)
        {
            ShowActivated = false,
        };
        ScrollViewer? viewport = null;
        MethodInfo? mouseDown = null;
        MethodInfo? mouseUp = null;
        try
        {
            preview.Show();
            Pump();

            viewport = Element<ScrollViewer>(preview, "ZoomViewport");
            mouseDown = typeof(CapturePreviewDialog).GetMethod("ZoomViewport_MouseLeftButtonDown", BindingFlags.Instance | BindingFlags.NonPublic)!;
            mouseUp = typeof(CapturePreviewDialog).GetMethod("ZoomViewport_MouseLeftButtonUp", BindingFlags.Instance | BindingFlags.NonPublic)!;

            Call(preview, "ZoomToFitWindow");
            Pump();
            Assert(ReferenceEquals(viewport.Cursor, Cursors.Arrow),
                "Capture Preview shows Arrow when fitted to window");

            Call(preview, "SetZoom", 4.0);
            Pump();
            viewport.UpdateLayout();
            Call(preview, "UpdateZoomCursor");

            var expectedOpen = CursorFactory.GetWpfGrabCursor(preview);
            var expectedClosed = CursorFactory.GetWpfGrabbingCursor(preview);
            Assert((viewport.ScrollableWidth > 1 || viewport.ScrollableHeight > 1)
                && ReferenceEquals(viewport.Cursor, expectedOpen)
                && !ReferenceEquals(viewport.Cursor, Cursors.SizeAll),
                "Zoomed Capture Preview shows the WPF open grab hand instead of SizeAll");

            mouseDown.Invoke(preview, [viewport, new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left)
            {
                RoutedEvent = UIElement.MouseLeftButtonDownEvent,
                Source = viewport,
            }]);
            Assert(GetField<bool>(preview, "_isPanning") && ReferenceEquals(viewport.Cursor, expectedClosed),
                "Dragging zoomed Capture Preview switches to the WPF closed fist cursor");

            mouseUp.Invoke(preview, [viewport, new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left)
            {
                RoutedEvent = UIElement.MouseLeftButtonUpEvent,
                Source = viewport,
            }]);
            Assert(!GetField<bool>(preview, "_isPanning") && ReferenceEquals(viewport.Cursor, expectedOpen),
                "Releasing Capture Preview pan restores the WPF open hand cursor");
        }
        finally
        {
            if (viewport is not null && mouseUp is not null && GetField<bool>(preview, "_isPanning"))
            {
                mouseUp.Invoke(preview, [viewport, new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left)
                {
                    RoutedEvent = UIElement.MouseLeftButtonUpEvent,
                    Source = viewport,
                }]);
            }
            if (viewport?.IsMouseCaptured == true)
                viewport.ReleaseMouseCapture();
            preview.Close();
            Pump();
        }
    }

    private static void CheckTrimmerGrabCursors(string temp)
    {
        using var trimmerSettings = new SettingsService(Path.Combine(temp, "grab-trimmer-settings.json"));
        trimmerSettings.Settings.InterfaceLanguage = "en";
        trimmerSettings.Settings.DisableAnimations = true;
        trimmerSettings.Save();
        trimmerSettings.FlushPendingWrites();

        string gifPath = Path.Combine(temp, "grab-trimmer.gif");
        using var poster = new Bitmap(600, 400);
        poster.Save(gifPath, ImageFormat.Gif);

        var trimmer = new VideoTrimmerWindow(gifPath, trimmerSettings, posterFrame: (Bitmap)poster.Clone(), ephemeral: true)
        {
            ShowActivated = false,
        };
        ScrollViewer? viewport = null;
        MethodInfo? mouseUp = null;
        try
        {
            trimmer.Show();
            AwaitCondition(() => Element<WpfImage>(trimmer, "GifPreviewImage").Source is BitmapSource,
                "VideoTrimmerWindow poster did not appear", timeoutMs: 10000);

            viewport = Element<ScrollViewer>(trimmer, "ZoomViewport");
            var mouseDown = typeof(VideoTrimmerWindow).GetMethod("ZoomViewport_MouseLeftButtonDown", BindingFlags.Instance | BindingFlags.NonPublic)!;
            mouseUp = typeof(VideoTrimmerWindow).GetMethod("ZoomViewport_MouseLeftButtonUp", BindingFlags.Instance | BindingFlags.NonPublic)!;

            Call(trimmer, "ZoomToFitWindow");
            Pump();
            Assert(ReferenceEquals(viewport.Cursor, Cursors.Arrow),
                "VideoTrimmerWindow shows Arrow when fitted to window");

            Call(trimmer, "ZoomToFixedPos", new System.Windows.Point(50, 50), 4.0);
            Pump();
            viewport.UpdateLayout();
            Call(trimmer, "UpdateZoomCursor");

            var expectedOpen = CursorFactory.GetWpfGrabCursor(trimmer);
            var expectedClosed = CursorFactory.GetWpfGrabbingCursor(trimmer);
            Assert((viewport.ScrollableWidth > 1 || viewport.ScrollableHeight > 1)
                && ReferenceEquals(viewport.Cursor, expectedOpen)
                && !ReferenceEquals(viewport.Cursor, Cursors.SizeAll),
                "Zoomed VideoTrimmerWindow shows the WPF open grab hand instead of SizeAll");

            mouseDown.Invoke(trimmer, [viewport, new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left)
            {
                RoutedEvent = UIElement.MouseLeftButtonDownEvent,
                Source = viewport,
            }]);
            Assert(GetField<bool>(trimmer, "_isPanning") && ReferenceEquals(viewport.Cursor, expectedClosed),
                "Dragging zoomed VideoTrimmerWindow switches to the WPF closed fist cursor");

            mouseUp.Invoke(trimmer, [viewport, new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left)
            {
                RoutedEvent = UIElement.MouseLeftButtonUpEvent,
                Source = viewport,
            }]);
            Assert(!GetField<bool>(trimmer, "_isPanning") && ReferenceEquals(viewport.Cursor, expectedOpen),
                "Releasing VideoTrimmerWindow pan restores the WPF open hand cursor");
        }
        finally
        {
            if (viewport is not null && mouseUp is not null && GetField<bool>(trimmer, "_isPanning"))
            {
                mouseUp.Invoke(trimmer, [viewport, new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left)
                {
                    RoutedEvent = UIElement.MouseLeftButtonUpEvent,
                    Source = viewport,
                }]);
            }
            if (viewport?.IsMouseCaptured == true)
                viewport.ReleaseMouseCapture();
            trimmer.Close();
            Pump();
        }
    }

    private static void CheckPinAndWidgetGrabCursors(SettingsService settings, string temp)
    {
        using var pinBmp = new Bitmap(200, 160);
        using (var pin = new PinImageForm((Bitmap)pinBmp.Clone(), new System.Drawing.Point(200, 200), settings.Settings))
        {
            pin.CreateControl();
            var expectedOpen = CursorFactory.GetGrabCursor(pin.DeviceDpi);
            var expectedClosed = CursorFactory.GetGrabbingCursor(pin.DeviceDpi);
            Assert(ReferenceEquals(pin.Cursor, expectedOpen),
                "PinImageForm defaults to the DPI-aware open grab hand cursor");

            var onMouseDown = typeof(PinImageForm).GetMethod("OnMouseDown", BindingFlags.Instance | BindingFlags.NonPublic)!;
            var onMouseUp = typeof(PinImageForm).GetMethod("OnMouseUp", BindingFlags.Instance | BindingFlags.NonPublic)!;

            onMouseDown.Invoke(pin, [new Forms.MouseEventArgs(Forms.MouseButtons.Left, 1, 100, 100, 0)]);
            Assert(ReferenceEquals(pin.Cursor, expectedClosed),
                "Dragging PinImageForm switches to the closed fist cursor");

            onMouseUp.Invoke(pin, [new Forms.MouseEventArgs(Forms.MouseButtons.Left, 1, 100, 100, 0)]);
            Assert(ReferenceEquals(pin.Cursor, expectedOpen),
                "Releasing PinImageForm restores the open hand cursor");
        }

        using var widgetSettings = new SettingsService(Path.Combine(temp, "grab-widget-settings.json"));
        widgetSettings.Settings.InterfaceLanguage = "en";
        widgetSettings.Settings.DisableAnimations = true;
        widgetSettings.Save();
        widgetSettings.FlushPendingWrites();

        var widget = new CaptureWidgetWindow(widgetSettings)
        {
            IsHitTestVisible = false,
            ShowActivated = false,
        };
        try
        {
            widget.Show();
            Pump();
            var expectedWidgetOpen = CursorFactory.GetWpfGrabCursor(widget);
            Assert(ReferenceEquals(Element<Border>(widget, "TopDragStrip").Cursor, expectedWidgetOpen)
                && ReferenceEquals(Element<Border>(widget, "BottomDragStrip").Cursor, expectedWidgetOpen),
                "CaptureWidgetWindow drag strips use the WPF open grab hand cursor");
        }
        finally
        {
            widget.Close();
            Pump();
        }
    }
}
