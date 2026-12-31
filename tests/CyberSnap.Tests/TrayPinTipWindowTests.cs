using System.IO;

namespace CyberSnap.Tests;

public sealed class TrayPinTipWindowTests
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

    [Fact]
    public void PinTipWindowKeepsATransparentShadowBufferAroundTheCard()
    {
        var root = FindRepoRoot();
        var xaml = File.ReadAllText(Path.Combine(root, "src", "CyberSnap", "UI", "TrayPinTipWindow.xaml"));
        var code = File.ReadAllText(Path.Combine(root, "src", "CyberSnap", "UI", "TrayPinTipWindow.xaml.cs"));

        Assert.Contains("Margin=\"20\"", xaml);
        Assert.Contains("DropShadowEffect", xaml);
        Assert.DoesNotContain("TopTail", xaml);
        Assert.DoesNotContain("BottomTail", xaml);
        Assert.Contains("CardBuffer = 20", code);
        Assert.Contains("const double gap = 6 - CardBuffer;", code);
    }
}
