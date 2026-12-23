using System.Drawing;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using Theme = CyberSnap.UI.Theme;

namespace CyberSnap.Helpers;

/// <summary>
/// Shared visual tokens for the capture chrome, pickers, and other floating surfaces.
/// Keeps spacing, typography, and icon sizing aligned across the app.
/// </summary>
public static class UiChrome
{
    public const int SurfacePadding = 10;
    public const int SurfaceGap = 8;
    public const int SurfaceRadius = 8;

    public const int ToolbarHeight = 48;
    public const int ToolbarButtonSize = 36;
    public const int ToolbarButtonSpacing = 3;
    public const int ToolbarTopMargin = 14;
    public const int ToolbarGroupGap = 10;
    public const int ToolbarInnerPadding = 8;
    public const int ToolbarFlyoutPadding = 7;
    public const float ToolbarCornerRadius = 8f;

    public const int PopupMargin = 20;
    public const int PopupGap = 8;
    public const int PopupRadius = 8;

    public const float IconGlyphSize = 15f;
    public const float ChromeBodySize = 9.5f;
    public const float ChromeBodyBoldSize = 10f;
    public const float ChromeSmallSize = 8.25f;
    public const float ChromeTitleSize = 11f;
    public const float ChromeHintSize = 13f;
    public const string DefaultFontFamily = "Segoe UI";

    // Real LayoutTransform factor (matches CyberSnap.UI.UiScale). Default 1.1 = Settings "100%".
    public static double UiScale { get; private set; } = 1.1;

    public static void SetUiScale(double scale)
        => UiScale = Math.Clamp(double.IsFinite(scale) ? scale : 1.1, 1.0, 1.4);

    public static int ScaleInt(int value)
        => Math.Max(1, (int)Math.Round(value * UiScale, MidpointRounding.AwayFromZero));

    public static float ScaleFloat(float value)
        => (float)(value * UiScale);

    public static int ScaledSurfacePadding => ScaleInt(SurfacePadding);
    public static int ScaledSurfaceGap => ScaleInt(SurfaceGap);
    public static int ScaledSurfaceRadius => ScaleInt(SurfaceRadius);
    public static int ScaledToolbarHeight => ScaleInt(ToolbarHeight);
    public static int ScaledToolbarButtonSize => ScaleInt(ToolbarButtonSize);
    public static int ScaledToolbarButtonSpacing => ScaleInt(ToolbarButtonSpacing);
    public static int ScaledToolbarTopMargin => ScaleInt(ToolbarTopMargin);
    public static int ScaledToolbarGroupGap => ScaleInt(ToolbarGroupGap);
    public static int ScaledToolbarInnerPadding => ScaleInt(ToolbarInnerPadding);
    public static int ScaledToolbarFlyoutPadding => ScaleInt(ToolbarFlyoutPadding);
    public static float ScaledToolbarCornerRadius => ScaleFloat(ToolbarCornerRadius);
    public static int ScaledPopupMargin => ScaleInt(PopupMargin);
    public static int ScaledPopupGap => ScaleInt(PopupGap);
    public static int ScaledPopupRadius => ScaleInt(PopupRadius);

    private static FontFamily? _fontFamily;
    public static FontFamily FontFamily =>
        _fontFamily ??= TryCreateFontFamily(PreferredFamilyName) ?? TryCreateFontFamily(FallbackFamilyName) ?? SystemFonts.DefaultFont.FontFamily;

    public static Font ChromeFont(float size = ChromeBodySize, FontStyle style = FontStyle.Regular)
    {
        try
        {
            return new Font(FontFamily.Name, ScaleFloat(size), style);
        }
        catch
        {
            return new Font(FallbackFamilyName, ScaleFloat(size), style);
        }
    }

    public static bool IsDark => Theme.IsDark;
    public static bool IsGray => Theme.IsGray;
    public static string PreferredFamilyName => "Segoe UI Variable Text";
    public static string FallbackFamilyName => "Segoe UI";

    // Surface tokens live in Theme.cs so WPF and GDI+ surfaces share one palette.
    public static System.Drawing.Color SurfaceWindowBackground => ToDrawingColor(Theme.CaptureWindowBackground);
    public static System.Drawing.Color SurfaceBackground => ToDrawingColor(Theme.CaptureSurfaceBackground);
    public static System.Drawing.Color SurfaceElevated => ToDrawingColor(Theme.CaptureSurfaceElevated);
    public static System.Drawing.Color SurfaceBorder => ToDrawingColor(Theme.CaptureSurfaceBorder);
    public static System.Drawing.Color SurfaceBorderStrong => ToDrawingColor(Theme.CaptureSurfaceBorderStrong);
    public static System.Drawing.Color SurfaceBorderSubtle => ToDrawingColor(Theme.CaptureSurfaceBorderSubtle);
    public static System.Drawing.Color SurfaceTextPrimary => ToDrawingColor(Theme.CaptureTextPrimary);
    public static System.Drawing.Color SurfaceTextSecondary => ToDrawingColor(Theme.CaptureTextSecondary);
    public static System.Drawing.Color SurfaceTextMuted => ToDrawingColor(Theme.CaptureTextMuted);
    public static System.Drawing.Color SurfaceHover => ToDrawingColor(Theme.SelectionBg);
    public static System.Drawing.Color SurfacePill => ToDrawingColor(Theme.CaptureSurfacePill);
    public static System.Drawing.Color SurfaceTier1 => ToDrawingColor(Theme.CaptureSurfaceTier1);
    public static System.Drawing.Color SurfaceTier2 => ToDrawingColor(Theme.CaptureSurfaceTier2);
    public static System.Drawing.Color SurfaceTooltip => ToDrawingColor(Theme.CaptureSurfaceTooltip);
    /// <summary>Keycap chrome shared with the in-app HotkeyBadge: faint well plus hairline.</summary>
    public static System.Drawing.Color KeycapBackground => ToDrawingColor(Theme.KeycapBackground);
    public static System.Drawing.Color KeycapBorder => ToDrawingColor(Theme.KeycapBorder);
    internal static Color ToDrawingColor(System.Windows.Media.Color color) =>
        Color.FromArgb(color.A, color.R, color.G, color.B);

    internal static (Color Base, Color Alternate) CheckerboardColors
    {
        get
        {
            var (baseColor, alternate) = Theme.CheckerboardColors;
            return (ToDrawingColor(baseColor), ToDrawingColor(alternate));
        }
    }

    public static System.Drawing.Color AccentColor =>
        ToDrawingColor(Theme.Accent);

    public static System.Drawing.Color AccentTier2 =>
        ToDrawingColor(Theme.CaptureAccentTier2);

    public static System.Drawing.Color GifAccentColor =>
        ToDrawingColor(Theme.CaptureGifAccent);

    public static System.Drawing.Color SelectionBracketColor => AccentColor;

    // Destructive-action accent (cancel/discard). Matches the menu's danger red so the X reads as "not a tool".
    public static System.Drawing.Color SurfaceDanger => ToDrawingColor(Theme.CaptureDanger);
    public static System.Drawing.Color SurfaceShadow => ToDrawingColor(Theme.CaptureShadow);
    public static System.Drawing.Color SurfaceDimOverlay => ToDrawingColor(Theme.CaptureDimOverlay);
    public static System.Drawing.Color SurfaceSelectionOverlay => ToDrawingColor(Theme.CaptureSelectionOverlay);
    public static System.Drawing.Color OverlayBlack => ToDrawingColor(Theme.OverlayBlack);
    public static System.Drawing.Color OverlayWhite => ToDrawingColor(Theme.OverlayWhite);
    public static System.Drawing.Color Transparent => ToDrawingColor(Theme.Transparent);

    // ─── Monitor refresh rate ────────────────────────────────────────

    /// <summary>Milliseconds per frame for the primary monitor's refresh rate.</summary>
    public static int FrameIntervalMs { get; private set; } = 16;

    /// <summary>The detected refresh rate in Hz (e.g. 60, 144, 240).</summary>
    public static int RefreshRateHz { get; private set; } = 60;

    /// <summary>
    /// Queries the primary monitor's refresh rate via EnumDisplaySettings.
    /// Call once at app startup. Safe to call multiple times (just updates cached values).
    /// </summary>
    public static void DetectRefreshRate()
    {
        try
        {
            var dm = new DEVMODE();
            dm.dmSize = (short)Marshal.SizeOf(dm);
            if (EnumDisplaySettings(null, -1 /* ENUM_CURRENT_SETTINGS */, ref dm) && dm.dmDisplayFrequency > 0)
            {
                RefreshRateHz = dm.dmDisplayFrequency;
                FrameIntervalMs = Math.Max(1, (int)Math.Round(1000.0 / RefreshRateHz));
            }
        }
        catch
        {
            // Fall back to 60 Hz defaults
        }
    }

    [DllImport("user32.dll", CharSet = CharSet.Auto)]
    private static extern bool EnumDisplaySettings(string? deviceName, int modeNum, ref DEVMODE devMode);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
    private struct DEVMODE
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string dmDeviceName;
        public short dmSpecVersion, dmDriverVersion;
        public short dmSize, dmDriverExtra;
        public int dmFields;
        public int dmPositionX, dmPositionY;
        public int dmDisplayOrientation, dmDisplayFixedOutput;
        public short dmColor, dmDuplex, dmYResolution, dmTTOption, dmCollate;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string dmFormName;
        public short dmLogPixels;
        public int dmBitsPerPel, dmPelsWidth, dmPelsHeight;
        public int dmDisplayFlags, dmDisplayFrequency;
        public int dmICMMethod, dmICMIntent, dmMediaType, dmDitherType;
        public int dmReserved1, dmReserved2, dmPanningWidth, dmPanningHeight;
    }

    public static float EaseOutCubic(float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        return 1f - MathF.Pow(1f - t, 3f);
    }

    public static float EaseInCubic(float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        return t * t * t;
    }

    private static FontFamily? TryCreateFontFamily(string name)
    {
        try { return new FontFamily(name); }
        catch { return null; }
    }
}
