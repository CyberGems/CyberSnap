using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using CyberSnap.Services;
using CyberSnap.UI;
using CyberSnap.UI.Editor;
using Forms = System.Windows.Forms;

internal static partial class Program
{
    [DllImport("user32.dll", EntryPoint = "GetWindow")]
    private static extern IntPtr ReadGalleryWindow(IntPtr hwnd, uint relationship);

    private static void CheckGalleryFocus(CyberSnap.App app, SettingsService settings)
    {
        using var history = new HistoryService();
        using var search = new ImageSearchIndexService();
        // Use empty services and leave the user's saved Gallery and captures alone.
        SetZoomAppField(app, "_historyService", history);
        SetZoomAppField(app, "_imageSearchIndexService", search);
        SetZoomAppField(app, "_historyMaintenanceScheduled", true);
        settings.Settings.AutoIndexImages = false;

        using var bitmap = new System.Drawing.Bitmap(128, 128);
        using var editor = new EditorForm(bitmap);
        var instance = typeof(EditorForm).GetField("_instance", BindingFlags.Static | BindingFlags.NonPublic)!;
        instance.SetValue(null, editor);
        try
        {
            editor.Show();
            AwaitCondition(() => editor.Visible && editor.Opacity == 1, "Editor did not finish opening");
            editor.Activate();
            AwaitCondition(() => GetForegroundWindow() == editor.Handle, "The fixture could not activate the Editor", 5000);
            var galleryButton = GetField<Forms.Button>(editor, "_galleryButton");
            var openingMonitor = MonitorFromPoint(Forms.Cursor.Position, 2);
            galleryButton.PerformClick();
            HistoryWindow? gallery = null;
            AwaitCondition(() => (gallery = ZoomAppField(app, "_historyWindow") as HistoryWindow) is { IsVisible: true, Opacity: 1 },
                "The Editor's Gallery button did not open the Gallery");
            IntPtr galleryHandle = new WindowInteropHelper(gallery!).Handle;
            var monitorInfo = new TrayMonitorInfo { Size = Marshal.SizeOf<TrayMonitorInfo>() };
            Assert(GetMonitorInfo(openingMonitor, ref monitorInfo), "the Gallery's opening monitor has a work area");
            Assert(GetWindowRect(galleryHandle, out var galleryBounds), "the Gallery has a physical window rectangle");
            var work = monitorInfo.Work.Rectangle;
            var bounds = galleryBounds.Rectangle;
            int expectedLeft = work.Left + Math.Max(0, (work.Width - bounds.Width) / 2);
            int expectedTop = work.Top + Math.Max(0, (work.Height - bounds.Height) / 2);
            Assert(Math.Abs(bounds.Left - expectedLeft) <= 1 && Math.Abs(bounds.Top - expectedTop) <= 1,
                $"the Gallery centers on its opening monitor at {GetDpiForWindow(galleryHandle)} DPI, "
                + $"actual={bounds}, expected origin=({expectedLeft}, {expectedTop})");
            Assert(ReadGalleryWindow(galleryHandle, 4 /* GW_OWNER */) == IntPtr.Zero && !gallery!.Topmost,
                "the Gallery opens as an independent window");
            AwaitCondition(() => GetForegroundWindow() == galleryHandle, "The new Gallery did not come to the foreground", 5000);

            editor.Activate();
            AwaitCondition(() => GetForegroundWindow() == editor.Handle, "Could not return focus to the Editor");
            Assert(IsAbove(editor.Handle, galleryHandle), "the Editor can cover the Gallery after regaining focus");

            galleryButton.PerformClick();
            AwaitCondition(() => GetForegroundWindow() == galleryHandle, "The open Gallery did not return to the foreground");
            Assert(IsAbove(galleryHandle, editor.Handle) && ReferenceEquals(gallery, ZoomAppField(app, "_historyWindow")),
                "the Editor's Gallery button raises the existing Gallery");

            gallery!.WindowState = WindowState.Minimized;
            editor.Activate();
            galleryButton.PerformClick();
            AwaitCondition(() => gallery.WindowState != WindowState.Minimized && GetForegroundWindow() == galleryHandle,
                "The Editor's Gallery button did not restore the minimized Gallery");
            Assert(IsAbove(galleryHandle, editor.Handle), "the minimized Gallery restores in front of the Editor");

            var tabStrip = Element<StackPanel>(gallery, "GalleryTabStrip");
            var tabIcon = (System.Windows.Controls.Image)((StackPanel)((Button)tabStrip.Children[0]).Content).Children[0];
            Assert(tabIcon.Source is DrawingImage,
                "Gallery tab icons use a vector source so they stay sharp at every DPI");
            var filterIcon = Element<System.Windows.Controls.Image>(gallery, "ImageSearchFilterIcon");
            Assert(filterIcon.Source is DrawingImage,
                "the search filter icon uses a vector source");

            // Every tab switches the visible panel through the category state.
            var expectedPanels = new[] { "ImagesPanel", "ImagesPanel", "GifsPanel", "TextPanel", "ColorsPanel", "CodesPanel" };
            for (int i = 0; i < expectedPanels.Length; i++)
            {
                ((Button)tabStrip.Children[i]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Pump();
                Assert(Element<ScrollViewer>(gallery, expectedPanels[i]).Visibility == Visibility.Visible,
                    $"Gallery tab {i} shows its panel");
            }
            ((Button)tabStrip.Children[0]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Pump();

            var titleBar = Element<FrameworkElement>(gallery, "SettingsTitleBar");
            var titleButton = (Button)titleBar.FindName("TitleAboutButton");
            titleButton.ApplyTemplate();
            var expectedFill = titleButton.IsMouseOver && !titleButton.IsMouseCaptured ? Theme.TitleHover : Colors.Transparent;
            Assert(titleButton.OverridesDefaultStyle
                && VisualTreeHelper.GetChild(titleButton, 0) is Border { Background: SolidColorBrush fill }
                && fill.Color == expectedFill,
                "the Gallery title uses only its explicit hover state for the fill");

            var focusVisual = new Control { Style = titleButton.FocusVisualStyle };
            focusVisual.ApplyTemplate();
            Assert(VisualTreeHelper.GetChild(focusVisual, 0) is Border { Background: null, BorderThickness.Left: > 0 },
                "keyboard focus outlines the shared title without filling it");

            titleButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert(ZoomAppField(app, "_aboutWindow") is AboutWindow { IsVisible: true },
                "the shared title still opens About");

            // Suite gesture: F1 opens About from the branding, and the About window
            // leaves the key alone (its branding has no action of its own).
            var firstAbout = (AboutWindow)ZoomAppField(app, "_aboutWindow")!;
            firstAbout.Close();
            AwaitCondition(() => ZoomAppField(app, "_aboutWindow") is null, "Closing About did not release it");
            var f1 = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(gallery),
                Environment.TickCount, Key.F1) { RoutedEvent = Keyboard.PreviewKeyDownEvent };
            gallery.RaiseEvent(f1);
            Pump();
            Assert(f1.Handled && ZoomAppField(app, "_aboutWindow") is AboutWindow { IsVisible: true },
                "F1 opens About from the title bar");
            var aboutFromF1 = (AboutWindow)ZoomAppField(app, "_aboutWindow")!;
            var f1OnAbout = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(aboutFromF1),
                Environment.TickCount, Key.F1) { RoutedEvent = Keyboard.PreviewKeyDownEvent };
            aboutFromF1.RaiseEvent(f1OnAbout);
            Pump();
            Assert(!f1OnAbout.Handled && ReferenceEquals(ZoomAppField(app, "_aboutWindow"), aboutFromF1),
                "the About window ignores F1 instead of reopening itself");
        }
        finally
        {
            (ZoomAppField(app, "_aboutWindow") as AboutWindow)?.Close();
            (ZoomAppField(app, "_historyWindow") as HistoryWindow)?.Close();
            instance.SetValue(null, null);
            SetZoomAppField(app, "_historyService", null);
            SetZoomAppField(app, "_imageSearchIndexService", null);
            Pump();
        }

        static bool IsAbove(IntPtr first, IntPtr second)
        {
            for (IntPtr window = ReadGalleryWindow(first, 2 /* GW_HWNDNEXT */);
                window != IntPtr.Zero; window = ReadGalleryWindow(window, 2))
            {
                if (window == second) return true;
            }
            return false;
        }
    }
}
