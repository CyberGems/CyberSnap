using System.Windows;
using System.Runtime.InteropServices;
using System.Diagnostics;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using CyberSnap.Helpers;
using CyberSnap.Models;
using CyberSnap.Services;
using CyberSnap.UI;
using Forms = System.Windows.Forms;

internal static partial class Program
{
    [DllImport("dwmapi.dll", EntryPoint = "DwmGetWindowAttribute")]
    private static extern int ReadWidgetCloak(IntPtr hwnd, int attribute, out int value, int size);

    private static void CheckWidgetCursorFollowing(SettingsService settings, string? renders)
    {
        var original = WidgetPreferences.FromSettings(settings.Settings);
        var screens = WidgetScreens();
        settings.Settings.WidgetMonitorIndex = WidgetPreferences.FollowCursor;
        settings.Settings.WidgetDockEdge = CaptureDockSide.Top;
        settings.Settings.WidgetDockPositionOffset = 0.5;
        settings.Save();
        var widget = new CaptureWidgetWindow(settings) { IsHitTestVisible = false };
        try
        {
            Assert(((Forms.Screen)Call(widget, "ResolvePlacementScreen", (object)screens)!).DeviceName == Forms.Screen.FromPoint(Forms.Control.MousePosition).DeviceName,
                "cursor-follow mode initially selects the cursor's monitor");
            widget.Show();
            AwaitCondition(() => widget.IsLoaded && widget.IsVisible,
                "Widget did not finish opening for cursor following", 3000);
            GetField<DispatcherTimer>(widget, "_activeMonitorTimer").Stop();
            widget.CollapseImmediately();
            CheckPausedCursorCrossings(widget, screens);
            if (Environment.GetEnvironmentVariable("CYBERSNAP_CHECK_PEEK_FRAMES") == "1")
            {
                // Keep the test peek away from the user's live widget.
                settings.Settings.WidgetDockPositionOffset = 0.12;
                try { CheckComposedPeekCrossing(widget, screens); }
                finally { settings.Settings.WidgetDockPositionOffset = 0.5; }
            }
            foreach (var target in screens.Reverse())
            {
                var cursor = new System.Drawing.Point(target.Bounds.X + target.Bounds.Width / 2, target.Bounds.Y + target.Bounds.Height / 2);
                IntPtr foreground = GetForegroundWindow();
                Call(widget, "FollowCursorOnMonitor", cursor); Pump();
                Assert(Here() == target.DeviceName && GetForegroundWindow() == foreground,
                    "cursor movement follows the requested physical monitor without a click or focus change");
                Assert(settings.Settings.WidgetMonitorIndex == WidgetPreferences.FollowCursor,
                    "following the cursor retains the automatic preference");
                foreach (string flag in new[] { "_mouseInWindow", "_isExpanded", "_contextMenuOpen", "_isDragArmed", "_isDragging", "_suppressHoverExpand", "_awaitingSessionRestore", "_sessionRestoreInProgress" })
                {
                    var elsewhere = screens.FirstOrDefault(s => s.DeviceName != Here()) ?? target;
                    string before = Here();
                    SetField(widget, flag, true);
                    try { Call(widget, "FollowCursorOnMonitor", new System.Drawing.Point(elsewhere.Bounds.X + 20, elsewhere.Bounds.Y + 20)); Pump(); }
                    finally { SetField(widget, flag, false); }
                    Assert(Here() == before, "cursor following pauses while the widget is in use: " + flag);
                }
            }
            var realCursor = Forms.Control.MousePosition;
            string cursorMonitor = Forms.Screen.FromPoint(realCursor).DeviceName;
            var other = screens.FirstOrDefault(s => s.DeviceName != cursorMonitor) ?? screens[0];
            Call(widget, "PositionWindowOnScreen", other); Pump();
            Call(widget, "FollowActiveMonitorTick", null!, EventArgs.Empty); Pump();
            Assert(Here() == cursorMonitor && Field(widget, "_monitorPointerHook") is IntPtr hook && hook == IntPtr.Zero,
                "the existing timer follows the real cursor without installing the click observer");
            settings.Settings.WidgetMonitorIndex = 0;
            Call(widget, "PositionWindowOnScreen", screens[0]); Pump();
            Call(widget, "FollowCursorOnMonitor", new System.Drawing.Point(screens[^1].Bounds.X + 20, screens[^1].Bounds.Y + 20)); Pump();
            Assert(Here() == screens[0].DeviceName, "a fixed monitor takes precedence over cursor following");
            settings.Settings.WidgetMonitorIndex = WidgetPreferences.FollowActiveMonitor;
            Call(widget, "FollowCursorOnMonitor", new System.Drawing.Point(screens[^1].Bounds.X + 20, screens[^1].Bounds.Y + 20)); Pump();
            Assert(Here() == screens[0].DeviceName, "following the active monitor does not start following cursor motion");
            Assert(WidgetStatic<int>("ResolveMonitorIndexAfterDisplayChange", -2, null!, new[] { "A" }) == -2
                && WidgetStatic<int>("ResolveMonitorIndexAfterDisplayChange", -2, null!, new[] { "B", "A" }) == -2,
                "cursor following survives display disconnection and reordering");
            widget.Hide();
            settings.Settings.WidgetMonitorIndex = WidgetPreferences.FollowCursor;
            Call(widget, "FollowCursorOnMonitor", new System.Drawing.Point(screens[^1].Bounds.X + 20, screens[^1].Bounds.Y + 20));
            Assert(Here() == screens[0].DeviceName, "a hidden widget does not move to follow the cursor");

            widget.Show();
            AwaitCondition(() => widget.IsLoaded && widget.IsVisible,
                "Widget did not finish reopening for hit testing", 3000);
            GetField<DispatcherTimer>(widget, "_activeMonitorTimer").Stop();
            widget.IsHitTestVisible = true;
            settings.Settings.WidgetShowCaptureModes = false;
            widget.RefreshLayout();
            Call(widget, "ExpandWidget");
            AwaitCondition(() => !widget.HasAnimatedProperties, "Widget expansion did not settle for hit testing");
            Pump();
            var button = Element<Button>(widget, "CaptureButton");
            button.ApplyTemplate();
            var tile = (Border)button.Template.FindName("CaptureTile", button);
            var ring = (FrameworkElement)button.Template.FindName("OuterRing", button);
            widget.UpdateLayout();
            button.UpdateLayout();
            AwaitCondition(() => button.IsLoaded && button.ActualWidth >= 160 && button.ActualHeight > 0
                && ring.ActualWidth > 0 && ring.ActualHeight > 0,
                "the widget capture tile did not finish laying out", 3000);
            var ringBounds = ring.TransformToAncestor(button).TransformBounds(new Rect(ring.RenderSize));
            Assert(button.ActualWidth >= 160 && ringBounds.Top >= 24 && button.ActualHeight - ringBounds.Bottom >= 24,
                "the capture tile leaves generous clickable space above and below the capture mark");
            foreach (double x in new[] { 6.0, button.ActualWidth - 6 })
            {
                var hit = widget.InputHitTest(button.TranslatePoint(new Point(x, button.ActualHeight / 2), widget)) as DependencyObject;
                while (hit is not null && hit is not Button) hit = VisualTreeHelper.GetParent(hit);
                Assert(ReferenceEquals(hit, button), "the widened capture area hits the capture button outside the ring");
            }
            foreach (double y in new[] { 6.0, button.ActualHeight - 6 })
            {
                var hit = widget.InputHitTest(button.TranslatePoint(new Point(button.ActualWidth / 2, y), widget)) as DependencyObject;
                while (hit is not null && hit is not Button) hit = VisualTreeHelper.GetParent(hit);
                Assert(ReferenceEquals(hit, button), "the added space above and below the icon activates the capture button");
            }
            foreach (var theme in new[] { AppThemeMode.Dark, AppThemeMode.Light, AppThemeMode.Grayscale })
            {
                Theme.SetMode(theme); Call(widget, "ApplyTheme"); Call(widget, "LoadIcons");
                button.Focus(); Pump();
                MovePickerPointer(button, new Point(6, button.ActualHeight / 2));
                widget.UpdateLayout();
                Assert(button.IsMouseOver && tile.Background is SolidColorBrush brush && brush.Color == Theme.BgCard,
                    "the whole capture tile uses the tray-style hover surface in " + theme);
                Render(widget, renders, "widget-capture-tile-" + theme + ".png");
            }
            CheckCapturePanelHover(widget, button);
            settings.Settings.WidgetShowCaptureModes = true;
            widget.RefreshLayout();
            CheckWidgetToolTipHandoff(widget);
        }
        finally
        {
            widget.Close(); Pump();
            original.ApplyTo(settings.Settings); settings.Save();
            Theme.SetMode(AppThemeMode.Dark);
        }
        string Here() => Forms.Screen.FromHandle(new WindowInteropHelper(widget).Handle).DeviceName;
    }

    private static void CheckCapturePanelHover(CaptureWidgetWindow widget, Button area)
    {
        var tray = new TrayContextMenuWindow(null!, Forms.Cursor.Position);
        var motion = typeof(CaptureWidgetWindow).Assembly.GetType("CyberSnap.UI.Motion")!
            .GetProperty("Disabled", BindingFlags.Static | BindingFlags.NonPublic)!;
        bool originalDisabled = (bool)motion.GetValue(null)!;
        try
        {
            Assert(ReferenceEquals(Element<Button>(widget, "VideoToolButton").Template, Element<Button>(tray, "VideoRecordBtn").Template)
                && ReferenceEquals(Element<Button>(widget, "WidgetMoreButton").Template, Element<Button>(tray, "PanelMenuBtn").Template),
                "the widget and tray share their action and header hover templates");
            var widgetMark = (ScaleTransform)area.Template.FindName("CaptureMarkScale", area);
            var trayMark = Element<ScaleTransform>(tray, "AreaMarkHoverScale");
            var mouse = new System.Windows.Input.MouseEventArgs(System.Windows.Input.Mouse.PrimaryDevice, Environment.TickCount);
            foreach (bool disabled in new[] { false, true })
            {
                motion.SetValue(null, disabled);
                Call(widget, "AnimateCaptureButton", true);
                Call(tray, "AreaCapture_MouseEnter", tray, mouse);
                AwaitCondition(() => IsScaled(1.04), "the two Area marks did not reach their shared 4% hover scale", 3000);
                Call(widget, "AnimateCaptureButton", false);
                Call(tray, "AreaCapture_MouseLeave", tray, mouse);
                AwaitCondition(() => IsScaled(1), "the two Area marks did not return to their idle scale", 3000);
            }
            Console.WriteLine("PASS: both Area marks share a 4% hover grow and return, with animations on and off.");

            bool IsScaled(double expected) => Math.Abs(widgetMark.ScaleX - expected) < 0.001
                && Math.Abs(widgetMark.ScaleY - expected) < 0.001 && Math.Abs(trayMark.ScaleX - expected) < 0.001
                && Math.Abs(trayMark.ScaleY - expected) < 0.001;
        }
        finally
        {
            motion.SetValue(null, originalDisabled);
            tray.Close();
        }
    }

    private static void CheckWidgetToolTipHandoff(CaptureWidgetWindow widget)
    {
        var area = Element<Button>(widget, "CaptureButton");
        var window = Element<Button>(widget, "WindowModeButton");
        var gallery = Element<Button>(widget, "GalleryShortcutButton");
        var areaTip = (ToolTip)area.ToolTip;
        var windowTip = (ToolTip)window.ToolTip;

        // Gallery has no help of its own, so hopping from it to Area is the case where the next
        // tooltip used to be lost inside WPF's safe area, and the hop waits for the framework's
        // initial delay. Both make a fixture that moves the shared desktop's cursor and waits a
        // fixed time depend on machine load, so the hover is reported the way WPF reports it for a
        // real pointer (the widget's own Enter/Leave handlers) and the handoff timestamp is seeded
        // instead of racing the window. The physical cursor is left alone on CI runners.
        Call(widget, "DismissWidgetToolTip");
        Pump();
        Enter(gallery);
        SetField(widget, "_lastToolTipHideTick", Environment.TickCount64);
        Enter(area);
        Assert(areaTip.IsOpen, "Area shows its hover tooltip as soon as the pointer enters it from a neighbor");

        Leave(area);
        Enter(window);
        Assert(!areaTip.IsOpen, "moving directly to Window dismisses Area's tooltip");
        Assert(windowTip.IsOpen, "Window shows its own hover help on the same handoff");

        // Clearing the timestamp proves the real close path records it again below.
        SetField(widget, "_lastToolTipHideTick", 0L);
        Leave(window);
        Enter(gallery);
        Assert(!windowTip.IsOpen && gallery.ToolTip is null,
            "the previous tooltip also closes when hovering a labeled button without help");
        Assert(GetField<long>(widget, "_lastToolTipHideTick") > 0,
            "closing a tooltip records when it hid so the next hover can take the handoff");
        Pump();

        static void Enter(Button button) => button.RaiseEvent(new System.Windows.Input.MouseEventArgs(
            System.Windows.Input.Mouse.PrimaryDevice, Environment.TickCount) { RoutedEvent = System.Windows.Input.Mouse.MouseEnterEvent });
        static void Leave(Button button) => button.RaiseEvent(new System.Windows.Input.MouseEventArgs(
            System.Windows.Input.Mouse.PrimaryDevice, Environment.TickCount) { RoutedEvent = System.Windows.Input.Mouse.MouseLeaveEvent });
    }

    private static void CheckPausedCursorCrossings(CaptureWidgetWindow widget, Forms.Screen[] screens)
    {
        if (screens.Length < 2) return;

        IntPtr hwnd = new WindowInteropHelper(widget).Handle;
        Call(widget, "PositionWindowOnScreen", screens[0]);
        WaitForWidgetAnimation(() => !IsCloaked());

        foreach (var target in new[] { screens[1], screens[0], screens[1], screens[0] })
        {
            // Let the existing layered frame settle before asking the widget to move.
            long pausedUntil = Environment.TickCount64 + 250;
            WaitForWidgetAnimation(() => Environment.TickCount64 >= pausedUntil);

            uint previousDpi = GetDpiForWindow(hwnd);
            var cursor = new System.Drawing.Point(target.Bounds.X + target.Bounds.Width / 2,
                target.Bounds.Y + target.Bounds.Height / 2);
            Call(widget, "FollowCursorOnMonitor", cursor);
            uint targetDpi = GetDpiForWindow(hwnd);
            Assert(Forms.Screen.FromHandle(hwnd).DeviceName == target.DeviceName,
                "a paused cursor crossing reaches the other monitor", false);
            if (previousDpi != targetDpi)
                Assert(IsCloaked(), "the old peek surface is hidden during the DPI change", false);

            WaitForWidgetAnimation(() => !IsCloaked());
            double visualDpi = VisualTreeHelper.GetDpi(widget).PixelsPerInchX;
            Assert(widget.IsVisible && widget.Opacity == 1 && Math.Abs(visualDpi - targetDpi) < 0.01,
                $"the peek is revealed at the destination DPI (visual={visualDpi}, native={targetDpi})", false);
        }

        bool IsCloaked()
        {
            Marshal.ThrowExceptionForHR(ReadWidgetCloak(hwnd, 14 /* DWMWA_CLOAKED */, out int value, sizeof(int)));
            return value != 0;
        }
    }

    private static void CheckComposedPeekCrossing(CaptureWidgetWindow widget, Forms.Screen[] screens)
    {
        Assert(screens.Length >= 2, "the desktop crossing check has two monitors");
        var hwnd = new WindowInteropHelper(widget).Handle;
        var monitors = screens.Take(2).Select(screen =>
        {
            Call(widget, "PositionWindowOnScreen", screen);
            WaitForWidgetAnimation(() => !GetField<bool>(widget, "_peekMoveCloaked"));
            return (Screen: screen, Dpi: GetDpiForWindow(hwnd));
        }).OrderBy(item => item.Dpi).ToArray();
        var source = monitors[0].Screen;
        var target = monitors[1].Screen;
        Assert(monitors[0].Dpi != monitors[1].Dpi, "the desktop crossing check uses different display scales");
        Call(widget, "PositionWindowOnScreen", target);

        var area = new System.Drawing.Rectangle(target.WorkingArea.Left, target.WorkingArea.Top, target.WorkingArea.Width / 2, 36);
        using var backdrop = new Forms.Form
        {
            FormBorderStyle = Forms.FormBorderStyle.None,
            ShowInTaskbar = false,
            StartPosition = Forms.FormStartPosition.Manual,
            TopMost = true,
            Bounds = area,
            BackColor = System.Drawing.Color.Magenta
        };
        backdrop.Show();
        widget.AssertWidgetTopmost();
        var captureRegion = typeof(CyberSnap.App).Assembly.GetType("CyberSnap.Capture.DxgiScreenCapture")!
            .GetMethod("CaptureRegion", BindingFlags.Static | BindingFlags.Public)!;
        Settle();
        using var normal = CaptureReference();
        Call(widget, "PositionWindowOnScreen", source);
        Settle();
        using var blank = CaptureReference();
        Assert(!SamePixels(normal, blank), "the reference frames distinguish the peek from the background");
        Assert(IsBackdrop(normal.GetPixel(0, area.Height - 1)) && IsBackdrop(blank.GetPixel(0, area.Height - 1)),
            "both reference frames contain the composed backdrop");
        Console.WriteLine($"Peek references: background {Describe(blank)}, settled {Describe(normal)}.");

        int bad = 0, seen = 0;
        for (int crossing = 0; crossing < 8; crossing++)
        {
            using var sampling = new ManualResetEventSlim();
            var frames = Task.Run(() =>
            {
                var elapsed = Stopwatch.StartNew();
                sampling.Set();
                while (elapsed.ElapsedMilliseconds < 350)
                {
                    try
                    {
                        using var frame = ReadFrame();
                        if (SamePixels(frame, normal)) seen++;
                        else if (!SamePixels(frame, blank))
                        {
                            if (bad < 12) Console.WriteLine($"Peek intermediate after {elapsed.ElapsedMilliseconds} ms: {Describe(frame)}.");
                            bad++;
                        }
                    }
                    catch (TargetInvocationException ex) when (ex.InnerException?.GetType().Name == "DxgiFrameTimeoutException")
                    {
                        // Static desktop: no new frame to inspect.
                    }
                }
            });
            WaitForWidgetAnimation(() => sampling.IsSet);
            Call(widget, "FollowCursorOnMonitor", new System.Drawing.Point(target.Bounds.Left + 100, target.Bounds.Top + 100));
            WaitForWidgetAnimation(() => frames.IsCompleted);
            frames.GetAwaiter().GetResult();
            Call(widget, "PositionWindowOnScreen", source);
            Settle();
        }
        Console.WriteLine($"Peek desktop frames at {monitors[1].Dpi} DPI: {seen} settled, {bad} intermediate.");
        Assert(seen > 0 && bad == 0, "the higher-DPI monitor presents only the settled peek or the background");

        System.Drawing.Bitmap ReadFrame() => (System.Drawing.Bitmap)captureRegion.Invoke(null, [area, 0L])!;
        System.Drawing.Bitmap CaptureReference() =>
            CyberSnap.Capture.ScreenCapture.CaptureRegion(area, frameNotBefore: Stopwatch.GetTimestamp());

        static bool IsBackdrop(System.Drawing.Color pixel) => pixel.R > 248 && pixel.B > 248 && pixel.G < 8;

        static bool SamePixels(System.Drawing.Bitmap a, System.Drawing.Bitmap b)
        {
            for (int y = 0; y < a.Height; y += 2)
            for (int x = 0; x < a.Width; x += 3)
            {
                var p = a.GetPixel(x, y);
                var q = b.GetPixel(x, y);
                if (Math.Abs(p.R - q.R) + Math.Abs(p.G - q.G) + Math.Abs(p.B - q.B) > 12) return false;
            }
            return true;
        }

        static string Describe(System.Drawing.Bitmap frame)
        {
            int left = frame.Width, right = -1, top = frame.Height, bottom = -1, pixels = 0;
            for (int y = 0; y < frame.Height; y++)
            for (int x = 0; x < frame.Width; x++)
            {
                var p = frame.GetPixel(x, y);
                if (IsBackdrop(p)) continue;
                left = Math.Min(left, x);
                right = Math.Max(right, x);
                top = Math.Min(top, y);
                bottom = Math.Max(bottom, y);
                pixels++;
            }
            return $"{left},{top} to {right},{bottom} ({pixels} non-background pixels)";
        }

        void Settle()
        {
            long end = Environment.TickCount64 + 300;
            WaitForWidgetAnimation(() => Environment.TickCount64 >= end
                && !GetField<bool>(widget, "_peekMoveCloaked"));
        }
    }
}
