using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using CyberSnap.Helpers;
using CyberSnap.Models;
using CyberSnap.Services;
using ButtonBase = System.Windows.Controls.Primitives.ButtonBase;
using Brushes = System.Windows.Media.Brushes;
using Color = System.Windows.Media.Color;
using ComboBox = System.Windows.Controls.ComboBox;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;
using RadioButton = System.Windows.Controls.RadioButton;
using ScrollBar = System.Windows.Controls.Primitives.ScrollBar;
using TextBox = System.Windows.Controls.TextBox;
using TextBoxBase = System.Windows.Controls.Primitives.TextBoxBase;
using ToolTip = System.Windows.Controls.ToolTip;

namespace CyberSnap.UI;

public partial class SetupWizard : Window
{
    private const int TotalSteps = 3;

    private enum PendingExit
    {
        None,
        Close,
        OpenSettings
    }

    private readonly SettingsService _settingsService;
    private readonly bool _isReplay;
    private readonly IInputElement? _openerFocus;
    private readonly StackPanel[] _panels;
    private readonly Border[] _stepDots;
    private readonly TextBlock[] _stepLabels;
    private readonly Dictionary<string, RadioButton> _languageCards = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<Controls.TintSwatch> _tintSwatches = new();
    private int _step;
    private bool _suppressLanguageChange;
    private bool _suppressThemeChange;
    private bool _loading;
    private AfterCaptureOutcomeState _wizOutcome;
    private DispatcherTimer? _blockedDetectTimer;
    private DispatcherTimer? _resetWarningTimer;
    private DispatcherTimer? _advisoryTimer;
    private ToolTip _tooltip = null!;
    private bool _wizPrtScBannerDismissed;
    private bool _completing;
    private bool _allowClose;
    private PendingExit _pendingExit;

    /// <summary>
    /// Raised after the wizard applies a new interface language, so the app can
    /// re-localize the windows that are open behind it.
    /// </summary>
    public event Action? LanguageChanged;

    public SetupWizard(SettingsService settingsService)
    {
        _settingsService = settingsService;
        _isReplay = !OnboardingFlow.IsPending(settingsService.Settings);
        _openerFocus = Keyboard.FocusedElement;
        Theme.Refresh();
        InitializeComponent();

        _panels = new[] { Step0Panel, Step1Panel, Step2Panel };
        _stepDots = new[] { StepDot0, StepDot1, StepDot2 };
        _stepLabels = new[] { StepLabel0, StepLabel1, StepLabel2 };

        ApplyTheme();
        InitializeReadyIcons();
        BuildLanguageCards();
        InitializeMainHotkey();
        WizAfterCapturePresetSelector.PresetSelected += WizPreset_Selected;
        LoadDefaults();
        LocalizationService.ApplyTo(this, _settingsService.Settings.InterfaceLanguage);
        RefreshLocalization();
        SyncWizPrtScBanner();
        SyncLanguageSelection();
        SetStep(0, focus: false);

        if (!_isReplay)
            Topmost = true;

        Closed += OnWizardClosed;
    }

    private void Window_Loaded(object sender, RoutedEventArgs e)
    {
        var area = ResolveWorkArea();
        FitToWorkArea(area);
        if (Owner != null)
            Topmost = false;
        FocusCurrentStep();
    }

    private Rect ResolveWorkArea()
    {
        try
        {
            if (Owner is { IsVisible: true } owner)
            {
                var screen = System.Windows.Forms.Screen.FromHandle(
                    new System.Windows.Interop.WindowInteropHelper(owner).Handle);
                return PopupWindowHelper.ScreenWorkingAreaToDips(screen);
            }
        }
        catch
        {
            // Fall back to the cursor monitor below.
        }
        return PopupWindowHelper.GetCurrentWorkArea();
    }

    /// <summary>Fits and centers the shell inside the given work area. Also used by layout checks.</summary>
    internal void FitToWorkArea(Rect workArea)
    {
        var bounds = OnboardingLayout.FitBounds(workArea.Left, workArea.Top, workArea.Width, workArea.Height);
        MinHeight = OnboardingLayout.FitMinHeight(workArea.Height);
        MaxHeight = Math.Max(1, workArea.Height);
        MaxWidth = Math.Max(1, workArea.Width);
        Width = bounds.Width;
        Height = bounds.Height;
        Left = bounds.Left;
        Top = bounds.Top;
    }

    private void OnWizardClosed(object? sender, EventArgs e)
    {
        Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() =>
        {
            if (_openerFocus is UIElement element && element.IsVisible)
            {
                element.Focus();
                Keyboard.Focus(element);
            }
        }));
    }

    private void OnSourceInit(object? sender, EventArgs e)
    {
        var hwnd = new System.Windows.Interop.WindowInteropHelper(this).Handle;
        Native.Dwm.DisableBackdrop(hwnd);
        Native.Dwm.TrySetWindowCornerPreference(hwnd, Native.Dwm.DWMWCP_DONOTROUND);
    }

    private void ApplyTheme()
    {
        Theme.Refresh();
        Theme.ApplyTo(Resources);
        if (Application.Current is { } app)
            Theme.ApplyTo(app.Resources);

        Foreground = Theme.Brush(Theme.TextPrimary);
        Icon = ThemedLogo.Square(32);
        BrandIcon.Source = ThemedLogo.Square(20);
        HeroIcon.Source = ThemedLogo.Square(40);
        UpdateWizTintAvailability();
    }

    private void BuildLanguageCards()
    {
        WizLanguageCardsHost.Children.Clear();
        _languageCards.Clear();
        var style = (Style)FindResource("OnbOptionCardRadio");
        var languages = OnboardingFlow.OrderLanguages(
            LocalizationService.Languages
                .Where(language => LocalizationService.HasInterfaceTranslations(language.Code)));

        for (int i = 0; i < languages.Count; i++)
        {
            var language = languages[i];
            var label = new TextBlock
            {
                Text = language.NativeName,
                FontSize = 10.5,
                FontWeight = FontWeights.SemiBold,
                TextAlignment = TextAlignment.Center,
                TextWrapping = TextWrapping.Wrap,
                HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
                VerticalAlignment = System.Windows.VerticalAlignment.Center
            };
            label.SetResourceReference(TextBlock.ForegroundProperty, "ThemeTextPrimaryBrush");

            var card = new RadioButton
            {
                GroupName = "WizLanguage",
                Style = style,
                Content = label,
                Tag = language.Code,
                Padding = new Thickness(3, 7, 3, 7),
                Margin = new Thickness(0, 0, i == languages.Count - 1 ? 0 : 4, 0)
            };
            AutomationProperties.SetName(card, language.NativeName);
            card.Checked += WizLanguageCard_Checked;
            _languageCards[language.Code] = card;
            WizLanguageCardsHost.Children.Add(card);
        }
    }

    private void SyncLanguageSelection()
    {
        _suppressLanguageChange = true;
        try
        {
            var selected = OnboardingFlow.PreselectLanguage(_settingsService.Settings);
            foreach (var (code, card) in _languageCards)
                card.IsChecked = string.Equals(code, selected, StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            _suppressLanguageChange = false;
        }
    }

    private void WizLanguageCard_Checked(object sender, RoutedEventArgs e)
    {
        if (_suppressLanguageChange || _loading) return;
        if (sender is not RadioButton { Tag: string code }) return;

        var normalized = LocalizationService.NormalizeLanguageSetting(code);
        if (string.Equals(normalized, LocalizationService.AutoLanguageCode, StringComparison.OrdinalIgnoreCase))
            return;

        var previous = _settingsService.Settings.InterfaceLanguage;
        if (string.Equals(previous, normalized, StringComparison.OrdinalIgnoreCase))
            return;

        _settingsService.Settings.InterfaceLanguage = normalized;
        LocalizationService.ApplyCurrentCulture(normalized);
        RefreshLocalization();
        PersistLive();
        LanguageChanged?.Invoke();
    }

    private void BuildTintSwatches()
    {
        WizTintSwatchHost.Children.Clear();
        _tintSwatches.Clear();
        var selectedTint = _settingsService.Settings.AccentTint;
        foreach (var tint in Tints.All)
        {
            var swatch = new Controls.TintSwatch
            {
                TintId = tint.Id,
                GroupName = "WizTint",
                IsChecked = string.Equals(tint.Id, selectedTint, StringComparison.OrdinalIgnoreCase),
                Tag = tint.Id,
            };
            swatch.RefreshLocalization();
            swatch.Checked += WizTintSwatch_Checked;
            WizTintSwatchHost.Children.Add(swatch);
            _tintSwatches.Add(swatch);
        }
        UpdateWizTintAvailability();
    }

    private void UpdateWizTintAvailability()
    {
        foreach (var swatch in _tintSwatches)
        {
            swatch.IsEnabled = true;
            swatch.SetAvailable(true);
        }
    }

    private void WizTintSwatch_Checked(object sender, RoutedEventArgs e)
    {
        if (_suppressThemeChange || _loading) return;
        if (sender is not Controls.TintSwatch { Tag: string id }) return;

        _settingsService.Settings.AccentTint = id;
        Theme.SetTint(id);
        ApplyTheme();
        UpdateStepBadges();
        PersistLive();
    }

    private void ThemeRadio_Changed(object sender, RoutedEventArgs e)
    {
        if (_suppressThemeChange || _loading) return;

        var mode = WizThemeDarkRadio.IsChecked == true ? AppThemeMode.Dark
            : WizThemeLightRadio.IsChecked == true ? AppThemeMode.Light
            : WizThemeGrayscaleRadio.IsChecked == true ? AppThemeMode.Grayscale
            : AppThemeMode.System;

        _settingsService.Settings.ThemeMode = mode;
        Theme.SetMode(mode);
        ApplyTheme();
        UpdateWizTintAvailability();
        UpdateStepBadges();
        PersistLive();
    }

    private void LoadDefaults()
    {
        _loading = true;
        try
        {
            _wizOutcome = AfterCaptureOutcomeModel.FromSettings(_settingsService.Settings);
            WizAfterCapturePresetSelector.Refresh(_wizOutcome);
            WizSaveToFileCheck.IsChecked = _wizOutcome.EffectiveSave;
            RefreshWizOutcomeSummary();
            LoadAppearanceDefaults();
            SyncLanguageSelection();
        }
        finally
        {
            _loading = false;
        }
    }

    private void LoadAppearanceDefaults()
    {
        _suppressThemeChange = true;
        try
        {
            var mode = _settingsService.Settings.ThemeMode;
            WizThemeDarkRadio.IsChecked = mode == AppThemeMode.Dark;
            WizThemeLightRadio.IsChecked = mode == AppThemeMode.Light;
            WizThemeGrayscaleRadio.IsChecked = mode == AppThemeMode.Grayscale;
            WizThemeAutoRadio.IsChecked = mode == AppThemeMode.System;
        }
        finally
        {
            _suppressThemeChange = false;
        }

        BuildTintSwatches();
    }

    private void WizPreset_Selected(AfterCapturePreset preset)
    {
        if (_loading) return;
        bool save = WizSaveToFileCheck.IsChecked == true;
        _wizOutcome = AfterCaptureOutcomeModel.Normalize(
            AfterCaptureOutcomePresets.GetState(preset) with { Save = save });
        ApplyOutcomeToSettings();
        WizAfterCapturePresetSelector.Refresh(_wizOutcome);
        RefreshWizOutcomeSummary();
        PersistLive();
    }

    private void WizSaveToFile_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        bool save = WizSaveToFileCheck.IsChecked == true;
        _wizOutcome = AfterCaptureOutcomeModel.Normalize(_wizOutcome with { Save = save });
        ApplyOutcomeToSettings();
        WizAfterCapturePresetSelector.Refresh(_wizOutcome);
        RefreshWizOutcomeSummary();
        PersistLive();
    }

    private void ApplyOutcomeToSettings() =>
        AfterCaptureOutcomeModel.ApplyToSettings(_wizOutcome, _settingsService.Settings);

    private void RefreshWizOutcomeSummary()
    {
        if (WizOutcomeSummaryText is null)
            return;

        var pills = AfterCaptureOutcomeModel.AllPills
            .OrderBy(AfterCaptureOutcomeModel.FlowDisplayOrder)
            .Where(pill => AfterCaptureOutcomeModel.IsActive(_wizOutcome, pill))
            .Select(pill => LocalizationService.Translate(AfterCaptureOutcomeModel.LabelKey(pill)));
        WizOutcomeSummaryText.Text = string.Join(" → ", pills);
    }

    private void InitializeMainHotkey()
    {
        _tooltip = new ToolTip();
        WizHotkeyTextBox.ToolTip = _tooltip;

        var (mod, key) = _settingsService.Settings.GetToolHotkey("rect");
        WizHotkeyTextBox.Text = HotkeyFormatter.Format(mod, key);

        WizHotkeyTextBox.GotFocus += WizHotkeyTextBox_GotFocus;
        WizHotkeyTextBox.LostFocus += WizHotkeyTextBox_LostFocus;
        WizHotkeyTextBox.PreviewKeyDown += WizHotkeyTextBox_PreviewKeyDown;
        WizHotkeyTextBox.PreviewKeyUp += WizHotkeyTextBox_PreviewKeyUp;
        WizHotkeyTextBox.PreviewTextInput += (_, e) => { e.Handled = true; };
        ClearWarningState();
    }

    private void ClearWarningState()
    {
        if (_resetWarningTimer != null)
        {
            _resetWarningTimer.Stop();
            _resetWarningTimer = null;
        }
        if (_blockedDetectTimer != null)
        {
            _blockedDetectTimer.Stop();
            _blockedDetectTimer = null;
        }
        HideWizAdvisory();
        WizHotkeyTextBox.ClearValue(TextBox.ForegroundProperty);
        WizHotkeyTextBox.ClearValue(TextBox.FontWeightProperty);
        _tooltip.Content = LocalizationService.Translate("Click and press your shortcut. If a combination is not captured, it is likely blocked by another running application.");
    }

    private void ShowWizAdvisory()
    {
        try
        {
            _tooltip.IsOpen = true;
            _advisoryTimer?.Stop();
            var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
            timer.Tick += (_, _) =>
            {
                timer.Stop();
                if (ReferenceEquals(_advisoryTimer, timer))
                {
                    _advisoryTimer = null;
                    try { _tooltip.IsOpen = false; }
                    catch { }
                }
            };
            _advisoryTimer = timer;
            timer.Start();
        }
        catch { }
    }

    private void HideWizAdvisory()
    {
        try
        {
            _advisoryTimer?.Stop();
            _advisoryTimer = null;
            _tooltip.IsOpen = false;
        }
        catch { }
    }

    private void WizHotkeyTextBox_GotFocus(object sender, RoutedEventArgs e)
    {
        WizHotkeyTextBox.Text = LocalizationService.Translate("Press keys...");
        ClearWarningState();
        if (Application.Current is App app)
            app.UnregisterAllHotkeys();
    }

    private void WizHotkeyTextBox_LostFocus(object sender, RoutedEventArgs e)
    {
        var (m, k) = _settingsService.Settings.GetToolHotkey("rect");
        WizHotkeyTextBox.Text = HotkeyFormatter.Format(m, k);
        ClearWarningState();
        if (Application.Current is App app)
            app.RegisterHotkeys(showReadyNotification: false);
    }

    private void WizHotkeyTextBox_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        e.Handled = true;
        var key = NormalizeHotkeyKey(e);

        if (_resetWarningTimer != null)
        {
            _resetWarningTimer.Stop();
            _resetWarningTimer = null;
            WizHotkeyTextBox.Text = LocalizationService.Translate("Press keys...");
        }
        ClearWarningState();

        if (IsModifierOnly(key))
        {
            if (_blockedDetectTimer == null)
            {
                _blockedDetectTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
                _blockedDetectTimer.Tick += (_, _) =>
                {
                    if (IsAnyNonModifierKeyPhysicallyDown())
                    {
                        _blockedDetectTimer!.Stop();
                        WizHotkeyTextBox.Text = LocalizationService.Translate("Taken");
                        WizHotkeyTextBox.Foreground = Brushes.Red;
                        WizHotkeyTextBox.FontWeight = FontWeights.Bold;
                        _tooltip.Content = LocalizationService.Translate("This hotkey is registered by another application.");
                        ShowWizAdvisory();
                    }
                };
            }
            _blockedDetectTimer.Stop();
            _blockedDetectTimer.Start();
            return;
        }

        if (_blockedDetectTimer != null)
        {
            _blockedDetectTimer.Stop();
            _blockedDetectTimer = null;
        }

        uint mod = (uint)Keyboard.Modifiers;
        uint vk = (uint)KeyInterop.VirtualKeyFromKey(key);
        if (mod == 0 && vk == 0) return;
        if (mod == 0 && vk != Native.User32.VK_SNAPSHOT)
        {
            ShowModifierRequiredWarning();
            return;
        }

        var conflict = ToolListBuilder.FindHotkeyConflict(_settingsService.Settings, "rect", mod, vk);
        if (conflict is not null)
        {
            ShowInternalHotkeyConflictWarning(mod, vk, conflict.Label);
            return;
        }

        var (prevMod, prevKey) = _settingsService.Settings.GetToolHotkey("rect");
        if (mod == 0 && vk == Native.User32.VK_SNAPSHOT)
        {
            if (!HotkeyConflictProbe.CanRegister(0, Native.User32.VK_SNAPSHOT))
            {
                WizHotkeyTextBox.Text = HotkeyFormatter.Format(prevMod, prevKey);
                if (Application.Current is App refusedApp)
                    refusedApp.RegisterHotkeys(showReadyNotification: false);
                ApplyPrintScreenFeedback(canRegister: false, Array.Empty<string>());
                SyncWizPrtScBanner();
                return;
            }
        }

        _settingsService.Settings.SetToolHotkey("rect", mod, vk);
        WizHotkeyTextBox.Text = HotkeyFormatter.Format(mod, vk);
        bool saved = PersistLive();

        var interceptors = mod == 0 && vk == Native.User32.VK_SNAPSHOT
            ? HotkeyConflictProbe.DetectPrintScreenInterceptors()
            : Array.Empty<string>();
        if (interceptors.Count > 0)
            ApplyPrintScreenFeedback(canRegister: true, interceptors);
        else if (saved)
            Keyboard.ClearFocus();
        SyncWizPrtScBanner();
    }

    private void WizHotkeyTextBox_PreviewKeyUp(object sender, KeyEventArgs e)
    {
        if (Keyboard.Modifiers != ModifierKeys.None) return;

        if (_blockedDetectTimer != null)
        {
            _blockedDetectTimer.Stop();
            _blockedDetectTimer = null;
        }

        var text = WizHotkeyTextBox.Text;
        if (text == LocalizationService.Translate("Taken") || text == LocalizationService.Translate("Modifier required"))
        {
            if (_resetWarningTimer != null) _resetWarningTimer.Stop();
            _resetWarningTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(2000) };
            _resetWarningTimer.Tick += (_, _) =>
            {
                _resetWarningTimer!.Stop();
                _resetWarningTimer = null;
                if (WizHotkeyTextBox.IsFocused)
                {
                    WizHotkeyTextBox.Text = LocalizationService.Translate("Press keys...");
                    WizHotkeyTextBox.ClearValue(TextBox.ForegroundProperty);
                    WizHotkeyTextBox.ClearValue(TextBox.FontWeightProperty);
                    _tooltip.Content = LocalizationService.Translate("Click and press your shortcut. If a combination is not captured, it is likely blocked by another running application.");
                    HideWizAdvisory();
                }
            };
            _resetWarningTimer.Start();
        }
        else
        {
            WizHotkeyTextBox.ClearValue(TextBox.ForegroundProperty);
            WizHotkeyTextBox.ClearValue(TextBox.FontWeightProperty);
            HideWizAdvisory();
        }
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int vKey);

    private static bool IsAnyNonModifierKeyPhysicallyDown()
    {
        for (int vk = 0x41; vk <= 0x5A; vk++)
            if ((GetAsyncKeyState(vk) & 0x8000) != 0) return true;
        for (int vk = 0x30; vk <= 0x39; vk++)
            if ((GetAsyncKeyState(vk) & 0x8000) != 0) return true;
        for (int vk = 0x70; vk <= 0x7B; vk++)
            if ((GetAsyncKeyState(vk) & 0x8000) != 0) return true;
        return false;
    }

    private static Key NormalizeHotkeyKey(KeyEventArgs e)
    {
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key == Key.ImeProcessed) key = e.ImeProcessedKey;
        if (key == Key.DeadCharProcessed) key = e.DeadCharProcessedKey;
        return key;
    }

    private static bool IsModifierOnly(Key key) =>
        key is Key.LeftAlt or Key.RightAlt or Key.LeftCtrl or Key.RightCtrl
            or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin;

    private static readonly SolidColorBrush HotkeyWarningBrush =
        new(Color.FromRgb(245, 158, 11));

    private void ShowModifierRequiredWarning()
    {
        WizHotkeyTextBox.Text = LocalizationService.Translate("Modifier required");
        WizHotkeyTextBox.Foreground = HotkeyWarningBrush;
        WizHotkeyTextBox.FontWeight = FontWeights.SemiBold;
        _tooltip.Content = LocalizationService.Translate("Global hotkeys require a modifier (Ctrl, Alt, or Shift).");
        ShowWizAdvisory();
    }

    private void ShowInternalHotkeyConflictWarning(uint mod, uint vk, string conflictLabelKey)
    {
        WizHotkeyTextBox.Text = LocalizationService.Translate("Taken");
        WizHotkeyTextBox.Foreground = HotkeyWarningBrush;
        WizHotkeyTextBox.FontWeight = FontWeights.SemiBold;
        var conflictLabel = LocalizationService.Translate(conflictLabelKey);
        _tooltip.Content = string.Format(
            LocalizationService.Translate("\"{0}\" is already assigned to {1}."),
            HotkeyFormatter.Format(mod, vk),
            conflictLabel);
        ShowWizAdvisory();
    }

    private void ApplyPrintScreenFeedback(bool canRegister, IReadOnlyList<string> interceptors)
    {
        if (!canRegister)
        {
            WizHotkeyTextBox.Text = LocalizationService.Translate("Taken");
            WizHotkeyTextBox.Foreground = Brushes.Red;
            WizHotkeyTextBox.FontWeight = FontWeights.Bold;
            _tooltip.Content = LocalizationService.Translate("This hotkey is registered by another application.");
            ShowWizAdvisory();
            return;
        }

        if (interceptors.Count > 0)
        {
            WizHotkeyTextBox.Foreground = HotkeyWarningBrush;
            WizHotkeyTextBox.FontWeight = FontWeights.SemiBold;
            _tooltip.Content = string.Format(
                LocalizationService.Translate("Print Screen assigned, but {0} may intercept it. Close it or change its shortcut."),
                string.Join(", ", interceptors));
            ShowWizAdvisory();
            return;
        }

        WizHotkeyTextBox.ClearValue(TextBox.ForegroundProperty);
        WizHotkeyTextBox.ClearValue(TextBox.FontWeightProperty);
        HideWizAdvisory();
    }

    private void WizPrtScBtn_Click(object sender, RoutedEventArgs e)
    {
        ClearWarningState();
        var app = Application.Current as App;
        bool canReg = true;
        if (app is not null)
        {
            app.UnregisterAllHotkeys();
            canReg = HotkeyConflictProbe.CanRegister(0, Native.User32.VK_SNAPSHOT);
        }
        var interceptors = HotkeyConflictProbe.DetectPrintScreenInterceptors();

        if (!canReg)
        {
            app?.RegisterHotkeys(showReadyNotification: false);
            ApplyPrintScreenFeedback(canRegister: false, interceptors);
            SyncWizPrtScBanner();
            return;
        }

        _settingsService.Settings.SetToolHotkey("rect", 0, Native.User32.VK_SNAPSHOT);
        WizHotkeyTextBox.Text = HotkeyFormatter.Format(0, Native.User32.VK_SNAPSHOT);
        PersistLive();
        app?.RegisterHotkeys(showReadyNotification: false);
        ApplyPrintScreenFeedback(true, interceptors);
        SyncWizPrtScBanner();
    }

    private void WizClearBtn_Click(object sender, RoutedEventArgs e)
    {
        ClearWarningState();
        _settingsService.Settings.SetToolHotkey("rect", 0, 0);
        WizHotkeyTextBox.Text = HotkeyFormatter.Format(0, 0);
        PersistLive();
        if (Application.Current is App app)
            app.RegisterHotkeys(showReadyNotification: false);
        Keyboard.ClearFocus();
        SyncWizPrtScBanner();
    }

    private void WizRestoreBtn_Click(object sender, RoutedEventArgs e)
    {
        ClearWarningState();
        uint defaultMod = Native.User32.MOD_ALT | Native.User32.MOD_SHIFT;
        uint defaultKey = 0x41;
        _settingsService.Settings.SetToolHotkey("rect", defaultMod, defaultKey);
        WizHotkeyTextBox.Text = HotkeyFormatter.Format(defaultMod, defaultKey);
        PersistLive();
        if (Application.Current is App app)
            app.RegisterHotkeys(showReadyNotification: false);
        Keyboard.ClearFocus();
        SyncWizPrtScBanner();
    }

    private void SyncWizPrtScBanner()
    {
        if (WizPrtScWarnBanner is null) return;
        if (_settingsService.Settings.HidePrtScBanner || _wizPrtScBannerDismissed)
        {
            WizPrtScWarnBanner.Visibility = Visibility.Collapsed;
            return;
        }

        var (rectMod, rectKey) = _settingsService.Settings.GetToolHotkey("rect");
        if (rectMod != 0 || rectKey != Native.User32.VK_SNAPSHOT)
        {
            WizPrtScWarnBanner.Visibility = Visibility.Collapsed;
            return;
        }

        bool trouble;
        var app = Application.Current as App;
        try
        {
            app?.UnregisterAllHotkeys();
            try
            {
                trouble = HotkeyConflictProbe.DetectPrintScreenInterceptors().Count > 0
                    || !HotkeyConflictProbe.CanRegister(0, Native.User32.VK_SNAPSHOT);
            }
            catch
            {
                trouble = false;
            }
        }
        finally
        {
            try { app?.RegisterHotkeys(showReadyNotification: false, notifyConflicts: false); }
            catch { }
        }

        WizPrtScWarnBanner.Visibility = trouble ? Visibility.Visible : Visibility.Collapsed;
        if (trouble)
        {
            try
            {
                SyncWizPrtScBannerCause();
            }
            catch (Exception ex)
            {
                AppDiagnostics.LogError("setup.prtsc-cause", ex);
            }
        }
    }

    private void SyncWizPrtScBannerCause()
    {
        bool snipping;
        IReadOnlyList<string> interceptors = Array.Empty<string>();
        try
        {
            snipping = Services.HotkeyConflictProbe.IsSnippingToolBound();
            if (!snipping)
                interceptors = Services.HotkeyConflictProbe.DetectPrintScreenInterceptors();
        }
        catch
        {
            snipping = false;
        }

        if (snipping)
        {
            WizPrtScBannerTitle.Text = LocalizationService.Translate("How to unbind Snipping Tool from the PrtSc key?");
            WizPrtScBannerDesc.Text = LocalizationService.Translate("Open Windows Settings > Accessibility > Keyboard and turn off the option that opens Snipping Tool with Print Screen.");
            WizOpenWinSettingsBtn.Visibility = Visibility.Visible;
            return;
        }

        WizPrtScBannerTitle.Text = LocalizationService.Translate("How to free the Print Screen key?");
        if (interceptors.Count > 0)
        {
            WizPrtScBannerDesc.Text = string.Format(
                LocalizationService.Translate("These apps may be holding the Print Screen key: {0}. Close them or change their shortcuts."),
                string.Join(", ", interceptors));
        }
        else
        {
            WizPrtScBannerDesc.Text = LocalizationService.Translate("Another application is holding the Print Screen key. Close it or change its shortcut to free the key.");
        }
        WizOpenWinSettingsBtn.Visibility = Visibility.Collapsed;
    }

    private static string T(string key) => LocalizationService.Translate(key);

    private void RefreshLocalization()
    {
        var setting = _settingsService.Settings.InterfaceLanguage;
        LocalizationService.ApplyTo(this, setting);

        Title = T("Welcome to CyberSnap");
        AutomationProperties.SetName(CloseBtn, T("Close"));
        CloseBtn.ToolTip = T("Close");
        BrandNameText.Text = T("CyberSnap");

        Step1TitleText.Text = T("Welcome to CyberSnap");
        Step1SubText.Text = T("Take screenshots, annotate them, and use OCR, QR, color, and zoom tools from one window.");
        Step1HintText.Text = T("You can change everything later in Settings.");
        LangHeaderText.Text = T("Language");
        ThemeHeaderText.Text = T("Interface Theme");
        ThemeHelperText.Text = T("Toggle between CyberSnap, Gray, Light and System Theme");
        TintHeaderText.Text = T("Theme accent color");
        TintHelperText.Text = T("Choose the main color that defines the overall tone");

        Step2TitleText.Text = T("Capture and saving");
        Step2SubText.Text = T("Choose your main shortcut and what happens after each capture.");
        ShortcutHeaderText.Text = T("Main shortcut");
        HotkeyTitleText.Text = T("Area Capture");
        HotkeyDescText.Text = T("The main shortcut to start a screenshot selection");
        WizHotkeysHintText.Text = $"{T("The rest of the shortcuts can be configured in")} {T("Settings")} > {T("Hotkeys")}.";
        AfterCaptureHeaderText.Text = T("After capture");
        ResultingHeaderText.Text = T("Resulting actions");
        WizSaveToFileLabel.Text = T("Save screenshots to file");
        AutomationProperties.SetName(WizSaveToFileCheck, T("Save screenshots to file"));

        AutomationProperties.SetName(WizHotkeyTextBox, T("Area Capture"));
        AutomationProperties.SetHelpText(WizHotkeyTextBox, T("Click and press your shortcut. If a combination is not captured, it is likely blocked by another running application."));
        WizPrtScBtn.ToolTip = T("Assign Print Screen (PrtSc) as the capture shortcut, replacing the default — works only if no other app is already using that key.");
        AutomationProperties.SetName(WizPrtScBtn, T("Assign Print Screen (PrtSc)"));
        WizRestoreBtn.ToolTip = T("Restore default shortcut");
        AutomationProperties.SetName(WizRestoreBtn, T("Restore default shortcut"));
        WizClearBtn.ToolTip = T("Clear shortcut");
        AutomationProperties.SetName(WizClearBtn, T("Clear shortcut"));
        WizPrtScBannerCloseBtn.ToolTip = T("Hide");
        AutomationProperties.SetName(WizPrtScBannerCloseBtn, T("Hide"));
        WizOpenWinSettingsText.Text = T("Open Windows Settings");
        AutomationProperties.SetName(WizOpenWinSettingsBtn, T("Open Windows Settings"));
        if (WizPrtScWarnBanner.Visibility == Visibility.Visible)
            SyncWizPrtScBannerCause();

        Step3TitleText.Text = T("You're all set!");
        Step3SubText.Text = T("Close this wizard to start using CyberSnap.");
        ReadyShortcutLabelText.Text = T("Main shortcut");
        ReadyAfterCaptureLabelText.Text = T("After capture");
        TipTrayText.Text = T("CyberSnap stays in the system tray. Right-click its icon for capture tools and Settings.");
        TipSettingsText.Text = T("Overlays, saving folder, sound, and every other shortcut live in Settings.");
        RefreshStep3ShortcutTip();
        RefreshReadySummary();
        OpenSettingsText.Text = T("Open Settings");
        AutomationProperties.SetName(OpenSettingsBtn, T("Open Settings"));

        SaveErrorText.Text = T("Your changes could not be saved. Check that the settings folder is writable, then try again.");
        RetrySaveText.Text = T("Retry");
        AutomationProperties.SetName(RetrySaveBtn, T("Retry"));

        foreach (var swatch in _tintSwatches)
            swatch.RefreshLocalization();

        if (!WizHotkeyTextBox.IsKeyboardFocusWithin)
        {
            var (mod, key) = _settingsService.Settings.GetToolHotkey("rect");
            WizHotkeyTextBox.Text = HotkeyFormatter.Format(mod, key);
        }
        _tooltip.Content = T("Click and press your shortcut. If a combination is not captured, it is likely blocked by another running application.");

        WizAfterCapturePresetSelector.RefreshLocalization();
        RefreshWizOutcomeSummary();
        UpdateFooter();
        UpdateStepBadges();
    }

    private void InitializeReadyIcons()
    {
        ReadyShortcutIcon.Data = FluentIcons.GetGeometry("camera");
        ReadyAfterCaptureIcon.Data = FluentIcons.GetGeometry("compose");
        TipShortcutIcon.Data = FluentIcons.GetGeometry("captureRect");
        TipTrayIcon.Data = FluentIcons.GetGeometry("pin");
        TipSettingsIcon.Data = FluentIcons.GetGeometry("gear");
    }

    private void RefreshReadySummary()
    {
        if (ReadyShortcutValueText is null)
            return;

        var (mod, key) = _settingsService.Settings.GetToolHotkey("rect");
        ReadyShortcutValueText.Text = mod == 0 && key == 0
            ? LocalizationService.Translate("Not set")
            : HotkeyFormatter.Format(mod, key);

        var preset = AfterCaptureOutcomePresets.Match(_wizOutcome);
        ReadyAfterCaptureValueText.Text = LocalizationService.Translate(AfterCaptureOutcomePresets.TitleKey(preset));
    }

    private void RefreshStep3ShortcutTip()
    {
        var (mod, key) = _settingsService.Settings.GetToolHotkey("rect");
        if (mod == 0 && key == 0)
        {
            TipShortcutText.Text = LocalizationService.Translate("Set your main shortcut in Settings > Hotkeys.");
            return;
        }

        TipShortcutText.Text = string.Format(
            LocalizationService.Translate("Press {0} to start a capture."),
            HotkeyFormatter.Format(mod, key));
    }

    private void UpdateFooter()
    {
        BackBtn.Visibility = _step > 0 ? Visibility.Visible : Visibility.Collapsed;
        SkipBtn.Visibility = Visibility.Visible;
        OpenSettingsBtn.Visibility = _step == TotalSteps - 1 && !_isReplay ? Visibility.Visible : Visibility.Collapsed;

        var nextKey = _step == TotalSteps - 1 ? (_isReplay ? "Close" : "Get started") : "Next";
        NextTextLbl.Text = LocalizationService.Translate(nextKey);
        AutomationProperties.SetName(NextBtn, LocalizationService.Translate(nextKey));
        AutomationProperties.SetAcceleratorKey(NextBtn, "Enter");

        SkipTextLbl.Text = LocalizationService.Translate("Skip");
        AutomationProperties.SetName(SkipBtn, LocalizationService.Translate("Skip"));
        AutomationProperties.SetAcceleratorKey(SkipBtn, "Esc");

        BackTextLbl.Text = LocalizationService.Translate("Back");
        AutomationProperties.SetName(BackBtn, LocalizationService.Translate("Back"));
    }

    private void UpdateStepBadges()
    {
        var labels = new[]
        {
            LocalizationService.Translate("Welcome"),
            LocalizationService.Translate("Capture and saving"),
            LocalizationService.Translate("Ready")
        };

        for (int i = 0; i < _stepLabels.Length; i++)
        {
            var active = i == _step;
            var dot = _stepDots[i];
            var label = _stepLabels[i];
            dot.Width = active ? 18 : 7;
            dot.SetResourceReference(Border.BackgroundProperty, active ? "ThemeAccentBrush" : "ThemeInputBorderBrush");
            label.Text = labels[i];
            label.SetResourceReference(TextBlock.ForegroundProperty, active ? "ThemeTextPrimaryBrush" : "ThemeTextSecondaryBrush");
            AutomationProperties.SetName(label, string.Format(
                LocalizationService.Translate("Step {0} of 3: {1}"), i + 1, labels[i]));
            AutomationProperties.SetItemStatus(label, active ? LocalizationService.Translate("Current step") : string.Empty);
        }
    }

    internal void SetStep(int step, bool focus = true)
    {
        _step = Math.Clamp(step, 0, TotalSteps - 1);
        for (int i = 0; i < _panels.Length; i++)
            _panels[i].Visibility = i == _step ? Visibility.Visible : Visibility.Collapsed;
        if (_step == TotalSteps - 1)
        {
            RefreshStep3ShortcutTip();
            RefreshReadySummary();
        }
        StepBodyScrollViewer?.ScrollToTop();
        UpdateFooter();
        UpdateStepBadges();
        if (focus)
        {
            if (IsLoaded)
                FocusCurrentStep();
            else
                Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
                {
                    if (IsLoaded) FocusCurrentStep();
                }));
        }
    }

    private void FocusCurrentStep()
    {
        if (!IsLoaded) return;

        FrameworkElement target;
        if (_step == 0)
        {
            var selected = OnboardingFlow.PreselectLanguage(_settingsService.Settings);
            target = _languageCards.TryGetValue(selected, out var card) ? card : Step1TitleText;
        }
        else if (_step == 1)
        {
            target = Step2TitleText;
        }
        else
        {
            target = Step3TitleText;
        }

        target.Focus();
        Keyboard.Focus(target);
    }

    private bool PersistLive()
    {
        if (_settingsService.TrySaveNow())
        {
            HideSaveError();
            return true;
        }
        ShowSaveError();
        return false;
    }

    private void ShowSaveError()
    {
        SaveErrorText.Text = LocalizationService.Translate("Your changes could not be saved. Check that the settings folder is writable, then try again.");
        SaveErrorBanner.Visibility = Visibility.Visible;
        StepBodyScrollViewer.ScrollToTop();
    }

    private void HideSaveError() => SaveErrorBanner.Visibility = Visibility.Collapsed;

    private void RetrySave_Click(object sender, RoutedEventArgs e)
    {
        if (_pendingExit != PendingExit.None)
        {
            if (!TryCompleteOnboarding())
            {
                ShowSaveError();
                return;
            }
            if (_pendingExit == PendingExit.OpenSettings)
                Tag = "OpenSettings";
            _pendingExit = PendingExit.None;
            _allowClose = true;
            Close();
            return;
        }

        if (_settingsService.TrySaveNow())
            HideSaveError();
        else
            ShowSaveError();
    }

    private bool TryCompleteOnboarding()
    {
        if (_completing) return false;
        _completing = true;
        try
        {
            if (!OnboardingFlow.Complete(_settingsService.Settings, _settingsService.TrySaveNow))
            {
                ShowSaveError();
                return false;
            }

            HideSaveError();
            return true;
        }
        finally
        {
            _completing = false;
        }
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (_allowClose)
        {
            base.OnClosing(e);
            return;
        }

        if (!TryCompleteOnboarding())
        {
            e.Cancel = true;
            return;
        }

        if (_pendingExit == PendingExit.OpenSettings)
            Tag = "OpenSettings";
        _pendingExit = PendingExit.None;
        _allowClose = true;
        base.OnClosing(e);
    }

    private void Next_Click(object sender, RoutedEventArgs e)
    {
        if (_step < TotalSteps - 1)
        {
            SetStep(_step + 1, focus: true);
            return;
        }

        _pendingExit = PendingExit.Close;
        Close();
    }

    private void Back_Click(object sender, RoutedEventArgs e)
    {
        if (_step > 0)
            SetStep(_step - 1, focus: true);
    }

    private void Skip_Click(object sender, RoutedEventArgs e)
    {
        _pendingExit = PendingExit.Close;
        Close();
    }

    private void CloseBtn_Click(object sender, RoutedEventArgs e)
    {
        _pendingExit = PendingExit.Close;
        Close();
    }

    private void OpenSettings_Click(object sender, RoutedEventArgs e)
    {
        _pendingExit = PendingExit.OpenSettings;
        Close();
    }

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        var focused = Keyboard.FocusedElement as DependencyObject;

        if (e.Key == Key.Escape)
        {
            if (IsTextEntryOwned(focused)) return;
            e.Handled = true;
            _pendingExit = PendingExit.Close;
            Close();
            return;
        }

        if (e.Key == Key.Tab)
        {
            if (MoveFocusByTab((Keyboard.Modifiers & ModifierKeys.Shift) == ModifierKeys.Shift))
                e.Handled = true;
            return;
        }

        if (Keyboard.Modifiers == ModifierKeys.None && (e.Key == Key.Enter || e.Key == Key.Space))
        {
            var radio = FindFocusAncestor<RadioButton>(focused);
            if (radio != null)
            {
                e.Handled = true;
                if (radio.IsChecked != true) radio.IsChecked = true;
                return;
            }
        }

        if (e.Key != Key.Enter || Keyboard.Modifiers != ModifierKeys.None) return;
        if (IsInteractiveControl(focused)) return;

        e.Handled = true;
        if (_step < TotalSteps - 1)
        {
            SetStep(_step + 1, focus: true);
        }
        else
        {
            _pendingExit = PendingExit.Close;
            Close();
        }
    }

    private static bool IsTextEntryOwned(DependencyObject? source) =>
        FindFocusAncestor<TextBoxBase>(source) != null;

    private static bool IsInteractiveControl(DependencyObject? source)
    {
        while (source != null)
        {
            if (source is ButtonBase or TextBoxBase or ComboBox or Slider or ScrollBar) return true;
            if (source is Border { Focusable: true }) return true;
            source = source is Visual visual
                ? VisualTreeHelper.GetParent(visual) ?? LogicalTreeHelper.GetParent(visual)
                : LogicalTreeHelper.GetParent(source);
        }
        return false;
    }

    private static T? FindFocusAncestor<T>(DependencyObject? source) where T : DependencyObject
    {
        while (source != null)
        {
            if (source is T match) return match;
            source = source is Visual visual
                ? VisualTreeHelper.GetParent(visual) ?? LogicalTreeHelper.GetParent(visual)
                : LogicalTreeHelper.GetParent(source);
        }
        return null;
    }

    private bool MoveFocusByTab(bool shift)
    {
        var controls = new List<FrameworkElement>();
        CollectFocusableElements(this, controls);
        if (controls.Count == 0) return false;

        var focused = Keyboard.FocusedElement as DependencyObject;
        var index = -1;
        for (int i = 0; i < controls.Count; i++)
        {
            var control = controls[i];
            if (ReferenceEquals(control, focused) ||
                (focused is DependencyObject element && control.IsAncestorOf(element)))
            {
                index = i;
                break;
            }
        }

        int next = index < 0
            ? (shift ? controls.Count - 1 : 0)
            : (shift ? (index - 1 + controls.Count) % controls.Count : (index + 1) % controls.Count);

        var target = controls[next];
        if (!target.Focus()) return false;
        Keyboard.Focus(target);
        return true;
    }

    private static void CollectFocusableElements(DependencyObject root, List<FrameworkElement> result)
    {
        int count = VisualTreeHelper.GetChildrenCount(root);
        for (int i = 0; i < count; i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is FrameworkElement element &&
                element.Focusable &&
                element.IsVisible &&
                element.IsEnabled &&
                element.Visibility == Visibility.Visible &&
                KeyboardNavigation.GetIsTabStop(element))
            {
                result.Add(element);
            }
            CollectFocusableElements(child, result);
        }
    }

    private void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left || e.Handled) return;
        if (FindFocusAncestor<ButtonBase>(e.OriginalSource as DependencyObject) != null) return;
        if (e.ButtonState != MouseButtonState.Pressed) return;
        try { DragMove(); }
        catch { }
    }

    private void WizOpenWinSettingsBtn_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("ms-settings:easeofaccess-keyboard") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            AppDiagnostics.LogWarning("setup.open-windows-keyboard-settings", ex.Message, ex);
        }
    }

    private void CloseWizPrtScWarnBanner_Click(object sender, RoutedEventArgs e)
    {
        _wizPrtScBannerDismissed = true;
        WizPrtScWarnBanner.Visibility = Visibility.Collapsed;
    }
}
