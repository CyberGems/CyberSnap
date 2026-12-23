using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using Point = System.Windows.Point;
using UserControl = System.Windows.Controls.UserControl;

namespace CyberSnap.UI.Controls;

public partial class BrandIcon : UserControl
{
    public static readonly DependencyProperty KindProperty =
        DependencyProperty.Register(
            nameof(Kind),
            typeof(BrandIconKind),
            typeof(BrandIcon),
            new PropertyMetadata(BrandIconKind.Main, OnKindChanged));

    public BrandIcon()
    {
        InitializeComponent();
        RebuildShapes();
    }

    public BrandIconKind Kind
    {
        get => (BrandIconKind)GetValue(KindProperty);
        set => SetValue(KindProperty, value);
    }

    private static void OnKindChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is BrandIcon icon)
            icon.RebuildShapes();
    }

    private void RebuildShapes()
    {
        IconCanvas.Children.Clear();
        IconCanvas.Width = BrandIconArtwork.CanvasSize;
        IconCanvas.Height = BrandIconArtwork.CanvasSize;

        var layer = new Canvas
        {
            Width = BrandIconArtwork.ViewBoxSize,
            Height = BrandIconArtwork.ViewBoxSize,
            ClipToBounds = false,
            RenderTransform = new TranslateTransform(BrandIconArtwork.Padding, BrandIconArtwork.Padding),
        };

        foreach (var shape in BrandIconArtwork.GetShapes(Kind))
        {
            var geometry = BuildGeometry(shape);
            var path = new Path
            {
                Data = geometry,
                UseLayoutRounding = false,
                SnapsToDevicePixels = false,
                ClipToBounds = false,
            };
            path.SetResourceReference(Shape.FillProperty, GetBrushKey(shape.Role));
            layer.Children.Add(path);
        }

        IconCanvas.Children.Add(layer);
    }

    private static string GetBrushKey(BrandColorRole role) => role switch
    {
        BrandColorRole.Base => "ThemeBrandBaseBrush",
        BrandColorRole.IconAccent => "ThemeBrandIconAccentBrush",
        BrandColorRole.Line => "ThemeBrandLineBrush",
        _ => "ThemeBrandIconAccentBrush",
    };

    private static Geometry BuildGeometry(BrandShape shape) => shape switch
    {
        BrandRectShape rect => BuildRect(rect),
        BrandPathShape path => Geometry.Parse("F0 " + path.Data),
        BrandPolygonShape poly => BuildPolygon(poly),
        BrandEllipseShape ellipse => new EllipseGeometry(
            new Point(ellipse.Cx, ellipse.Cy),
            ellipse.Rx,
            ellipse.Ry),
        _ => Geometry.Empty,
    };

    private static Geometry BuildRect(BrandRectShape rect)
    {
        var geometry = new RectangleGeometry(
            new Rect(rect.X, rect.Y, rect.Width, rect.Height),
            rect.Rx,
            rect.Ry);
        if (rect.Transform is { } m)
        {
            geometry.Transform = new MatrixTransform(m.M11, m.M12, m.M21, m.M22, m.OffsetX, m.OffsetY);
        }
        return geometry;
    }

    private static Geometry BuildPolygon(BrandPolygonShape poly)
    {
        var geometry = new StreamGeometry { FillRule = FillRule.EvenOdd };
        if (poly.Points.Length > 0)
        {
            using var ctx = geometry.Open();
            ctx.BeginFigure(new Point(poly.Points[0].X, poly.Points[0].Y), isFilled: true, isClosed: true);
            for (int i = 1; i < poly.Points.Length; i++)
                ctx.LineTo(new Point(poly.Points[i].X, poly.Points[i].Y), isStroked: false, isSmoothJoin: false);
        }
        geometry.Freeze();
        return geometry;
    }
}
