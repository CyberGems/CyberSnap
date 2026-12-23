using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.Text.RegularExpressions;

namespace CyberSnap.UI;

/// <summary>
/// Pure GDI+ vector painter for adaptive CyberSnap branding icons on WinForms surfaces
/// (Editor title bar and startup splash).
/// </summary>
public static partial class BrandIconPainter
{
    private const float QuarterCircleKappa = 0.5522847498f;

    [GeneratedRegex(@"[MmLlHhVvCcZz]|[-+]?(?:\d+\.?\d*|\.\d+)(?:[eE][-+]?\d+)?")]
    private static partial Regex TokenRegex();

    public static Bitmap Render(BrandIconKind kind, int size, bool isDark, bool isGray, string? tintId)
    {
        var colors = BrandPalettes.ResolveDrawing(isDark, isGray, tintId);
        return Render(kind, size, colors.Base, colors.IconAccent, colors.Line);
    }

    public static Bitmap Render(
        BrandIconKind kind,
        int size,
        Color baseColor,
        Color iconAccentColor,
        Color lineColor)
    {
        int clamped = Math.Max(1, size);
        var bitmap = new Bitmap(clamped, clamped, PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(bitmap);
        g.Clear(Color.Transparent);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.CompositingQuality = CompositingQuality.HighQuality;

        float scale = clamped / (float)BrandIconArtwork.CanvasSize;
        float pad = (float)BrandIconArtwork.Padding;
        g.ScaleTransform(scale, scale);
        g.TranslateTransform(pad, pad);

        using var baseBrush = new SolidBrush(baseColor);
        using var accentBrush = new SolidBrush(iconAccentColor);
        using var lineBrush = new SolidBrush(lineColor);

        foreach (var shape in BrandIconArtwork.GetShapes(kind))
        {
            var brush = shape.Role switch
            {
                BrandColorRole.Base => baseBrush,
                BrandColorRole.IconAccent => accentBrush,
                BrandColorRole.Line => lineBrush,
                _ => accentBrush,
            };

            using var path = BuildPath(shape);
            if (path.PointCount > 0)
                g.FillPath(brush, path);
        }

        return bitmap;
    }

    private static GraphicsPath BuildPath(BrandShape shape)
    {
        var path = new GraphicsPath(FillMode.Alternate);
        switch (shape)
        {
            case BrandRectShape rect:
                AddRoundedRect(
                    path,
                    (float)rect.X,
                    (float)rect.Y,
                    (float)rect.Width,
                    (float)rect.Height,
                    (float)rect.Rx,
                    (float)rect.Ry);
                if (rect.Transform is { } m)
                {
                    using var matrix = new Matrix(
                        (float)m.M11,
                        (float)m.M12,
                        (float)m.M21,
                        (float)m.M22,
                        (float)m.OffsetX,
                        (float)m.OffsetY);
                    path.Transform(matrix);
                }
                break;

            case BrandPathShape p:
                AppendSvgPath(path, p.Data);
                break;

            case BrandPolygonShape poly when poly.Points.Length > 0:
                var pts = new PointF[poly.Points.Length];
                for (int i = 0; i < poly.Points.Length; i++)
                    pts[i] = new PointF((float)poly.Points[i].X, (float)poly.Points[i].Y);
                path.AddPolygon(pts);
                break;

            case BrandEllipseShape ellipse:
                path.AddEllipse(
                    (float)(ellipse.Cx - ellipse.Rx),
                    (float)(ellipse.Cy - ellipse.Ry),
                    (float)(ellipse.Rx * 2.0),
                    (float)(ellipse.Ry * 2.0));
                break;
        }
        return path;
    }

    private static void AddRoundedRect(GraphicsPath path, float x, float y, float w, float h, float rx, float ry)
    {
        rx = Math.Clamp(rx, 0f, w / 2f);
        ry = Math.Clamp(ry, 0f, h / 2f);
        if (rx <= 0f || ry <= 0f)
        {
            path.AddRectangle(new RectangleF(x, y, w, h));
            return;
        }

        float kx = rx * QuarterCircleKappa;
        float ky = ry * QuarterCircleKappa;
        float r = x + w;
        float b = y + h;

        path.StartFigure();
        path.AddLine(x + rx, y, r - rx, y);
        path.AddBezier(r - rx, y, r - rx + kx, y, r, y + ry - ky, r, y + ry);
        path.AddLine(r, y + ry, r, b - ry);
        path.AddBezier(r, b - ry, r, b - ry + ky, r - rx + kx, b, r - rx, b);
        path.AddLine(r - rx, b, x + rx, b);
        path.AddBezier(x + rx, b, x + rx - kx, b, x, b - ry + ky, x, b - ry);
        path.AddLine(x, b - ry, x, y + ry);
        path.AddBezier(x, y + ry, x, y + ry - ky, x + rx - kx, y, x + rx, y);
        path.CloseFigure();
    }

    private static void AppendSvgPath(GraphicsPath path, string data)
    {
        var tokens = TokenRegex().Matches(data);
        int index = 0;
        char command = '\0';
        var current = PointF.Empty;
        var figureStart = PointF.Empty;

        static bool IsCommand(string token) =>
            token.Length == 1 && char.IsLetter(token[0]);

        float NextFloat()
        {
            return float.Parse(tokens[index++].Value, CultureInfo.InvariantCulture);
        }

        while (index < tokens.Count)
        {
            if (IsCommand(tokens[index].Value))
                command = tokens[index++].Value[0];

            switch (command)
            {
                case 'M':
                case 'm':
                {
                    bool relative = command == 'm';
                    float x = NextFloat();
                    float y = NextFloat();
                    current = relative ? new PointF(current.X + x, current.Y + y) : new PointF(x, y);
                    figureStart = current;
                    path.StartFigure();
                    // Implicit subsequent coordinates after M/m are L/l.
                    command = relative ? 'l' : 'L';
                    break;
                }
                case 'L':
                case 'l':
                {
                    bool relative = command == 'l';
                    float x = NextFloat();
                    float y = NextFloat();
                    var next = relative ? new PointF(current.X + x, current.Y + y) : new PointF(x, y);
                    path.AddLine(current, next);
                    current = next;
                    break;
                }
                case 'H':
                case 'h':
                {
                    float x = NextFloat();
                    var next = command == 'h' ? new PointF(current.X + x, current.Y) : new PointF(x, current.Y);
                    path.AddLine(current, next);
                    current = next;
                    break;
                }
                case 'V':
                case 'v':
                {
                    float y = NextFloat();
                    var next = command == 'v' ? new PointF(current.X, current.Y + y) : new PointF(current.X, y);
                    path.AddLine(current, next);
                    current = next;
                    break;
                }
                case 'C':
                case 'c':
                {
                    bool relative = command == 'c';
                    float x1 = NextFloat();
                    float y1 = NextFloat();
                    float x2 = NextFloat();
                    float y2 = NextFloat();
                    float x = NextFloat();
                    float y = NextFloat();
                    var c1 = relative ? new PointF(current.X + x1, current.Y + y1) : new PointF(x1, y1);
                    var c2 = relative ? new PointF(current.X + x2, current.Y + y2) : new PointF(x2, y2);
                    var end = relative ? new PointF(current.X + x, current.Y + y) : new PointF(x, y);
                    path.AddBezier(current, c1, c2, end);
                    current = end;
                    break;
                }
                case 'Z':
                case 'z':
                    path.CloseFigure();
                    current = figureStart;
                    break;
                default:
                    throw new NotSupportedException($"Unsupported SVG path command: '{command}'");
            }
        }
    }
}
