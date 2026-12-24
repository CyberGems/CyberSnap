using System.Collections.Concurrent;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using CyberSnap.UI;
using Microsoft.Win32.SafeHandles;

namespace CyberSnap.Helpers;

internal static class CursorFactory
{
    private const int SmCxCursor = 13;

    private static readonly ConcurrentDictionary<(bool Closed, int DpiBucket), Cursor> GrabCache = new();
    private static readonly ConcurrentDictionary<(bool Closed, int DpiBucket), System.Windows.Input.Cursor> WpfGrabCache = new();

    private static readonly Color GrabCreaseDark = UiChrome.ToDrawingColor(Theme.CursorGrabCreaseDark);
    private static readonly Color GrabCreaseMid = UiChrome.ToDrawingColor(Theme.CursorGrabCreaseMid);
    private static readonly Color GrabCreaseLight = UiChrome.ToDrawingColor(Theme.CursorGrabCreaseLight);

    // 120 DPI (125%): pixel-matched 18x18 open hand and 14x14 closed fist inside a 32x32 cursor.
    // Both anchor their 7px wrist base at x=13..19, y=24 with a shared palm hotspot at (16, 17).
    private static readonly string[] GrabOpen120 =
    [
        ".........KK.......",
        ".....KK.KWWKKK....",
        "....KWLKKWWKWWK...",
        "....KWWMDWWKWWK...",
        "....KMWLMWWKWWKKK.",
        ".....KWLMWWKWWDMwK".Replace('w', 'W'),
        ".....KWWMWWKWWKWWK",
        ".....KWWDWWDWWDWLK",
        ".KKK.KWWWWWLWLMWMK",
        "KWWMDMWWWWWWWWWWK.",
        "KWWWWMWWWWWWWWWWK.",
        ".KWWWWKWWWWWWWWLK.",
        "..KLWWWWWWWWWWWK..",
        "...KLWWWWWWWWWWK..",
        "....KWWWWWWWWWK...",
        ".....KWWWWWWWWK...",
        ".....KLWWWWWLK....",
        "......KKKKKKK.....",
    ];

    private static readonly string[] GrabClosed120 =
    [
        "......KK......",
        "...KKDWWKKK...",
        "..KWWMWWDWWK..",
        "..KWWDWWDWWDK.",
        "..KWWWWWLWLMWK",
        ".KMWWWWWWWWWWK",
        "KWMWWWWWWWWWWK",
        "KWWKWWWWWWWWLK",
        "KWWWWWWWWWWWK.",
        "KLWWWWWWWWWWK.",
        ".KWWWWWWWWWK..",
        "..KWWWWWWWWK..",
        "..KLWWWWWLK...",
        "...KKKKKKK....",
    ];

    // 96 DPI (100%): pixel-crafted 16x16 open hand and 13x13 closed fist inside a 32x32 cursor.
    // Both anchor their 6px wrist base at x=13..18, y=23 with a shared palm hotspot at (16, 16).
    private static readonly string[] GrabOpen96 =
    [
        "........KK......",
        "....KK.KWWKK....",
        "...KWWKKWWKWWK..",
        "...KWWDKWWKWWKK.",
        "...KWWKMWWKWWKWK",
        "....KWWDWWDWWDWK",
        "....KWWMWWDWWDWK",
        ".KK.KWWWWWLWLMWK",
        "KWWDMWWWWWWWWWK.",
        "KWWWMKWWWWWWWWK.",
        ".KWWWKWWWWWWWLK.",
        "..KLWWWWWWWWWWK.",
        "...KWWWWWWWWWK..",
        "....KWWWWWWWWK..",
        "....KLWWWWWLK...",
        ".....KKKKKKK....",
    ];

    private static readonly string[] GrabClosed96 =
    [
        ".....KK......",
        "..KKDWWKKK...",
        ".KWWMWWDWWK..",
        ".KWWDWWDWWDK.",
        ".KWWWWWLWLMWK",
        "KMWWWWWWWWWWK",
        "KWWKWWWWWWWLK",
        "KWWWWWWWWWWK.",
        "KLWWWWWWWWWK.",
        ".KWWWWWWWWK..",
        ".KWWWWWWWWK..",
        ".KLWWWWWLK...",
        "..KKKKKKK....",
    ];

    private static Cursor? _eraserCursor;
    private static Cursor? _eyedropperCursor;
    private static Cursor? _precisionCursor;
    private static Cursor? _rotateCursor;
    private static Cursor? _hiddenCursor;

    /// <summary>A fully transparent 1×1 cursor — hides the pointer over a control while keeping
    /// hover/move events flowing (used where an on-canvas ghost is the pointer itself).</summary>
    public static Cursor HiddenCursor
    {
        get
        {
            if (_hiddenCursor is null)
            {
                using var bmp = new Bitmap(1, 1, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                var hIcon = bmp.GetHicon();
                try
                {
                    _hiddenCursor = new Cursor(hIcon);
                }
                catch
                {
                    DestroyIcon(hIcon);
                    _hiddenCursor = Cursors.Default;
                }
            }
            return _hiddenCursor;
        }
    }

    [DllImport("user32.dll")]
    private static extern IntPtr CreateIconIndirect(ref IconInfo iconInfo);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyIcon(IntPtr hIcon);

    [StructLayout(LayoutKind.Sequential)]
    private struct IconInfo
    {
        [MarshalAs(UnmanagedType.Bool)]
        public bool fIcon;
        public int xHotspot;
        public int yHotspot;
        public IntPtr hbmMask;
        public IntPtr hbmColor;
    }

    public static Cursor PanCursor => GrabCursor;

    public static Cursor GrabCursor => GetGrabCursor(GetSystemDpi());

    public static Cursor GrabbingCursor => GetGrabbingCursor(GetSystemDpi());

    public static Cursor GetPanCursor(int dpi) => GetGrabCursor(dpi);

    public static Cursor GetGrabCursor(int dpi) => GetOrCreateGrabCursor(closed: false, dpi);

    public static Cursor GetGrabbingCursor(int dpi) => GetOrCreateGrabCursor(closed: true, dpi);

    public static System.Windows.Input.Cursor GetWpfGrabCursor(int dpi) => GetOrCreateWpfGrabCursor(closed: false, dpi);

    public static System.Windows.Input.Cursor GetWpfGrabbingCursor(int dpi) => GetOrCreateWpfGrabCursor(closed: true, dpi);

    public static System.Windows.Input.Cursor GetWpfGrabCursor(System.Windows.Media.Visual? visual = null)
        => GetWpfGrabCursor(GetVisualDpi(visual));

    public static System.Windows.Input.Cursor GetWpfGrabbingCursor(System.Windows.Media.Visual? visual = null)
        => GetWpfGrabbingCursor(GetVisualDpi(visual));

    private static int GetVisualDpi(System.Windows.Media.Visual? visual)
    {
        if (visual is null)
            return GetSystemDpi();

        try
        {
            var dpiScale = System.Windows.Media.VisualTreeHelper.GetDpi(visual);
            int px = (int)Math.Round(dpiScale.PixelsPerInchX);
            if (px > 0)
                return px;
        }
        catch
        {
            // Fall back to system DPI when the visual has no presentation source.
        }
        return GetSystemDpi();
    }

    private static int GetSystemDpi()
    {
        try
        {
            int dpi = (int)GetDpiForSystem();
            if (dpi > 0)
                return dpi;
        }
        catch (EntryPointNotFoundException)
        {
            // Fallback for older Windows builds without GetDpiForSystem.
        }
        return 96;
    }

    private static int NormalizeGrabDpi(int dpi)
    {
        if (dpi <= 0)
            return 96;

        return dpi switch
        {
            <= 108 => 96,
            <= 132 => 120,
            _ => dpi,
        };
    }

    private static int GetGrabCursorSize(int dpi)
    {
        try
        {
            int metric = GetSystemMetricsForDpi(SmCxCursor, (uint)dpi);
            if (metric is >= 32 and <= 128)
                return metric;
        }
        catch (EntryPointNotFoundException)
        {
            // Fallback for older Windows builds without GetSystemMetricsForDpi.
        }

        return dpi switch
        {
            <= 120 => 32,
            <= 144 => 48,
            _ => 64,
        };
    }

    private static Cursor GetOrCreateGrabCursor(bool closed, int dpi)
    {
        int bucket = NormalizeGrabDpi(dpi);
        return GrabCache.GetOrAdd((closed, bucket), static key => CreateWinFormsGrabCursor(key.Closed, key.DpiBucket));
    }

    private static System.Windows.Input.Cursor GetOrCreateWpfGrabCursor(bool closed, int dpi)
    {
        int bucket = NormalizeGrabDpi(dpi);
        return WpfGrabCache.GetOrAdd((closed, bucket), static key => CreateWpfGrabCursor(key.Closed, key.DpiBucket));
    }

    private static IntPtr CreateGrabCursorHandle(bool closed, int dpi, out Cursor fallback)
    {
        fallback = Cursors.Hand;
        using var bmp = RenderGrabBitmap(closed, dpi, out var hotspot);
        IntPtr hIcon = bmp.GetHicon();
        try
        {
            var iconInfo = new IconInfo();
            if (GetIconInfo(hIcon, ref iconInfo))
            {
                try
                {
                    iconInfo.fIcon = false;
                    iconInfo.xHotspot = hotspot.X;
                    iconInfo.yHotspot = hotspot.Y;
                    return CreateIconIndirect(ref iconInfo);
                }
                finally
                {
                    if (iconInfo.hbmMask != IntPtr.Zero)
                        DeleteObject(iconInfo.hbmMask);
                    if (iconInfo.hbmColor != IntPtr.Zero)
                        DeleteObject(iconInfo.hbmColor);
                }
            }
        }
        finally
        {
            DestroyIcon(hIcon);
        }
        return IntPtr.Zero;
    }

    private static Cursor CreateWinFormsGrabCursor(bool closed, int dpi)
    {
        IntPtr handle = CreateGrabCursorHandle(closed, dpi, out var fallback);
        return handle != IntPtr.Zero ? new Cursor(handle) : fallback;
    }

    private static System.Windows.Input.Cursor CreateWpfGrabCursor(bool closed, int dpi)
    {
        IntPtr handle = CreateGrabCursorHandle(closed, dpi, out _);
        if (handle == IntPtr.Zero)
            return System.Windows.Input.Cursors.Hand;

        var safeHandle = new SafeCursorHandle(handle);
        return System.Windows.Interop.CursorInteropHelper.Create(safeHandle);
    }

    internal static Bitmap RenderGrabBitmap(bool closed, int dpi, out Point hotspot)
    {
        int effectiveDpi = NormalizeGrabDpi(dpi);
        int size = GetGrabCursorSize(effectiveDpi);
        var bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb);

        if (effectiveDpi <= 108)
        {
            int offset = (size - 32) / 2;
            hotspot = new Point(16 + offset, 16 + offset);
            DrawGrabSprite(bmp, closed ? GrabClosed96 : GrabOpen96, (closed ? 11 : 8) + offset, (closed ? 11 : 8) + offset);
            return bmp;
        }

        if (effectiveDpi <= 132)
        {
            int offset = (size - 32) / 2;
            hotspot = new Point(16 + offset, 17 + offset);
            DrawGrabSprite(bmp, closed ? GrabClosed120 : GrabOpen120, (closed ? 10 : 7) + offset, (closed ? 11 : 7) + offset);
            return bmp;
        }

        hotspot = new Point(size / 2, size / 2);
        DrawGrabVector(bmp, closed, size, effectiveDpi);
        return bmp;
    }

    private static void DrawGrabSprite(Bitmap bmp, string[] rows, int originX, int originY)
    {
        for (int y = 0; y < rows.Length; y++)
        {
            string row = rows[y];
            for (int x = 0; x < row.Length; x++)
            {
                Color color = row[x] switch
                {
                    'K' => UiChrome.OverlayBlack,
                    'D' => GrabCreaseDark,
                    'M' => GrabCreaseMid,
                    'L' => GrabCreaseLight,
                    'W' => UiChrome.OverlayWhite,
                    _ => Color.Transparent,
                };
                if (color.A != 0)
                    bmp.SetPixel(originX + x, originY + y, color);
            }
        }
    }

    private static void DrawGrabVector(Bitmap bmp, bool closed, int canvasSize, int dpi)
    {
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;

        float scale = dpi / 96f;
        float center = canvasSize / 2f;
        g.TranslateTransform(center, center);
        g.ScaleTransform(scale, scale);

        using var outlinePen = new Pen(UiChrome.OverlayBlack, 0.9f)
        {
            StartCap = LineCap.Round,
            EndCap = LineCap.Round,
            LineJoin = LineJoin.Round,
        };
        using var creasePen = new Pen(Color.FromArgb(215, UiChrome.OverlayBlack), 0.78f)
        {
            StartCap = LineCap.Round,
            EndCap = LineCap.Round,
            LineJoin = LineJoin.Round,
        };

        using var silhouette = BuildGrabVectorSilhouette(closed);
        using var silhouetteBrush = new SolidBrush(UiChrome.OverlayWhite);
        g.FillPath(silhouetteBrush, silhouette);
        g.DrawPath(outlinePen, silhouette);

        foreach (var crease in BuildGrabVectorCreases(closed))
        {
            using (crease)
                g.DrawPath(creasePen, crease);
        }
    }

    private static GraphicsPath BuildGrabVectorSilhouette(bool closed)
    {
        var path = new GraphicsPath();
        if (!closed)
        {
            path.AddLines(new PointF[]
            {
                new(-2.8f, 6.6f),
                new(-3.6f, 4.4f),
                new(-6.6f, 1.8f),
                new(-7.4f, 0.8f),
                new(-7.3f, -0.1f),
                new(-6.3f, -0.4f),
                new(-5.1f, 0.2f),
                new(-3.8f, 1.4f),
                new(-3.8f, -4.4f),
                new(-3.4f, -5.6f),
                new(-2.1f, -5.6f),
                new(-1.6f, -4.4f),
                new(-1.5f, -2.5f),
                new(-1.4f, -5.8f),
                new(-0.9f, -6.8f),
                new(0.4f, -6.8f),
                new(0.9f, -5.8f),
                new(1.0f, -2.6f),
                new(1.1f, -5.2f),
                new(1.6f, -6.2f),
                new(2.9f, -6.2f),
                new(3.4f, -5.1f),
                new(3.4f, -2.1f),
                new(3.6f, -3.5f),
                new(4.1f, -4.4f),
                new(5.3f, -4.3f),
                new(5.7f, -3.2f),
                new(5.4f, 1.6f),
                new(4.4f, 4.4f),
                new(3.2f, 6.6f),
            });
            path.CloseFigure();
        }
        else
        {
            path.AddLines(new PointF[]
            {
                new(-2.8f, 6.6f),
                new(-3.9f, 4.5f),
                new(-5.1f, 2.5f),
                new(-5.2f, 0.7f),
                new(-4.5f, -0.1f),
                new(-3.7f, 0.1f),
                new(-3.7f, -1.7f),
                new(-3.1f, -2.5f),
                new(-1.9f, -2.5f),
                new(-1.4f, -1.9f),
                new(-1.1f, -2.8f),
                new(-0.5f, -3.4f),
                new(0.7f, -3.4f),
                new(1.2f, -2.6f),
                new(1.5f, -2.5f),
                new(2.5f, -2.7f),
                new(3.3f, -2.2f),
                new(3.5f, -1.5f),
                new(3.9f, -1.6f),
                new(4.8f, -1.4f),
                new(5.3f, -0.5f),
                new(5.0f, 2.2f),
                new(4.2f, 4.5f),
                new(3.2f, 6.6f),
            });
            path.CloseFigure();
        }
        return path;
    }

    private static IEnumerable<GraphicsPath> BuildGrabVectorCreases(bool closed)
    {
        if (!closed)
        {
            yield return GrabCreaseLine(-1.55f, -2.5f, -1.45f, -0.4f);
            yield return GrabCreaseLine(1.05f, -2.6f, 1.0f, -0.4f);
            yield return GrabCreaseLine(3.5f, -2.1f, 3.4f, -0.2f);
            yield return GrabCreaseLine(-3.8f, 1.4f, -2.6f, 2.7f);
        }
        else
        {
            yield return GrabCreaseLine(-1.35f, -1.9f, -1.35f, -0.2f);
            yield return GrabCreaseLine(1.3f, -2.5f, 1.3f, -0.3f);
            yield return GrabCreaseLine(3.6f, -1.5f, 3.6f, -0.1f);
            yield return GrabCreaseLine(-3.7f, 0.1f, -2.8f, 2.3f);
        }
    }

    private static GraphicsPath GrabCreaseLine(float x1, float y1, float x2, float y2)
    {
        var path = new GraphicsPath();
        path.AddLine(x1, y1, x2, y2);
        return path;
    }

    private sealed class SafeCursorHandle : SafeHandleZeroOrMinusOneIsInvalid
    {
        public SafeCursorHandle(IntPtr handle) : base(ownsHandle: true) => SetHandle(handle);

        protected override bool ReleaseHandle() => DestroyIcon(handle);
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint GetDpiForSystem();

    [DllImport("user32.dll", SetLastError = true)]
    private static extern int GetSystemMetricsForDpi(int nIndex, uint dpi);

    public static Cursor EraserCursor
    {
        get
        {
            if (_eraserCursor is null)
                _eraserCursor = CreateEraserCursor();
            return _eraserCursor;
        }
    }

    private static Cursor CreateEraserCursor()
    {
        const int size = 44;
        const int cx = size / 2, cy = size / 2;

        using var bmp = new Bitmap(size, size);
        using var g = Graphics.FromImage(bmp);
        g.Clear(Color.Transparent);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;

        // Render the toolbar eraser icon (Filled version for solid appearance).
        // Use a shadow technique (dark offset + white) for visibility on any background.
        const int iconSize = 30;
        int offset = (size - iconSize) / 2;

        // Shadow offset by 1px down-right — dark version first
        var shadow = StreamlineIcons.RenderBitmap("eraser", Color.FromArgb(160, UiChrome.OverlayBlack), iconSize, active: true);
        if (shadow != null)
        {
            g.DrawImage(shadow, offset + 1, offset + 1, iconSize, iconSize);
            shadow.Dispose();
        }

        // White main icon (nearly opaque for crispness)
        var icon = StreamlineIcons.RenderBitmap("eraser", Color.FromArgb(245, UiChrome.OverlayWhite), iconSize, active: true);
        if (icon != null)
        {
            g.DrawImage(icon, offset, offset, iconSize, iconSize);
            icon.Dispose();
        }

        IntPtr hIcon = bmp.GetHicon();
        try
        {
            var iconInfo = new IconInfo();
            if (GetIconInfo(hIcon, ref iconInfo))
            {
                iconInfo.fIcon = false;
                iconInfo.xHotspot = cx;
                iconInfo.yHotspot = cy;

                IntPtr hCursor = CreateIconIndirect(ref iconInfo);

                if (iconInfo.hbmMask != IntPtr.Zero)
                    DeleteObject(iconInfo.hbmMask);
                if (iconInfo.hbmColor != IntPtr.Zero)
                    DeleteObject(iconInfo.hbmColor);

                if (hCursor != IntPtr.Zero)
                {
                    DestroyIcon(hIcon);
                    return new Cursor(hCursor);
                }
            }
        }
        catch
        {
            DestroyIcon(hIcon);
        }

        return Cursors.Default;
    }

    /// <summary>
    /// Eyedropper cursor for screen color picking. Hotspot sits at the dropper tip so the
    /// sampled pixel aligns with where the user is pointing.
    /// </summary>
    public static Cursor EyedropperCursor
    {
        get
        {
            if (_eyedropperCursor is null)
                _eyedropperCursor = CreateEyedropperCursor();
            return _eyedropperCursor;
        }
    }

    private static Cursor CreateEyedropperCursor()
    {
        const int size = 50;
        const int iconSize = 36;
        int offset = (size - iconSize) / 2;

        // Fluent eyedropper tip ≈ (3.4, 12.85) in a 20×20 viewBox — nudge Y down so the
        // hotspot aligns with the visible tip (rendered icon tip sits lower than path coords).
        int hotspotX = offset + (int)Math.Round(3.4 / 20.0 * iconSize);
        int hotspotY = offset + (int)Math.Round(12.85 / 20.0 * iconSize) + 6;

        using var bmp = new Bitmap(size, size);
        using var g = Graphics.FromImage(bmp);
        g.Clear(Color.Transparent);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;

        var shadow = StreamlineIcons.RenderBitmap("picker", Color.FromArgb(160, UiChrome.OverlayBlack), iconSize, active: true);
        if (shadow != null)
        {
            g.DrawImage(shadow, offset + 1, offset + 1, iconSize, iconSize);
            shadow.Dispose();
        }

        var icon = StreamlineIcons.RenderBitmap("picker", Color.FromArgb(245, UiChrome.OverlayWhite), iconSize, active: true);
        if (icon != null)
        {
            g.DrawImage(icon, offset, offset, iconSize, iconSize);
            icon.Dispose();
        }

        IntPtr hIcon = bmp.GetHicon();
        try
        {
            var iconInfo = new IconInfo();
            if (GetIconInfo(hIcon, ref iconInfo))
            {
                iconInfo.fIcon = false;
                iconInfo.xHotspot = hotspotX;
                iconInfo.yHotspot = hotspotY;

                IntPtr hCursor = CreateIconIndirect(ref iconInfo);

                if (iconInfo.hbmMask != IntPtr.Zero)
                    DeleteObject(iconInfo.hbmMask);
                if (iconInfo.hbmColor != IntPtr.Zero)
                    DeleteObject(iconInfo.hbmColor);

                if (hCursor != IntPtr.Zero)
                {
                    DestroyIcon(hIcon);
                    return new Cursor(hCursor);
                }
            }
        }
        catch
        {
            DestroyIcon(hIcon);
        }

        return Cursors.Cross;
    }

    /// <summary>
    /// A fine precision crosshair for the drawing/crop tools: four short arms around a
    /// central gap (so the exact target pixel stays visible), each white arm wrapped in a
    /// soft dark halo so it reads on any background. Replaces the heavy stock
    /// <see cref="Cursors.Cross"/>.
    /// </summary>
    public static Cursor PrecisionCursor
    {
        get
        {
            if (_precisionCursor is null)
                _precisionCursor = CreatePrecisionCursor();
            return _precisionCursor;
        }
    }

    private static Cursor CreatePrecisionCursor()
    {
        // Larger canvas + longer arms so the cross is easier to find on high-DPI
        // displays, while stroke widths stay thin so the center stays precise.
        const int size = 40;
        const int c = size / 2;

        using var bmp = new Bitmap(size, size);
        using var g = Graphics.FromImage(bmp);
        g.Clear(Color.Transparent);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;

        const float gap = 4f;     // clear space around the exact center (target pixel visible)
        const float arm = 10.5f;  // length of each crosshair arm (was 7 on a 32px cursor)

        void Arms(Graphics gr, Pen p)
        {
            gr.DrawLine(p, c, c - gap - arm, c, c - gap); // top
            gr.DrawLine(p, c, c + gap, c, c + gap + arm); // bottom
            gr.DrawLine(p, c - gap - arm, c, c - gap, c); // left
            gr.DrawLine(p, c + gap, c, c + gap + arm, c); // right
        }

        // Soft dark halo for contrast on light backgrounds — kept thinner/lighter so it
        // doesn't grey out the arms. White stroke is fully opaque for maximum brightness.
        using (var halo = new Pen(Color.FromArgb(110, UiChrome.OverlayBlack), 2.8f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            Arms(g, halo);
        using (var line = new Pen(UiChrome.OverlayWhite, 1.55f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            Arms(g, line);

        // Bright center pip marks the hotspot without filling the gap.
        using (var pip = new SolidBrush(UiChrome.OverlayWhite))
            g.FillEllipse(pip, c - 0.8f, c - 0.8f, 1.6f, 1.6f);

        IntPtr hIcon = bmp.GetHicon();
        try
        {
            var iconInfo = new IconInfo();
            if (GetIconInfo(hIcon, ref iconInfo))
            {
                iconInfo.fIcon = false;
                iconInfo.xHotspot = c;
                iconInfo.yHotspot = c;

                IntPtr hCursor = CreateIconIndirect(ref iconInfo);

                if (iconInfo.hbmMask != IntPtr.Zero)
                    DeleteObject(iconInfo.hbmMask);
                if (iconInfo.hbmColor != IntPtr.Zero)
                    DeleteObject(iconInfo.hbmColor);

                if (hCursor != IntPtr.Zero)
                {
                    DestroyIcon(hIcon);
                    return new Cursor(hCursor);
                }
            }
        }
        catch
        {
            DestroyIcon(hIcon);
        }

        return Cursors.Cross;
    }

    /// <summary>
    /// Circular double-headed rotate cursor (open at the top), white with a black
    /// outline so it reads on light and dark backgrounds.
    /// </summary>
    public static Cursor RotateCursor
    {
        get
        {
            if (_rotateCursor is null)
                _rotateCursor = CreateRotateCursor();
            return _rotateCursor;
        }
    }

    private static Cursor CreateRotateCursor()
    {
        const int size = 32;
        const int c = size / 2;
        const float r = 9.2f;

        using var bmp = new Bitmap(size, size);
        using var g = Graphics.FromImage(bmp);
        g.Clear(Color.Transparent);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;

        // GDI+ 0° = east, clockwise. Gap at the top (270°): draw from 310° through the
        // bottom to 230° so both tips sit at the upper-left / upper-right.
        const float startDeg = 310f;
        const float sweepDeg = 280f;
        var box = new RectangleF(c - r, c - r, r * 2f, r * 2f);

        using (var halo = new Pen(Color.FromArgb(240, UiChrome.OverlayBlack), 3.4f)
               { StartCap = LineCap.Round, EndCap = LineCap.Round })
            g.DrawArc(halo, box, startDeg, sweepDeg);
        using (var pen = new Pen(UiChrome.OverlayWhite, 1.85f)
               { StartCap = LineCap.Round, EndCap = LineCap.Round })
            g.DrawArc(pen, box, startDeg, sweepDeg);

        PointF On(float deg)
        {
            float a = deg * MathF.PI / 180f;
            return new PointF(c + MathF.Cos(a) * r, c + MathF.Sin(a) * r);
        }

        PointF From(float deg, float delta) => On(deg + delta);
        using var outline = new SolidBrush(Color.FromArgb(240, UiChrome.OverlayBlack));
        using var fill = new SolidBrush(UiChrome.OverlayWhite);
        PaintCursorArrowHead(g, outline, From(startDeg, 18f), On(startDeg), 6.4f);
        PaintCursorArrowHead(g, fill, From(startDeg, 18f), On(startDeg), 5.3f);
        float endDeg = startDeg + sweepDeg;
        PaintCursorArrowHead(g, outline, From(endDeg, -18f), On(endDeg), 6.4f);
        PaintCursorArrowHead(g, fill, From(endDeg, -18f), On(endDeg), 5.3f);

        return CursorFromBitmap(bmp, c, c, Cursors.Hand);
    }

    private static void PaintCursorArrowHead(Graphics g, Brush brush, PointF from, PointF tip, float size)
    {
        float dx = tip.X - from.X, dy = tip.Y - from.Y;
        float len = MathF.Sqrt(dx * dx + dy * dy);
        if (len < 0.01f) return;
        dx /= len; dy /= len;
        float px = -dy, py = dx;
        g.FillPolygon(brush,
        [
            tip,
            new PointF(tip.X - dx * size + px * size * 0.48f, tip.Y - dy * size + py * size * 0.48f),
            new PointF(tip.X - dx * size - px * size * 0.48f, tip.Y - dy * size - py * size * 0.48f),
        ]);
    }

    private static Cursor CursorFromBitmap(Bitmap bmp, int hotspotX, int hotspotY, Cursor fallback)
    {
        IntPtr hIcon = bmp.GetHicon();
        try
        {
            var iconInfo = new IconInfo();
            if (GetIconInfo(hIcon, ref iconInfo))
            {
                iconInfo.fIcon = false;
                iconInfo.xHotspot = hotspotX;
                iconInfo.yHotspot = hotspotY;

                IntPtr hCursor = CreateIconIndirect(ref iconInfo);

                if (iconInfo.hbmMask != IntPtr.Zero)
                    DeleteObject(iconInfo.hbmMask);
                if (iconInfo.hbmColor != IntPtr.Zero)
                    DeleteObject(iconInfo.hbmColor);

                if (hCursor != IntPtr.Zero)
                {
                    DestroyIcon(hIcon);
                    return new Cursor(hCursor);
                }
            }
        }
        catch
        {
            DestroyIcon(hIcon);
        }

        return fallback;
    }

    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(IntPtr hObject);

    [DllImport("user32.dll")]
    private static extern bool GetIconInfo(IntPtr hIcon, ref IconInfo pIconInfo);
}
