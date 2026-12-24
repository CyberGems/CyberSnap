using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Windows.Forms;
using CyberSnap.Capture;
using CyberSnap.Helpers;
using CyberSnap.Services;
using CyberSnap.UI.Controls;

namespace CyberSnap.UI.Editor;

internal static class EditorColors
{
    public static bool IsDark => CyberSnap.UI.Theme.IsDark;
    public static bool IsGray => CyberSnap.UI.Theme.IsGray;

    private static Color FromTheme(System.Windows.Media.Color color) =>
        Color.FromArgb(color.A, color.R, color.G, color.B);

    // The editor chrome reads the same tokens as the rest of the app, so a tint
    // or theme change reaches every surface instead of leaving the default cyan.
    public static Color BgPrimary => FromTheme(Theme.BgPrimary);
    public static Color BgSecondary => FromTheme(Theme.BgSecondary);
    public static Color BgCard => FromTheme(Theme.BgCard);
    public static Color BgHover => FromTheme(Theme.BgHover);
    // The checkerboard and canvas surround stay neutral and do not take the accent.
    public static Color CanvasBg => FromTheme(Theme.EditorCanvasBackground);
    public static Color TitleBar => BgPrimary;
    public static Color TextPrimary => FromTheme(Theme.TextPrimary);
    public static Color TextSecondary => FromTheme(Theme.TextSecondary);
    public static Color TextMuted => FromTheme(Theme.TextMuted);
    public static Color Accent => FromTheme(Theme.Accent);
    public static Color AccentPressed => FromTheme(Theme.AccentPrimaryPressed);
    public static Color AccentForeground => FromTheme(Theme.AccentForeground);
    public static Color Border => FromTheme(Theme.Border);
    public static Color BorderSubtle => FromTheme(Theme.BorderSubtle);
    public static Color WindowBorder => FromTheme(Theme.WindowBorder);
    public static Color Separator => FromTheme(Theme.Separator);
    public static Color Danger => FromTheme(Theme.Danger);
    public static Color DangerSubtle => FromTheme(Theme.DangerSubtle);
    public static Color Success => FromTheme(Theme.Success);
    public static Color Warning => FromTheme(Theme.WarningInk);

    // Neutral editor states follow the active theme face instead of frozen literals.
    public static Color TextDisabled => FromTheme(Theme.EditorTextDisabled);
    public static Color BgDisabled => FromTheme(Theme.EditorBackgroundDisabled);
    public static Color BgPressed => FromTheme(Theme.EditorBackgroundPressed);
    public static Color BorderDisabled => FromTheme(Theme.EditorBorderDisabled);
    public static Color ButtonBorder => FromTheme(Theme.EditorButtonBorder);
    public static Color BadgeBg => FromTheme(Theme.EditorBadgeBackground);
    public static Color SwatchOutline => FromTheme(Theme.EditorSwatchOutline);
    public static Color SwatchSeparator => FromTheme(Theme.EditorSwatchSeparator);
    public static Color ToggleOff => FromTheme(Theme.EditorToggleOff);
    public static Color ToggleKnobInk => FromTheme(Theme.EditorToggleKnobInk);
    public static Color ToggleKnob => FromTheme(Theme.EditorToggleKnob);
    public static Color TitleBarCloseInk => FromTheme(Theme.EditorTitleBarCloseInk);
    public static Color StatusLedHighlight => FromTheme(Theme.EditorStatusLedHighlight);

    public static void DrawStatusLed(Graphics g, float left, float centerY, bool dirty, bool hasSavedPath, float coreSize = 8f, float auraSize = 14f)
    {
        Color core;
        if (dirty)
            core = Warning;
        else if (!hasSavedPath)
            core = Accent;
        else
            core = Success;
        var aura = Color.FromArgb(50, core);

        float ledX = left + (auraSize - coreSize) / 2f;
        float ledY = centerY - coreSize / 2f;
        using (var auraBrush = new SolidBrush(aura))
            g.FillEllipse(auraBrush, left, centerY - auraSize / 2f, auraSize, auraSize);
        using (var coreBrush = new SolidBrush(core))
            g.FillEllipse(coreBrush, ledX, ledY, coreSize, coreSize);
        using (var spec = new SolidBrush(StatusLedHighlight))
            g.FillEllipse(spec, ledX + coreSize * 0.25f, ledY + coreSize * 0.25f, coreSize * 0.31f, coreSize * 0.31f);
    }
}

internal static class EditorPaint
{
    public const int WindowCornerRadius = 12;   // matches WPF Settings/Gallery root Border
    public const int WindowFrameInset = 2;      // uniform inset of the accent frame
    public const int ResizeHitSize = 8;         // edge thickness that triggers window resize

    public static GraphicsPath RoundedRect(Rectangle rect, int radius)
    {
        var path = new GraphicsPath();
        int diameter = Math.Max(1, radius * 2);
        if (rect.Width < diameter || rect.Height < diameter)
        {
            path.AddRectangle(rect);
            return path;
        }

        path.AddArc(rect.Left, rect.Top, diameter, diameter, 180, 90);
        path.AddArc(rect.Right - diameter, rect.Top, diameter, diameter, 270, 90);
        path.AddArc(rect.Right - diameter, rect.Bottom - diameter, diameter, diameter, 0, 90);
        path.AddArc(rect.Left, rect.Bottom - diameter, diameter, diameter, 90, 90);
        path.CloseFigure();
        return path;
    }

    public static GraphicsPath RoundedRect(Rectangle rect, int radius, bool roundLeft, bool roundRight)
    {
        var path = new GraphicsPath();
        int diameter = Math.Max(1, radius * 2);
        if (rect.Width < diameter || rect.Height < diameter)
        {
            path.AddRectangle(rect);
            return path;
        }

        if (roundLeft)
            path.AddArc(rect.Left, rect.Top, diameter, diameter, 180, 90);
        else
            path.AddLine(rect.Left, rect.Top, rect.Left, rect.Top);

        if (roundRight)
            path.AddArc(rect.Right - diameter, rect.Top, diameter, diameter, 270, 90);
        else
            path.AddLine(rect.Right, rect.Top, rect.Right, rect.Top);

        if (roundRight)
            path.AddArc(rect.Right - diameter, rect.Bottom - diameter, diameter, diameter, 0, 90);
        else
            path.AddLine(rect.Right, rect.Bottom, rect.Right, rect.Bottom);

        if (roundLeft)
            path.AddArc(rect.Left, rect.Bottom - diameter, diameter, diameter, 90, 90);
        else
            path.AddLine(rect.Left, rect.Bottom, rect.Left, rect.Bottom);

        path.CloseFigure();
        return path;
    }
}
