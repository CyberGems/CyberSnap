using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using UserControl = System.Windows.Controls.UserControl;

namespace CyberSnap.UI;

public partial class TrayPinAnimationControl : UserControl
{
    private Storyboard? _storyboard;

    public ImageSource? AppIconSource
    {
        get => AppIcon.Source;
        set => AppIcon.Source = value;
    }

    public TrayPinAnimationControl()
    {
        InitializeComponent();
        ApplyThemeColors();
        _storyboard = Resources["PinAnimationStoryboard"] as Storyboard;
    }

    private void ApplyThemeColors()
    {
        var glowMask = new RadialGradientBrush
        {
            GradientOrigin = new System.Windows.Point(0.78, 0.18),
            Center = new System.Windows.Point(0.78, 0.18),
            RadiusX = 0.75,
            RadiusY = 0.75,
        };
        glowMask.GradientStops.Add(new GradientStop(Theme.OverlayWhite, 0));
        glowMask.GradientStops.Add(new GradientStop(Theme.WithAlpha(Theme.OverlayWhite, 0), 1));
        glowMask.Freeze();
        AccentGlow.OpacityMask = glowMask;
        CursorPath.Fill = Theme.Brush(Theme.OverlayWhite);
        CursorPath.Stroke = Theme.Brush(Theme.TrayPinCursorStroke);
    }

    private void UserControl_Loaded(object sender, RoutedEventArgs e)
    {
        if (!SystemParameters.ClientAreaAnimation)
        {
            ApplyStaticFallback();
            return;
        }
        _storyboard?.Begin(this, true);
    }

    private void UserControl_Unloaded(object sender, RoutedEventArgs e)
    {
        _storyboard?.Stop(this);
    }

    private void ApplyStaticFallback()
    {
        Flyout.Opacity = 1;
        FlyoutScale.ScaleX = 1;
        FlyoutScale.ScaleY = 1;
        FlyoutTranslate.Y = 0;

        SourceGhost.Opacity = 1;
        TaskbarSlot.Width = 26;
        SlotTarget.Opacity = 0.7;

        DragIcon.Opacity = 1;
        DragScale.ScaleX = 1;
        DragScale.ScaleY = 1;
        DragTranslate.X = 3;
        DragTranslate.Y = 65;

        CursorPath.Opacity = 0;
        StaticArrow.Visibility = Visibility.Visible;
    }
}
