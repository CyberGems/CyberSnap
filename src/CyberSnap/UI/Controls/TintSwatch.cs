using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Shapes;
using CyberSnap.Models;
using CyberSnap.Services;
using RadioButton = System.Windows.Controls.RadioButton;
using Brushes = System.Windows.Media.Brushes;
using WpfColor = System.Windows.Media.Color;

namespace CyberSnap.UI.Controls;

/// <summary>
/// One round accent swatch, styled as a radio button so grouping, IsChecked and
/// keyboard focus keep working. It paints the tint's own colour for the face
/// currently on screen, so the row never advertises a bright accent while the
/// pale face would paint the darkened one.
/// </summary>
internal sealed class TintSwatch : RadioButton
{
    private const double Diameter = 22;
    private const double RingGap = 7;

    private readonly Ellipse _fill = new() { Width = Diameter, Height = Diameter };
    private readonly Ellipse _ring = new()
    {
        Width = Diameter + RingGap,
        Height = Diameter + RingGap,
        StrokeThickness = 2,
        Fill = Brushes.Transparent,
        Visibility = Visibility.Collapsed,
    };

    public static readonly DependencyProperty TintIdProperty =
        DependencyProperty.Register(nameof(TintId), typeof(string), typeof(TintSwatch),
            new PropertyMetadata(Tints.DefaultId, OnVisualInputChanged));

    public string TintId
    {
        get => (string)GetValue(TintIdProperty);
        set => SetValue(TintIdProperty, value);
    }

    public TintSwatch()
    {
        Focusable = true;
        Cursor = System.Windows.Input.Cursors.Hand;
        Background = Brushes.Transparent;
        BorderThickness = new Thickness(0);
        Margin = new Thickness(0, 0, 10, 0);

        var host = new Grid { Width = Diameter + RingGap, Height = Diameter + RingGap };
        host.Children.Add(_ring);
        host.Children.Add(_fill);
        Content = host;

        // A bare ContentPresenter: the swatch is the circle, not a themed button.
        var template = new ControlTemplate(typeof(TintSwatch));
        template.VisualTree = new FrameworkElementFactory(typeof(ContentPresenter));
        Template = template;

        Checked += (_, _) => Refresh();
        Unchecked += (_, _) => Refresh();
        Loaded += (_, _) =>
        {
            Refresh();
            RefreshLocalization();
        };
        Theme.ModeChanged += OnThemeChanged;
        Unloaded += (_, _) => Theme.ModeChanged -= OnThemeChanged;
        RefreshLocalization();
    }

    private void OnThemeChanged() => Dispatcher.BeginInvoke(Refresh);

    /// <summary>
    /// Applies the localized tint name to the accessible name and the shared
    /// tooltip, and caches the catalog key so a language switch re-translates it.
    /// The swatch shows colour only, so the tooltip is its visible name.
    /// </summary>
    internal void RefreshLocalization()
    {
        var label = LocalizationService.Translate(TintId);
        LocalizationService.SetSourceAutomationName(this, TintId);
        LocalizationService.SetSourceToolTip(this, TintId);
        AutomationProperties.SetName(this, label);
        ToolTip = label;
    }

    /// <summary>Repaints both the swatch and its selection ring for the live theme.</summary>
    internal void Refresh()
    {
        var tint = Tints.Resolve(TintId);
        var color = Theme.IsDark ? tint.Dark : tint.Light;

        _fill.Fill = new SolidColorBrush(color);
        _ring.Stroke = IsChecked == true
            ? new SolidColorBrush(Theme.IsDark ? WpfColor.FromRgb(255, 255, 255) : WpfColor.FromRgb(26, 26, 26))
            : Brushes.Transparent;
        _ring.Visibility = IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>The ring is a state badge, so the swatch dims rather than disappears on gray.</summary>
    internal void SetAvailable(bool available)
    {
        Opacity = available ? 1.0 : 0.4;
        Cursor = available ? System.Windows.Input.Cursors.Hand : System.Windows.Input.Cursors.Arrow;
    }

    private static void OnVisualInputChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is TintSwatch swatch)
        {
            swatch.Refresh();
            swatch.RefreshLocalization();
        }
    }

    protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.Property == IsEnabledProperty) Refresh();
    }
}
