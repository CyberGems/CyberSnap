using System.Windows;
using CyberSnap.Models;
using CyberSnap.Services;

namespace CyberSnap.Helpers;

public sealed record HelpMenuContext
{
    public Window? OwnerWindow { get; init; }
    public IntPtr OwnerHandle { get; init; }
    public Func<IntPtr>? HandleProvider { get; init; }
    public AppSettings? Settings { get; init; }
    public Action? CloseMenu { get; init; }
    public Action? BeforeAction { get; init; }
    public Action? ShowShortcuts { get; init; }

    public IntPtr ResolveOwnerHandle() =>
        OwnerHandle != IntPtr.Zero ? OwnerHandle : HandleProvider?.Invoke() ?? IntPtr.Zero;
}

public static class HelpMenuActions
{
    public static void Execute(HelpMenuEntry entry, HelpMenuContext context) =>
        Execute(entry.Action, context);

    public static void Execute(HelpMenuExtra extra, HelpMenuContext context)
    {
        context.CloseMenu?.Invoke();
        context.BeforeAction?.Invoke();
        extra.Invoke();
    }

    public static void Execute(HelpMenuAction action, HelpMenuContext context)
    {
        if (action == HelpMenuAction.CopyDiagnosticInfo)
        {
            // Build the report while the owner window still has its handle and monitor DPI.
            context.BeforeAction?.Invoke();
            DiagnosticReportService.Copy(ResolveSettings(context), context.OwnerWindow, context.ResolveOwnerHandle());
            context.CloseMenu?.Invoke();
            return;
        }

        context.CloseMenu?.Invoke();
        context.BeforeAction?.Invoke();

        var app = Application.Current as App;
        switch (action)
        {
            case HelpMenuAction.KeyboardShortcuts:
                if (context.ShowShortcuts is not null)
                    context.ShowShortcuts();
                else
                    app?.ShowShortcuts(context.OwnerWindow, context.ResolveOwnerHandle());
                break;
            case HelpMenuAction.OnlineDocumentation:
                WikiLinks.OpenHome();
                break;
            case HelpMenuAction.Faq:
                WikiLinks.Open(WikiLinks.FaqPage);
                break;
            case HelpMenuAction.Changelog:
                WikiLinks.OpenUrl(WikiLinks.ChangelogUrl);
                break;
            case HelpMenuAction.ReportIssue:
                WikiLinks.OpenUrl(WikiLinks.IssuesUrl);
                break;
            case HelpMenuAction.StarOnGitHub:
                _ = GitHubStarService.StarAsync();
                break;
            case HelpMenuAction.OfficialWebsite:
                WikiLinks.OpenUrl(WikiLinks.HomepageUrl);
                break;
            case HelpMenuAction.Donate:
                DonationLinks.Open();
                break;
            case HelpMenuAction.KeepVisibleInTray:
                app?.ShowTrayPinTip();
                break;
            case HelpMenuAction.CheckForUpdates:
                app?.ShowAboutAndCheckForUpdates();
                break;
            case HelpMenuAction.About:
                app?.ShowAbout();
                break;
        }
    }

    private static AppSettings ResolveSettings(HelpMenuContext context) =>
        context.Settings
        ?? (Application.Current as App)?.GetSettings()
        ?? SettingsService.LoadStatic()
        ?? new AppSettings();
}
