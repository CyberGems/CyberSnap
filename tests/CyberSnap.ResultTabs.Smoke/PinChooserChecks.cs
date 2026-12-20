using System.Collections;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using CyberSnap.Capture;
using CyberSnap.Models;
using CyberSnap.Services;
using CyberSnap.UI;
using Forms = System.Windows.Forms;

internal static partial class Program
{
    [DllImport("user32.dll")]
    private static extern int GetWindowRgn(IntPtr hwnd, IntPtr region);

    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateRectRgn(int left, int top, int right, int bottom);

    [DllImport("gdi32.dll")]
    private static extern int GetRgnBox(IntPtr region, out TrayRect rectangle);

    [DllImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeleteObject(IntPtr value);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetWindowDisplayAffinity(IntPtr hwnd, out uint affinity);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowDisplayAffinity(IntPtr hwnd, uint affinity);

    private static void CheckPinChooserPresentation(string? renders)
    {
        CheckPinChooserClipboard(renders);
        double originalScale = UiScale.Current;
        string originalLanguage = LocalizationService.CurrentLanguageSetting;
        var helper = typeof(PinSourceWindow).Assembly.GetType("CyberSnap.UI.PopupWindowHelper")!;
        var hoverKey = (DependencyPropertyKey)typeof(UIElement).GetField("IsMouseOverPropertyKey", BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null)!;
        try
        {
            foreach (var screen in Forms.Screen.AllScreens)
            {
                var monitor = MonitorFromPoint(new System.Drawing.Point(screen.Bounds.X + screen.Bounds.Width / 2,
                    screen.Bounds.Y + screen.Bounds.Height / 2), 2);
                var info = new TrayMonitorInfo { Size = Marshal.SizeOf<TrayMonitorInfo>() };
                Assert(GetMonitorInfo(monitor, ref info), "Pin chooser monitor bounds are available");
                var work = info.Work.Rectangle;
                var center = new System.Drawing.Point(work.X + work.Width / 2, work.Y + work.Height / 2);
                var dpi = ((double X, double Y))helper.GetMethod("GetScaleForPoint", BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null, [center])!;
                Console.WriteLine($"Pin chooser monitor {screen.DeviceName}: work={work}, scale={dpi.X:P0}/{dpi.Y:P0}.");
                foreach (string language in new[] { "en", "es" })
                foreach (var theme in new[] { AppThemeMode.Dark, AppThemeMode.Light })
                foreach (double scale in new[] { 1.2, 1.0, 1.1, 1.3, 1.4 })
                {
                    UiScale.Set(scale); Theme.SetMode(theme); LocalizationService.ApplyCurrentCulture(language);
                    helper.GetMethod("SetMonitorHintPoint")!.Invoke(null, [center]);
                    var chooser = CreatePinChooserForTest(() => true);
                    chooser.IsHitTestVisible = false;
                    // Also exercise HWND creation on the non-primary monitor,
                    // rather than only moving a window created on the primary.
                    chooser.Left = (work.Left + 100) / dpi.X;
                    chooser.Top = (work.Top + 100) / dpi.Y;
                    PinSourceBackdrop? backdrop = null;
                    IntPtr handle = IntPtr.Zero, backdropHandle = IntPtr.Zero;
                    try
                    {
                        // Changing a later hint must not retarget a chooser already constructed.
                        helper.GetMethod("SetMonitorHintPoint")!.Invoke(null, [new System.Drawing.Point(0, 0)]);
                        chooser.Show();
                        var deadline = DateTime.UtcNow.AddSeconds(3);
                        while (chooser.Opacity != 1 && DateTime.UtcNow < deadline)
                        {
                            Forms.Application.DoEvents(); Pump(); Thread.Sleep(10);
                        }
                        Pump();
                        handle = new WindowInteropHelper(chooser).Handle;
                        backdrop = (PinSourceBackdrop)Field(chooser, "_backdrop"); backdropHandle = backdrop.Handle;
                        Assert(GetWindowRect(handle, out var rectangle), "Pin chooser has a native HWND rectangle");
                        var bounds = rectangle.Rectangle;
                        var region = CreateRectRgn(0, 0, 0, 0);
                        try
                        {
                            int kind = GetWindowRgn(handle, region);
                            GetRgnBox(region, out var clip);
                            Assert(kind == 0,
                                $"the transparent chooser has no second native clipping region at {dpi.X:P0}: region={clip.Rectangle}, window={bounds.Size}");
                        }
                        finally { DeleteObject(region); }
                        Assert(Math.Abs(bounds.Left + bounds.Width / 2.0 - (work.Left + work.Width / 2.0)) <= 2
                            && Math.Abs(bounds.Top + bounds.Height / 2.0 - (work.Top + work.Height / 2.0)) <= 2,
                            $"Pin chooser is physically centered: {screen.DeviceName}, {language}, {theme}, UI={scale}, window={bounds}, work={work}");
                        var panel = (StackPanel)((Border)chooser.Content).Child;
                        Assert(Math.Abs(VisualTreeHelper.GetDpi(chooser).DpiScaleX - dpi.X) < .001
                            && Math.Abs(panel.LayoutTransform.Value.M11 - scale) < .001
                            && Math.Abs(bounds.Width - 620 * scale * dpi.X) <= 2 && chooser.Opacity == 1,
                            $"Pin chooser renders at its opening monitor's scale before becoming visible: expected={dpi.X}, render={VisualTreeHelper.GetDpi(chooser).DpiScaleX}, correction={panel.LayoutTransform.Value.M11}, native={GetDpiForWindow(handle)}, opacity={chooser.Opacity}, Width={chooser.Width}, ActualWidth={chooser.ActualWidth}");
                        Assert(bounds.Width <= work.Width && bounds.Height <= work.Height,
                            "the localized chooser fits its monitor at each tested UI scale");
                        // Inspect the HWND's actual composited pixels. A 96-DPI
                        // RenderTargetBitmap can look correct while Windows crops it.
                        int frames = 0;
                        EventHandler onRender = (_, _) => frames++;
                        CompositionTarget.Rendering += onRender;
                        try
                        {
                            chooser.InvalidateVisual();
                            var ready = DateTime.UtcNow.AddSeconds(2);
                            while (frames < 2 && DateTime.UtcNow < ready)
                            {
                                Forms.Application.DoEvents(); Pump(); Thread.Sleep(8);
                            }
                            Assert(frames >= 2, "the revealed chooser has presented its native surface before inspection");
                        }
                        finally { CompositionTarget.Rendering -= onRender; }
                        bool hasAffinity = GetWindowDisplayAffinity(handle, out uint affinity);
                        bool backdropHasAffinity = GetWindowDisplayAffinity(backdropHandle, out uint backdropAffinity);
                        Assert(PinChooserExcluded(handle), "the chooser is registered for capture exclusion before inspection");
                        try
                        {
                            // Read the presented desktop surface: PrintWindow can
                            // return a black WPF GPU buffer even after Rendering.
                            // Only the synthetic chooser and its owner veil become
                            // inspectable; restore both exclusions even on failure.
                            Assert((!hasAffinity || SetWindowDisplayAffinity(handle, 0))
                                && (!backdropHasAffinity || SetWindowDisplayAffinity(backdropHandle, 0)),
                                "the synthetic chooser permits native pixel inspection");
                            // Capture affinity changes can leave the previous,
                            // excluded surface in DWM until the next presentation.
                            // Rendering events before SetWindowDisplayAffinity do
                            // not establish that the inspectable surface is ready.
                            int inspectableFrames = 0;
                            EventHandler onInspectableRender = (_, _) => inspectableFrames++;
                            CompositionTarget.Rendering += onInspectableRender;
                            try
                            {
                                chooser.InvalidateVisual();
                                var ready = DateTime.UtcNow.AddSeconds(2);
                                while (inspectableFrames < 2 && DateTime.UtcNow < ready)
                                {
                                    Forms.Application.DoEvents(); Pump(); Thread.Sleep(8);
                                }
                                Assert(inspectableFrames >= 2, "the inspectable chooser surface has been presented after changing capture affinity");
                            }
                            finally { CompositionTarget.Rendering -= onInspectableRender; }
                            using var snapshot = new System.Drawing.Bitmap(bounds.Width, bounds.Height);
                            int gutterX = bounds.Width - (int)(10 * dpi.X), gutterY = (int)(bounds.Height * .65);
                            int stablePresentations = 0, samples = 0;
                            var presentationDeadline = DateTime.UtcNow.AddSeconds(2);
                            do
                            {
                                // WPF Rendering is raised before DWM presents the frame.
                                // Affinity changes can leave an older or partially faded
                                // desktop surface visible even after two Rendering events.
                                Forms.Application.DoEvents(); Pump();
                                Marshal.ThrowExceptionForHR(FlushZoomTransitionComposition());
                                using (var graphics = System.Drawing.Graphics.FromImage(snapshot))
                                    graphics.CopyFromScreen(bounds.Left, bounds.Top, 0, 0, snapshot.Size,
                                        System.Drawing.CopyPixelOperation.SourceCopy);
                                var presented = snapshot.GetPixel(gutterX, gutterY);
                                bool matches = Math.Abs(presented.R - Theme.BgPrimary.R) <= 2
                                    && Math.Abs(presented.G - Theme.BgPrimary.G) <= 2
                                    && Math.Abs(presented.B - Theme.BgPrimary.B) <= 2;
                                stablePresentations = matches ? stablePresentations + 1 : 0;
                                samples++;
                                if (stablePresentations < 2) Thread.Sleep(16);
                            }
                            while (stablePresentations < 2 && DateTime.UtcNow < presentationDeadline);
                            if (samples > 2)
                                Console.WriteLine($"Pin native presentation settled after {samples} samples (stable={stablePresentations}).");
                            if (renders is not null && language == "es" && theme == AppThemeMode.Dark && scale == 1.2)
                                snapshot.Save(Path.Combine(renders, $"pin-native-{dpi.X:0.0}.png"));
                            var rightGutter = snapshot.GetPixel(gutterX, gutterY);
                            if (renders is not null && (Math.Abs(rightGutter.R - Theme.BgPrimary.R) > 2
                                || Math.Abs(rightGutter.G - Theme.BgPrimary.G) > 2 || Math.Abs(rightGutter.B - Theme.BgPrimary.B) > 2))
                                snapshot.Save(Path.Combine(renders, $"pin-native-failure-{language}-{theme}-{dpi.X:0.00}-{scale:0.0}.png"));
                            Assert(Math.Abs(rightGutter.R - Theme.BgPrimary.R) <= 2
                                && Math.Abs(rightGutter.G - Theme.BgPrimary.G) <= 2
                                && Math.Abs(rightGutter.B - Theme.BgPrimary.B) <= 2,
                                $"the native surface retains the right frame gutter without clipping a source card: pixel={rightGutter}, background={Theme.BgPrimary}");
                        }
                        finally
                        {
                            bool chooserRestored = !hasAffinity || (SetWindowDisplayAffinity(handle, affinity)
                                && GetWindowDisplayAffinity(handle, out uint restored) && restored == affinity);
                            bool backdropRestored = !backdropHasAffinity || (SetWindowDisplayAffinity(backdropHandle, backdropAffinity)
                                && GetWindowDisplayAffinity(backdropHandle, out uint restoredBackdrop) && restoredBackdrop == backdropAffinity);
                            Assert(chooserRestored && backdropRestored
                                && PinChooserExcluded(handle), "capture exclusion is preserved after pixel inspection");
                        }
                        Assert(GetWindowRect(backdropHandle, out var veil) && veil.Rectangle == ScreenCapture.GetVirtualScreenBounds()
                            && backdrop.Visible && Math.Abs(backdrop.Opacity - .40) < .001,
                            "a 40% veil covers the whole physical desktop across mixed DPI monitors");
                        Assert(IsWidgetToolTipAbove(handle, backdropHandle),
                            "the selector stays above its topmost backdrop");
                        Assert(PinChooserExcluded(handle) && PinChooserExcluded(backdropHandle),
                            "the chooser and veil are both excluded from captures");

                        var buttons = PinSourceButtons(chooser);
                        Assert(buttons.Length == 3, "all three image sources remain accessible and localized");
                        var last = buttons.Last();
                        var sourceEdge = last.PointToScreen(new System.Windows.Point(last.ActualWidth, last.ActualHeight));
                        Assert(sourceEdge.X <= bounds.Right && sourceEdge.Y <= bounds.Bottom,
                            $"the third source card fits in the physical client area: card={sourceEdge}, window={bounds}");
                        foreach (var button in buttons)
                        {
                            button.ApplyTemplate();
                            var border = (Border)button.Template.FindName("Bd", button);
                            var glyph = VisualDescendants(button).OfType<System.Windows.Shapes.Path>().Single();
                            Assert(((SolidColorBrush)button.Foreground).Color == Theme.TextPrimary,
                                "source actions use neutral text at rest");
                            button.SetValue(hoverKey, true); Pump();
                            Assert(((SolidColorBrush)border.Background).Color == Theme.AccentSubtle
                                && ((SolidColorBrush)border.BorderBrush).Color == Theme.Accent
                                && ((SolidColorBrush)button.Foreground).Color == Theme.Accent
                                && ((SolidColorBrush)glyph.Fill).Color == Theme.Accent,
                                "hover uses About-style subtle fill, accent border, text and icon");
                            if (button == buttons[0]) Render(chooser, renders,
                                $"pin-chooser-hover-{language}-{theme}-dpi{dpi.X:0.0}-ui{scale:0.0}.png");
                            button.SetValue(hoverKey, false); Pump();
                        }
                        if (theme == AppThemeMode.Dark && scale == 1.2)
                            CheckPinChooserAttention(chooser, backdrop, bounds, dpi.X);
                        var escape = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(chooser),
                            Environment.TickCount, Key.Escape) { RoutedEvent = Keyboard.PreviewKeyDownEvent };
                        chooser.RaiseEvent(escape);
                        Assert(escape.Handled && !chooser.IsVisible && backdrop.IsDisposed
                            && Field(chooser, "_attentionTimer") is null,
                            "Escape closes the chooser, stops pending attention and removes its desktop veil immediately");
                    }
                    finally { chooser.Close(); Pump(); }
                    Assert(!PinChooserExcluded(handle) && !PinChooserExcluded(backdropHandle),
                        "closing releases both native capture exclusions without orphaning a backdrop");
                }
            }
        }
        finally
        {
            helper.GetMethod("ClearMonitorHintPoint")!.Invoke(null, null);
            UiScale.Set(originalScale); Theme.SetMode(AppThemeMode.System);
            LocalizationService.ApplyCurrentCulture(originalLanguage);
        }
    }

    private static Button[] PinSourceButtons(PinSourceWindow chooser)
    {
        var sourceNames = new[]
        {
            LocalizationService.Translate("Select region..."),
            LocalizationService.Translate("From clipboard"),
            LocalizationService.Translate("Select image...")
        }.ToHashSet();
        return VisualDescendants(chooser).OfType<Button>()
            .Where(button => sourceNames.Contains(AutomationProperties.GetName(button)))
            .ToArray();
    }

    private static PinSourceWindow CreatePinChooserForTest(Func<bool> clipboardContainsImage)
        => (PinSourceWindow)Activator.CreateInstance(typeof(PinSourceWindow),
            BindingFlags.Instance | BindingFlags.NonPublic, null, [clipboardContainsImage], null)!;

    private static void CheckPinChooserClipboard(string? renders)
    {
        string originalLanguage = LocalizationService.CurrentLanguageSetting;
        try
        {
            foreach (string language in new[] { "en", "es" })
            {
                LocalizationService.ApplyCurrentCulture(language);
                bool hasImage = false;
                var chooser = CreatePinChooserForTest(() => hasImage);
                var requests = new List<string>();
                chooser.SourceRequested += requests.Add;
                try
                {
                    chooser.Show(); Pump();
                    var deadline = DateTime.UtcNow.AddSeconds(3);
                    while (chooser.Opacity != 1 && DateTime.UtcNow < deadline)
                    {
                        Forms.Application.DoEvents(); Pump(); Thread.Sleep(8);
                    }
                    var handle = new WindowInteropHelper(chooser).Handle;
                    var button = (Button)Field(chooser, "_clipboardButton");
                    Assert(!button.IsEnabled && ToolTipService.GetShowOnDisabled(button)
                        && Equals(button.ToolTip, LocalizationService.Translate("The clipboard does not contain an image.")),
                        "an empty clipboard disables its source and explains why in a localized tooltip: " + language);
                    button.ApplyTemplate();
                    var border = (Border)button.Template.FindName("Bd", button);
                    Assert(border.Opacity == .45, "the unavailable clipboard source uses the shared disabled appearance");
                    var sourceButtons = PinSourceButtons(chooser);
                    Assert(sourceButtons.Length == 3 && sourceButtons.Count(candidate => candidate.IsEnabled) == 2
                        && sourceButtons[0].IsEnabled && sourceButtons[1].IsEnabled == false && sourceButtons[2].IsEnabled,
                        "region and file sources stay enabled when there is no clipboard image");
                    button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    Assert(requests.Count == 0, "an unavailable clipboard source never starts Pin or requests an error toast");
                    if (renders is not null) Render(chooser, renders, "pin-empty-clipboard-" + language + ".png");
                    Assert((bool)Field(chooser, "_clipboardListenerRegistered")
                        || Field(chooser, "_clipboardPollTimer") is System.Windows.Threading.DispatcherTimer { IsEnabled: true },
                        "the open chooser watches clipboard changes with a notification listener or fallback timer");
                    hasImage = true;
                    SendMessageW(handle, 0x031D, IntPtr.Zero, IntPtr.Zero); Pump();
                    Assert(button.IsEnabled && button.ToolTip is null && border.Opacity == 1,
                        "a clipboard image immediately enables the source and clears its unavailable tooltip");
                    button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    Assert(requests.SequenceEqual(new[] { "clipboard" }), "an available image keeps the normal clipboard Pin route");
                    hasImage = false;
                    SendMessageW(handle, 0x031D, IntPtr.Zero, IntPtr.Zero); Pump();
                    Assert(!button.IsEnabled && Equals(button.ToolTip, LocalizationService.Translate("The clipboard does not contain an image.")),
                        "copying text or clearing the clipboard disables the source again without reopening Pin");
                    hasImage = true;
                    SendMessageW(handle, 0x031D, IntPtr.Zero, IntPtr.Zero);
                    hasImage = false; // Contents change after the notification but before clicking.
                    button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    Assert(!button.IsEnabled && requests.Count == 1,
                        "the click rechecks clipboard availability and blocks a stale enabled action");
                }
                finally { chooser.Close(); Pump(); }
                Assert(!(bool)Field(chooser, "_clipboardListenerRegistered") && Field(chooser, "_windowSource") is null
                    && Field(chooser, "_clipboardPollTimer") is not System.Windows.Threading.DispatcherTimer { IsEnabled: true },
                    "closing Pin unregisters clipboard notifications and stops any fallback polling");
            }
        }
        finally { LocalizationService.ApplyCurrentCulture(originalLanguage); }
    }

    private static void CheckPinChooserAttention(PinSourceWindow chooser, PinSourceBackdrop backdrop,
        System.Drawing.Rectangle origin, double dpi)
    {
        var disabled = typeof(PinSourceWindow).Assembly.GetType("CyberSnap.UI.Motion")!
            .GetProperty("Disabled", BindingFlags.Static | BindingFlags.NonPublic)!;
        bool originalMotion = (bool)disabled.GetValue(null)!;
        void ClickOutside() => SendMessageW(backdrop.Handle, 0x0201, (IntPtr)1, new IntPtr((5 << 16) | 5));
        var handle = new WindowInteropHelper(chooser).Handle;
        try
        {
            disabled.SetValue(null, false);
            ClickOutside();
            var timer = Field(chooser, "_attentionTimer");
            Assert(timer is not null, "an outside click starts gentle attention without dismissing Pin");
            ClickOutside();
            Assert(ReferenceEquals(timer, Field(chooser, "_attentionTimer")),
                "repeated outside clicks do not restart the shake or accumulate position offsets");
            int peak = 0;
            var deadline = DateTime.UtcNow.AddSeconds(2);
            while (Field(chooser, "_attentionTimer") is not null && DateTime.UtcNow < deadline)
            {
                Forms.Application.DoEvents(); Pump(); Thread.Sleep(8);
                GetWindowRect(handle, out var current);
                peak = Math.Max(peak, Math.Abs(current.Left - origin.Left));
                Assert(current.Top == origin.Top, "attention keeps the chooser's vertical position", false);
            }
            Assert(peak > 0 && peak <= Math.Ceiling(4 * dpi)
                && Field(chooser, "_attentionTimer") is null
                && GetWindowRect(handle, out var final) && final.Rectangle == origin
                && chooser.IsVisible && backdrop.Visible,
                "the short shake is bounded and restores the exact physical position on each monitor");
            disabled.SetValue(null, true);
            ClickOutside();
            Assert(Field(chooser, "_attentionTimer") is null
                && GetWindowRect(handle, out var still) && still.Rectangle == origin,
                "Disable animations keeps outside-click attention stationary");
            disabled.SetValue(null, false);
            ClickOutside();
            disabled.SetValue(null, true);
            ClickOutside();
            Assert(Field(chooser, "_attentionTimer") is null
                && GetWindowRect(handle, out var stopped) && stopped.Rectangle == origin,
                "disabling motion during attention cancels it and restores the original position");
            // The caller closes immediately afterward, exercising timer cleanup
            // while attention is still active rather than only after completion.
            disabled.SetValue(null, false);
            ClickOutside();
        }
        finally { disabled.SetValue(null, originalMotion); }
    }

    private static bool PinChooserExcluded(IntPtr handle)
    {
        var exclusion = typeof(ScreenCapture).Assembly.GetType("CyberSnap.Capture.CaptureWindowExclusion")!;
        return ((IEnumerable)exclusion.GetField("RegisteredWindows", BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null)!)
            .Cast<object>().Any(window => (IntPtr)window.GetType().GetProperty("Handle")!.GetValue(window)! == handle);
    }
}
