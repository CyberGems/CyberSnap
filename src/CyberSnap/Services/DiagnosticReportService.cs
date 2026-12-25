using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using CyberSnap.Capture;
using CyberSnap.Models;
using CyberSnap.Native;
using CyberSnap.UI;
using Forms = System.Windows.Forms;

namespace CyberSnap.Services;

public static class DiagnosticReportService
{
    public static string Build(AppSettings settings, Window? ownerWindow = null, IntPtr ownerHandle = default)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var (screen, pixelsPerInch, scalePercent) = ResolveDisplay(ownerWindow, ownerHandle);
        var ffmpeg = VideoRecorder.FindFfmpeg();
        var themeSetting = settings.ThemeMode.ToString();
        var themeEffective = Theme.IsGray ? "grayscale" : Theme.IsDark ? "dark" : "light";
        var install = InstallService.IsInstalled() ? "installed" : "portable or development";

        return string.Join(Environment.NewLine,
            "CyberSnap diagnostic report",
            "",
            $"- Version: {UpdateService.GetCurrentVersionLabel()}",
            $"- Install: {install}",
            $"- OS: {RuntimeInformation.OSDescription}",
            $"- Display: {screen.Bounds.Width}x{screen.Bounds.Height} at ({screen.Bounds.X}, {screen.Bounds.Y}), DPI {pixelsPerInch:0} ({scalePercent:0}%)",
            $"- Language: {settings.InterfaceLanguage} (resolved {LocalizationService.CurrentLanguageCode})",
            $"- Theme: {themeSetting} (effective {themeEffective})",
            $"- Check for updates on startup: {OnOff(settings.AutoCheckForUpdates)}",
            $"- Suite suggestions: {OnOff(settings.ShowSuiteRecommendations)}",
            $"- FFmpeg: {(string.IsNullOrWhiteSpace(ffmpeg) ? "not found" : ffmpeg)}",
            $"- Runtime: {RuntimeInformation.FrameworkDescription}",
            $"- Local time: {DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss zzz} ({TimeZoneInfo.Local.DisplayName})");
    }

    public static bool Copy(AppSettings settings, Window? ownerWindow = null, IntPtr ownerHandle = default)
    {
        try
        {
            ClipboardService.CopyTextToClipboard(Build(settings, ownerWindow, ownerHandle));
            return true;
        }
        catch (Exception ex)
        {
            AppDiagnostics.LogError("diagnostics.copy", ex);
            return false;
        }
    }

    private static (Forms.Screen Screen, double PixelsPerInch, double ScalePercent) ResolveDisplay(
        Window? ownerWindow, IntPtr ownerHandle)
    {
        try
        {
            Forms.Screen? screen = null;
            double pixelsPerInch = 96;
            double scalePercent = 100;
            if (ownerWindow is not null)
            {
                var handle = ownerHandle != IntPtr.Zero
                    ? ownerHandle
                    : new WindowInteropHelper(ownerWindow).Handle;
                if (handle != IntPtr.Zero)
                    screen = Forms.Screen.FromHandle(handle);
                var dpi = VisualTreeHelper.GetDpi(ownerWindow);
                if (dpi.PixelsPerInchX > 0 && dpi.DpiScaleX > 0)
                {
                    pixelsPerInch = dpi.PixelsPerInchX;
                    scalePercent = dpi.DpiScaleX * 100;
                }
                else if (handle != IntPtr.Zero)
                {
                    ReadNativeDpi(handle, ref pixelsPerInch, ref scalePercent);
                }
            }
            else if (ownerHandle != IntPtr.Zero)
            {
                screen = Forms.Screen.FromHandle(ownerHandle);
                ReadNativeDpi(ownerHandle, ref pixelsPerInch, ref scalePercent);
            }

            if (screen is null)
            {
                var point = Forms.Cursor.Position;
                screen = Forms.Screen.FromPoint(point);
                var (scaleX, _) = PopupWindowHelper.GetScaleForPoint(point);
                if (scaleX > 0)
                {
                    pixelsPerInch = 96 * scaleX;
                    scalePercent = scaleX * 100;
                }
            }

            return (screen, pixelsPerInch, scalePercent);
        }
        catch
        {
            var point = Forms.Cursor.Position;
            return (Forms.Screen.FromPoint(point), 96, 100);
        }
    }

    private static void ReadNativeDpi(IntPtr handle, ref double pixelsPerInch, ref double scalePercent)
    {
        uint dpi = Native.User32.GetDpiForWindow(handle);
        if (dpi == 0)
            return;
        pixelsPerInch = dpi;
        scalePercent = dpi / 96.0 * 100;
    }

    private static string OnOff(bool value) => value ? "on" : "off";
}
