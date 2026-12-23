using System.Windows;
using FontFamily = System.Windows.Media.FontFamily;
using UserControl = System.Windows.Controls.UserControl;

namespace CyberSnap.UI.Controls;

public partial class BrandWordmark : UserControl
{
    public static readonly DependencyProperty WordmarkFontSizeProperty =
        DependencyProperty.Register(
            nameof(WordmarkFontSize),
            typeof(double),
            typeof(BrandWordmark),
            new PropertyMetadata(13.5));

    public static readonly DependencyProperty WordmarkFontFamilyProperty =
        DependencyProperty.Register(
            nameof(WordmarkFontFamily),
            typeof(FontFamily),
            typeof(BrandWordmark),
            new PropertyMetadata(new FontFamily("Segoe UI Variable Display")));

    public BrandWordmark()
    {
        InitializeComponent();
        PrefixText.FontWeight = FontWeight.FromOpenTypeWeight(550);
    }

    public double WordmarkFontSize
    {
        get => (double)GetValue(WordmarkFontSizeProperty);
        set => SetValue(WordmarkFontSizeProperty, value);
    }

    public FontFamily WordmarkFontFamily
    {
        get => (FontFamily)GetValue(WordmarkFontFamilyProperty);
        set => SetValue(WordmarkFontFamilyProperty, value);
    }
}
