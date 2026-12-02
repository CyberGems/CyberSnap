using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Markup;

namespace CyberSnap.Services;

public sealed record LocalizationLanguage(string Code, string EnglishName, string NativeName, bool IsRightToLeft,
    string? InstallerName = null, string? InstallerMessagesFile = null);

public static class LocalizationService
{
    public const string AutoLanguageCode = "auto";
    public const string DefaultLanguageCode = "en";

    // Shipped interface languages. Every entry here must have a locale file at
    // full key coverage; Test-Localization.ps1 fails otherwise. Adding a
    // language requires a reviewer who can verify the translated text, not just
    // a complete file.
    private static readonly LocalizationLanguage[] BuiltInLanguages =
    [
        new(DefaultLanguageCode, "English", "English", false, "english", "Default.isl"),
        new("de", "German", "Deutsch", false, "german", "Languages\\German.isl"),
        new("es", "Spanish", "Español", false, "spanish", "Languages\\Spanish.isl"),
        new("fr", "French", "Français", false, "french", "Languages\\French.isl"),
        new("it", "Italian", "Italiano", false, "italian", "Languages\\Italian.isl"),
        new("pt-BR", "Portuguese (Brazil)", "Português (Brasil)", false, "brazilianportuguese", "Languages\\BrazilianPortuguese.isl"),
    ];

    private static readonly DependencyProperty SourceTextProperty =
        DependencyProperty.RegisterAttached("SourceText", typeof(string), typeof(LocalizationService));

    public static string GetSourceText(DependencyObject obj) => (string)obj.GetValue(SourceTextProperty);
    public static void SetSourceText(DependencyObject obj, string value) => obj.SetValue(SourceTextProperty, value);

    private static readonly DependencyProperty SourceContentProperty =
        DependencyProperty.RegisterAttached("SourceContent", typeof(string), typeof(LocalizationService));

    public static string GetSourceContent(DependencyObject obj) => (string)obj.GetValue(SourceContentProperty);
    public static void SetSourceContent(DependencyObject obj, string value) => obj.SetValue(SourceContentProperty, value);

    private static readonly DependencyProperty SourceHeaderProperty =
        DependencyProperty.RegisterAttached("SourceHeader", typeof(string), typeof(LocalizationService));

    private static readonly DependencyProperty SourceToolTipProperty =
        DependencyProperty.RegisterAttached("SourceToolTip", typeof(string), typeof(LocalizationService));

    public static string GetSourceToolTip(DependencyObject obj) => (string)obj.GetValue(SourceToolTipProperty);
    public static void SetSourceToolTip(DependencyObject obj, string value) => obj.SetValue(SourceToolTipProperty, value);

    // Original text for the accessible name and help text. UI Automation reads
    // AutomationProperties.Name/HelpText, which ApplyTo never translated, so a
    // screen reader in a Spanish, German, French, Italian or Portuguese build
    // announced English. Cached like the other Source* properties so a second
    // ApplyTo pass re-translates the original rather than the translation.
    private static readonly DependencyProperty SourceAutomationNameProperty =
        DependencyProperty.RegisterAttached("SourceAutomationName", typeof(string), typeof(LocalizationService));

    public static string GetSourceAutomationName(DependencyObject obj) => (string)obj.GetValue(SourceAutomationNameProperty);
    public static void SetSourceAutomationName(DependencyObject obj, string value) => obj.SetValue(SourceAutomationNameProperty, value);

    private static readonly DependencyProperty SourceAutomationHelpTextProperty =
        DependencyProperty.RegisterAttached("SourceAutomationHelpText", typeof(string), typeof(LocalizationService));

    public static string GetSourceAutomationHelpText(DependencyObject obj) => (string)obj.GetValue(SourceAutomationHelpTextProperty);
    public static void SetSourceAutomationHelpText(DependencyObject obj, string value) => obj.SetValue(SourceAutomationHelpTextProperty, value);

    private static readonly object Gate = new();
    private static readonly Dictionary<string, IReadOnlyDictionary<string, string>> TranslationCache =
        new(StringComparer.OrdinalIgnoreCase);

    public static string CurrentLanguageCode { get; private set; } = DefaultLanguageCode;
    public static string CurrentLanguageSetting { get; private set; } = AutoLanguageCode;

    public static IReadOnlyList<LocalizationLanguage> Languages => GetAvailableLanguages();

    public static bool HasInterfaceTranslations(string languageCode)
    {
        var normalized = NormalizeLanguageSetting(languageCode);
        if (string.Equals(normalized, DefaultLanguageCode, StringComparison.OrdinalIgnoreCase))
            return true;

        if (string.Equals(normalized, AutoLanguageCode, StringComparison.OrdinalIgnoreCase))
            normalized = ResolveLanguageCode(normalized);

        return File.Exists(Path.Combine(GetLocalizationDirectory(), $"{normalized}.json"));
    }

    public static string NormalizeLanguageSetting(string? languageCode)
    {
        if (string.IsNullOrWhiteSpace(languageCode) ||
            string.Equals(languageCode, AutoLanguageCode, StringComparison.OrdinalIgnoreCase))
        {
            return AutoLanguageCode;
        }

        var normalized = NormalizeLanguageAlias(languageCode.Trim().Replace('_', '-'));
        var languages = Languages;
        var exact = languages.FirstOrDefault(language =>
            string.Equals(language.Code, normalized, StringComparison.OrdinalIgnoreCase));
        if (exact is not null)
            return exact.Code;

        var neutral = NormalizeLanguageAlias(normalized.Split('-', 2)[0]);
        return languages.Any(language => string.Equals(language.Code, neutral, StringComparison.OrdinalIgnoreCase))
            ? neutral
            : AutoLanguageCode;
    }

    private static string NormalizeLanguageAlias(string languageCode)
    {
        // Portuguese is the only shipped language whose neutral culture code
        // differs from its file name. Removed languages (Chinese, Norwegian,
        // Arabic and the rest) have no alias: an unknown culture falls through
        // to the auto-detect path instead of pointing at a missing file.
        if (languageCode.Equals("pt", StringComparison.OrdinalIgnoreCase))
            return "pt-BR";

        return languageCode;
    }

    public static string ResolveLanguageCode(string? languageSetting, CultureInfo? systemCulture = null)
    {
        var normalized = NormalizeLanguageSetting(languageSetting);
        if (!string.Equals(normalized, AutoLanguageCode, StringComparison.OrdinalIgnoreCase))
            return normalized;

        var culture = systemCulture ?? CultureInfo.CurrentUICulture;
        var languages = Languages;
        var exact = languages.FirstOrDefault(language =>
            string.Equals(language.Code, culture.Name, StringComparison.OrdinalIgnoreCase));
        if (exact is not null)
            return exact.Code;

        var neutral = culture.TwoLetterISOLanguageName;
        return languages.Any(language => string.Equals(language.Code, neutral, StringComparison.OrdinalIgnoreCase))
            ? neutral
            : DefaultLanguageCode;
    }

    public static LocalizationLanguage GetLanguage(string languageCode)
    {
        var resolved = ResolveLanguageCode(languageCode);
        return Languages.First(language => string.Equals(language.Code, resolved, StringComparison.OrdinalIgnoreCase));
    }

    public static void ApplyCurrentCulture(string? languageSetting)
    {
        CurrentLanguageSetting = NormalizeLanguageSetting(languageSetting);
        var languageCode = ResolveLanguageCode(CurrentLanguageSetting);
        CurrentLanguageCode = languageCode;

        try
        {
            var culture = CultureInfo.GetCultureInfo(languageCode);
            CultureInfo.CurrentUICulture = culture;
            CultureInfo.CurrentCulture = culture;
            CultureInfo.DefaultThreadCurrentUICulture = culture;
            CultureInfo.DefaultThreadCurrentCulture = culture;
        }
        catch (CultureNotFoundException)
        {
            CurrentLanguageCode = DefaultLanguageCode;
        }
    }

    public static string ResolveContentLanguageCode(string? languageSetting = null, CultureInfo? systemCulture = null)
    {
        var normalized = NormalizeLanguageSetting(languageSetting ?? CurrentLanguageSetting);
        if (!string.Equals(normalized, AutoLanguageCode, StringComparison.OrdinalIgnoreCase))
            return ResolveLanguageCode(normalized);

        var culture = systemCulture ?? CultureInfo.InstalledUICulture;
        return string.IsNullOrWhiteSpace(culture.Name) ? DefaultLanguageCode : culture.Name;
    }

    public static string Translate(string text) => Translate(CurrentLanguageCode, text);

    public static string Translate(string languageCode, string text)
    {
        if (string.IsNullOrEmpty(text))
            return text;

        var resolved = ResolveLanguageCode(languageCode);
        var translations = GetTranslations(resolved);
        
        if (translations.TryGetValue(text, out var translated) && !string.IsNullOrWhiteSpace(translated))
            return translated;

        return text;
    }

    public static void ApplyTo(DependencyObject root, string? languageSetting = null)
    {
        var languageCode = ResolveLanguageCode(languageSetting ?? CurrentLanguageCode);
        CurrentLanguageCode = languageCode;
        var language = GetLanguage(languageCode);
        var flowDirection = language.IsRightToLeft ? System.Windows.FlowDirection.RightToLeft : System.Windows.FlowDirection.LeftToRight;

        foreach (var element in Enumerate(root))
        {
            try
            {
                ApplyToElement(element, languageCode, flowDirection);
            }
            catch (Exception ex)
            {
                AppDiagnostics.LogWarning("localization.apply-element", ex.Message, ex);
            }
        }
    }

    private static void ApplyToElement(DependencyObject element, string languageCode, System.Windows.FlowDirection flowDirection)
    {
        if (element is FrameworkElement frameworkElement)
        {
            frameworkElement.FlowDirection = ShouldPreserveLeftToRight(frameworkElement)
                ? System.Windows.FlowDirection.LeftToRight
                : flowDirection;
            try { frameworkElement.Language = XmlLanguage.GetLanguage(languageCode); } catch { }
        }

        if (element is Window window)
        {
            window.FlowDirection = flowDirection;
            if (!string.IsNullOrWhiteSpace(window.Title))
            {
                var source = GetOrSetSource(window, SourceTextProperty, window.Title);
                window.Title = Translate(languageCode, source);
            }
        }

        if (element is TextBlock textBlock)
        {
            if (IsIconTextBlock(textBlock))
            {
                textBlock.FlowDirection = System.Windows.FlowDirection.LeftToRight;
                return;
            }

            // Skip the ComboBox "selection box" (the ContentPresenter/TextBlock in the
            // ComboBox chrome that mirrors the selected item while closed). It is NOT a
            // ComboBoxItem, so it would otherwise be translated directly here — caching a
            // stale SourceText (e.g. "English") and re-translating it on the next pass,
            // overwriting the correct selected-item display. Letting it mirror the already-
            // translated selected ComboBoxItem.Content keeps it correct without double work.
            if (IsInComboBoxSelectionBox(textBlock))
                return;

            if (textBlock.Inlines.Count > 0)
            {
                foreach (var inline in textBlock.Inlines.ToArray())
                    ApplyToInline(inline, languageCode);
            }
            else
            {
                var sourceText = textBlock.GetValue(SourceTextProperty) as string;
                if (!string.IsNullOrEmpty(textBlock.Text))
                {
                    if (!string.IsNullOrEmpty(sourceText))
                    {
                        textBlock.Text = Translate(languageCode, sourceText);
                    }
                    else
                    {
                        var source = GetOrSetSource(textBlock, SourceTextProperty, textBlock.Text);
                        textBlock.Text = Translate(languageCode, source);
                    }
                }
                else if (!string.IsNullOrEmpty(sourceText))
                {
                    textBlock.Text = Translate(languageCode, sourceText);
                }
            }
        }

        if (element is HeaderedContentControl headered && headered.Header is string header)
        {
            var source = GetOrSetSource(headered, SourceHeaderProperty, header);
            headered.Header = Translate(languageCode, source);
        }

        if (element is ContentControl contentControl)
        {
            // Skip ContentControls inside a ComboBoxItem template (e.g. the
            // ContentPresenter that renders the selected item display).  The visual-
            // tree walk reaches this ContentPresenter, caches its string Content via
            // SourceContentProperty, then re-translates from the stale cache on every
            // ApplyTo pass — overwriting the correct labels set by
            // RefreshLanguageComboDisplay.  ComboBoxItems themselves are NOT skipped
            // so that other ComboBoxes (toast duration, monitor, etc.) still get their
            // SourceContent translated.
            if (element is not ComboBoxItem && IsInsideComboBoxItem(contentControl))
                return;

            // Check if SourceContent attached property is set
            var sourceContent = contentControl.GetValue(SourceContentProperty) as string;
            if (!string.IsNullOrEmpty(sourceContent))
            {
                contentControl.Content = Translate(languageCode, sourceContent);
            }
            else if (contentControl.Content is string content)
            {
                var source = GetOrSetSource(contentControl, SourceContentProperty, content);
                contentControl.Content = Translate(languageCode, source);
            }
        }

        if (element is FrameworkElement toolTipElement)
        {
            // Check if SourceToolTip attached property is set
            var sourceToolTip = toolTipElement.GetValue(SourceToolTipProperty) as string;
            if (!string.IsNullOrEmpty(sourceToolTip))
            {
                toolTipElement.ToolTip = Translate(languageCode, sourceToolTip);
            }
            else if (toolTipElement.ToolTip is string toolTip)
            {
                var source = GetOrSetSource(toolTipElement, SourceToolTipProperty, toolTip);
                toolTipElement.ToolTip = Translate(languageCode, source);
            }
        }

        if (element is FrameworkElement automationElement)
            TranslateAutomation(automationElement, languageCode);
    }

    /// <summary>
    /// UI Automation reads AutomationProperties.Name/HelpText, which no other
    /// branch of this pass touches. A screen reader in a translated build
    /// therefore announced English. Only a value that is itself an English
    /// catalog key is treated as source text: a value some code path already
    /// localized is not an English key, so it is left alone and the pass stays
    /// idempotent. The cached SourceAutomation* value is what carries the
    /// original across a later language switch, when the property holds the
    /// previous language's text.
    /// </summary>
    private static void TranslateAutomation(FrameworkElement element, string languageCode)
    {
        TranslateAutomationValue(element, SourceAutomationNameProperty,
            System.Windows.Automation.AutomationProperties.NameProperty, languageCode);
        TranslateAutomationValue(element, SourceAutomationHelpTextProperty,
            System.Windows.Automation.AutomationProperties.HelpTextProperty, languageCode);
    }

    private static void TranslateAutomationValue(
        FrameworkElement element,
        DependencyProperty sourceProperty,
        DependencyProperty targetProperty,
        string languageCode)
    {
        var current = element.GetValue(targetProperty) as string;

        if (element.GetValue(sourceProperty) is string cached)
        {
            // Translate from the cached original, never from the value produced
            // by the previous pass: that keeps a language switch stable and
            // avoids translating a translation.
            element.SetValue(targetProperty, Translate(languageCode, cached));
            return;
        }

        if (string.IsNullOrWhiteSpace(current))
            return;

        // Only a value that is itself an English catalog key is treated as source
        // text. A name some code path already localized is not an English key,
        // so it is left alone and the pass stays idempotent.
        if (!GetTranslations(DefaultLanguageCode).ContainsKey(current))
            return;

        element.SetValue(sourceProperty, current);
        element.SetValue(targetProperty, Translate(languageCode, current));
    }

    private static string GetOrSetSource(DependencyObject element, DependencyProperty property, string currentValue)
    {
        if (element.GetValue(property) is string existing)
            return existing;

        element.SetValue(property, currentValue);
        return currentValue;
    }

    private static bool ShouldPreserveLeftToRight(FrameworkElement element) =>
        element is TextBlock textBlock && IsIconTextBlock(textBlock);

    private static bool IsInsideComboBox(DependencyObject element)
    {
        var current = element;
        while (current != null)
        {
            current = System.Windows.Media.VisualTreeHelper.GetParent(current);
            if (current is System.Windows.Controls.ComboBox)
                return true;
        }
        return false;
    }

    private static bool IsInsideComboBoxItem(DependencyObject element)
    {
        var current = element;
        while (current != null)
        {
            current = System.Windows.Media.VisualTreeHelper.GetParent(current);
            if (current is System.Windows.Controls.ComboBoxItem)
                return true;
        }
        return false;
    }

    // True for elements that live in a ComboBox's selection box (the chrome that
    // mirrors the selected item while the popup is closed): inside a ComboBox but
    // not inside any ComboBoxItem. Used to keep ApplyTo from translating — and thus
    // caching a stale source for — the selected-item display.
    private static bool IsInComboBoxSelectionBox(DependencyObject element) =>
        IsInsideComboBox(element) && !IsInsideComboBoxItem(element);


    private static bool IsIconTextBlock(TextBlock textBlock)
    {
        if (IsIconFont(textBlock.FontFamily))
            return true;

        return IsPrivateUseGlyph(textBlock.Text);
    }

    private static bool IsIconFont(System.Windows.Media.FontFamily? fontFamily)
    {
        var family = fontFamily?.ToString();
        return !string.IsNullOrWhiteSpace(family) &&
               (family.Contains("Segoe Fluent Icons", StringComparison.OrdinalIgnoreCase) ||
                family.Contains("Segoe MDL2 Assets", StringComparison.OrdinalIgnoreCase));
    }

    private static bool IsPrivateUseGlyph(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return false;

        var trimmed = text.Trim();
        return trimmed.Length <= 2 && trimmed.All(ch => ch is >= '\uE000' and <= '\uF8FF');
    }

    private static void ApplyToInline(Inline inline, string languageCode)
    {
        if (inline is Run run)
        {
            if (string.IsNullOrEmpty(run.Text))
                return;

            var source = GetOrSetSource(run, SourceTextProperty, run.Text);
            run.Text = Translate(languageCode, source);
            return;
        }

        if (inline is Span span)
        {
            foreach (var child in span.Inlines.ToArray())
                ApplyToInline(child, languageCode);
        }
    }

    private static IEnumerable<DependencyObject> Enumerate(DependencyObject root)
    {
        var seen = new HashSet<DependencyObject>();
        var stack = new Stack<DependencyObject>();
        stack.Push(root);

        while (stack.Count > 0)
        {
            var current = stack.Pop();
            if (!seen.Add(current))
                continue;

            yield return current;

            DependencyObject[] logicalChildren;
            try
            {
                logicalChildren = LogicalTreeHelper.GetChildren(current)
                    .OfType<DependencyObject>()
                    .ToArray();
            }
            catch (Exception ex)
            {
                AppDiagnostics.LogWarning("localization.enumerate-logical", ex.Message, ex);
                logicalChildren = [];
            }

            foreach (var child in logicalChildren)
                stack.Push(child);

            int visualChildren;
            try { visualChildren = System.Windows.Media.VisualTreeHelper.GetChildrenCount(current); }
            catch { visualChildren = 0; }

            for (int i = visualChildren - 1; i >= 0; i--)
            {
                try { stack.Push(System.Windows.Media.VisualTreeHelper.GetChild(current, i)); }
                catch { }
            }
        }
    }

    private static IReadOnlyDictionary<string, string> GetTranslations(string languageCode)
    {
        lock (Gate)
        {
            if (TranslationCache.TryGetValue(languageCode, out var cached))
                return cached;

            var loaded = LoadTranslations(languageCode);
            TranslationCache[languageCode] = loaded;
            return loaded;
        }
    }

    private static IReadOnlyDictionary<string, string> LoadTranslations(string languageCode)
    {
        var path = Path.Combine(GetLocalizationDirectory(), $"{languageCode}.json");
        if (!File.Exists(path))
            return new Dictionary<string, string>(StringComparer.Ordinal);

        try
        {
            var json = File.ReadAllText(path);
            return JsonSerializer.Deserialize<Dictionary<string, string>>(json) ??
                   new Dictionary<string, string>(StringComparer.Ordinal);
        }
        catch (Exception ex)
        {
            AppDiagnostics.LogError("localization.load", ex, $"Failed to load {path}.");
            return new Dictionary<string, string>(StringComparer.Ordinal);
        }
    }

    private static IReadOnlyList<LocalizationLanguage> GetAvailableLanguages()
    {
        var languages = new Dictionary<string, LocalizationLanguage>(StringComparer.OrdinalIgnoreCase);
        foreach (var language in BuiltInLanguages)
            languages[language.Code] = language;

        var directory = GetLocalizationDirectory();
        if (Directory.Exists(directory))
        {
            foreach (var file in Directory.EnumerateFiles(directory, "*.json"))
            {
                var code = Path.GetFileNameWithoutExtension(file);
                if (!string.IsNullOrWhiteSpace(code) && !languages.ContainsKey(code))
                    languages[code] = CreateLanguageFromCode(code);
            }
        }

        return languages.Values
            .OrderBy(language => language.NativeName, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    private static LocalizationLanguage CreateLanguageFromCode(string code)
    {
        try
        {
            var culture = CultureInfo.GetCultureInfo(code);
            return new LocalizationLanguage(code, culture.EnglishName, culture.NativeName, culture.TextInfo.IsRightToLeft);
        }
        catch (CultureNotFoundException)
        {
            return new LocalizationLanguage(code, code, code, false);
        }
    }

    private static string GetLocalizationDirectory() =>
        Path.Combine(AppContext.BaseDirectory, "Localization");
}
