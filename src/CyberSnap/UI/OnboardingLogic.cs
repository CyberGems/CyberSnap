using System.Windows;
using CyberSnap.Models;
using CyberSnap.Services;

namespace CyberSnap.UI;

/// <summary>Window dimensions chosen by the onboarding shell for a work area.</summary>
internal readonly record struct OnboardingSize(double Width, double Height);

internal static class OnboardingLayout
{
    public const double PreferredWidth = 600;
    public const double PreferredHeight = 600;
    public const double MinHeight = 430;
    public const double EdgeInset = 16;

    /// <summary>
    /// Fits the 600px shell inside the work area with a 16px safety edge, keeping a
    /// usable minimum height and letting the body scroll instead of clipping.
    /// </summary>
    public static OnboardingSize Fit(double workAreaWidth, double workAreaHeight)
    {
        var maxWidth = Math.Max(1, workAreaWidth - EdgeInset * 2);
        var maxHeight = Math.Max(1, workAreaHeight - EdgeInset * 2);
        var width = Math.Min(PreferredWidth, maxWidth);
        var height = Math.Min(PreferredHeight, maxHeight);
        return new OnboardingSize(width, height);
    }

    /// <summary>Centers the fitted shell inside the work area, clamped to the 16px edge.</summary>
    public static Rect FitBounds(double workAreaLeft, double workAreaTop, double workAreaWidth, double workAreaHeight)
    {
        var size = Fit(workAreaWidth, workAreaHeight);
        var left = workAreaLeft + Math.Max(EdgeInset, (workAreaWidth - size.Width) / 2);
        var top = workAreaTop + Math.Max(EdgeInset, (workAreaHeight - size.Height) / 2);
        left = Math.Clamp(left, workAreaLeft + EdgeInset,
            Math.Max(workAreaLeft + EdgeInset, workAreaLeft + workAreaWidth - size.Width - EdgeInset));
        top = Math.Clamp(top, workAreaTop + EdgeInset,
            Math.Max(workAreaTop + EdgeInset, workAreaTop + workAreaHeight - size.Height - EdgeInset));
        return new Rect(left, top, size.Width, size.Height);
    }

    /// <summary>Minimum window height for a fitted work area, never taller than the shell itself.</summary>
    public static double FitMinHeight(double workAreaHeight)
    {
        var size = Fit(PreferredWidth, workAreaHeight);
        return Math.Min(MinHeight, size.Height);
    }
}

internal static class OnboardingFlow
{
    /// <summary>Onboarding stays pending until the persisted completion flag is true.</summary>
    public static bool IsPending(AppSettings settings) => !settings.HasCompletedSetup;

    /// <summary>The language preselectable in the guide: the resolved language, never "auto".</summary>
    public static string PreselectLanguage(AppSettings settings) =>
        LocalizationService.ResolveLanguageCode(settings.InterfaceLanguage);

    /// <summary>
    /// Orders the language picker with English and Spanish first, then the
    /// remaining languages in the order supplied by the caller.
    /// </summary>
    public static IReadOnlyList<LocalizationLanguage> OrderLanguages(
        IEnumerable<LocalizationLanguage> languages)
    {
        var source = languages.ToArray();
        var ordered = new List<LocalizationLanguage>(source.Length);
        foreach (var code in new[] { LocalizationService.DefaultLanguageCode, "es" })
        {
            foreach (var language in source)
            {
                if (string.Equals(language.Code, code, StringComparison.OrdinalIgnoreCase))
                    ordered.Add(language);
            }
        }

        foreach (var language in source)
        {
            if (!ordered.Contains(language))
                ordered.Add(language);
        }
        return ordered;
    }

    /// <summary>
    /// Persists completion through a supplied synchronous save. A failed save
    /// restores the previous completion flag so a later retry starts cleanly.
    /// </summary>
    public static bool Complete(AppSettings settings, Func<bool> persist)
    {
        var previous = settings.HasCompletedSetup;
        settings.HasCompletedSetup = true;
        bool saved;
        try
        {
            saved = persist();
        }
        catch (Exception ex)
        {
            AppDiagnostics.LogError("setup.complete", ex);
            saved = false;
        }

        if (!saved)
            settings.HasCompletedSetup = previous;
        return saved;
    }
}
