using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace CyberSnap.Helpers;

/// <summary>
/// Positions the IME composition/candidate window at the painted caret of the
/// editor's off-screen text input, so CJK input does not use the field's
/// off-screen window location.
/// </summary>
internal static class ImeComposition
{
    private const int CfsPoint = 0x0002;

    [StructLayout(LayoutKind.Sequential)]
    private struct CompositionForm
    {
        public int dwStyle;
        public Point ptCurrentPos;
        public RECT rcArea;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT
    {
        public int Left, Top, Right, Bottom;
    }

    [DllImport("imm32.dll")]
    private static extern IntPtr ImmGetContext(IntPtr hWnd);

    [DllImport("imm32.dll")]
    private static extern bool ImmReleaseContext(IntPtr hWnd, IntPtr hIMC);

    [DllImport("imm32.dll")]
    private static extern bool ImmSetCompositionWindow(IntPtr hIMC, ref CompositionForm form);

    public static void PositionAt(Control control, Point screenPoint)
    {
        if (control is null || !control.IsHandleCreated || control.IsDisposed)
            return;

        try
        {
            var hImc = ImmGetContext(control.Handle);
            if (hImc == IntPtr.Zero)
                return;
            try
            {
                var origin = control.PointToScreen(Point.Empty);
                var form = new CompositionForm
                {
                    dwStyle = CfsPoint,
                    ptCurrentPos = new Point(screenPoint.X - origin.X, screenPoint.Y - origin.Y),
                };
                ImmSetCompositionWindow(hImc, ref form);
            }
            finally
            {
                ImmReleaseContext(control.Handle, hImc);
            }
        }
        catch
        {
            // IME is optional; never break editing if imm32 is unavailable.
        }
    }
}
