using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using CyberSnap.Helpers;
using CyberSnap.Models;
using CyberSnap.Services;
using CyberSnap.UI;
using CyberSnap.UI.Controls;
using RadioButton = System.Windows.Controls.RadioButton;
using Button = System.Windows.Controls.Button;
using CheckBox = System.Windows.Controls.CheckBox;
using StackPanel = System.Windows.Controls.StackPanel;
using TextBlock = System.Windows.Controls.TextBlock;
using TextBox = System.Windows.Controls.TextBox;
using UniformGrid = System.Windows.Controls.Primitives.UniformGrid;
using WpfKeyEventArgs = System.Windows.Input.KeyEventArgs;

internal static partial class Program
{
    private static SettingsService NewOnboardingSettings(
        string temp,
        string fileName,
        bool completed,
        Action<AppSettings>? configure = null)
    {
        var settings = new SettingsService(Path.Combine(temp, fileName));
        settings.Settings.InterfaceLanguage = "en";
        settings.Settings.DisableAnimations = true;
        settings.Settings.ThemeMode = AppThemeMode.Dark;
        settings.Settings.AccentTint = "cyan";
        settings.Settings.HasCompletedSetup = completed;
        configure?.Invoke(settings.Settings);
        LocalizationService.ApplyCurrentCulture(settings.Settings.InterfaceLanguage);
        UiScale.Set(1);
        Theme.SetMode(settings.Settings.ThemeMode);
        Theme.SetTint(settings.Settings.AccentTint);
        Theme.ApplyTo(Application.Current.Resources);
        settings.Save();
        settings.FlushPendingWrites();
        return settings;
    }

    private static SetupWizard OpenWizard(SettingsService settings)
    {
        var wizard = new SetupWizard(settings);
        wizard.Show();
        wizard.Activate();
        Pump();
        return wizard;
    }

    private static void PressWizardKey(SetupWizard wizard, Key key)
    {
        var args = new WpfKeyEventArgs(
            Keyboard.PrimaryDevice,
            PresentationSource.FromVisual(wizard)!,
            Environment.TickCount,
            key)
        {
            RoutedEvent = Keyboard.PreviewKeyDownEvent
        };
        Call(wizard, "Window_PreviewKeyDown", wizard, args);
        Pump();
    }

    private static void ClickWizardButton(Button button)
    {
        button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Pump();
    }

    private static bool IsInsideOnboarding(DependencyObject? element, DependencyObject ancestor)
    {
        while (element != null)
        {
            if (ReferenceEquals(element, ancestor)) return true;
            element = element is Visual visual
                ? VisualTreeHelper.GetParent(visual) ?? LogicalTreeHelper.GetParent(visual)
                : LogicalTreeHelper.GetParent(element);
        }
        return false;
    }

    private static RadioButton WizardLanguageCard(SetupWizard wizard, string code) =>
        Element<UniformGrid>(wizard, "WizLanguageCardsHost").Children
            .OfType<RadioButton>()
            .First(card => string.Equals(card.Tag as string, code, StringComparison.OrdinalIgnoreCase));

    private static Point PointInWizard(Visual element, Window wizard) =>
        element.TransformToAncestor(wizard).Transform(new Point(0, 0));

    /// <summary>
    /// Drives the 3-step onboarding surface with real WPF windows: first-run
    /// layout and focus, keyboard flow, every exit path, replay preservation,
    /// save failure and retry, the Settings Welcome guide entry, modal veil,
    /// and accessible names in the longest translations and all themes.
    /// </summary>
    private static void CheckOnboarding(string temp, string? renderDirectory)
    {
        string originalLanguage = LocalizationService.CurrentLanguageSetting;
        try
        {
            CheckOnboardingFirstRun(temp, renderDirectory);
            CheckOnboardingKeyboardAndExitPaths(temp);
            CheckOnboardingSaveFailureAndRetry(temp);
            CheckOnboardingReplayAndBackdrop(temp);
            CheckOnboardingWelcomeGuideSettings(temp);
            CheckOnboardingReadyAndPresetAppearance(temp, renderDirectory);
            CheckModalBackdrops(temp);
            CheckOnboardingLayoutThemesAndLanguages(temp, renderDirectory);
        }
        finally
        {
            Theme.SetMode(AppThemeMode.Dark);
            Theme.SetTint("cyan");
            Theme.ApplyTo(Application.Current.Resources);
            LocalizationService.ApplyCurrentCulture(originalLanguage);
        }
    }

    private static void CheckOnboardingFirstRun(string temp, string? renderDirectory)
    {
        using var settings = NewOnboardingSettings(temp, "onboarding-first-run.json", completed: false);
        var wizard = OpenWizard(settings);
        try
        {
            Assert(Element<StackPanel>(wizard, "Step0Panel").Visibility == Visibility.Visible &&
                   Element<StackPanel>(wizard, "Step1Panel").Visibility == Visibility.Collapsed &&
                   Element<StackPanel>(wizard, "Step2Panel").Visibility == Visibility.Collapsed,
                "first-run onboarding opens on step 1 of 3");
            Assert(Element<TextBlock>(wizard, "Step1TitleText").Text == LocalizationService.Translate("Welcome to CyberSnap"),
                "first-run heading is the localized welcome title");
            Assert(wizard.Title == LocalizationService.Translate("Welcome to CyberSnap"),
                "window title is localized");

            var host = Element<UniformGrid>(wizard, "WizLanguageCardsHost");
            var cards = host.Children.OfType<RadioButton>().ToList();
            Assert(cards.Count == 6, "all six shipped languages appear once in the welcome step");
            Assert(cards.All(card => card.IsChecked != true ? true : true) &&
                   cards.Count(card => card.IsChecked == true) == 1 &&
                   cards.Single(card => card.IsChecked == true).Tag as string == "en",
                "the system-selected language is preselected without an Auto option");
            var ys = cards.Cast<Visual>().Select(card => PointInWizard(card, wizard).Y).ToList();
            Assert(ys.Max() - ys.Min() < 0.6, "language cards sit in a single horizontal row");
            var xs = cards.Cast<Visual>().Select(card => PointInWizard(card, wizard).X).ToList();
            Assert(xs.Zip(xs.Skip(1), (a, b) => b > a).All(ok => ok), "language cards keep a stable left-to-right order");
            var codes = cards.Select(card => card.Tag as string ?? string.Empty).ToList();
            Assert(codes.Take(2).SequenceEqual(new[] { "en", "es" }),
                "English and Spanish are the first two languages in the onboarding list");
            Assert(codes.Skip(2).SequenceEqual(LocalizationService.Languages
                    .Select(language => language.Code)
                    .Where(code => code is not ("en" or "es"))),
                "the remaining onboarding languages keep their established order");

            var allCheckBoxes = AllVisualDescendants(wizard).OfType<CheckBox>().ToList();
            var saveCheck = Element<CheckBox>(wizard, "WizSaveToFileCheck");
            Assert(allCheckBoxes.Count == 1 && ReferenceEquals(allCheckBoxes[0], saveCheck),
                "onboarding has no start-with-Windows toggle; only the after-capture save option is a checkbox");

            Assert(Element<TextBlock>(wizard, "SkipTextLbl").Text == LocalizationService.Translate("Skip") &&
                   Element<TextBlock>(wizard, "NextTextLbl").Text == LocalizationService.Translate("Next") &&
                   Element<Button>(wizard, "SkipBtn").Visibility == Visibility.Visible &&
                   Element<Button>(wizard, "BackBtn").Visibility == Visibility.Collapsed,
                "step 1 footer offers Skip and Next with Back hidden");
            Assert(AutomationProperties.GetAcceleratorKey(Element<Button>(wizard, "NextBtn")) == "Enter" &&
                   AutomationProperties.GetAcceleratorKey(Element<Button>(wizard, "SkipBtn")) == "Esc",
                "primary and skip actions expose Enter and Esc accelerator keys");
            Assert(AutomationProperties.GetName(Element<Button>(wizard, "NextBtn")) == LocalizationService.Translate("Next") &&
                   AutomationProperties.GetName(Element<Button>(wizard, "SkipBtn")) == LocalizationService.Translate("Skip"),
                "footer buttons have localized accessible names");

            var focused = Keyboard.FocusedElement as DependencyObject;
            Assert(IsInsideOnboarding(focused, wizard), "opening the dialog moves focus into it");
            Assert(focused is RadioButton focusedCard &&
                   string.Equals(focusedCard.Tag as string, "en", StringComparison.OrdinalIgnoreCase),
                "initial focus lands on the selected language option, not Close or Skip");

            var bodyScroll = Element<ScrollViewer>(wizard, "StepBodyScrollViewer");
            var header = Element<Border>(wizard, "HeaderBorder");
            var footer = Element<Border>(wizard, "FooterBorder");
            Assert(header.TranslatePoint(new Point(0, header.ActualHeight), wizard).Y <= bodyScroll.TranslatePoint(new Point(0, 0), wizard).Y + 0.6,
                "header is fixed above the scrolling body");
            Assert(bodyScroll.TranslatePoint(new Point(0, bodyScroll.ActualHeight), wizard).Y <= footer.TranslatePoint(new Point(0, 0), wizard).Y + 0.6,
                "footer is fixed below the scrolling body");

            Render(wizard, renderDirectory, "onboarding-welcome-en.png");
        }
        finally
        {
            wizard.Close();
            Pump();
        }
    }

    private static void CheckOnboardingKeyboardAndExitPaths(string temp)
    {
        // Keyboard-only walk from the first step to Get started.
        using (var settings = NewOnboardingSettings(temp, "onboarding-keyboard.json", completed: false))
        {
            var wizard = OpenWizard(settings);
            try
            {
                var firstFocusable = Element<Button>(wizard, "CloseBtn");
                var lastFocusable = Element<Button>(wizard, "NextBtn");
                firstFocusable.Focus();
                Keyboard.Focus(firstFocusable);
                Pump();
                PressWizardKey(wizard, Key.Tab);
                Assert(IsInsideOnboarding(Keyboard.FocusedElement as DependencyObject, wizard) &&
                       Keyboard.FocusedElement is RadioButton,
                    "Tab stays inside the modal and moves from Close into the options");

                lastFocusable.Focus();
                Keyboard.Focus(lastFocusable);
                Pump();
                PressWizardKey(wizard, Key.Tab);
                Assert(ReferenceEquals(Keyboard.FocusedElement, firstFocusable),
                    "Tab wraps from the primary action back to the first control");

                firstFocusable.Focus();
                Keyboard.Focus(firstFocusable);
                Pump();
                Call(wizard, "MoveFocusByTab", true);
                Pump();
                Assert(ReferenceEquals(Keyboard.FocusedElement, lastFocusable),
                    "Shift+Tab wraps from the first control to the primary action");

                // Pressing Enter on a heading advances the wizard without hijacking an interactive control.
                var step1Heading = Element<TextBlock>(wizard, "Step1TitleText");
                step1Heading.Focus();
                Keyboard.Focus(step1Heading);
                Pump();
                PressWizardKey(wizard, Key.Enter);
                Assert(Element<StackPanel>(wizard, "Step1Panel").Visibility == Visibility.Visible,
                    "Enter advances from step 1 to the capture step");
                Assert(Keyboard.FocusedElement is TextBlock heading && ReferenceEquals(heading, Element<TextBlock>(wizard, "Step2TitleText")),
                    "changing step moves focus to the new heading");

                PressWizardKey(wizard, Key.Enter);
                Assert(Element<StackPanel>(wizard, "Step2Panel").Visibility == Visibility.Visible &&
                       Element<TextBlock>(wizard, "NextTextLbl").Text == LocalizationService.Translate("Get started") &&
                       Element<Button>(wizard, "SkipBtn").Visibility == Visibility.Visible &&
                       Element<Button>(wizard, "BackBtn").Visibility == Visibility.Visible &&
                       Element<Button>(wizard, "OpenSettingsBtn").Visibility == Visibility.Visible,
                    "final step offers Skip, Back, Get started and first-run Open Settings");
                Assert(Keyboard.FocusedElement is TextBlock readyHeading && ReferenceEquals(readyHeading, Element<TextBlock>(wizard, "Step3TitleText")),
                    "final step moves focus to its heading");

                PressWizardKey(wizard, Key.Enter);
                Assert(!wizard.IsVisible && settings.Settings.HasCompletedSetup,
                    "Enter on the final step completes onboarding and closes the dialog");
            }
            finally
            {
                if (wizard.IsVisible) wizard.Close();
                Pump();
            }
        }

        // Skip persists completion and closes.
        using (var settings = NewOnboardingSettings(temp, "onboarding-skip.json", completed: false))
        {
            var wizard = OpenWizard(settings);
            ClickWizardButton(Element<Button>(wizard, "SkipBtn"));
            Assert(!wizard.IsVisible && settings.Settings.HasCompletedSetup,
                "Skip persists completion");
        }

        // The title-bar close button persists completion.
        using (var settings = NewOnboardingSettings(temp, "onboarding-close-btn.json", completed: false))
        {
            var wizard = OpenWizard(settings);
            ClickWizardButton(Element<Button>(wizard, "CloseBtn"));
            Assert(!wizard.IsVisible && settings.Settings.HasCompletedSetup,
                "the close button behaves like Skip and persists completion");
        }

        // Native close (Alt+F4) persists completion.
        using (var settings = NewOnboardingSettings(temp, "onboarding-native-close.json", completed: false))
        {
            var wizard = OpenWizard(settings);
            wizard.Close();
            Pump();
            Assert(!wizard.IsVisible && settings.Settings.HasCompletedSetup,
                "native close and Alt+F4 persist completion");
        }

        // Esc persists completion and restores focus to the opener.
        using (var settings = NewOnboardingSettings(temp, "onboarding-esc.json", completed: false))
        {
            var opener = new Window { Width = 240, Height = 120, WindowStartupLocation = WindowStartupLocation.Manual, Left = 40, Top = 40 };
            var openerButton = new Button { Content = "Open guide" };
            opener.Content = openerButton;
            opener.Show();
            opener.Activate();
            Pump();
            openerButton.Focus();
            Keyboard.Focus(openerButton);
            Pump();

            var wizard = new SetupWizard(settings) { Owner = opener };
            wizard.Show();
            wizard.Activate();
            Pump();
            PressWizardKey(wizard, Key.Escape);
            Assert(!wizard.IsVisible && settings.Settings.HasCompletedSetup,
                "Esc skips onboarding, persists completion and closes the dialog");
            AwaitCondition(() => openerButton.IsKeyboardFocused || ReferenceEquals(Keyboard.FocusedElement, openerButton),
                "closing onboarding restores focus to the opener", 4000);
            opener.Close();
            Pump();
        }
    }

    private static void CheckOnboardingSaveFailureAndRetry(string temp)
    {
        string settingsPath = Path.Combine(temp, "onboarding-save-failure.json");
        using (var settings = NewOnboardingSettings(temp, "onboarding-save-failure.json", completed: false))
        {
            var wizard = OpenWizard(settings);
            try
            {
                // Block the destination so the live theme write fails.
                File.Delete(settingsPath);
                Directory.CreateDirectory(settingsPath);
                Element<RadioButton>(wizard, "WizThemeLightRadio").IsChecked = true;
                Pump();
                Assert(Element<Border>(wizard, "SaveErrorBanner").Visibility == Visibility.Visible,
                    "a failed live save shows the localized error banner");
                Assert(settings.Settings.ThemeMode == AppThemeMode.Light,
                    "the live preview keeps the chosen value for retry");
                Assert(wizard.IsVisible, "a failed live save keeps the onboarding surface open");

                Directory.Delete(settingsPath);
                ClickWizardButton(Element<Button>(wizard, "RetrySaveBtn"));
                Assert(Element<Border>(wizard, "SaveErrorBanner").Visibility == Visibility.Collapsed,
                    "retrying a live save clears the error banner");
                Assert(settings.Settings.ThemeMode == AppThemeMode.Light,
                    "retrying a live save persists the choice");

                Call(wizard, "SetStep", 2, false);
                Pump();
                Element<Button>(wizard, "NextBtn").RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                Pump();
                Assert(!wizard.IsVisible && settings.Settings.HasCompletedSetup,
                    "retry allows the interrupted flow to finish");
            }
            finally
            {
                if (Directory.Exists(settingsPath))
                {
                    try { Directory.Delete(settingsPath); } catch { }
                }
                if (wizard.IsVisible)
                {
                    try { wizard.Close(); } catch { }
                }
                Pump();
            }
        }

        // A failed completion stays open and Retry performs the pending close.
        string completionPath = Path.Combine(temp, "onboarding-completion-failure.json");
        using (var settings = NewOnboardingSettings(temp, "onboarding-completion-failure.json", completed: false))
        {
            var wizard = OpenWizard(settings);
            try
            {
                Call(wizard, "SetStep", 2, false);
                Pump();
                File.Delete(completionPath);
                Directory.CreateDirectory(completionPath);
                ClickWizardButton(Element<Button>(wizard, "NextBtn"));
                Assert(wizard.IsVisible && !settings.Settings.HasCompletedSetup,
                    "a failed completion keeps onboarding open and leaves setup pending");
                Assert(Element<Border>(wizard, "SaveErrorBanner").Visibility == Visibility.Visible &&
                       !string.IsNullOrWhiteSpace(Element<TextBlock>(wizard, "SaveErrorText").Text),
                    "a failed completion shows a localized error");
                Assert(!File.Exists(completionPath) || Directory.Exists(completionPath),
                    "the failed write did not create a settings file over the blocked path");

                Directory.Delete(completionPath);
                ClickWizardButton(Element<Button>(wizard, "RetrySaveBtn"));
                Assert(!wizard.IsVisible && settings.Settings.HasCompletedSetup,
                    "retrying completion persists HasCompletedSetup and closes the dialog");
            }
            finally
            {
                if (Directory.Exists(completionPath))
                {
                    try { Directory.Delete(completionPath); } catch { }
                }
                if (wizard.IsVisible)
                {
                    try { wizard.Close(); } catch { }
                }
                Pump();
            }

            using var reloaded = new SettingsService(completionPath);
            reloaded.Load();
            Assert(reloaded.Settings.HasCompletedSetup, "completion survives a settings reload");
        }
    }

    private static void CheckOnboardingReplayAndBackdrop(string temp)
    {
        string legacyDirectory = Path.Combine(temp, "legacy-save-folder");
        using var settings = NewOnboardingSettings(temp, "onboarding-replay.json", completed: true, s =>
        {
            s.InterfaceLanguage = "es";
            s.ThemeMode = AppThemeMode.Light;
            s.AccentTint = "violet";
            s.SaveToFile = true;
            s.SaveDirectory = legacyDirectory;
            s.ShowCaptureMagnifier = true;
            s.ShowCrosshairGuides = true;
            s.ShowCaptureWidget = true;
            s.MuteSounds = true;
        });
        LocalizationService.ApplyCurrentCulture("es");
        Theme.SetMode(AppThemeMode.Light);
        Theme.SetTint("violet");
        Theme.ApplyTo(Application.Current.Resources);

        var wizard = OpenWizard(settings);
        try
        {
            Assert(WizardLanguageCard(wizard, "es").IsChecked == true,
                "reopening preselects the stored language");
            Assert(Element<RadioButton>(wizard, "WizThemeLightRadio").IsChecked == true,
                "reopening preselects the stored theme");
            Assert(Element<StackPanel>(wizard, "WizTintSwatchHost").Children.OfType<RadioButton>()
                    .Single(swatch => swatch.IsChecked == true).Tag as string == "violet",
                "reopening preselects the stored accent tint");
            Assert(Element<CheckBox>(wizard, "WizSaveToFileCheck").IsChecked == true,
                "reopening reflects the stored after-capture save setting");

            Call(wizard, "SetStep", 2, false);
            Pump();
            Assert(Element<Button>(wizard, "OpenSettingsBtn").Visibility == Visibility.Collapsed &&
                   Element<TextBlock>(wizard, "NextTextLbl").Text == LocalizationService.Translate("Close"),
                "replay hides Open Settings and closes with Close");

            // A touched setting changes, untouched legacy settings stay intact, and replay stays completed.
            Element<RadioButton>(wizard, "WizThemeDarkRadio").IsChecked = true;
            Pump();
            wizard.Close();
            Pump();

            Assert(settings.Settings.HasCompletedSetup, "closing replay keeps setup completed");
            Assert(settings.Settings.ThemeMode == AppThemeMode.Dark, "replay persists a touched theme");
            Assert(settings.Settings.SaveDirectory == legacyDirectory &&
                   settings.Settings.ShowCaptureMagnifier &&
                   settings.Settings.ShowCrosshairGuides &&
                   settings.Settings.ShowCaptureWidget &&
                   settings.Settings.MuteSounds,
                "replay leaves untouched legacy settings and data intact");
            Assert(settings.Settings.AccentTint == "violet" && settings.Settings.SaveToFile,
                "replay leaves untouched appearance and saving choices intact");
        }
        finally
        {
            if (wizard.IsVisible) wizard.Close();
            Pump();
            LocalizationService.ApplyCurrentCulture("en");
            Theme.SetMode(AppThemeMode.Dark);
            Theme.SetTint("cyan");
            Theme.ApplyTo(Application.Current.Resources);
        }

        // Shared modal veil for onboarding replayed from Settings: plain translucent black,
        // non-activating, no taskbar entry, closes with the modal.
        var owner = new Window { Width = 300, Height = 200, WindowStartupLocation = WindowStartupLocation.Manual, Left = 80, Top = 80 };
        owner.Show();
        Pump();
        try
        {
            Theme.SetMode(AppThemeMode.Dark);
            Theme.ApplyTo(Application.Current.Resources);
            var backdrop = ModalBackdrop.CreateBackdrop(owner);
            backdrop.Show();
            Pump();
            Assert(ReferenceEquals(backdrop.Owner, owner) && !backdrop.ShowInTaskbar && !backdrop.ShowActivated &&
                   !backdrop.IsHitTestVisible && backdrop.AllowsTransparency,
                "modal backdrop is an owned, non-activating, hit-test-free veil");
            var dim = ((SolidColorBrush)((Border)backdrop.Content).Background).Color;
            Assert(dim.R == 0 && dim.G == 0 && dim.B == 0 &&
                   Math.Abs(dim.A - Math.Round(0.52 * 255)) <= 1,
                "dark themes use a plain 52% black veil without acrylic or blur");
            backdrop.Left += 25;
            owner.Left += 25;
            Pump();
            Assert(Math.Abs(backdrop.Left - owner.Left) < 0.6, "the veil follows the owner bounds");
            backdrop.Close();
            Pump();
            Assert(!backdrop.IsVisible, "the veil closes with the modal");
        }
        finally
        {
            owner.Close();
            Pump();
        }
    }

    private static void CheckOnboardingWelcomeGuideSettings(string temp)
    {
        using var settings = NewOnboardingSettings(temp, "onboarding-settings-entry.json", completed: true);
        using var history = new HistoryService();
        using var search = new ImageSearchIndexService();
        var window = new SettingsWindow(settings, history, search);
        try
        {
            window.Show();
            Pump();
            var row = Element<Grid>(window, "SetupWizardRow");
            Assert(AllVisualDescendants(row).OfType<TextBlock>().Any(tb => tb.Text == LocalizationService.Translate("Welcome guide")),
                "Settings > General shows the Welcome guide row");
            var button = Element<Button>(window, "OpenSetupWizardBtn");
            Assert(button.Content?.ToString() == LocalizationService.Translate("Show welcome guide") &&
                   AutomationProperties.GetName(button) == LocalizationService.Translate("Show welcome guide"),
                "Welcome guide row has a localized Show welcome guide action");
            Assert(ReferenceEquals(Call(window, "FindSettingControl", "welcomeGuide"), row) &&
                   ReferenceEquals(Call(window, "FindSettingControl", "general.welcomeGuide"), row) &&
                   ReferenceEquals(Call(window, "FindSettingControl", "setupwizard"), row),
                "Settings search resolves welcomeGuide and the legacy setupwizard id to the Welcome guide row");
        }
        finally
        {
            window.Close();
            Pump();
        }
    }

    private static void CheckOnboardingReadyAndPresetAppearance(string temp, string? renderDirectory)
    {
        using var settings = NewOnboardingSettings(temp, "onboarding-ready-preset.json", completed: false);
        var wizard = OpenWizard(settings);
        try
        {
            var selector = Element<AfterCapturePresetSelector>(wizard, "WizAfterCapturePresetSelector");
            Call(wizard, "WizPreset_Selected", AfterCapturePreset.Intermediate);
            Pump();
            Call(wizard, "SetStep", 1, false);
            wizard.UpdateLayout();
            Pump();

            var intermediateCard = AllVisualDescendants(selector).OfType<Border>()
                .Single(border => border.Tag is AfterCapturePreset preset && preset == AfterCapturePreset.Intermediate);
            Assert(AllVisualDescendants(intermediateCard).OfType<System.Windows.Shapes.Path>()
                    .Any(path => path.Visibility == Visibility.Visible),
                "the selected Intermediate preset shows a visible selection check");
            Assert(AllVisualDescendants(selector).OfType<Border>()
                    .Where(border => border.Tag is AfterCapturePreset preset && preset != AfterCapturePreset.Intermediate)
                    .All(border => AllVisualDescendants(border).OfType<System.Windows.Shapes.Path>()
                        .All(path => path.Visibility != Visibility.Visible)),
                "unselected preset cards do not show the selection check");

            var readyIcons = new[]
                {
                    "ReadyShortcutIcon", "ReadyAfterCaptureIcon",
                    "TipShortcutIcon", "TipTrayIcon", "TipSettingsIcon"
                }
                .Select(name => Element<System.Windows.Shapes.Path>(wizard, name))
                .ToList();
            Assert(readyIcons.All(icon => icon.Data is not null),
                "ready step shows illustrative icons in the summary and tips");
            Assert(readyIcons.All(icon => icon.Fill is SolidColorBrush { Color.A: > 0 }),
                "ready step icons are themed and visible");

            ClickWizardButton(Element<Button>(wizard, "WizClearBtn"));
            Call(wizard, "SetStep", 2, false);
            wizard.UpdateLayout();
            Pump();
            Assert(Element<TextBlock>(wizard, "ReadyShortcutValueText").Text == LocalizationService.Translate("Not set") &&
                   Element<TextBlock>(wizard, "TipShortcutText").Text ==
                       LocalizationService.Translate("Set your main shortcut in Settings > Hotkeys."),
                "ready summary and tip refresh from the current shortcut when entering the final step");

            Call(wizard, "SetStep", 1, false);
            Pump();
            ClickWizardButton(Element<Button>(wizard, "WizRestoreBtn"));
            Call(wizard, "SetStep", 2, false);
            wizard.UpdateLayout();
            Pump();
            var (restoredMod, restoredKey) = settings.Settings.GetToolHotkey("rect");
            var restoredLabel = HotkeyFormatter.Format(restoredMod, restoredKey);
            Assert(Element<TextBlock>(wizard, "ReadyShortcutValueText").Text == restoredLabel &&
                   Element<TextBlock>(wizard, "TipShortcutText").Text == string.Format(
                       LocalizationService.Translate("Press {0} to start a capture."), restoredLabel),
                "ready step shows the restored shortcut");
            Assert(Element<TextBlock>(wizard, "ReadyAfterCaptureValueText").Text ==
                       LocalizationService.Translate("Intermediate"),
                "ready summary names the selected after-capture preset");

            // The selector is built once in the wizard constructor; changing theme
            // or tint afterwards must update the selected Intermediate card live.
            Call(wizard, "SetStep", 1, false);
            Pump();
            var swatches = Element<StackPanel>(wizard, "WizTintSwatchHost").Children
                .OfType<RadioButton>().ToList();
            foreach (var mode in new[] { AppThemeMode.Dark, AppThemeMode.Grayscale, AppThemeMode.Light })
            {
                var themeRadio = mode == AppThemeMode.Dark
                    ? Element<RadioButton>(wizard, "WizThemeDarkRadio")
                    : mode == AppThemeMode.Grayscale
                        ? Element<RadioButton>(wizard, "WizThemeGrayscaleRadio")
                        : Element<RadioButton>(wizard, "WizThemeLightRadio");
                themeRadio.IsChecked = true;
                Pump();
                foreach (var tint in Tints.All)
                {
                    var swatch = swatches.Single(candidate => candidate.Tag as string == tint.Id);
                    swatch.IsChecked = true;
                    wizard.UpdateLayout();
                    Pump();
                    Assert(Theme.TintId == tint.Id &&
                           Theme.IsDark == (mode != AppThemeMode.Light) &&
                           Theme.IsGray == (mode == AppThemeMode.Grayscale),
                        $"wizard switches live to {mode}/{tint.Id}");

                    Call(wizard, "SetStep", 2, false);
                    wizard.UpdateLayout();
                    Pump();
                    var card = AllVisualDescendants(selector).OfType<Border>()
                        .Single(border => border.Tag is AfterCapturePreset preset &&
                                          preset == AfterCapturePreset.Intermediate);
                    Assert(card.Background is SolidColorBrush background &&
                           background.Color == Theme.TabActiveBg &&
                           card.BorderBrush is SolidColorBrush border &&
                           border.Color == Theme.Accent,
                        $"selected Intermediate preset follows the live theme and tint ({mode}, {tint.Id})");
                    var subtitle = AllVisualDescendants(card).OfType<TextBlock>()
                        .Single(text => text.Text == LocalizationService.Translate("Save and preview"));
                    Assert(subtitle.Foreground is SolidColorBrush subtitleInk &&
                           subtitleInk.Color == Theme.Accent,
                        $"selected Intermediate subtitle follows the live tint ({mode}, {tint.Id})");

                    var hoverBrush = Application.Current.Resources["ThemeAccentPrimaryHoverBrush"] as SolidColorBrush;
                    var pressedBrush = Application.Current.Resources["ThemeAccentPrimaryPressedBrush"] as SolidColorBrush;
                    var nextInk = Element<Button>(wizard, "NextBtn").Foreground as SolidColorBrush;
                    Assert(hoverBrush is not null && pressedBrush is not null && nextInk is not null &&
                           hoverBrush.Color.A == 255 && pressedBrush.Color.A == 255 &&
                           nextInk.Color == Theme.AccentForeground &&
                           ContrastRatio(nextInk.Color, hoverBrush.Color) >= 4.5 &&
                           ContrastRatio(nextInk.Color, pressedBrush.Color) >= 4.5,
                        $"Next hover and pressed fills stay opaque and readable ({mode}, {tint.Id})");

                    AssertTextContrast(wizard, $"onboarding live switch ({mode}, {tint.Id})");
                    Render(wizard, renderDirectory, $"onboarding-preset-{mode}-{tint.Id}.png");
                    Call(wizard, "SetStep", 1, false);
                    Pump();
                }
            }
        }
        finally
        {
            wizard.Close();
            Pump();
        }
    }

    private static void CheckOnboardingLayoutThemesAndLanguages(string temp, string? renderDirectory)
    {
        var themes = new[] { AppThemeMode.Dark, AppThemeMode.Grayscale, AppThemeMode.Light };
        foreach (var language in new[] { "en", "es", "de", "fr", "it", "pt-BR" })
        {
            foreach (var mode in themes)
            {
                Theme.SetMode(mode);
                Theme.ApplyTo(Application.Current.Resources);
                LocalizationService.ApplyCurrentCulture(language);
                using var settings = NewOnboardingSettings(temp, $"onboarding-layout-{mode}-{language}.json", completed: false);
                settings.Settings.InterfaceLanguage = language;
                LocalizationService.ApplyCurrentCulture(language);
                settings.Settings.ThemeMode = mode;
                Theme.SetMode(mode);
                Theme.ApplyTo(Application.Current.Resources);
                settings.Save();
                settings.FlushPendingWrites();

                var wizard = new SetupWizard(settings);
                wizard.Show();
                Pump();
                try
                {
                    // 1024x768 at 125% leaves a ~534 DIP tall work area after the taskbar.
                    wizard.FitToWorkArea(new Rect(0, 0, 819, 534));
                    wizard.UpdateLayout();
                    Pump();

                    Assert(wizard.Width <= 600 && wizard.Height <= 534 - 32 + 0.5,
                        $"onboarding fits the scaled work area ({mode}, {language})");
                    Assert(Element<Border>(wizard, "HeaderBorder").ActualHeight > 20 &&
                           Element<Border>(wizard, "FooterBorder").ActualHeight > 20 &&
                           Element<ScrollViewer>(wizard, "StepBodyScrollViewer").ActualHeight > 60,
                        $"header, body and footer all keep usable height ({mode}, {language})");

                    foreach (int step in new[] { 0, 1, 2 })
                    {
                        Call(wizard, "SetStep", step, false);
                        wizard.UpdateLayout();
                        Pump();
                        var headerBottom = Element<Border>(wizard, "HeaderBorder")
                            .TranslatePoint(new Point(0, Element<Border>(wizard, "HeaderBorder").ActualHeight), wizard).Y;
                        var bodyTop = Element<ScrollViewer>(wizard, "StepBodyScrollViewer")
                            .TranslatePoint(new Point(0, 0), wizard).Y;
                        var bodyBottom = Element<ScrollViewer>(wizard, "StepBodyScrollViewer")
                            .TranslatePoint(new Point(0, Element<ScrollViewer>(wizard, "StepBodyScrollViewer").ActualHeight), wizard).Y;
                        var footerTop = Element<Border>(wizard, "FooterBorder")
                            .TranslatePoint(new Point(0, 0), wizard).Y;
                        var footerBottom = Element<Border>(wizard, "FooterBorder")
                            .TranslatePoint(new Point(0, Element<Border>(wizard, "FooterBorder").ActualHeight), wizard).Y;
                        var footerRight = Element<Border>(wizard, "FooterBorder")
                            .TranslatePoint(new Point(Element<Border>(wizard, "FooterBorder").ActualWidth, 0), wizard).X;
                        Assert(headerBottom <= bodyTop + 0.6 && bodyBottom <= footerTop + 0.6 && footerBottom <= wizard.ActualHeight + 0.6,
                            $"fixed header, scrolling body and footer stay aligned on step {step + 1} ({mode}, {language})");
                        Assert(Element<Button>(wizard, "NextBtn").ActualWidth > 0 && footerRight <= wizard.ActualWidth + 0.6,
                            $"primary action stays inside the shell on step {step + 1} ({mode}, {language})");
                        if (step == 2)
                        {
                            var summary = Element<Border>(wizard, "ReadySummaryCard");
                            var summaryRight = summary.TranslatePoint(new Point(summary.ActualWidth, 0), wizard).X;
                            Assert(summary.ActualWidth > 20 && summaryRight <= wizard.ActualWidth + 0.6,
                                $"ready summary card stays inside the shell ({mode}, {language})");
                        }

                        if (language == "en")
                        {
                            AssertTextContrast(wizard, $"onboarding ({mode}, step {step + 1})");
                            Render(wizard, renderDirectory, $"onboarding-{mode}-step{step + 1}.png");
                        }
                    }

                    // Accessibility labels stay localized and associated in Spanish.
                    if (language == "es")
                    {
                        Call(wizard, "SetStep", 0, false);
                        wizard.UpdateLayout();
                        Pump();
                        Assert(Element<TextBlock>(wizard, "Step1TitleText").Text == LocalizationService.Translate("Welcome to CyberSnap") &&
                               Element<TextBlock>(wizard, "SkipTextLbl").Text == LocalizationService.Translate("Skip") &&
                               Element<TextBlock>(wizard, "NextTextLbl").Text == LocalizationService.Translate("Next"),
                            "Spanish copy is rendered on the welcome step");
                        Assert(AutomationProperties.GetName(Element<CheckBox>(wizard, "WizSaveToFileCheck")) ==
                                   LocalizationService.Translate("Save screenshots to file") &&
                               ReferenceEquals(AutomationProperties.GetLabeledBy(Element<CheckBox>(wizard, "WizSaveToFileCheck")),
                                   Element<TextBlock>(wizard, "WizSaveToFileLabel")),
                            "after-capture save checkbox has an associated, localized accessible name");
                        Assert(AutomationProperties.GetName(Element<TextBox>(wizard, "WizHotkeyTextBox")) ==
                                   LocalizationService.Translate("Area Capture") &&
                               AutomationProperties.GetName(Element<Button>(wizard, "WizPrtScBtn")) ==
                                   LocalizationService.Translate("Assign Print Screen (PrtSc)"),
                            "hotkey recorder and Print Screen button expose localized accessible names");
                        var stepLabels = new[]
                        {
                            Element<TextBlock>(wizard, "StepLabel0"),
                            Element<TextBlock>(wizard, "StepLabel1"),
                            Element<TextBlock>(wizard, "StepLabel2")
                        };
                        Assert(AutomationProperties.GetName(stepLabels[0]) ==
                                   string.Format(LocalizationService.Translate("Step {0} of 3: {1}"), 1,
                                       LocalizationService.Translate("Welcome")) &&
                               AutomationProperties.GetItemStatus(stepLabels[0]) ==
                                   LocalizationService.Translate("Current step") &&
                               AutomationProperties.GetItemStatus(stepLabels[1]) == string.Empty,
                            "step progress exposes the current step and total count");
                        Assert(AllVisualDescendants(wizard).OfType<Button>()
                                .Where(button => button.Visibility == Visibility.Visible && button.IsVisible)
                                .All(button => !string.IsNullOrWhiteSpace(AutomationProperties.GetName(button))),
                            "every visible onboarding button has an accessible name");
                        Call(wizard, "SetStep", 2, false);
                        wizard.UpdateLayout();
                        Pump();
                        Assert(Element<TextBlock>(wizard, "ReadyShortcutLabelText").Text == LocalizationService.Translate("Main shortcut") &&
                               Element<TextBlock>(wizard, "ReadyAfterCaptureLabelText").Text == LocalizationService.Translate("After capture") &&
                               Element<TextBlock>(wizard, "Step3TitleText").Text == LocalizationService.Translate("You're all set!"),
                            "ready summary labels and heading are localized in Spanish");
                    }
                }
                finally
                {
                    wizard.Close();
                    Pump();
                }
            }
        }
    }
}
