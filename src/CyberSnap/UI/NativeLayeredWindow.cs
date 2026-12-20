using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using CyberSnap.Native;
using CyberSnap.Services;

namespace CyberSnap.UI;

/// <summary>
/// Plain solid-black layered Win32 window used for temporary veils and modal
/// backdrops. Registering a black window class and applying the layered alpha
/// while the window is still hidden keeps the first presented frame dark; a
/// WinForms Form with Opacity under WS_EX_NOACTIVATE presented an unpainted
/// white frame first, which caused a visible near-white flash.
/// </summary>
internal sealed class NativeLayeredWindow : NativeWindow, IDisposable
{
    private const int WsPopup = unchecked((int)0x80000000);
    private const uint LwaAlpha = 0x02;
    private const int CsHRedraw = 0x0002;
    private const int CsVRedraw = 0x0001;
    private const int BlackBrushStockObject = 4;
    private const int ErrorClassAlreadyExists = 1410;
    private const int WmLeftButtonDown = 0x0201;
    private const int WmLeftButtonDoubleClick = 0x0203;
    private const string NativeWindowClassName = "CyberSnap.NativeLayeredVeil";

    private static readonly object NativeClassSync = new();
    private static bool _nativeClassRegistered;
    private static WndProcDelegate? _nativeWndProc;

    private readonly bool _topMost;
    private double _opacity;
    private System.Drawing.Rectangle _bounds;
    private bool _disposed;

    internal NativeLayeredWindow(
        IntPtr ownerHandle,
        System.Drawing.Rectangle bounds,
        double opacity,
        bool topMost,
        bool clickThrough)
    {
        EnsureNativeWindowClass();
        _bounds = bounds;
        _opacity = Math.Clamp(opacity, 0, 1);
        _topMost = topMost;

        int exStyle = User32.WS_EX_LAYERED | User32.WS_EX_NOACTIVATE | User32.WS_EX_TOOLWINDOW;
        if (clickThrough)
            exStyle |= User32.WS_EX_TRANSPARENT;

        IntPtr handle = CreateWindowExW(
            exStyle,
            NativeWindowClassName,
            string.Empty,
            WsPopup,
            bounds.X,
            bounds.Y,
            bounds.Width,
            bounds.Height,
            ownerHandle,
            IntPtr.Zero,
            Kernel32.GetModuleHandle(null),
            IntPtr.Zero);
        if (handle == IntPtr.Zero)
            throw new Win32Exception(Marshal.GetLastWin32Error(), "Native layered window could not be created.");

        AssignHandle(handle);
        ApplyOpacity();
    }

    internal event EventHandler? MouseDown;

    internal bool IsDisposed => _disposed;

    internal bool Visible =>
        !_disposed && Handle != IntPtr.Zero && User32.IsWindow(Handle) && User32.IsWindowVisible(Handle);

    internal double Opacity
    {
        get => _opacity;
        set
        {
            double clamped = Math.Clamp(value, 0, 1);
            if (Math.Abs(_opacity - clamped) < 0.0001)
                return;
            _opacity = clamped;
            if (!_disposed && Handle != IntPtr.Zero && User32.IsWindow(Handle))
                ApplyOpacity();
        }
    }

    internal System.Drawing.Rectangle Bounds
    {
        get => _bounds;
        set
        {
            if (_bounds == value)
                return;
            _bounds = value;
            if (!_disposed && Handle != IntPtr.Zero && User32.IsWindow(Handle))
            {
                User32.SetWindowPos(Handle, IntPtr.Zero, value.X, value.Y, value.Width, value.Height,
                    User32.SWP_NOZORDER | User32.SWP_NOACTIVATE | User32.SWP_NOOWNERZORDER);
            }
        }
    }

    internal void Show()
    {
        if (_disposed || Handle == IntPtr.Zero || !User32.IsWindow(Handle))
            return;

        ApplyOpacity();
        User32.ShowWindow(Handle, User32.SW_SHOWNOACTIVATE);
        if (_topMost)
        {
            User32.SetWindowPos(Handle, User32.HWND_TOPMOST, 0, 0, 0, 0,
                User32.SWP_NOMOVE | User32.SWP_NOSIZE | User32.SWP_NOACTIVATE);
        }
        else
        {
            User32.SetWindowPos(Handle, IntPtr.Zero, 0, 0, 0, 0,
                User32.SWP_NOMOVE | User32.SWP_NOSIZE | User32.SWP_NOACTIVATE | User32.SWP_NOZORDER);
        }
    }

    internal void Hide()
    {
        if (_disposed || Handle == IntPtr.Zero || !User32.IsWindow(Handle))
            return;
        User32.ShowWindow(Handle, User32.SW_HIDE);
    }

    internal void Close()
    {
        if (_disposed)
            return;
        _disposed = true;
        IntPtr handle = Handle;
        try
        {
            if (handle != IntPtr.Zero && User32.IsWindow(handle))
                User32.DestroyWindow(handle);
        }
        catch (Exception ex)
        {
            AppDiagnostics.LogWarning("layered-window.close", ex.Message, ex);
        }
        try { ReleaseHandle(); } catch { }
    }

    public void Dispose() => Close();

    protected override void WndProc(ref Message m)
    {
        if (m.Msg is WmLeftButtonDown or WmLeftButtonDoubleClick)
            MouseDown?.Invoke(this, EventArgs.Empty);
        base.WndProc(ref m);
    }

    private void ApplyOpacity()
    {
        if (Handle == IntPtr.Zero)
            return;
        byte alpha = (byte)Math.Round(_opacity * 255);
        if (!SetLayeredWindowAttributes(Handle, 0, alpha, LwaAlpha))
            throw new Win32Exception(Marshal.GetLastWin32Error(), "Layered window opacity could not be applied.");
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
                lpszClassName = NativeWindowClassName
            };
            if (RegisterClassExW(ref windowClass) == 0)
            {
                int error = Marshal.GetLastWin32Error();
                if (error != ErrorClassAlreadyExists)
                    throw new Win32Exception(error, "Native layered window class could not be registered.");
            }
            _nativeClassRegistered = true;
        }
    }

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
