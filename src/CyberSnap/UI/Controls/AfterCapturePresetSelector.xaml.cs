using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using CyberSnap.Helpers;
using CyberSnap.Services;
using Orientation = System.Windows.Controls.Orientation;
using UserControl = System.Windows.Controls.UserControl;
using WpfFontFamily = System.Windows.Media.FontFamily;
using Brushes = System.Windows.Media.Brushes;
using HAlign = System.Windows.HorizontalAlignment;
using Panel = System.Windows.Controls.Panel;
using Cursors = System.Windows.Input.Cursors;
using Path = System.Windows.Shapes.Path;
using Shape = System.Windows.Shapes.Shape;

namespace CyberSnap.UI.Controls;

/// <summary>
/// Shared capture-preset picker (Basic / Intermediate / Advanced) used by both the
/// SetupWizard (vertical cards + result summary) and Configuration (horizontal cards
/// above the manual chip editor). Selecting a preset raises <see cref="PresetSelected"/>;
/// <see cref="Refresh"/> highlights the preset matching a state, or a read-only
/// Custom badge when the state matches none (manual chip setup).
/// </summary>
public partial class AfterCapturePresetSelector : UserControl
{
    private AfterCapturePreset _selected = AfterCapturePreset.Custom;
    private bool _hasState;

    public AfterCapturePresetSelector()
    {
        InitializeComponent();
        Loaded += (_, _) => Rebuild();
    }

    /// <summary>Raised when the user selects a preset (never for Custom).</summary>
    public event Action<AfterCapturePreset>? PresetSelected;

    public AfterCapturePreset Selected => _selected;

    public Orientation CardsOrientation { get; set; } = Orientation.Horizontal;

    /// <summary>Two-line cards (title + subtitle on one row, description below)
    /// for narrow hosts like the SetupWizard.</summary>
    public bool CompactText { get; set; }

    /// <summary>Highlight the preset matching <paramref name="state"/>, or Custom.</summary>
    public void Refresh(AfterCaptureOutcomeState state)
    {
        _selected = AfterCaptureOutcomePresets.Match(state);
        _hasState = true;
        Rebuild();
    }

    public void RefreshLocalization() => Rebuild();

    private void Rebuild()
    {
        if (CardsHost is null)
            return;

        CardsHost.Children.Clear();
        CardsHost.Orientation = Orientation.Vertical;

        Panel host = CardsOrientation == Orientation.Horizontal
            // One shared row: three equal thirds, no wrap, no dead space.
            ? new System.Windows.Controls.Primitives.UniformGrid { Columns = 3 }
            : new StackPanel { Orientation = Orientation.Vertical };
        CardsHost.Children.Add(host);

        var presets = AfterCaptureOutcomePresets.Selectable;
        for (int i = 0; i < presets.Length; i++)
        {
            var card = BuildPresetCard(presets[i]);
            if (CardsOrientation == Orientation.Horizontal
                && i == presets.Length - 1
                && card is Border last)
                last.Margin = new Thickness(0);
            host.Children.Add(card);
        }

        if (_hasState && _selected == AfterCapturePreset.Custom)
            host.Children.Add(BuildCustomBadge());
    }

    private FrameworkElement BuildPresetCard(AfterCapturePreset preset)
    {
        string title = LocalizationService.Translate(AfterCaptureOutcomePresets.TitleKey(preset));
        string subtitle = LocalizationService.Translate(AfterCaptureOutcomePresets.SubtitleKey(preset));
        string desc = LocalizationService.Translate(AfterCaptureOutcomePresets.DescriptionKey(preset));
        bool selected = _hasState && _selected == preset;

        var titleBlock = new TextBlock
        {
            Text = title,
            FontSize = 13,
            FontWeight = FontWeights.SemiBold,
            FontFamily = new WpfFontFamily("Segoe UI Variable Text"),
            IsHitTestVisible = false
        };
        titleBlock.SetResourceReference(TextBlock.ForegroundProperty, "ThemeTextPrimaryBrush");

        var subtitleBlock = new TextBlock
        {
            Text = subtitle,
            FontSize = 11.5,
            FontWeight = FontWeights.SemiBold,
            FontFamily = new WpfFontFamily("Segoe UI Variable Text"),
            Margin = new Thickness(0, 1, 0, 0),
            IsHitTestVisible = false
        };
        subtitleBlock.SetResourceReference(
            TextBlock.ForegroundProperty,
            selected ? "ThemeAccentBrush" : "ThemeTextSecondaryBrush");

        var descBlock = new TextBlock
        {
            Text = desc,
            FontSize = 11.5,
            FontFamily = new WpfFontFamily("Segoe UI Variable Text"),
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 4, 0, 0),
            IsHitTestVisible = false
        };
        descBlock.SetResourceReference(TextBlock.ForegroundProperty, "ThemeTextSecondaryBrush");

        var body = new StackPanel { Orientation = Orientation.Vertical, VerticalAlignment = VerticalAlignment.Center };
        if (CompactText)
        {
            var header = new StackPanel { Orientation = Orientation.Horizontal };
            titleBlock.Margin = new Thickness(0);
            subtitleBlock.Margin = new Thickness(6, 0, 0, 0);
            subtitleBlock.VerticalAlignment = VerticalAlignment.Center;
            header.Children.Add(titleBlock);
            header.Children.Add(subtitleBlock);
            body.Children.Add(header);
        }
        else
        {
            body.Children.Add(titleBlock);
            body.Children.Add(subtitleBlock);
        }
        body.Children.Add(descBlock);

        var indicator = BuildSelectionIndicator(selected);
        indicator.Margin = new Thickness(10, 0, 0, 0);

        var content = new Grid();
        content.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        content.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        content.Children.Add(body);
        Grid.SetColumn(indicator, 1);
        content.Children.Add(indicator);

        var card = new Border
        {
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(12, 10, 12, 10),
            Margin = CardsOrientation == Orientation.Horizontal
                ? new Thickness(0, 0, 8, 0)
                : new Thickness(0, 0, 0, 8),
            MinWidth = 0,
            HorizontalAlignment = HAlign.Stretch,
            BorderThickness = new Thickness(selected ? 1.5 : 1),
            SnapsToDevicePixels = true,
            Cursor = Cursors.Hand,
            Focusable = true,
            Tag = preset,
            Child = content,
            ToolTip = desc
        };
        card.SetResourceReference(
            Border.BackgroundProperty,
            selected ? "ThemeTabActiveBrush" : "ThemeInputBackgroundBrush");
        card.SetResourceReference(
            Border.BorderBrushProperty,
            selected ? "ThemeAccentBrush" : "ThemeInputBorderBrush");
        card.SetResourceReference(FrameworkElement.FocusVisualStyleProperty, "CyberSnapFocusVisual");
        System.Windows.Automation.AutomationProperties.SetName(card, $"{title} — {subtitle}");

        if (!selected)
        {
            // Dynamic references keep the hover colors in sync when the user
            // switches theme or accent tint while the selector stays open.
            card.MouseEnter += (_, _) =>
            {
                card.SetResourceReference(Border.BackgroundProperty, "ThemeTabHoverBrush");
                card.SetResourceReference(Border.BorderBrushProperty, "ThemeHoverBorderBrush");
            };
            card.MouseLeave += (_, _) =>
            {
                card.SetResourceReference(Border.BackgroundProperty, "ThemeInputBackgroundBrush");
                card.SetResourceReference(Border.BorderBrushProperty, "ThemeInputBorderBrush");
            };
        }

        // MouseLeftButtonDown (not Up): SetupWizard DragMove on bubbling
        // LeftButtonDown otherwise swallows the click, same as outcome pills.
        card.MouseLeftButtonDown += (_, e) =>
        {
            if (e.ChangedButton != MouseButton.Left) return;
            e.Handled = true;
            PresetSelected?.Invoke(preset);
        };
        card.KeyDown += (_, e) =>
        {
            if (e.Key is Key.Enter or Key.Space)
            {
                e.Handled = true;
                PresetSelected?.Invoke(preset);
            }
        };

        return card;
    }

    private static FrameworkElement BuildSelectionIndicator(bool selected)
    {
        var check = new Path
        {
            Data = Geometry.Parse("M 1 4.5 L 3.6 7 L 8.2 2"),
            StrokeThickness = 1.8,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            StrokeLineJoin = PenLineJoin.Round,
            Width = 10,
            Height = 9,
            Stretch = Stretch.Uniform,
            Visibility = selected ? Visibility.Visible : Visibility.Collapsed,
            IsHitTestVisible = false
        };
        if (selected)
            check.SetResourceReference(Shape.StrokeProperty, "ThemeAccentForegroundBrush");

        var circle = new Border
        {
            Width = 18,
            Height = 18,
            CornerRadius = new CornerRadius(9),
            BorderThickness = new Thickness(1.5),
            VerticalAlignment = VerticalAlignment.Center,
            Background = Brushes.Transparent,
            Child = check,
            IsHitTestVisible = false
        };
        if (selected)
        {
            circle.SetResourceReference(Border.BackgroundProperty, "ThemeAccentBrush");
            circle.SetResourceReference(Border.BorderBrushProperty, "ThemeAccentBrush");
        }
        else
        {
            circle.SetResourceReference(Border.BorderBrushProperty, "ThemeTextSecondaryBrush");
        }
        return circle;
    }

    private static FrameworkElement BuildCustomBadge()
    {
        string label = LocalizationService.Translate("Custom");
        var text = new TextBlock
        {
            Text = label,
            FontSize = 11.5,
            VerticalAlignment = VerticalAlignment.Center,
            IsHitTestVisible = false
        };
        text.SetResourceReference(TextBlock.ForegroundProperty, "ThemeTextPrimaryBrush");

        var badge = new Border
        {
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(10, 5, 10, 5),
            Margin = new Thickness(0, 0, 0, 8),
            MinHeight = 26,
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HAlign.Left,
            BorderThickness = new Thickness(1),
            SnapsToDevicePixels = true,
            Child = text
        };
        badge.SetResourceReference(Border.BackgroundProperty, "ThemeInputBackgroundBrush");
        badge.SetResourceReference(Border.BorderBrushProperty, "ThemeInputBorderBrush");
        System.Windows.Automation.AutomationProperties.SetName(badge, label);
        return badge;
    }
}
