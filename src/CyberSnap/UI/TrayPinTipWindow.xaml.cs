using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using CyberSnap.Capture;
using CyberSnap.Helpers;
using CyberSnap.Services;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;

namespace CyberSnap.UI;

public partial class TrayPinTipWindow : Window
{
    // Transparent buffer around the card in TrayPinTipWindow.xaml so the drop
    // shadow renders inside the window bounds instead of being clipped.
    private const double CardBuffer = 20;
    private readonly SettingsService _settingsService;
    private readonly TrayIcon _trayIcon;
    private readonly bool _automatic;
    private bool _closing;
    private HwndSource? _hwndSource;
    private const int WM_NCHITTEST = 0x0084;
    private static readonly IntPtr HTTRANSPARENT = new(-1);

    public TrayPinTipWindow(SettingsService settingsService, TrayIcon trayIcon, bool automatic)
    {
        _settingsService = settingsService;
        _trayIcon = trayIcon;
        _automatic = automatic;
        InitializeComponent();

        Theme.Refresh();
        Theme.ApplyTo(Resources);
        RefreshPinPrimaryFill();
        if (Application.Current != null)
            Theme.ApplyTo(Application.Current.Resources);
        Theme.ModeChanged += OnThemeModeChanged;

        DontShowAgainCheck.Visibility = automatic ? Visibility.Visible : Visibility.Collapsed;
        DontShowAgainCheck.IsChecked = automatic;
        RefreshLocalization();

        PinAnim.AppIconSource = ThemedLogo.Square(24);

        SourceInitialized += (_, _) =>
        {
            PopupWindowHelper.ApplyNoActivateChrome(this);
            var hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd != IntPtr.Zero)
            {
                CaptureWindowExclusion.Apply(hwnd);
                var source = HwndSource.FromHwnd(hwnd);
                if (source != null)
                {
                    _hwndSource = source;
                    source.AddHook(ClickThroughWndProc);
                }
            }
        };
        Closed += (_, _) =>
        {
            Theme.ModeChanged -= OnThemeModeChanged;
            var hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd != IntPtr.Zero)
                CaptureWindowExclusion.Unregister(hwnd);
            _hwndSource?.RemoveHook(ClickThroughWndProc);
            _hwndSource = null;
        };
    }

    // The transparent buffer only carries the shadow: let clicks on it reach the
    // windows below (including tray icons) while the card itself stays interactive.
    private IntPtr ClickThroughWndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg != WM_NCHITTEST) return IntPtr.Zero;
        try
        {
            long packed = lParam.ToInt64();
            int screenX = unchecked((short)(packed & 0xFFFF));
            int screenY = unchecked((short)((packed >> 16) & 0xFFFF));
            var point = PointFromScreen(new System.Windows.Point(screenX, screenY));
            bool onCard =
                point.X >= CardBuffer && point.Y >= CardBuffer &&
                point.X <= ActualWidth - CardBuffer && point.Y <= ActualHeight - CardBuffer;
            if (!onCard)
            {
                handled = true;
                return HTTRANSPARENT;
            }
        }
        catch
        {
            // Fail open: the card stays clickable if hit testing cannot be resolved.
        }
        return IntPtr.Zero;
    }

    private void OnThemeModeChanged()
    {
        Dispatcher.BeginInvoke(new Action(() =>
        {
            if (_closing) return;
            Theme.Refresh();
            Theme.ApplyTo(Resources);
            RefreshPinPrimaryFill();
        }));
    }

    private void RefreshPinPrimaryFill()
    {
        Resources["PinPrimaryFillBrush"] = Theme.Brush(WithReadableWhiteText(Theme.Accent));
        Resources["PinPrimaryFgBrush"] = Theme.Brush(Theme.OverlayWhite);
    }

    internal static System.Windows.Media.Color WithReadableWhiteText(System.Windows.Media.Color color)
    {
        static double Linearize(byte channel)
        {
            double v = channel / 255.0;
            return v <= 0.04045 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4);
        }

        for (int step = 100; step >= 0; step--)
        {
            byte r = (byte)Math.Round(color.R * step / 100.0);
            byte g = (byte)Math.Round(color.G * step / 100.0);
            byte b = (byte)Math.Round(color.B * step / 100.0);
            double luminance = 0.2126 * Linearize(r) + 0.7152 * Linearize(g) + 0.0722 * Linearize(b);
            if (1.05 / (luminance + 0.05) >= 4.5)
                return System.Windows.Media.Color.FromRgb(r, g, b);
        }

        return Theme.OverlayBlack;
    }

    /// <summary>Re-reads every catalog string after an interface language change.</summary>
    public void RefreshLocalization()
    {
        TitleText.Text = T("Keep CyberSnap visible in the tray");
        TrayOverflowText.Set(BodyText, T("Windows hides new tray icons behind the overflow (^). Drag CyberSnap onto the taskbar, or pin it in Windows Settings."));
        DontShowAgainCheck.Content = T("Don't show again");
        GotItBtn.Content = T("Got it");
        OpenSettingsBtn.Content = T("Open Windows Settings");
        CloseBtn.ToolTip = T("Dismiss");
    }

    private void Window_Loaded(object sender, RoutedEventArgs e)
    {
        try
        {
            PositionNearTray();
        }
        catch (Exception ex)
        {
            AppDiagnostics.LogWarning("tray.pin-tip.position", ex.Message, ex);
        }
    }

    private void PositionNearTray()
    {
        _trayIcon.TryGetIconScreenRect(out var anchor);
        if (anchor.Width <= 0 || anchor.Height <= 0)
            anchor = new System.Drawing.Rectangle(System.Windows.Forms.Cursor.Position, new System.Drawing.Size(16, 16));

        var edge = WindowsNotificationArea.GetTaskbarEdge(anchor);

        var screen = System.Windows.Forms.Screen.FromPoint(
            new System.Drawing.Point(anchor.X + anchor.Width / 2, anchor.Y + anchor.Height / 2));
        var physWork = screen.WorkingArea;

        try
        {
            var hwnd = new WindowInteropHelper(this).EnsureHandle();
            if (hwnd != IntPtr.Zero)
            {
                Native.User32.SetWindowPos(
                    hwnd,
                    IntPtr.Zero,
                    physWork.X,
                    physWork.Y,
                    0,
                    0,
                    Native.User32.SWP_NOSIZE | Native.User32.SWP_NOACTIVATE | Native.User32.SWP_NOZORDER);
            }
        }
        catch (Exception ex)
        {
            AppDiagnostics.LogWarning("tray.pin-tip.setwindowpos", ex.Message, ex);
        }

        Rect PhysicalToWindowDips(System.Drawing.Rectangle r)
        {
            var tl = PointFromScreen(new System.Windows.Point(r.Left, r.Top));
            var br = PointFromScreen(new System.Windows.Point(r.Right, r.Bottom));
            return new Rect(
                Left + tl.X,
                Top + tl.Y,
                Math.Max(0, br.X - tl.X),
                Math.Max(0, br.Y - tl.Y));
        }

        UpdateLayout();
        double windowWidth = ActualWidth > 0 ? ActualWidth : Width;
        double windowHeight = ActualHeight > 0 ? ActualHeight : 340;
        if (windowWidth <= 0) windowWidth = 360;
        if (windowHeight <= 0) windowHeight = 340;

        var workArea = PhysicalToWindowDips(physWork);
        var anchorDip = PhysicalToWindowDips(anchor);
        double ax = anchorDip.X + anchorDip.Width / 2;
        double ay = anchorDip.Y + anchorDip.Height / 2;
        // The window edge includes the transparent shadow buffer; keep the card
        // itself 6 DIP away from the tray icon.
        const double gap = 6 - CardBuffer;

        double left;
        double top;
        switch (edge)
        {
            case WindowsNotificationArea.TaskbarEdge.Top:
                left = ax - windowWidth / 2;
                top = anchorDip.Bottom + gap;
                break;
            case WindowsNotificationArea.TaskbarEdge.Left:
                left = anchorDip.Right + gap;
                top = ay - windowHeight / 2;
                break;
            case WindowsNotificationArea.TaskbarEdge.Right:
                left = anchorDip.Left - windowWidth - gap;
                top = ay - windowHeight / 2;
                break;
            default:
                left = ax - windowWidth / 2;
                top = anchorDip.Top - windowHeight - gap;
                break;
        }

        double minLeft = workArea.Left + 8 - CardBuffer;
        double maxLeft = workArea.Right - windowWidth - 8 + CardBuffer;
        double minTop = workArea.Top + 8 - CardBuffer;
        double maxTop = workArea.Bottom - windowHeight - 8 + CardBuffer;

        if (maxLeft < minLeft) left = workArea.Left + (workArea.Width - windowWidth) / 2;
        else left = Math.Clamp(left, minLeft, maxLeft);

        if (maxTop < minTop) top = workArea.Top + (workArea.Height - windowHeight) / 2;
        else top = Math.Clamp(top, minTop, maxTop);

        Left = left;
        Top = top;
    }

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            Dismiss(markSeen: true);
        }
    }

    private void CloseBtn_Click(object sender, RoutedEventArgs e) => Dismiss(markSeen: true);

    private void GotItBtn_Click(object sender, RoutedEventArgs e) => Dismiss(markSeen: true);

    private void OpenSettingsBtn_Click(object sender, RoutedEventArgs e)
    {
        WindowsNotificationArea.OpenIconSettings();
        Dismiss(markSeen: true);
    }

    private void Dismiss(bool markSeen)
    {
        if (_closing) return;
        _closing = true;
        try
        {
            if (markSeen && _automatic && DontShowAgainCheck.IsChecked == true)
                MarkSeen();
            Close();
        }
        catch (Exception ex)
        {
            AppDiagnostics.LogWarning("tray.pin-tip.close", ex.Message, ex);
        }
    }

    private void MarkSeen()
    {
        try
        {
            if (_settingsService.Settings.HasSeenTrayPinTip)
                return;
            _settingsService.Settings.HasSeenTrayPinTip = true;
            _settingsService.Save();
        }
        catch (Exception ex)
        {
            AppDiagnostics.LogWarning("tray.pin-tip.save", ex.Message, ex);
        }
    }

    private static string T(string text) => LocalizationService.Translate(text);
}
