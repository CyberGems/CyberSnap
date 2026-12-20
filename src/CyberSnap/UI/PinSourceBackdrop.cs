using CyberSnap.Capture;
using CyberSnap.Native;

namespace CyberSnap.UI;

/// <summary>
/// Temporary desktop veil behind the Pin source chooser, in physical pixels.
/// It uses the shared layered Win32 window so the veil never flashes an
/// unpainted white frame before the chooser appears.
/// </summary>
internal sealed class PinSourceBackdrop : IDisposable
{
    private const double VeilOpacity = 0.40;
    private readonly NativeLayeredWindow _window;

    internal PinSourceBackdrop()
    {
        var bounds = ScreenCapture.GetVirtualScreenBounds();
        _window = new NativeLayeredWindow(IntPtr.Zero, bounds, VeilOpacity, topMost: true, clickThrough: false);
        _window.MouseDown += (_, _) => MouseDown?.Invoke(this, EventArgs.Empty);
        try { Dwm.TrySetWindowCornerPreference(_window.Handle, Dwm.DWMWCP_DONOTROUND); } catch { }
        CaptureWindowExclusion.Apply(_window.Handle);
    }

    internal event EventHandler? MouseDown;

    internal IntPtr Handle => _window.Handle;
    internal bool IsDisposed => _window.IsDisposed;
    internal double Opacity => _window.Opacity;

    internal bool Visible
    {
        get => _window.Visible;
        set
        {
            if (value)
                Show();
            else
                _window.Hide();
        }
    }

    internal void Show()
    {
        if (_window.IsDisposed)
            return;
        var bounds = ScreenCapture.GetVirtualScreenBounds();
        _window.Bounds = bounds;
        _window.Show();
    }

    internal void Close()
    {
        CaptureWindowExclusion.Unregister(_window.Handle);
        _window.Close();
    }

    public void Dispose()
    {
        CaptureWindowExclusion.Unregister(_window.Handle);
        _window.Dispose();
    }
}
