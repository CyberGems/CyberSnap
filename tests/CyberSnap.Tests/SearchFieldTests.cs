using System.IO;

namespace CyberSnap.Tests;

public sealed class SearchFieldTests
{
    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "CyberSnap.sln"))
                || Directory.Exists(Path.Combine(dir.FullName, "src", "CyberSnap")))
                return dir.FullName;
            dir = dir.Parent;
        }
        throw new DirectoryNotFoundException("Could not locate CyberSnap repository root.");
    }

    private static string Read(params string[] parts) =>
        File.ReadAllText(Path.Combine(new[] { FindRepoRoot() }.Concat(parts).ToArray()));

    [Fact]
    public void AppTemplateOwnsTheHoverFocusAndUnderlineLayers()
    {
        var app = Read("src", "CyberSnap", "App.xaml");
        Assert.Contains("<Style TargetType=\"{x:Type controls:SearchField}\">", app);
        Assert.Contains("x:Name=\"HoverBorder\"", app);
        Assert.Contains("x:Name=\"FocusBorder\"", app);
        Assert.Contains("x:Name=\"HoverSurface\"", app);
        Assert.Contains("x:Name=\"FocusSurface\"", app);
        Assert.Contains("x:Name=\"TopHighlight\"", app);
        Assert.Contains("x:Name=\"UnderlineTrack\"", app);
        Assert.Contains("SearchFieldUnderlineMaskBrush", app);
        Assert.Contains("x:Key=\"SearchFieldIconStyle\"", app);
        Assert.Contains("x:Key=\"SearchFieldGlyphStyle\"", app);
        Assert.Contains("xmlns:controls=\"clr-namespace:CyberSnap.UI.Controls\"", app);
        // The control must follow the live theme and accent tint, never fixed colours.
        Assert.DoesNotContain("Background=\"#", app);
    }

    [Fact]
    public void ControlCreatesTheUnderlineTransformInCode()
    {
        var code = Read("src", "CyberSnap", "UI", "Controls", "SearchField.cs");
        Assert.Contains("new ScaleTransform(0, 1)", code);
        Assert.Contains("SystemParameters.ClientAreaAnimation", code);
        Assert.Contains("QuadraticEase", code);
    }

    [Theory]
    [InlineData("src/CyberSnap/UI/HistoryWindow.xaml", "<controls:SearchField x:Name=\"ImageSearchField\"")]
    [InlineData("src/CyberSnap/UI/SettingsWindow.xaml", "<controls:SearchField x:Name=\"SettingsSearchBar\"")]
    [InlineData("src/CyberSnap/UI/ShortcutsWindow.xaml", "<controls:SearchField Grid.Row=\"1\"")]
    [InlineData("src/CyberSnap/UI/OcrResultWindow.xaml", "<controls:SearchField x:Name=\"SearchBoxShell\"")]
    public void EachWpfSearchSurfaceUsesTheSharedSearchField(string relativePath, string marker)
    {
        var xaml = Read(relativePath.Split('/'));
        Assert.Contains(marker, xaml);
        Assert.Contains("</controls:SearchField>", xaml);
    }

    [Theory]
    [InlineData("src/CyberSnap/UI/HistoryWindow.xaml")]
    [InlineData("src/CyberSnap/UI/SettingsWindow.xaml")]
    [InlineData("src/CyberSnap/UI/ShortcutsWindow.xaml")]
    [InlineData("src/CyberSnap/UI/OcrResultWindow.xaml")]
    public void EachWpfSearchSurfaceShowsAMagnifier(string relativePath)
    {
        // Every search box in the app carries a magnifier that is muted at rest and
        // takes the accent while the field has focus. SearchFieldIconStyle covers the
        // Path glyph and SearchFieldGlyphStyle the font glyph, both keyed on the
        // SearchField ancestor.
        var xaml = Read(relativePath.Split('/'));
        var start = xaml.IndexOf("<controls:SearchField", StringComparison.Ordinal);
        Assert.True(start >= 0, $"SearchField not found in {relativePath}");
        var end = xaml.IndexOf("</controls:SearchField>", start, StringComparison.Ordinal);
        Assert.True(end > start, $"SearchField block is not closed in {relativePath}");
        var block = xaml[start..end];
        Assert.True(
            block.Contains("SearchFieldIconStyle", StringComparison.Ordinal) ||
            block.Contains("SearchFieldGlyphStyle", StringComparison.Ordinal),
            $"{relativePath} search field has no magnifier icon");
    }

    [Fact]
    public void HistorySearchFieldNoLongerPaintsItsOwnBorder()
    {
        var xaml = Read("src", "CyberSnap", "UI", "HistoryWindow.xaml");
        var actions = Read("src", "CyberSnap", "UI", "History", "HistoryWindow.Actions.cs");
        Assert.DoesNotContain("ImageSearchBorder", xaml);
        Assert.DoesNotContain("ApplyIdleSearchBorder", actions);
        Assert.DoesNotContain("ImageSearchBorder", actions);
    }

    [Fact]
    public void OcrSearchTextBoxCentersItsCaretInsideTheField()
    {
        // The OCR field is only 24 DIP high. When the TextBox filled the whole field
        // and its content host bound Margin/VerticalContentAlignment, the caret line
        // landed 1-2.5 px below centre at 125% DPI (1 px gap to the underline at
        // UiScale 1.25). Keeping the TextBox shorter than the field and centred, with
        // the same plain content host the Gallery and Settings fields use, measured
        // a 0 px offset at UiScale 1.0, 1.1, 1.25 and 1.5.
        var xaml = Read("src", "CyberSnap", "UI", "OcrResultWindow.xaml");
        var start = xaml.IndexOf("<TextBox x:Name=\"SearchTextBox\"", StringComparison.Ordinal);
        Assert.True(start >= 0, "SearchTextBox not found in OcrResultWindow.xaml");
        var end = xaml.IndexOf("</TextBox>", start, StringComparison.Ordinal);
        Assert.True(end > start, "SearchTextBox block is not closed");
        var block = xaml[start..end];
        Assert.Contains("Height=\"22\"", block);
        Assert.Contains("VerticalAlignment=\"Center\"", block);
        Assert.Contains("VerticalContentAlignment=\"Center\"", block);
        Assert.Contains("Margin=\"0\"", block);
        Assert.Contains("<ScrollViewer x:Name=\"PART_ContentHost\" Background=\"Transparent\"/>", block);
        Assert.DoesNotContain("Margin=\"{TemplateBinding Padding}\"", block);
        Assert.DoesNotContain("VerticalContentAlignment=\"{TemplateBinding VerticalContentAlignment}\"", block);
    }

    [Fact]
    public void EveryHostedTextBoxOptsOutOfTheDefaultFocusVisual()
    {
        foreach (var path in new[]
                 {
                     new[] { "src", "CyberSnap", "UI", "HistoryWindow.xaml" },
                     new[] { "src", "CyberSnap", "UI", "SettingsWindow.xaml" },
                     new[] { "src", "CyberSnap", "UI", "OcrResultWindow.xaml" },
                 })
        {
            var xaml = Read(path);
            Assert.Contains("FocusVisualStyle=\"{x:Null}\"", xaml);
            Assert.Contains("CaretBrush=\"{DynamicResource ThemeAccentBrush}\"", xaml);
        }
        var shortcuts = Read("src", "CyberSnap", "UI", "ShortcutsWindow.xaml");
        Assert.Contains("<Setter Property=\"FocusVisualStyle\" Value=\"{x:Null}\"/>", shortcuts);
        Assert.Contains("<Setter Property=\"CaretBrush\" Value=\"{DynamicResource ThemeAccentBrush}\"/>", shortcuts);
    }
}
