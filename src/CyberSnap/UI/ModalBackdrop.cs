using System.ComponentModel;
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
        NativeOwnerBackdrop? backdrop = null;
        try
        {
            backdrop = CreateNativeBackdrop(ownerHandle);
            backdrop?.Show();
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
    /// Creates a plain layered Win32 window for a native owner. A WinForms Form was
    /// used before, but its first presented frame is an unpainted white surface
    /// under WS_EX_NOACTIVATE, which caused a visible near-white flash before the
    /// modal appeared. Registering a black window class and setting the layered
    /// alpha while the window is still hidden avoids that first white frame.
    /// </summary>
    internal static NativeOwnerBackdrop? CreateNativeBackdrop(IntPtr ownerHandle)
    {
        if (ownerHandle == IntPtr.Zero
            || !User32.IsWindowVisible(ownerHandle)
            || User32.IsIconic(ownerHandle))
            return null;
        return new NativeOwnerBackdrop(ownerHandle);
    }

    internal sealed class NativeOwnerBackdrop : IDisposable
    {
        private readonly IntPtr _ownerHandle;
        private readonly System.Windows.Forms.Control? _ownerControl;
        private readonly System.Windows.Forms.Timer _syncTimer;
        private readonly EventHandler _ownerChanged;
        private readonly IntPtr _handle;
        private readonly bool _ownerTopMost;
        private double _opacity;
        private System.Drawing.Rectangle _bounds;
        private bool _cleanedUp;
        private bool _closed;

        internal NativeOwnerBackdrop(IntPtr ownerHandle)
        {
            _ownerHandle = ownerHandle;
            _ownerControl = System.Windows.Forms.Control.FromHandle(ownerHandle);
            _ownerTopMost = (User32.GetWindowLongA(ownerHandle, User32.GWL_EXSTYLE) & User32.WS_EX_TOPMOST) != 0;
            _opacity = DimAlpha;
            _bounds = ComputeBounds(ownerHandle);
            _ownerChanged = (_, _) => SyncBounds();

            EnsureNativeWindowClass();
            _handle = CreateWindowExW(
                User32.WS_EX_LAYERED | User32.WS_EX_NOACTIVATE | User32.WS_EX_TOOLWINDOW | User32.WS_EX_TRANSPARENT,
                NativeVeilClassName,
                string.Empty,
                WsPopup,
                _bounds.X,
                _bounds.Y,
                _bounds.Width,
                _bounds.Height,
                ownerHandle,
                IntPtr.Zero,
                Kernel32.GetModuleHandle(null),
                IntPtr.Zero);
            if (_handle == IntPtr.Zero)
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Modal backdrop window could not be created.");

            ApplyOpacity();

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
        }

        internal IntPtr Handle => _handle;
        internal bool IsDisposed => _closed;
        internal bool ShowInTaskbar => false;
        internal bool Visible => !_closed && _handle != IntPtr.Zero && User32.IsWindow(_handle) && User32.IsWindowVisible(_handle);
        internal int Left => _bounds.X;
        internal int Top => _bounds.Y;
        internal int Width => _bounds.Width;
        internal int Height => _bounds.Height;

        internal double Opacity
        {
            get => _opacity;
            set
            {
                double clamped = Math.Clamp(value, 0, 1);
                if (Math.Abs(_opacity - clamped) < 0.0001)
                    return;
                _opacity = clamped;
                if (!_closed && _handle != IntPtr.Zero && User32.IsWindow(_handle))
                    ApplyOpacity();
            }
        }

        internal void Show()
        {
            if (_closed || _handle == IntPtr.Zero)
                return;

            SyncBounds();
            User32.ShowWindow(_handle, User32.SW_SHOWNOACTIVATE);
            if (_ownerTopMost)
                User32.SetWindowPos(_handle, User32.HWND_TOPMOST, 0, 0, 0, 0,
                    User32.SWP_NOMOVE | User32.SWP_NOSIZE | User32.SWP_NOACTIVATE);
            else
                User32.SetWindowPos(_handle, IntPtr.Zero, 0, 0, 0, 0,
                    User32.SWP_NOMOVE | User32.SWP_NOSIZE | User32.SWP_NOACTIVATE | User32.SWP_NOZORDER);
            try { Dwm.TrySetWindowCornerPreference(_handle, Dwm.DWMWCP_DONOTROUND); } catch { }
            _syncTimer.Start();
        }

        internal void Close()
        {
            if (_closed)
                return;
            _closed = true;
            CleanupOwnerTracking();
            try
            {
                if (_handle != IntPtr.Zero && User32.IsWindow(_handle))
                    User32.DestroyWindow(_handle);
            }
            catch (Exception ex)
            {
                AppDiagnostics.LogWarning("modal.backdrop.close", ex.Message, ex);
            }
        }

        public void Dispose() => Close();

        private void ApplyOpacity()
        {
            byte alpha = (byte)Math.Round(_opacity * 255);
            if (!SetLayeredWindowAttributes(_handle, 0, alpha, LwaAlpha))
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Modal backdrop opacity could not be applied.");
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
            if (_closed || _handle == IntPtr.Zero || !User32.IsWindow(_handle))
                return;
            if (!User32.IsWindowVisible(_ownerHandle) || User32.IsIconic(_ownerHandle))
                return;

            var bounds = ComputeBounds(_ownerHandle);
            if (bounds.IsEmpty || bounds == _bounds)
                return;

            _bounds = bounds;
            User32.SetWindowPos(_handle, IntPtr.Zero, bounds.X, bounds.Y, bounds.Width, bounds.Height,
                User32.SWP_NOZORDER | User32.SWP_NOACTIVATE | User32.SWP_NOOWNERZORDER);
        }

        private static System.Drawing.Rectangle ComputeBounds(IntPtr ownerHandle)
        {
            if (User32.IsZoomed(ownerHandle))
                return System.Windows.Forms.Screen.FromHandle(ownerHandle).Bounds;
            if (User32.GetWindowRect(ownerHandle, out var rect))
                return new System.Drawing.Rectangle(rect.Left, rect.Top, rect.Width, rect.Height);
            return System.Drawing.Rectangle.Empty;
        }
    }

    private const int GwlExStyle = -20;
    private const int WsExNoActivate = 0x08000000;
    private const int WsExToolWindow = 0x00000080;
    private const int WsPopup = unchecked((int)0x80000000);
    private const uint LwaAlpha = 0x02;
    private const int CsHRedraw = 0x0002;
    private const int CsVRedraw = 0x0001;
    private const int BlackBrushStockObject = 4;
    private const int ErrorClassAlreadyExists = 1410;
    private const string NativeVeilClassName = "CyberSnap.ModalBackdrop.NativeVeil";

    private static readonly object NativeClassSync = new();
    private static bool _nativeClassRegistered;
    private static WndProcDelegate? _nativeWndProc;

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate IntPtr WndProcDelegate(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WndClassEx
    {
        public int cbSize;
        public uint style;
        public WndProcDelegate lpfnWndProc;
        public int cbClsExtra;
        public int cbWndExtra;
        public IntPtr hInstance;
        public IntPtr hIcon;
        public IntPtr hCursor;
        public IntPtr hbrBackground;
        public string? lpszMenuName;
        public string lpszClassName;
        public IntPtr hIconSm;
    }

    private static void EnsureNativeWindowClass()
    {
        lock (NativeClassSync)
        {
            if (_nativeClassRegistered)
                return;

            _nativeWndProc = DefWindowProcW;
            var windowClass = new WndClassEx
            {
                cbSize = Marshal.SizeOf<WndClassEx>(),
                style = CsHRedraw | CsVRedraw,
                lpfnWndProc = _nativeWndProc,
                hInstance = Kernel32.GetModuleHandle(null),
                hbrBackground = GetStockObject(BlackBrushStockObject),
                lpszClassName = NativeVeilClassName
            };
            if (RegisterClassExW(ref windowClass) == 0)
            {
                int error = Marshal.GetLastWin32Error();
                if (error != ErrorClassAlreadyExists)
                    throw new Win32Exception(error, "Modal backdrop window class could not be registered.");
            }
            _nativeClassRegistered = true;
        }
    }

    [DllImport("user32.dll", EntryPoint = "GetWindowLong")]
    private static extern int GetWindowLong(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll", EntryPoint = "SetWindowLong")]
    private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetLayeredWindowAttributes(IntPtr hWnd, uint crKey, byte bAlpha, uint dwFlags);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern ushort RegisterClassExW(ref WndClassEx lpwcx);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CreateWindowExW(
        int dwExStyle,
        string lpClassName,
        string lpWindowName,
        int dwStyle,
        int x,
        int y,
        int nWidth,
        int nHeight,
        IntPtr hWndParent,
        IntPtr hMenu,
        IntPtr hInstance,
        IntPtr lpParam);

    [DllImport("user32.dll")]
    private static extern IntPtr DefWindowProcW(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

    [DllImport("gdi32.dll")]
    private static extern IntPtr GetStockObject(int i);
}
