using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using CyberSnap.Models;
using CyberSnap.Services;
using RadioButton = System.Windows.Controls.RadioButton;
using Brush = System.Windows.Media.Brush;
using Brushes = System.Windows.Media.Brushes;
using WpfColor = System.Windows.Media.Color;
using WpfPoint = System.Windows.Point;
using WpfFontFamily = System.Windows.Media.FontFamily;
using WpfHorizontalAlignment = System.Windows.HorizontalAlignment;
using WpfVerticalAlignment = System.Windows.VerticalAlignment;

namespace CyberSnap.UI.Controls;

/// <summary>
/// A theme picker card: a rounded miniature of the app window painted with the
/// theme's own surfaces and the live accent tint, with the theme name under it
/// and an accent border plus glow when selected. It IS a RadioButton, so
/// grouping / IsChecked / the existing Checked handlers keep working — only the
/// presentation changes.
///
/// The preview is painted from Theme.PreviewPalette(mode), computed off-band, so each
/// card shows its OWN theme instead of the single global DynamicResource palette. The
/// "System" card renders a diagonal light/dark split to signal "follows OS".
/// </summary>
internal sealed class ThemeCard : RadioButton
{
    // Card footprint is configurable so the same control fits the roomy Settings row
    // and the narrow SetupWizard column. Everything inside scales off it.
    private const double DefaultCardWidth = 132;
    private const double PreviewAspect = 9.0 / 16.0;   // height / width of the mini-window

    private double CardW => CardWidth;
    private double PreviewW => CardWidth;
    private double PreviewH => PreviewW * PreviewAspect;

    private Border _card = null!;
    private Border _glow = null!;
    private TextBlock _caption = null!;

    public static readonly DependencyProperty ThemeModeProperty =
        DependencyProperty.Register(nameof(ThemeMode), typeof(AppThemeMode), typeof(ThemeCard),
            new PropertyMetadata(AppThemeMode.Dark, OnVisualChanged));

    public static readonly DependencyProperty CaptionProperty =
        DependencyProperty.Register(nameof(Caption), typeof(string), typeof(ThemeCard),
            new PropertyMetadata("Theme", OnVisualChanged));

    public static readonly DependencyProperty CardWidthProperty =
        DependencyProperty.Register(nameof(CardWidth), typeof(double), typeof(ThemeCard),
            new PropertyMetadata(DefaultCardWidth, OnVisualChanged));

    public static readonly DependencyProperty IsDefaultThemeProperty =
        DependencyProperty.Register(nameof(IsDefaultTheme), typeof(bool), typeof(ThemeCard),
            new PropertyMetadata(false, OnDefaultThemeChanged));

    public AppThemeMode ThemeMode
    {
        get => (AppThemeMode)GetValue(ThemeModeProperty);
        set => SetValue(ThemeModeProperty, value);
    }

    public string Caption
    {
        get => (string)GetValue(CaptionProperty);
        set => SetValue(CaptionProperty, value);
    }

    public double CardWidth
    {
        get => (double)GetValue(CardWidthProperty);
        set => SetValue(CardWidthProperty, value);
    }

    public bool IsDefaultTheme
    {
        get => (bool)GetValue(IsDefaultThemeProperty);
        set => SetValue(IsDefaultThemeProperty, value);
    }

    public ThemeCard()
    {
        Cursor = System.Windows.Input.Cursors.Hand;
        // The card is a RadioButton with a content-only template: keep a focus ring
        // so keyboard users can see which theme they are about to pick.
        FocusVisualStyle = Application.Current?.TryFindResource("CyberSnapFocusVisual") as Style;
        Background = Brushes.Transparent;
        BorderBrush = Brushes.Transparent;
        HorizontalAlignment = WpfHorizontalAlignment.Center;
        VerticalAlignment = WpfVerticalAlignment.Top;
        // Strip the default radio bullet: the whole card is the control.
        Template = (ControlTemplate)XamlReader.Parse(
            "<ControlTemplate xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\" " +
            "TargetType=\"RadioButton\"><ContentPresenter/></ControlTemplate>");

        Content = Build();
        UpdateSelectionVisual();

        Checked += (_, _) => UpdateSelectionVisual();
        Unchecked += (_, _) => UpdateSelectionVisual();
        MouseEnter += (_, _) => UpdateSelectionVisual();
        MouseLeave += (_, _) => UpdateSelectionVisual();
        Loaded += (_, _) =>
        {
            ApplyDefaultTooltip();
            ApplyAccessibleName();
            HookThemeChanges();
        };
        Unloaded += (_, _) =>
        {
            Theme.ModeChanged -= OnThemeChanged;
            _themeHooked = false;
        };
    }

    private bool _themeHooked;

    /// <summary>
    /// The preview panes and the selection glow both carry the accent, and the
    /// card only built them once. A tint change therefore left the most visible
    /// element in Settings showing the previous colour until the theme itself
    /// was switched. Rebuilding on ModeChanged keeps them in step.
    /// </summary>
    private void HookThemeChanges()
    {
        if (_themeHooked) return;
        _themeHooked = true;
        Theme.ModeChanged += OnThemeChanged;
    }

    private void OnThemeChanged() => Dispatcher.BeginInvoke(() => Rebuild());

    /// <summary>
    /// The brush actually painted around the selected card, so a check can see
    /// the highlight the user sees instead of re-deriving it.
    /// </summary>
    internal Brush? HighlightBrush => _card?.BorderBrush;

    private static void OnVisualChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is ThemeCard c) c.Rebuild();
    }

    private static void OnDefaultThemeChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is ThemeCard c) c.ApplyDefaultTooltip();
    }

    private bool _applyingDefaultTip;

    public void ApplyDefaultTooltip()
    {
        if (!IsDefaultTheme || _applyingDefaultTip) return;
        var translated = LocalizationService.Translate("Always use the signature CyberSnap theme. (Default)");
        if (ToolTip?.ToString() == translated) return; // already correct
        _applyingDefaultTip = true;
        ToolTip = translated;
        _applyingDefaultTip = false;
    }

    /// <summary>
    /// The preview is decorative; the card's accessible name is the visible
    /// theme name under it. Keep the catalog key cached so language changes
    /// re-translate the name together with the caption.
    /// </summary>
    private void ApplyAccessibleName()
    {
        if (string.IsNullOrWhiteSpace(Caption)) return;
        LocalizationService.SetSourceAutomationName(this, Caption);
        AutomationProperties.SetName(this, LocalizationService.Translate(Caption));
    }

    private void Rebuild()
    {
        Content = Build();
        UpdateSelectionVisual();
    }

    private FrameworkElement Build()
    {
        var stack = new StackPanel { Width = CardW };
        var pal = Theme.PreviewPalette(ThemeMode);

        // Accent glow sits UNDER the card so a selected tile reads as lit from behind.
        _glow = new Border
        {
            CornerRadius = new CornerRadius(11),
            Margin = new Thickness(-2),
            Background = Brushes.Transparent
        };

        _card = new Border
        {
            Width = CardW,
            Height = PreviewH,
            CornerRadius = new CornerRadius(9),
            Background = new SolidColorBrush(pal.Background),
            BorderThickness = new Thickness(1),
            BorderBrush = new SolidColorBrush(Theme.WithAlpha(pal.TextMuted, 60)),
            ClipToBounds = true,
            Clip = new RectangleGeometry(new Rect(0, 0, CardW, PreviewH), 9, 9),
            Child = BuildPreview(pal)
        };

        var cardHost = new Grid();
        cardHost.Children.Add(_glow);
        cardHost.Children.Add(_card);

        _caption = new TextBlock
        {
            Text = LocalizationService.Translate(Caption),
            TextAlignment = TextAlignment.Center,
            HorizontalAlignment = WpfHorizontalAlignment.Center,
            Margin = new Thickness(0, 8, 0, 0),
            FontFamily = new WpfFontFamily("Segoe UI Variable Text"),
            FontSize = 12.5
        };
        // Keep the English source key cached so ApplyTo re-translates this caption
        // whenever the interface language changes (Rebuild() recreates this TextBlock
        // after ApplyLocalization has already run, so without the cached source the
        // label would either stay English or get stuck on the previously selected one).
        LocalizationService.SetSourceText(_caption, Caption);
        ApplyAccessibleName();

        stack.Children.Add(cardHost);
        stack.Children.Add(_caption);
        return stack;
    }

    private FrameworkElement BuildPreview(Theme.ThemePalette pal)
    {
        if (ThemeMode == AppThemeMode.System)
            return BuildSystemSplit();

        return BuildWindowContent(pal);
    }

    // Three-pane miniature: sidebar with accent pip, main pane with lines, and a
    // pane carrying an accent top bar. Painted from the theme's own palette.
    private FrameworkElement BuildWindowContent(Theme.ThemePalette pal)
    {
        var root = new Grid { Background = new SolidColorBrush(pal.Background) };
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0.24, GridUnitType.Star) });
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0.46, GridUnitType.Star) });

        double insetX = Math.Max(3.0, PreviewW * 0.055);
        double insetY = Math.Max(2.5, PreviewH * 0.10);
        double barHeight = Math.Max(2.0, PreviewH * 0.055);

        var sidebar = new Border
        {
            Background = new SolidColorBrush(pal.Sidebar),
            Padding = new Thickness(insetX * 0.8, insetY, insetX * 0.7, insetY)
        };
        var sidebarStack = new StackPanel();
        sidebarStack.Children.Add(new Ellipse
        {
            Width = 5.5,
            Height = 5.5,
            Fill = new SolidColorBrush(pal.Accent),
            HorizontalAlignment = WpfHorizontalAlignment.Left,
            Margin = new Thickness(0, 0, 0, 4)
        });
        sidebarStack.Children.Add(Line(pal.TextMuted, 0.80, Math.Max(4, PreviewW * 0.10), 4, barHeight));
        sidebarStack.Children.Add(Line(pal.TextMuted, 0.50, Math.Max(4, PreviewW * 0.07), 4, barHeight));
        sidebar.Child = sidebarStack;
        Grid.SetColumn(sidebar, 0);

        var main = new StackPanel
        {
            VerticalAlignment = WpfVerticalAlignment.Center,
            Margin = new Thickness(insetX, 0, insetX * 0.7, 0)
        };
        main.Children.Add(Line(pal.TextLine, 0.95, Math.Max(8, PreviewW * 0.28), 0, barHeight));
        main.Children.Add(Line(pal.TextMuted, 0.72, Math.Max(6, PreviewW * 0.20), 4, barHeight));
        main.Children.Add(Line(pal.TextMuted, 0.48, Math.Max(5, PreviewW * 0.12), 4, barHeight));
        var accentChip = new Border
        {
            Width = Math.Max(6, PreviewW * 0.10),
            Height = Math.Max(3, barHeight),
            CornerRadius = new CornerRadius(barHeight / 2),
            Background = new SolidColorBrush(pal.Accent),
            HorizontalAlignment = WpfHorizontalAlignment.Left,
            Margin = new Thickness(0, 5, 0, 0)
        };
        main.Children.Add(accentChip);
        Grid.SetColumn(main, 1);

        var pane = new Border
        {
            Background = new SolidColorBrush(pal.Surface),
            BorderBrush = new SolidColorBrush(pal.Accent),
            BorderThickness = new Thickness(0, Math.Max(2, PreviewH * 0.035), 0, 0),
            Padding = new Thickness(insetX * 0.7, insetY * 0.75, insetX * 0.5, insetY * 0.75)
        };
        var paneStack = new StackPanel();
        paneStack.Children.Add(Line(pal.TextLine, 0.78, Math.Max(5, PreviewW * 0.12), 0, barHeight));
        paneStack.Children.Add(Line(pal.TextMuted, 0.55, Math.Max(4, PreviewW * 0.09), 4, barHeight));
        pane.Child = paneStack;
        Grid.SetColumn(pane, 2);

        root.Children.Add(sidebar);
        root.Children.Add(main);
        root.Children.Add(pane);
        return root;
    }

    private static FrameworkElement Line(WpfColor color, double opacity, double width, double topMargin, double height)
    {
        return new Border
        {
            Height = height,
            Width = width,
            CornerRadius = new CornerRadius(height / 2),
            Background = new SolidColorBrush(color) { Opacity = opacity },
            HorizontalAlignment = WpfHorizontalAlignment.Left,
            Margin = new Thickness(0, topMargin, 0, 0)
        };
    }

    // Diagonal light/dark split for the "System / follows OS" card.
    private FrameworkElement BuildSystemSplit()
    {
        var light = Theme.PreviewPalette(AppThemeMode.Light);
        var dark = Theme.PreviewPalette(AppThemeMode.Dark);

        var grid = new Grid();

        // Dark half fills the whole window; light half is a clipped top-left triangle.
        var darkLayer = BuildWindowContent(dark);
        var lightLayer = BuildWindowContent(light);
        lightLayer.Clip = new PathGeometry(new[]
        {
            new PathFigure(new WpfPoint(0, 0), new[]
            {
                new LineSegment(new WpfPoint(PreviewW, 0), false),
                new LineSegment(new WpfPoint(0, PreviewH), false)
            }, true)
        });

        grid.Children.Add(darkLayer);
        grid.Children.Add(lightLayer);
        return grid;
    }

    private void UpdateSelectionVisual()
    {
        if (_card == null) return;

        var pal = Theme.PreviewPalette(ThemeMode);
        var accent = ThemeMode == AppThemeMode.System
            ? Theme.PreviewPalette(AppThemeMode.Dark).Accent
            : pal.Accent;

        bool selected = IsChecked == true;
        bool hover = IsMouseOver;

        if (selected)
        {
            _card.BorderBrush = new SolidColorBrush(accent);
            _card.BorderThickness = new Thickness(1.6);
            _glow.Background = new SolidColorBrush(accent);
            _glow.Effect = new DropShadowEffect
            {
                BlurRadius = 9,
                ShadowDepth = 0,
                Opacity = 0.5,
                Color = accent
            };
            _glow.Opacity = 1;
            _caption.FontWeight = FontWeights.SemiBold;
            // The caption sits on the window background, not on the preview tile:
            // fixed near-white text vanished in the Light theme.
            _caption.Foreground = Theme.Brush(Theme.TextPrimary);
        }
        else
        {
            var alpha = hover ? (byte)105 : (byte)55;
            _card.BorderBrush = new SolidColorBrush(Theme.WithAlpha(pal.TextLine, alpha));
            _card.BorderThickness = new Thickness(1);
            _glow.Effect = null;
            _glow.Background = Brushes.Transparent;
            _glow.Opacity = 0;
            _caption.FontWeight = FontWeights.Normal;
            _caption.Foreground = Theme.Brush(Theme.TextSecondary);
        }
    }
}
