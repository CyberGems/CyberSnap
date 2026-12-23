using System.Windows;
using System.Windows.Controls;
using CyberSnap;
using CyberSnap.Models;
using CyberSnap.Services;
using CyberSnap.UI;

internal static partial class Program
{
    private static void CheckUpdateNotice(string? renderDirectory)
    {
        string originalLanguage = LocalizationService.CurrentLanguageSetting;
        const int noteCount = 12;
        string notes = "### Highlights\n" + string.Join("\n", Enumerable.Range(1, noteCount)
            .Select(i => $"- Change {i}: " + string.Join(" ", Enumerable.Repeat("A complete release highlight with enough detail to wrap.", 3))))
            + "\n<details><summary>Español</summary>\n### Novedades\n"
            + string.Join("\n", Enumerable.Range(1, noteCount).Select(i => $"- Cambio {i}: "
                + string.Join(" ", Enumerable.Repeat("Una novedad completa con suficiente detalle para ocupar varias líneas.", 3))))
            + "\n</details>";
        var release = new UpdateCheckResult(new Version(1, 0), new Version(2, 0), "v2.0.0",
            "https://github.com/CyberGems/CyberSnap/releases", null, DateTimeOffset.UtcNow, notes);
        try
        {
            foreach (var theme in new[] { AppThemeMode.Dark, AppThemeMode.Grayscale, AppThemeMode.Light })
            foreach (var language in LocalizationService.Languages)
            {
                Theme.SetMode(theme);
                Theme.ApplyTo(Application.Current.Resources);
                LocalizationService.ApplyCurrentCulture(language.Code);
                var window = new UpdateNoticeWindow();
                try
                {
                    window.Render(release, UpdateNoticePhase.Available, default, false, null);
                    window.Present(new System.Drawing.Point(400, 400), false);
                    Pump();
                    var scroll = Element<ScrollViewer>(window, "NotesScroll");
                    var list = Element<ItemsControl>(window, "NotesList");
                    var later = Element<Button>(window, "LaterButton");
                    Assert(window.Foreground is System.Windows.Media.SolidColorBrush ink && ink.Color == Theme.TextPrimary,
                        "notice renders with the active theme resources");
                    Assert(list.Items.Count == noteCount, "all release highlights remain available");
                    Assert(window.Title.StartsWith("CyberSnap")
                        && (VisualDescendants(window).OfType<TextBlock>().Any(t => t.Text == "CyberSnap")
                            || VisualDescendants(window).OfType<CyberSnap.UI.Controls.BrandWordmark>().Any()),
                        "update notice identifies the app visually and to window automation");
                    Assert(scroll.ScrollableHeight > 0 && scroll.ComputedVerticalScrollBarVisibility == Visibility.Visible,
                        "long release notes have a visible vertical scrollbar");
                    Assert(!scroll.IsAncestorOf(later) && later.TranslatePoint(new Point(), window).Y + later.ActualHeight <= window.ActualHeight,
                        "update actions stay outside scrolling notes and inside the window");
                    scroll.ScrollToEnd(); Pump();
                    Assert(scroll.VerticalOffset > 0 && Math.Abs(scroll.VerticalOffset - scroll.ScrollableHeight) < 1,
                        "release notes can scroll to the final highlight");
                    Render(window, renderDirectory, $"update-notice-{theme}-{language.Code}.png");
                    window.Width = 320;
                    window.MaxHeight = 400;
                    scroll.MaxHeight = 140;
                    Pump();
                    Assert(later.TranslatePoint(new Point(), window).Y + later.ActualHeight <= window.ActualHeight,
                        "wrapped actions remain visible in a compact notice");
                    foreach (var phase in new[] { UpdateNoticePhase.Downloading, UpdateNoticePhase.Ready, UpdateNoticePhase.Installing })
                    {
                        window.Render(release, phase, new UpdateDownloadProgress(50, 100), false, null);
                        Pump();
                        Assert(window.Title.StartsWith("CyberSnap"), "every update phase keeps the app name");
                    }
                }
                finally { window.Close(); Pump(); }
            }
        }
        finally
        {
            Theme.SetMode(AppThemeMode.Dark);
            LocalizationService.ApplyCurrentCulture(originalLanguage);
        }
    }
}
