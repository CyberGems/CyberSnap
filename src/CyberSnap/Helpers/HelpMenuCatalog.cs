namespace CyberSnap.Helpers;

public enum HelpMenuAction
{
    KeyboardShortcuts,
    OnlineDocumentation,
    Faq,
    Changelog,
    ReportIssue,
    CopyDiagnosticInfo,
    StarOnGitHub,
    OfficialWebsite,
    Donate,
    KeepVisibleInTray,
    CheckForUpdates,
    About,
}

public sealed record HelpMenuEntry(
    HelpMenuAction Action,
    string LabelKey,
    string IconId,
    bool SeparatorBefore = false,
    string? Shortcut = null);

public sealed record HelpMenuExtra(
    string Id,
    string LabelKey,
    string IconId,
    Action Invoke);

/// <summary>
/// Single source of truth for the suite Help submenu order, labels and icons.
/// The tray Help submenu includes Donate; the in-app More menus keep Donate as
/// the first row of the menu itself and omit it from Help.
/// </summary>
public static class HelpMenuCatalog
{
    public const string HelpLabelKey = "Help";
    public const string HelpIconId = "question";

    public static IReadOnlyList<HelpMenuEntry> Tray { get; } = Build(includeDonate: true);
    public static IReadOnlyList<HelpMenuEntry> More { get; } = Build(includeDonate: false);

    private static IReadOnlyList<HelpMenuEntry> Build(bool includeDonate)
    {
        var entries = new List<HelpMenuEntry>
        {
            new(HelpMenuAction.KeyboardShortcuts, "Keyboard shortcuts", "menu", Shortcut: "Ctrl+/"),
            new(HelpMenuAction.OnlineDocumentation, "Online documentation", "document"),
            new(HelpMenuAction.Faq, "FAQ", "question"),
            new(HelpMenuAction.Changelog, "Changelog", "restore"),
            new(HelpMenuAction.ReportIssue, "Report an issue", "warning"),
            new(HelpMenuAction.CopyDiagnosticInfo, "Copy diagnostic info", "copy"),
            new(HelpMenuAction.StarOnGitHub, "Star on GitHub", "star", SeparatorBefore: true),
            new(HelpMenuAction.OfficialWebsite, "Official website", "gem"),
        };
        if (includeDonate)
            entries.Add(new(HelpMenuAction.Donate, "Donate", "heart"));
        entries.Add(new(HelpMenuAction.KeepVisibleInTray, "Keep visible in tray...", "pin", SeparatorBefore: true));
        entries.Add(new(HelpMenuAction.CheckForUpdates, "Check for updates...", "download", SeparatorBefore: true));
        entries.Add(new(HelpMenuAction.About, "About CyberSnap...", "info"));
        return entries;
    }
}
