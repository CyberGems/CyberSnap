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
