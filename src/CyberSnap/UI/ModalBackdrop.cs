using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using CyberSnap.Native;
using CyberSnap.Services;
using MediaBrushes = System.Windows.Media.Brushes;
using MediaColor = System.Windows.Media.Color;

namespace CyberSnap.UI;

/// <summary>
/// Plain translucent black veil behind modal dialogs, matching the suite modal
/// standard: about 52% in dark themes and 36% in light themes, no DWM acrylic or
/// blur pass. The veil is an owned, non-activating window that follows the owner
/// and closes with the modal it accompanies. Both WPF and native (WinForms) owners
/// are supported through one shared helper.
/// </summary>
internal static class ModalBackdrop
{
    internal static double DimAlpha => Theme.IsDark ? 0.52 : 0.36;

    /// <summary>Shows a modal dialog owned by a WPF window or with no owner.</summary>
    internal static bool? ShowModal(Window dialog)
    {
        var backdrop = CreateFor(dialog);
        try
        {
            backdrop?.Show();
            return dialog.ShowDialog();
        }
        finally
        {
            backdrop?.Close();
        }
    }

    /// <summary>
    /// Shows a modal dialog owned by a native HWND (typically a WinForms editor or
    /// overlay) and veils that owner. With a zero handle it falls back to the WPF
    /// owner overload so callers can forward their owner handle unconditionally.
    /// </summary>
    internal static bool? ShowModal(Window dialog, IntPtr ownerHandle)
    {
        if (ownerHandle == IntPtr.Zero)
            return ShowModal(dialog);

        new WindowInteropHelper(dialog).Owner = ownerHandle;
        System.Windows.Forms.Form? backdrop = null;
        try
        {
            backdrop = CreateNativeBackdrop(ownerHandle);
            if (backdrop is not null)
                backdrop.Show(new OwnerHandleWindow(ownerHandle));
        }
        catch (Exception ex)
        {
            AppDiagnostics.LogWarning("modal.backdrop.native", ex.Message, ex);
            try { backdrop?.Dispose(); } catch { }
            backdrop = null;
        }

        try
        {
            return dialog.ShowDialog();
        }
        finally
        {
            if (backdrop is not null && !backdrop.IsDisposed)
            {
                try { backdrop.Close(); } catch { }
            }
        }
    }

    private static Window? CreateFor(Window dialog) =>
        dialog.Owner is { IsVisible: true, WindowState: not WindowState.Minimized } owner
            ? CreateBackdrop(owner)
            : null;

    internal static Window CreateBackdrop(Window owner)
    {
        var alpha = (byte)Math.Round(DimAlpha * 255);
        var backdrop = new Window
        {
            Owner = owner,
            WindowStyle = WindowStyle.None,
            ResizeMode = ResizeMode.NoResize,
            AllowsTransparency = true,
            Background = MediaBrushes.Transparent,
            ShowActivated = false,
            ShowInTaskbar = false,
            Topmost = false,
            Focusable = false,
            IsHitTestVisible = false,
            Content = new Border
            {
                Background = new SolidColorBrush(MediaColor.FromArgb(alpha, 0, 0, 0)),
                IsHitTestVisible = false
            }
        };

        void UpdateBounds()
        {
            if (owner.WindowState == WindowState.Maximized)
            {
                backdrop.Left = SystemParameters.VirtualScreenLeft;
                backdrop.Top = SystemParameters.VirtualScreenTop;
                backdrop.Width = SystemParameters.VirtualScreenWidth;
                backdrop.Height = SystemParameters.VirtualScreenHeight;
                return;
            }

            backdrop.Left = owner.Left;
            backdrop.Top = owner.Top;
            backdrop.Width = owner.ActualWidth > 0 ? owner.ActualWidth : owner.Width;
            backdrop.Height = owner.ActualHeight > 0 ? owner.ActualHeight : owner.Height;
        }

        UpdateBounds();
        owner.LocationChanged += OnOwnerChanged;
        owner.SizeChanged += OnOwnerChanged;
        owner.StateChanged += OnOwnerChanged;
        backdrop.Closed += (_, _) =>
        {
            owner.LocationChanged -= OnOwnerChanged;
            owner.SizeChanged -= OnOwnerChanged;
            owner.StateChanged -= OnOwnerChanged;
        };

        void OnOwnerChanged(object? sender, EventArgs e) => UpdateBounds();

        backdrop.SourceInitialized += (_, _) =>
        {
            var hwnd = new WindowInteropHelper(backdrop).Handle;
            var style = GetWindowLong(hwnd, GwlExStyle);
            SetWindowLong(hwnd, GwlExStyle, style | WsExNoActivate | WsExToolWindow);
        };
        return backdrop;
    }

    /// <summary>
    /// Creates a WinForms veil for a native owner window. Returned visible by the
    /// caller through <c>Show(owner)</c> or an <c>IWin32Window</c> wrapper; the
    /// form is not a taskbar window, never activates and follows the owner bounds.
    /// </summary>
    internal static System.Windows.Forms.Form? CreateNativeBackdrop(IntPtr ownerHandle)
    {
        if (ownerHandle == IntPtr.Zero
            || !User32.IsWindowVisible(ownerHandle)
            || User32.IsIconic(ownerHandle))
            return null;
        return new NativeOwnerBackdrop(ownerHandle);
    }

    private sealed class OwnerHandleWindow : System.Windows.Forms.IWin32Window
    {
        public OwnerHandleWindow(IntPtr handle) => Handle = handle;
        public IntPtr Handle { get; }
    }

    private sealed class NativeOwnerBackdrop : System.Windows.Forms.Form
    {
        private readonly IntPtr _ownerHandle;
        private readonly System.Windows.Forms.Control? _ownerControl;
        private readonly System.Windows.Forms.Timer _syncTimer;
        private readonly EventHandler _ownerChanged;
        private bool _cleanedUp;

        internal NativeOwnerBackdrop(IntPtr ownerHandle)
        {
            _ownerHandle = ownerHandle;
            _ownerControl = System.Windows.Forms.Control.FromHandle(ownerHandle);
            AutoScaleMode = System.Windows.Forms.AutoScaleMode.None;
            FormBorderStyle = System.Windows.Forms.FormBorderStyle.None;
            StartPosition = System.Windows.Forms.FormStartPosition.Manual;
            ShowInTaskbar = false;
            TopMost = (User32.GetWindowLongA(ownerHandle, User32.GWL_EXSTYLE) & User32.WS_EX_TOPMOST) != 0;
            BackColor = System.Drawing.Color.Black;
            Opacity = DimAlpha;
            DoubleBuffered = true;
            _ownerChanged = (_, _) => SyncBounds();

            if (_ownerControl is not null)
            {
                _ownerControl.Move += _ownerChanged;
                _ownerControl.Resize += _ownerChanged;
                _ownerControl.SizeChanged += _ownerChanged;
                _ownerControl.LocationChanged += _ownerChanged;
                _ownerControl.VisibleChanged += _ownerChanged;
            }

            // Covers owners that are not WinForms controls or move through Win32 calls
            // that do not raise Control events.
            _syncTimer = new System.Windows.Forms.Timer { Interval = 50 };
            _syncTimer.Tick += _ownerChanged;
            _syncTimer.Start();
            SyncBounds();
        }

        protected override bool ShowWithoutActivation => true;

        protected override System.Windows.Forms.CreateParams CreateParams
        {
            get
            {
                var parameters = base.CreateParams;
                parameters.ExStyle |= User32.WS_EX_NOACTIVATE | User32.WS_EX_TOOLWINDOW;
                return parameters;
            }
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            try { Dwm.TrySetWindowCornerPreference(Handle, Dwm.DWMWCP_DONOTROUND); } catch { }
            SyncBounds();
        }

        protected override void OnFormClosed(System.Windows.Forms.FormClosedEventArgs e)
        {
            CleanupOwnerTracking();
            base.OnFormClosed(e);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
                CleanupOwnerTracking();
            base.Dispose(disposing);
        }

        private void CleanupOwnerTracking()
        {
            if (_cleanedUp)
                return;
            _cleanedUp = true;
            _syncTimer.Stop();
            _syncTimer.Dispose();
            if (_ownerControl is not null)
            {
                _ownerControl.Move -= _ownerChanged;
                _ownerControl.Resize -= _ownerChanged;
                _ownerControl.SizeChanged -= _ownerChanged;
                _ownerControl.LocationChanged -= _ownerChanged;
                _ownerControl.VisibleChanged -= _ownerChanged;
            }
        }

        private void SyncBounds()
        {
            if (IsDisposed || Disposing)
                return;
            if (!User32.IsWindowVisible(_ownerHandle) || User32.IsIconic(_ownerHandle))
                return;

            System.Drawing.Rectangle bounds;
            if (User32.IsZoomed(_ownerHandle))
            {
                bounds = System.Windows.Forms.Screen.FromHandle(_ownerHandle).Bounds;
            }
            else if (User32.GetWindowRect(_ownerHandle, out var rect))
            {
                bounds = new System.Drawing.Rectangle(rect.Left, rect.Top, rect.Width, rect.Height);
            }
            else
            {
                return;
            }

            if (Bounds != bounds)
                Bounds = bounds;
        }
    }

    private const int GwlExStyle = -20;
    private const int WsExNoActivate = 0x08000000;
    private const int WsExToolWindow = 0x00000080;

    [DllImport("user32.dll", EntryPoint = "GetWindowLong")]
    private static extern int GetWindowLong(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll", EntryPoint = "SetWindowLong")]
    private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);
}
