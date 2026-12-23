using CyberSnap.Services;
using CyberSnap.UI.Editor;

namespace CyberSnap.Tests;

public class EditorUntitledTitleTests
{
    [Fact]
    public void UntitledTitleUsesLocalizedFormatAndClampsNonPositiveNumbers()
    {
        string format = LocalizationService.Translate("Untitled {0}");
        Assert.Equal(string.Format(format, 1), EditorDocument.FormatUntitledTitle(1));
        Assert.Equal(string.Format(format, 12), EditorDocument.FormatUntitledTitle(12));
        Assert.Equal(string.Format(format, 1), EditorDocument.FormatUntitledTitle(0));
        Assert.Equal(string.Format(format, 1), EditorDocument.FormatUntitledTitle(-3));
    }
}
