using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using MediaBrushes = System.Windows.Media.Brushes;
using MediaColor = System.Windows.Media.Color;

namespace CyberSnap.UI;

/// <summary>
/// Plain translucent black veil behind modal dialogs, matching the suite modal
/// standard: about 52% in dark themes and 36% in light themes, no DWM acrylic or
/// blur pass. The veil is an owned, non-activating window that follows the owner
/// and closes with the modal it accompanies.
/// </summary>
internal static class ModalBackdrop
{
    internal static double DimAlpha => Theme.IsDark ? 0.52 : 0.36;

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

    private const int GwlExStyle = -20;
    private const int WsExNoActivate = 0x08000000;
    private const int WsExToolWindow = 0x00000080;

    [DllImport("user32.dll", EntryPoint = "GetWindowLong")]
    private static extern int GetWindowLong(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll", EntryPoint = "SetWindowLong")]
    private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);
}
