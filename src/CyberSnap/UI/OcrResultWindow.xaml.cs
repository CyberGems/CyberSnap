using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using CyberSnap.Helpers;
using CyberSnap.Services;
using ComboBox = System.Windows.Controls.ComboBox;
using ComboBoxItem = System.Windows.Controls.ComboBoxItem;
using TextBox = System.Windows.Controls.TextBox;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;
using MouseEventArgs = System.Windows.Input.MouseEventArgs;

namespace CyberSnap.UI;

public partial class OcrResultWindow : Window
{
    private const int SearchHighlightMinLength = 2;
    private const string CopyOnlyShortcut = "Ctrl+Shift+C";

    private readonly SettingsService _settingsService;
    private string? _copiedText;
    private readonly OcrResultWindowLifecycle _lifecycle = new();

    // Store full item lists for filtering
    private readonly List<ComboBoxItem> _fromLanguageItems = new();
    private readonly List<ComboBoxItem> _toLanguageItems = new();
    private bool _suppressTranslationPreferenceChange;
    // True while the language filter reports that nothing matched. Tracked as state
    // because the status text is localized and cannot be compared literally.
    private bool _translationFilterShowsNoMatch;
    private readonly List<int> _searchMatchStarts = new();
    private int _currentMatchIndex = -1;
    private bool _restoreOcrSelectionOnContextMenuClose;
    private ScrollViewer? _ocrTextScrollViewer;
    private readonly SolidColorBrush _searchHighlightBrush = new(Theme.OcrSearchHighlight);
    private readonly SolidColorBrush _activeSearchHighlightBrush = new(Theme.OcrSearchHighlightActive);

    public OcrResultWindow(
        string ocrText,
        SettingsService settingsService,
        ImageSource? previewSource = null,
        string? alreadyCopiedText = null)
    {
        _settingsService = settingsService;
        _copiedText = alreadyCopiedText;
        InitializeComponent();
        _tabs = new ResultTabHost<OcrResultSession>(this, ResultTabStrip,
            CreateSession(ocrText, previewSource, alreadyCopiedText),
            session => string.Format(LocalizationService.Translate("OCR {0}"), session.Ordinal),
            CaptureSession, ApplySession, session => session.CancelTranslation());
        CyberSnapWindowChrome.Apply(this);
        UiScale.Set(settingsService.Settings.UiScale);
        UiScale.ApplyToWindow(this, RootBorder, scaleWindowBounds: true);

        Theme.Refresh();
        ApplyTheme();
        Theme.ModeChanged += OnThemeModeChanged;
        LocalizationService.ApplyCurrentCulture(settingsService.Settings.InterfaceLanguage);

        OcrTextBox.Text = ocrText;
        ApplyCopyActionState();
        OcrPreviewImage.Source = previewSource;
        OcrPreviewImage.Visibility = previewSource is null ? Visibility.Collapsed : Visibility.Visible;
        OcrPreviewEmptyText.Visibility = previewSource is null ? Visibility.Visible : Visibility.Collapsed;
        OcrTextBox.TextChanged += OcrTextBox_TextChanged;
        UpdateCharCount();

        RefreshDeliveryOptions();
        SettingsService.AutoCopyPreferencesChanged += OnDeliveryPreferencesChanged;

        // Dominance swap: hovering the ghost Copy hands it the cyan voice while
        // the accent CTA falls back to plain text. The CTA side is restored with
        // ClearValue (never a local brush), so its own hover trigger keeps working
        // and cyan-on-cyan can never stick.
        CopyOnlyBtn.MouseEnter += (_, _) =>
            CopyBtn.SetResourceReference(System.Windows.Controls.Control.ForegroundProperty, "ThemeTextPrimaryBrush");
        CopyOnlyBtn.MouseLeave += (_, _) =>
            CopyBtn.ClearValue(System.Windows.Controls.Control.ForegroundProperty);
        CopyBtn.MouseEnter += (_, _) =>
            CopyBtn.ClearValue(System.Windows.Controls.Control.ForegroundProperty);

        SetupOcrContextMenu();

        OcrTextBoxBorder.PreviewMouseRightButtonDown += OcrTextBoxBorder_PreviewMouseRightButtonDown;
        OcrTextBox.SizeChanged += (_, _) => RedrawSearchHighlights();
        OcrSearchHighlightCanvas.SizeChanged += (_, _) => RedrawSearchHighlights();

        // Use a composite font family so CJK / Arabic / Cyrillic glyphs render correctly
        var fontFamily = new System.Windows.Media.FontFamily("Segoe UI, Microsoft YaHei UI, Malgun Gothic, Yu Gothic UI, Arial Unicode MS, Segoe UI Symbol");
        OcrTextBox.FontFamily = fontFamily;
        TranslatedTextBox.FontFamily = fontFamily;

        PopulateLanguageCombos();
        SelectTranslationModelCombo(settingsService.Settings.TranslationModel);
        SetTranslationPanelExpanded(settingsService.Settings.OcrTranslationPanelExpanded, animate: false);
        RefreshLocalization();

        Activated += (_, _) => ApplyTheme();

        Loaded += (_, _) =>
        {
            ApplyMicaBackdrop();
            HookOcrTextScrollViewer();
            RedrawSearchHighlights();
            OcrTextBox.Focus();
            OcrTextBox.CaretIndex = OcrTextBox.Text.Length;

            // Force window to foreground on show, even if the user switched to another app
            CyberSnapWindowChrome.EnsureForeground(this);
        };

        TranslationService.SetGoogleApiKey(settingsService.Settings.GoogleTranslateApiKey);
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);

        // WindowChrome + WindowStyle=None bypasses WPF's normal non-client maximize
        // calculation on some Windows 10 multi-monitor/DPI combinations. Supply the
        // monitor work area explicitly so the taskbar is never covered.
        var source = PresentationSource.FromVisual(this) as HwndSource;
        source?.AddHook(WndProc);
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == 0x0024) // WM_GETMINMAXINFO
        {
            WmGetMinMaxInfo(hwnd, lParam);
            handled = true;
        }

        return IntPtr.Zero;
    }

    private void WmGetMinMaxInfo(IntPtr hwnd, IntPtr lParam)
    {
        var mmi = Marshal.PtrToStructure<Native.User32.MINMAXINFO>(lParam);
        var monitor = Native.User32.MonitorFromWindow(hwnd, Native.User32.MONITOR_DEFAULTTONEAREST);
        if (monitor != IntPtr.Zero)
        {
            var monitorInfo = new Native.User32.MONITORINFO
            {
                cbSize = Marshal.SizeOf<Native.User32.MONITORINFO>()
            };
            if (Native.User32.GetMonitorInfo(monitor, ref monitorInfo))
            {
                var work = monitorInfo.rcWork;
                var monitorBounds = monitorInfo.rcMonitor;
                mmi.ptMaxPosition.X = work.Left - monitorBounds.Left;
                mmi.ptMaxPosition.Y = work.Top - monitorBounds.Top;
                mmi.ptMaxSize.X = work.Width;
                mmi.ptMaxSize.Y = work.Height;
            }
        }

        var dpi = VisualTreeHelper.GetDpi(this);
        mmi.ptMinTrackSize.X = (int)Math.Ceiling(MinWidth * dpi.DpiScaleX);
        mmi.ptMinTrackSize.Y = (int)Math.Ceiling(MinHeight * dpi.DpiScaleY);
        Marshal.StructureToPtr(mmi, lParam, true);
    }

    private void CloseWindow()
    {
        _tabs.CloseActive();
    }

    public void ApplyTheme()
    {
        Theme.Refresh();
        RootBorder.Background = Theme.Brush(Theme.BgPrimary);
        RootBorder.BorderBrush = Theme.Brush(Theme.WindowBorder);
        RootBorder.BorderThickness = new Thickness(1);

        Resources["ThemeTextPrimaryBrush"] = Theme.Brush(Theme.TextPrimary);
        Resources["ThemeTextSecondaryBrush"] = Theme.Brush(Theme.TextSecondary);
        Resources["ThemeMutedBrush"] = Theme.Brush(Theme.TextMuted);
        Resources["ThemeCardBrush"] = Theme.Brush(Theme.BgCard);
        Resources["ThemeInputBackgroundBrush"] = Theme.Brush(Theme.BgSecondary);
        Resources["ThemeInputBorderBrush"] = Theme.Brush(Theme.BorderSubtle);
        Resources["ThemeWindowBorderBrush"] = Theme.Brush(Theme.WindowBorder);
        Resources["ThemeAccentBrush"] = Theme.Brush(Theme.Accent);
        Resources["ThemeAccentSubtleBrush"] = Theme.Brush(Theme.AccentSubtle);
        Resources["ThemeAccentHoverBrush"] = Theme.Brush(Theme.AccentHover);
        Resources["ThemeAccentForegroundBrush"] = Theme.Brush(Theme.AccentForeground);
        Resources["ThemeHoverBorderBrush"] = Theme.Brush(Theme.HoverBorder);
        Resources["ThemeTabHoverBrush"] = Theme.Brush(Theme.TabHoverBg);
        Resources["ThemeTabActiveBrush"] = Theme.Brush(Theme.TabActiveBg);
        Resources["ThemeSeparatorBrush"] = Theme.Brush(Theme.Separator);
        Resources["ThemeBgHoverBrush"] = Theme.Brush(Theme.BgHover);
        Resources["TranslationTintBrush"] = Theme.Brush(Theme.AccentSubtle);
        Resources["TranslationTintBorderBrush"] = Theme.Brush(Theme.AccentHover);
        Resources["TranslationShimmerBrush"] = Theme.Brush(Theme.OcrTranslationShimmer);
        Resources["TranslationLoadingOverlayBrush"] = Theme.Brush(Theme.OcrTranslationLoadingOverlay);
        Resources["TranslationSkeletonStrongBrush"] = Theme.Brush(Theme.OcrSkeletonStrong);
        Resources["TranslationSkeletonSoftBrush"] = Theme.Brush(Theme.OcrSkeletonSoft);
        OcrCheckerboardHost.Background = Theme.CreateCheckerboardBrush();
        OcrPreviewFrame.Background = Theme.Brush(Theme.BgSecondary);
        Icon = WindowIcons.Wpf(WindowIconKind.Ocr);
        OcrTitleBar?.RefreshIcons();
        _tabs?.Refresh();
    }

    private void OnThemeModeChanged()
    {
        if (Dispatcher.CheckAccess())
            ApplyTheme();
        else
            Dispatcher.BeginInvoke(new Action(ApplyTheme));
    }

    public void RefreshLocalization()
    {
        var lang = _settingsService.Settings.InterfaceLanguage;
        LocalizationService.ApplyCurrentCulture(lang);
        LocalizationService.ApplyTo(this, lang);
        WindowTitles.ApplyTaskbar(this, WindowTitles.Ocr, lang);
        OcrTitleBar.Title = LocalizationService.Translate(lang, WindowTitles.Ocr);
        OcrPreviewEmptyText.Text = LocalizationService.Translate(lang, "Source preview unavailable");
        SearchBoxShell.ToolTip = LocalizationService.Translate(lang,
            "Search OCR text. Press Enter to cycle through matches; Shift+Enter goes back.");
        SearchPlaceholder.Text = LocalizationService.Translate(lang, "Search...");
        SearchClearBtn.ToolTip = LocalizationService.Translate(lang, "Clear search");
        OcrTitleBar.CloseToolTip = LocalizationService.Translate(lang, "Close");
        OcrTitleBar.RefreshLocalization();
        CopyOnlyBtn.ToolTip = CyberSnap.Helpers.HotkeyToolTipContent.WithShortcutHint(
            LocalizationService.Translate(lang, "Copy the text and keep this window open."),
            CopyOnlyShortcut);
        CopyBtn.ToolTip = CyberSnap.Helpers.HotkeyToolTipContent.WithShortcut(
            LocalizationService.Translate(lang, "Copy and close"), "Ctrl+Enter");
        CopyOnlyBtnText.Text = LocalizationService.Translate(lang, "Copy");
        CopiedBadgeText.Text = LocalizationService.Translate(lang, "Copied");
        UpdateCharCount();
        ApplyCopyActionState();
        bool wasSuppressed = _suppressTranslationPreferenceChange;
        _suppressTranslationPreferenceChange = true;
        try { PopulateLanguageCombos(); }
        finally { _suppressTranslationPreferenceChange = wasSuppressed; }
        _tabs?.Refresh();
        // The text-box menus are built once per text box, so they are rebuilt
        // here instead of relying on ApplyTo, which cannot reach a closed menu.
        SetupOcrContextMenu();
    }

    private void ApplyMicaBackdrop()
    {
        try
        {
            var hwnd = new System.Windows.Interop.WindowInteropHelper(this).Handle;
            Native.Dwm.DisableBackdrop(hwnd);
        }
        catch (Exception ex)
        {
            AppDiagnostics.LogWarning("ocr-result.backdrop", ex.Message, ex);
        }
    }

    private void PopulateLanguageCombos()
    {
        var currentFrom = (FromLanguageCombo.SelectedItem as ComboBoxItem)?.Tag as string ?? _settingsService.Settings.OcrDefaultTranslateFrom;
        var currentTo = (ToLanguageCombo.SelectedItem as ComboBoxItem)?.Tag as string ?? _settingsService.Settings.OcrDefaultTranslateTo;

        _fromLanguageItems.Clear();
        _toLanguageItems.Clear();
        FromLanguageCombo.Items.Clear();
        ToLanguageCombo.Items.Clear();

        var lang = _settingsService.Settings.InterfaceLanguage;

        // Order: Auto-detect first, then English & Spanish, then rest alphabetically
        var ordered = TranslationService.SupportedLanguages
            .Select(l => (l.Code, Name: LocalizationService.Translate(lang, l.Name)))
            .ToList();

        // Extract and sort: auto, en, es first, then rest by name
        var auto = ordered.First(l => l.Code == "auto");
        var en = ordered.First(l => l.Code == "en");
        var es = ordered.First(l => l.Code == "es");
        var rest = ordered
            .Where(l => l.Code != "auto" && l.Code != "en" && l.Code != "es")
            .OrderBy(l => l.Name)
            .ToList();

        var sorted = new List<(string Code, string Name)> { auto, en, es };
        sorted.AddRange(rest);

        foreach (var (code, name) in sorted)
        {
            var fromItem = new ComboBoxItem { Content = name, Tag = code };
            _fromLanguageItems.Add(fromItem);
            FromLanguageCombo.Items.Add(fromItem);

            var toName = code == "auto"
                ? LocalizationService.Translate(lang, "Auto (interface/system language)")
                : name;
            var toItem = new ComboBoxItem { Content = toName, Tag = code };
            _toLanguageItems.Add(toItem);
            ToLanguageCombo.Items.Add(toItem);
        }

        SelectComboByTag(FromLanguageCombo, currentFrom);
        SelectComboByTag(ToLanguageCombo, currentTo);
    }

    /// <summary>Returns the localized name for a language code, falling back to the English name.</summary>
    private static string LocalizeLanguageName(string code, string englishName)
    {
        // Use the English name as the localization key
        return LocalizationService.Translate(englishName);
    }

    private static void SelectComboByTag(ComboBox combo, string tag)
    {
        var item = combo.Items.OfType<ComboBoxItem>()
            .FirstOrDefault(i => string.Equals(i.Tag as string, tag, StringComparison.OrdinalIgnoreCase));
        if (item != null) combo.SelectedItem = item;
        else if (combo.Items.Count > 0) combo.SelectedIndex = 0;
    }

    private void ToggleTranslationBtn_Click(object sender, RoutedEventArgs e)
    {
        var expand = TranslationPanel.Visibility != Visibility.Visible;
        SetTranslationPanelExpanded(expand, animate: true);
        PersistTranslationPanelExpanded(expand);
    }

    private void SetTranslationPanelExpanded(bool expand, bool animate)
    {
        TranslationPanel.Visibility = expand ? Visibility.Visible : Visibility.Collapsed;
        TranslatedSection.Visibility = expand ? Visibility.Visible : Visibility.Collapsed;

        var targetAngle = expand ? 90.0 : 0.0;
        if (animate && !Motion.Disabled)
        {
            var spin = new DoubleAnimation(targetAngle, Motion.Ms(160))
            {
                EasingFunction = Motion.Ease(Motion.SmoothOut)
            };
            TranslationChevronRotation.BeginAnimation(RotateTransform.AngleProperty, spin);
        }
        else
        {
            // Clear any running animation before setting the value directly.
            TranslationChevronRotation.BeginAnimation(RotateTransform.AngleProperty, null);
            TranslationChevronRotation.Angle = targetAngle;
        }
    }

    private void PersistTranslationPanelExpanded(bool expanded)
    {
        if (_settingsService.Settings.OcrTranslationPanelExpanded == expanded)
            return;

        try
        {
            _settingsService.Settings.OcrTranslationPanelExpanded = expanded;
            _settingsService.Save();
        }
        catch (Exception ex)
        {
            AppDiagnostics.LogWarning("ocr-result.translation-panel-expanded", ex.Message, ex);
        }
    }

    private void UpdateCharCount()
    {
        var text = OcrTextBox.Text ?? "";
        CharCountText.Text = $"{text.Length} {LocalizationService.Translate("characters")}";
    }

    private void OcrTextBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        UpdateCharCount();
        RefreshSearchMatches(keepCurrentMatch: true);
        ApplyCopyActionState();

        if (!IsLoaded || _applyingSession)
            return;

        ResetTranslationForSourceEdit();
    }

    private void ResetTranslationForSourceEdit() => ResetTranslationForTranslationInputChange();

    private void ResetTranslationForTranslationOptionChange() => ResetTranslationForTranslationInputChange();

    private void ResetTranslationForTranslationInputChange()
    {
        _tabs.Active.CancelTranslation();
        _tabs.Active.TranslatedText = string.Empty;
        _tabs.Active.TranslationStatus = string.Empty;

        StopTranslationConfigurationCheck();
        StopTranslationLoading(keepStatusVisible: false);
        TranslatedTextBox.Text = string.Empty;
        SetTranslationCopyVisible(false);
    }

    private void SetTranslationCopyVisible(bool visible)
    {
        CopyTranslationBtn.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        CopyBtnKeyBadge.Visibility = visible ? Visibility.Collapsed : Visibility.Visible;
    }

    private void TitleBar_CloseRequested(object? sender, EventArgs e) => Close();

    private void CopyOnlyBtn_Click(object sender, RoutedEventArgs e)
    {
        CopyOcrText(closeAfter: false);
    }

    private void CopyBtn_Click(object sender, RoutedEventArgs e)
    {
        if (IsOcrTextCopied())
        {
            CloseWindow();
            return;
        }

        CopyOcrText(closeAfter: true);
    }

    private void CopyOcrText(bool closeAfter)
    {
        var text = OcrTextBox.Text;
        if (string.IsNullOrWhiteSpace(text))
        {
            ToastWindow.Show(ToastSpec.Standard("Nothing to copy", "OCR text is empty.") with { SuppressSound = true });
            return;
        }

        if (!ResultDelivery.TryCopyText(text))
        {
            _copiedText = null;
            ApplyCopyActionState();
            ToastWindow.ShowError(
                LocalizationService.Translate("Copy failed"),
                LocalizationService.Translate("CyberSnap could not copy the OCR text. Keep the result window open and try again."));
            return;
        }

        _copiedText = text;
        SoundService.PlayTextSound();
        ApplyCopyActionState();
        if (closeAfter)
            CloseWindow();
    }

    private bool IsOcrTextCopied() =>
        ResultDelivery.MatchesCopied(OcrTextBox.Text, _copiedText);

    private void ApplyCopyActionState()
    {
        if (CopyBtnText is null || CopiedBadge is null || CopyOnlyBtn is null)
            return;

        // The CTA morphs to a compact "Close" when copied: message clarity wins
        // over frozen geometry, and the badge sits by the toggle that caused it.
        bool copied = IsOcrTextCopied();
        CopiedBadge.Visibility = copied ? Visibility.Visible : Visibility.Collapsed;
        CopyBtnText.Text = LocalizationService.Translate(copied ? "Close" : "Copy and close");
        CopyBtnIcon.Visibility = copied ? Visibility.Collapsed : Visibility.Visible;
        // The ghost copy is pointless while the box holds exactly what is already
        // on the clipboard (e.g. just auto-copied): it wakes up on the first edit.
        CopyOnlyBtn.IsEnabled = !copied && !string.IsNullOrWhiteSpace(OcrTextBox.Text);
    }

    private async void CopyTranslationBtn_Click(object sender, RoutedEventArgs e)
    {
        var session = _tabs.Active;
        var text = TranslatedTextBox.Text;
        if (string.IsNullOrWhiteSpace(text))
        {
            ToastWindow.Show(ToastSpec.Standard("No translation to copy", "Translate text first.") with { SuppressSound = true });
            return;
        }

        try
        {
            ClipboardService.CopyTextToClipboard(text);
            SoundService.PlayTextSound();
            ToastWindow.Show(ToastSpec.Standard("Copied translation", FormatCopyToastPreview(text)) with { SuppressSound = true });
            CopyTranslationBtn.IsHitTestVisible = false;
            await Task.Delay(120);
            _tabs.Close(session);
        }
        catch (Exception ex)
        {
            if (ReferenceEquals(_tabs.Active, session))
                CopyTranslationBtn.IsHitTestVisible = true;
            ToastWindow.ShowError(
                LocalizationService.Translate("Copy failed"),
                LocalizationService.Translate("CyberSnap could not copy the translated text. Keep the result window open and try again.") + $"\n{ex.Message}");
        }
    }

    private static string FormatCopyToastPreview(string text)
    {
        var preview = string.Join(" ", text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return preview.Length > 80 ? preview[..80] + "..." : preview;
    }

    private void Window_PreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (_tabs.HandleHotkey(e))
            return;
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            CloseWindow();
            return;
        }

        // Ctrl+Enter copies + closes from anywhere, including inside text boxes
        // where plain Enter must keep making new lines.
        if (e.Key is Key.Enter or Key.Return
            && Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
        {
            e.Handled = true;
            if (CopyTranslationBtn.Visibility == Visibility.Visible)
                CopyTranslationBtn_Click(CopyTranslationBtn, new RoutedEventArgs());
            else
                CopyBtn_Click(CopyBtn, new RoutedEventArgs());
            return;
        }

        // Ctrl+Shift+C copies and keeps the window open (the ghost button's
        // gesture; TextBox has no binding for it, so nothing is hijacked).
        if (e.Key == Key.C
            && Keyboard.Modifiers.HasFlag(ModifierKeys.Control)
            && Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))
        {
            e.Handled = true;
            CopyOnlyBtn_Click(CopyOnlyBtn, new RoutedEventArgs());
            return;
        }

        // Enter copies + closes, but never hijacks text inputs (search box commits
        // its own search, combos handle their own selection).
        if (e.Key is Key.Enter or Key.Return
            && FocusManager.GetFocusedElement(this) is not TextBox
            && FocusManager.GetFocusedElement(this) is not ComboBox)
        {
            e.Handled = true;
            if (CopyTranslationBtn.Visibility == Visibility.Visible)
                CopyTranslationBtn_Click(CopyTranslationBtn, new RoutedEventArgs());
            else
                CopyBtn_Click(CopyBtn, new RoutedEventArgs());
        }
    }


    private bool _suppressDeliveryOptions;

    private void RefreshDeliveryOptions()
    {
        _settingsService.RefreshResultDeliveryPreferences();
        var plan = ResultDelivery.ForOcr(_settingsService.Settings);

        _suppressDeliveryOptions = true;
        try
        {
            AutoCopyCheck.IsChecked = plan.Copy;
            ShowWindowCheck.IsChecked = plan.ShowWindow;
        }
        finally { _suppressDeliveryOptions = false; }
    }

    private void AutoCopyCheck_Changed(object sender, RoutedEventArgs e)
    {
        if (_suppressDeliveryOptions) return;

        _settingsService.RefreshResultDeliveryPreferences();
        var settings = _settingsService.Settings;
        ResultDelivery.SetCopyEnabled(settings, AutoCopyKind.Ocr, AutoCopyCheck.IsChecked == true);
        try { _settingsService.Save(); }
        catch (Exception ex) { AppDiagnostics.LogError("ocr-result.auto-copy", ex); }
        SettingsService.PublishAutoCopyPreferences(settings);
        RefreshDeliveryOptions();
    }

    internal bool IsShowResultWindow => _settingsService.Settings.OcrShowResultWindow;

    /// <summary>Change delivery for this tool and refresh its footer and title-bar menu.</summary>
    internal bool SetShowResultWindow(bool show)
    {
        _settingsService.RefreshResultDeliveryPreferences();
        var settings = _settingsService.Settings;
        ResultDelivery.SetShowWindow(settings, AutoCopyKind.Ocr, show);
        try { _settingsService.Save(); }
        catch (Exception ex) { AppDiagnostics.LogError("ocr-result.show-window", ex); }
        SettingsService.PublishAutoCopyPreferences(settings);
        RefreshDeliveryOptions();
        return settings.OcrShowResultWindow;
    }

    private void ShowWindowCheck_Changed(object sender, RoutedEventArgs e)
    {
        if (!_suppressDeliveryOptions)
            SetShowResultWindow(ShowWindowCheck.IsChecked == true);
    }

    private void DeliveryLabel_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (sender is System.Windows.Controls.Label { Target: System.Windows.Controls.CheckBox toggle })
        {
            toggle.IsChecked = toggle.IsChecked != true;
            toggle.Focus();
            e.Handled = true;
        }
    }

    private void OnDeliveryPreferencesChanged()
    {
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.BeginInvoke(new Action(() => RefreshDeliveryOptions()));
            return;
        }
        RefreshDeliveryOptions();
    }

    protected override void OnClosed(EventArgs e)
    {
        _lifecycle.TryBeginClose();
        Theme.ModeChanged -= OnThemeModeChanged;
        SettingsService.AutoCopyPreferencesChanged -= OnDeliveryPreferencesChanged;
        StopTranslateTimer();
        if (_ocrTextScrollViewer != null)
            _ocrTextScrollViewer.ScrollChanged -= OcrTextScrollViewer_ScrollChanged;
        base.OnClosed(e);
    }

    private void FromLanguageCombo_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded || _suppressTranslationPreferenceChange) return;
        if (FromLanguageCombo.SelectedItem is not ComboBoxItem item) return;

        var previous = _settingsService.Settings.OcrDefaultTranslateFrom;
        var selected = TranslationService.ResolveSourceLanguage(item.Tag as string);
        if (string.Equals(previous, selected, StringComparison.OrdinalIgnoreCase))
        {
            SetTranslationPreferenceStatus(string.Empty);
            ResetTranslationForTranslationOptionChange();
            return;
        }

        if (UpdateTranslationPreference(
            "ocr-result.translation-source-language",
            "Default source language",
            previous,
            selected,
            value => _settingsService.Settings.OcrDefaultTranslateFrom = value,
            value => SelectComboByTag(FromLanguageCombo, value)))
        {
            ResetTranslationForTranslationOptionChange();
        }
    }

    private void ToLanguageCombo_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded || _suppressTranslationPreferenceChange) return;
        if (ToLanguageCombo.SelectedItem is not ComboBoxItem item) return;

        var previous = _settingsService.Settings.OcrDefaultTranslateTo;
        var selected = item.Tag as string ?? "auto";
        if (string.Equals(previous, selected, StringComparison.OrdinalIgnoreCase))
        {
            SetTranslationPreferenceStatus(string.Empty);
            ResetTranslationForTranslationOptionChange();
            return;
        }

        if (UpdateTranslationPreference(
            "ocr-result.translation-target-language",
            "Default target language",
            previous,
            selected,
            value => _settingsService.Settings.OcrDefaultTranslateTo = value,
            value => SelectComboByTag(ToLanguageCombo, value)))
        {
            ResetTranslationForTranslationOptionChange();
        }
    }

    private void ModelCombo_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded || _suppressTranslationPreferenceChange) return;

        var previous = _settingsService.Settings.TranslationModel;
        var selected = (int)GetSelectedModel();
        if (previous == selected)
        {
            SetTranslationPreferenceStatus(string.Empty);
            ResetTranslationForTranslationOptionChange();
            return;
        }

        if (UpdateTranslationPreference(
            "ocr-result.translation-model",
            "Translation model",
            previous,
            selected,
            value => _settingsService.Settings.TranslationModel = value,
            SelectTranslationModelCombo))
        {
            ResetTranslationForTranslationOptionChange();
        }
    }

    private bool UpdateTranslationPreference<T>(
        string diagnosticKey,
        string label,
        T previous,
        T current,
        Action<T> setValue,
        Action<T> restoreUi)
    {
        try
        {
            setValue(current);
            _settingsService.Save();
            SetTranslationPreferenceStatus(string.Empty);
            return true;
        }
        catch (Exception ex)
        {
            AppDiagnostics.LogError(diagnosticKey, ex);
            setValue(previous);
            try
            {
                _settingsService.Save();
            }
            catch (Exception rollbackEx)
            {
                AppDiagnostics.LogError($"{diagnosticKey}-rollback", rollbackEx);
            }

            _suppressTranslationPreferenceChange = true;
            try
            {
                restoreUi(previous);
            }
            finally
            {
                _suppressTranslationPreferenceChange = false;
            }

            SetTranslationPreferenceStatus(string.Format(
                LocalizationService.Translate("{0} failed"),
                LocalizationService.Translate(label)));
            ToastWindow.ShowError(
                string.Format(LocalizationService.Translate("{0} failed"), LocalizationService.Translate(label)),
                LocalizationService.Translate("The previous setting was restored. Check Config and try again.") + "\n" + ex.Message);
            return false;
        }
    }

    private void SetTranslationPreferenceStatus(string message)
    {
        TranslationPreferenceStatusText.Text = message;
        TranslationPreferenceStatusText.Visibility = string.IsNullOrWhiteSpace(message)
            ? Visibility.Collapsed
            : Visibility.Visible;
    }

    private TranslationModel GetSelectedModel()
    {
        if (ModelCombo.SelectedItem is ComboBoxItem item &&
            item.Tag is string tag &&
            int.TryParse(tag, out var raw) &&
            Enum.IsDefined(typeof(TranslationModel), raw))
        {
            return (TranslationModel)raw;
        }

        return TranslationModel.MyMemory;
    }

    private void SelectTranslationModelCombo(int rawValue)
    {
        var selected = ModelCombo.Items.OfType<ComboBoxItem>()
            .FirstOrDefault(item =>
                item.Tag is string tag &&
                int.TryParse(tag, out var parsed) &&
                parsed == rawValue);

        if (selected is not null)
            ModelCombo.SelectedItem = selected;
        else if (ModelCombo.Items.Count > 0)
            ModelCombo.SelectedIndex = 0;
    }

    private void FilterCombo_PreviewTextInput(object sender, TextCompositionEventArgs e)
    {
        if (sender is not ComboBox combo) return;
        combo.IsDropDownOpen = true;
        Dispatcher.BeginInvoke(new Action(() => FilterComboItems(combo)), System.Windows.Threading.DispatcherPriority.Background);
    }

    private void FilterCombo_PreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Back || e.Key == Key.Delete)
        {
            if (sender is ComboBox combo)
                Dispatcher.BeginInvoke(new Action(() => FilterComboItems(combo)), System.Windows.Threading.DispatcherPriority.Background);
        }
    }

    private void FilterComboItems(ComboBox combo)
    {
        var editText = combo.Text?.Trim() ?? "";
        var allItems = combo == FromLanguageCombo ? _fromLanguageItems : _toLanguageItems;

        var currentTag = GetFilteredComboSelectionTag(combo);
        var matchCount = 0;
        var wasSuppressingPreferenceChange = _suppressTranslationPreferenceChange;

        _suppressTranslationPreferenceChange = true;
        try
        {
            combo.Items.Clear();

            if (string.IsNullOrEmpty(editText))
            {
                foreach (var item in allItems)
                {
                    combo.Items.Add(item);
                    matchCount++;
                }
            }
            else
            {
                var lower = editText.ToLowerInvariant();
                foreach (var item in allItems)
                {
                    var content = (item.Content as string ?? "").ToLowerInvariant();
                    var tag = (item.Tag as string ?? "").ToLowerInvariant();
                    if (content.Contains(lower) || tag.Contains(lower))
                    {
                        combo.Items.Add(item);
                        matchCount++;
                    }
                }
            }

            RestoreFilteredComboSelection(combo, currentTag);
        }
        finally
        {
            _suppressTranslationPreferenceChange = wasSuppressingPreferenceChange;
        }

        if (matchCount == 0)
        {
            _translationFilterShowsNoMatch = true;
            SetTranslationPreferenceStatus(LocalizationService.Translate("No languages match that filter."));
        }
        else if (_translationFilterShowsNoMatch)
        {
            // Tracked as state instead of comparing the label text: the message is
            // translated, so a text comparison would stop matching in every locale.
            _translationFilterShowsNoMatch = false;
            SetTranslationPreferenceStatus(string.Empty);
        }

        combo.IsDropDownOpen = true;
    }

    private static void RestoreFilteredComboSelection(ComboBox combo, string? selectedTag)
    {
        if (string.IsNullOrWhiteSpace(selectedTag))
            return;

        foreach (var item in combo.Items.OfType<ComboBoxItem>())
        {
            if (string.Equals(item.Tag as string, selectedTag, StringComparison.OrdinalIgnoreCase))
            {
                combo.SelectedItem = item;
                return;
            }
        }
    }

    private string? GetFilteredComboSelectionTag(ComboBox combo)
    {
        if ((combo.SelectedItem as ComboBoxItem)?.Tag is string selectedTag &&
            !string.IsNullOrWhiteSpace(selectedTag))
        {
            return selectedTag;
        }

        return combo == FromLanguageCombo
            ? _settingsService.Settings.OcrDefaultTranslateFrom
            : _settingsService.Settings.OcrDefaultTranslateTo;
    }

    private System.Windows.Threading.DispatcherTimer? _translateTimer;
    private DateTime _translateStartTime;

    private void StartTranslateTimer()
    {
        StopTranslateTimer();
        _translateStartTime = _tabs.Active.TranslationStartedAt;
        _translateTimer = new System.Windows.Threading.DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(500)
        };
        _translateTimer.Tick += (_, _) =>
        {
            var elapsed = (int)(DateTime.Now - _translateStartTime).TotalSeconds;
            UpdateTranslateStatusText(elapsed);
        };
        _translateTimer.Start();
        UpdateTranslateStatusText(0);
    }

    private void StopTranslateTimer()
    {
        _translateTimer?.Stop();
        _translateTimer = null;
    }

    private void StartTranslationConfigurationCheck()
    {
        TranslatedTextBox.Text = string.Empty;
        TranslateStatus.Visibility = Visibility.Visible;
        TranslateStatus.Text = LocalizationService.Translate("Checking translation setup...");
        SetTranslationCopyVisible(false);
        TranslateBtn.IsEnabled = false;
        TranslateBtn.Content = LocalizationService.Translate("Checking...");
    }

    private void StopTranslationConfigurationCheck()
    {
        TranslateBtn.IsEnabled = true;
        TranslateBtn.Content = LocalizationService.Translate("Translate");
    }

    private void StartTranslationLoading(TranslationModel model)
    {
        TranslatedTextBox.Text = "";
        TranslateStatus.Visibility = Visibility.Visible;
        TranslationLoadingOverlay.Visibility = Visibility.Visible;
        SetTranslationCopyVisible(false);
        TranslateBtn.IsEnabled = false;
        TranslateBtn.Content = LocalizationService.Translate("Translating...");
        FromLanguageCombo.IsEnabled = false;
        ToLanguageCombo.IsEnabled = false;
        ModelCombo.IsEnabled = false;
        TranslateProgressBar.IsIndeterminate = true;
        TranslateStatus.Text = GetTranslationStatusLabel(model, 0);
        LoadingTextShimmer.Start(TranslateStatus, Theme.OverlayWhite, opacity: 0.7);

    }

    private void StopTranslationLoading(bool keepStatusVisible)
    {
        StopTranslateTimer();
        TranslationLoadingOverlay.Visibility = Visibility.Collapsed;
        TranslateProgressBar.IsIndeterminate = false;
        TranslateBtn.IsEnabled = true;
        TranslateBtn.Content = LocalizationService.Translate("Translate");
        FromLanguageCombo.IsEnabled = true;
        ToLanguageCombo.IsEnabled = true;
        ModelCombo.IsEnabled = true;
        LoadingTextShimmer.Stop(TranslateStatus, Theme.Brush(Theme.TextPrimary), 0.25);
        if (!keepStatusVisible)
            TranslateStatus.Visibility = Visibility.Collapsed;
    }

    private void UpdateTranslateStatusText(int elapsedSeconds)
    {
        var model = GetSelectedModel();
        TranslateStatus.Text = $"{GetTranslationStatusLabel(model, elapsedSeconds)} ({elapsedSeconds}s)";
    }

    private void SetTranslationIdleStatus(string message)
    {
        StopTranslateTimer();
        TranslationLoadingOverlay.Visibility = Visibility.Collapsed;
        TranslateProgressBar.IsIndeterminate = false;
        LoadingTextShimmer.Stop(TranslateStatus, Theme.Brush(Theme.TextPrimary), 0.25);
        TranslateStatus.Visibility = Visibility.Visible;
        TranslateStatus.Text = message;
    }

    private static string GetTranslationStatusLabel(TranslationModel model, int elapsedSeconds)
    {
        if (elapsedSeconds <= 1)
            return model == TranslationModel.MyMemory ? "Sending to MyMemory..." : "Starting translation...";
        if (elapsedSeconds <= 3)
            return model == TranslationModel.MyMemory ? "Translating via web..." : "Sending text...";
        if (elapsedSeconds <= 6)
            return model == TranslationModel.MyMemory ? "Waiting for response..." : "Translating...";
        return model == TranslationModel.MyMemory ? "Finishing up..." : "Finishing translation...";
    }

    private async void TranslateBtn_Click(object sender, RoutedEventArgs e)
    {
        var text = OcrTextBox.Text;
        if (string.IsNullOrWhiteSpace(text))
        {
            SetTranslationIdleStatus(LocalizationService.Translate("No text to translate."));
            return;
        }

        var fromItem = FromLanguageCombo.SelectedItem as ComboBoxItem;
        var toItem = ToLanguageCombo.SelectedItem as ComboBoxItem;
        if (fromItem == null || toItem == null)
        {
            SetTranslationIdleStatus(LocalizationService.Translate("Choose translation languages first."));
            return;
        }

        var fromCode = TranslationService.ResolveSourceLanguage(fromItem.Tag as string);
        var toCode = TranslationService.ResolveTargetLanguage(
            toItem.Tag as string,
            _settingsService.Settings.InterfaceLanguage);

        var session = _tabs.Active;
        CaptureSession(session);
        session.CancelTranslation();
        var requestCts = new CancellationTokenSource();
        session.TranslationCts = requestCts;
        var token = requestCts.Token;
        var model = GetSelectedModel();
        session.TranslatedText = "";
        session.TranslationStatus = "";
        session.CheckingTranslation = true;
        ApplyTranslationSession(session);

        bool IsCurrentRequest() => !_lifecycle.IsCloseRequested
            && ReferenceEquals(session.TranslationCts, requestCts) && !token.IsCancellationRequested;

        try
        {
            var configurationError = await TranslationService.GetConfigurationErrorAsync(fromCode, model, token);
            if (!IsCurrentRequest())
                return;

            if (!string.IsNullOrWhiteSpace(configurationError))
            {
                session.TranslationStatus = $"Error: {configurationError}";
                return;
            }

            session.CheckingTranslation = false;
            session.Translating = true;
            session.TranslationStartedAt = DateTime.Now;
            ApplyTranslationSession(session);

            await TranslationService.EnsureReadyAsync(fromCode, model, token);
            if (!IsCurrentRequest())
                return;

            var result = await TranslationService.TranslateAsync(text, fromCode, toCode, model, token);
            if (!IsCurrentRequest())
                return;
            session.TranslatedText = result;
        }
        catch (OperationCanceledException)
        {
            // Closing or editing invalidates only this result's request.
        }
        catch (Exception ex)
        {
            if (IsCurrentRequest())
                session.TranslationStatus = $"Error: {ex.Message}";
        }
        finally
        {
            if (ReferenceEquals(session.TranslationCts, requestCts))
            {
                session.TranslationCts = null;
                session.CheckingTranslation = false;
                session.Translating = false;
                ApplyTranslationSession(session);
            }

            requestCts.Dispose();
        }
    }

    private void SetupOcrContextMenu()
    {
        OcrTextBox.ContextMenu = BuildThemedTextBoxMenu(
            OcrTextBox,
            undoAction: () => OcrTextBox.Undo(),
            cutAction: () => OcrTextBox.Cut(),
            copyAction: () => OcrTextBox.Copy(),
            pasteAction: () => OcrTextBox.Paste(),
            selectAllAction: () => OcrTextBox.SelectAll(),
            deleteAction: () => OcrTextBox.SelectedText = "");
        SearchTextBox.ContextMenu = BuildThemedTextBoxMenu(
            SearchTextBox,
            undoAction: () => SearchTextBox.Undo(),
            cutAction: () => SearchTextBox.Cut(),
            copyAction: () => SearchTextBox.Copy(),
            pasteAction: () => SearchTextBox.Paste(),
            selectAllAction: () => SearchTextBox.SelectAll(),
            deleteAction: () => SearchTextBox.SelectedText = "");
    }

    /// <summary>Shared dark menu for text boxes; selection-bound rows disable
    /// themselves when there is nothing selected instead of confusing anyone.</summary>
    private ContextMenu BuildThemedTextBoxMenu(
        TextBox target,
        Action undoAction,
        Action cutAction,
        Action copyAction,
        Action pasteAction,
        Action selectAllAction,
        Action deleteAction)
    {
        var menu = new ContextMenu();
        if (TryFindResource("OcrContextMenuStyle") is Style menuStyle)
            menu.Style = menuStyle;
        menu.Focusable = false;

        MenuItem AddItem(string header, string gesture, string iconId, Action action)
        {
            var item = new MenuItem
            {
                Header = LocalizationService.Translate(header),
                InputGestureText = gesture,
                Focusable = false,
                Icon = CreateMenuIcon(iconId)
            };
            if (TryFindResource("OcrMenuItemStyle") is Style itemStyle)
                item.Style = itemStyle;
            item.Click += (_, _) =>
            {
                _restoreOcrSelectionOnContextMenuClose = false;
                action();
            };
            menu.Items.Add(item);
            return item;
        }

        var undoItem = AddItem("Undo", "Ctrl+Z", "undo", undoAction);
        menu.Items.Add(new Separator { Style = (TryFindResource("OcrSeparatorStyle") as Style) });
        var cutItem = AddItem("Cut", "Ctrl+X", "cut", cutAction);
        var copyItem = AddItem("Copy", "Ctrl+C", "copy", copyAction);
        var pasteItem = AddItem("Paste", "Ctrl+V", "paste", pasteAction);
        menu.Items.Add(new Separator { Style = (TryFindResource("OcrSeparatorStyle") as Style) });
        AddItem("Select All", "Ctrl+A", "select", selectAllAction);
        var deleteItem = AddItem("Delete", "Del", "trash", deleteAction);

        menu.Opened += (_, _) =>
        {
            bool hasSelection = target.SelectionLength > 0;
            bool editable = !target.IsReadOnly;
            undoItem.IsEnabled = target.CanUndo;
            cutItem.IsEnabled = hasSelection && editable;
            copyItem.IsEnabled = hasSelection;
            pasteItem.IsEnabled = editable && System.Windows.Clipboard.ContainsText();
            deleteItem.IsEnabled = hasSelection && editable;
        };

        return menu;
    }

    private static System.Windows.Controls.Image CreateMenuIcon(string iconId)
    {
        var ink = Theme.TextPrimary;
        var iconColor = System.Drawing.Color.FromArgb(225, ink.R, ink.G, ink.B);
        return new System.Windows.Controls.Image
        {
            Source = Helpers.FluentIcons.RenderWpf(iconId, iconColor, 16),
            Width = 16,
            Height = 16,
            Stretch = Stretch.Uniform,
            Opacity = 0.88
        };
    }

    private int _savedOcrSelectionStart;
    private int _savedOcrSelectionLength;

    private void OcrTextBoxBorder_PreviewMouseRightButtonDown(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        OpenOcrContextMenu();
    }

    private void OpenOcrContextMenu()
    {
        if (OcrTextBox.ContextMenu == null) return;

        _savedOcrSelectionStart = OcrTextBox.SelectionStart;
        _savedOcrSelectionLength = OcrTextBox.SelectionLength;
        _restoreOcrSelectionOnContextMenuClose = true;

        var pos = Mouse.GetPosition(OcrTextBox);
        OcrTextBox.ContextMenu.PlacementTarget = OcrTextBox;
        OcrTextBox.ContextMenu.Placement = System.Windows.Controls.Primitives.PlacementMode.RelativePoint;
        OcrTextBox.ContextMenu.PlacementRectangle = new Rect(pos, new System.Windows.Size(0, 0));
        OcrTextBox.ContextMenu.Closed += OnOcrContextMenuClosed;
        OcrTextBox.ContextMenu.IsOpen = true;
    }

    private void OnOcrContextMenuClosed(object? sender, RoutedEventArgs e)
    {
        if (OcrTextBox.ContextMenu != null)
            OcrTextBox.ContextMenu.Closed -= OnOcrContextMenuClosed;
        if (_restoreOcrSelectionOnContextMenuClose)
            OcrTextBox.Select(_savedOcrSelectionStart, _savedOcrSelectionLength);
        _restoreOcrSelectionOnContextMenuClose = false;
        OcrTextBox.Focus();
    }

    private void SearchTextBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        var query = SearchTextBox.Text ?? "";
        UpdateSearchPlaceholderVisibility();
        SearchClearBtn.Visibility = string.IsNullOrEmpty(query) ? Visibility.Collapsed : Visibility.Visible;
        RefreshSearchMatches(keepCurrentMatch: false);
    }

    private void SearchTextBox_GotKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        UpdateSearchPlaceholderVisibility();
    }

    private void SearchTextBox_LostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        UpdateSearchPlaceholderVisibility();
    }

    private void UpdateSearchPlaceholderVisibility()
    {
        SearchPlaceholder.Visibility = string.IsNullOrWhiteSpace(SearchTextBox.Text) &&
                                       !SearchTextBox.IsKeyboardFocusWithin
            ? Visibility.Visible
            : Visibility.Collapsed;
    }

    private void SearchClearBtn_Click(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        SearchTextBox.Clear();
        SearchTextBox.Focus();
    }

    private void SearchBoxShell_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource == SearchClearBtn)
            return;

        SearchTextBox.Focus();
        e.Handled = true;
    }

    private void SearchTextBox_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key is Key.Enter or Key.Return)
        {
            e.Handled = true;
            MoveToSearchMatch(Keyboard.Modifiers == ModifierKeys.Shift ? -1 : 1);
        }
        else if (e.Key == Key.Escape)
        {
            SearchTextBox.Text = "";
            OcrTextBox.Focus();
        }
    }

    private void PrevMatchBtn_Click(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        MoveToSearchMatch(-1);
    }

    private void NextMatchBtn_Click(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        MoveToSearchMatch(1);
    }

    private void MoveToSearchMatch(int direction)
    {
        if (_searchMatchStarts.Count == 0)
            return;

        _currentMatchIndex = _currentMatchIndex < 0
            ? 0
            : (_currentMatchIndex + direction + _searchMatchStarts.Count) % _searchMatchStarts.Count;
        ScrollTextBoxToMatch(_currentMatchIndex);
        UpdateSearchStatus();
        RedrawSearchHighlights();
    }

    private void ScrollTextBoxToMatch(int matchIndex)
    {
        if (matchIndex < 0 || matchIndex >= _searchMatchStarts.Count)
            return;

        try
        {
            var matchStart = _searchMatchStarts[matchIndex];
            var lineIndex = OcrTextBox.GetLineIndexFromCharacterIndex(matchStart);
            OcrTextBox.ScrollToLine(Math.Max(0, lineIndex - 2));
            OcrTextBox.UpdateLayout();

            var rect = OcrTextBox.GetRectFromCharacterIndex(matchStart);
            if (rect.IsEmpty) return;
            var sv = FindVisualChild<ScrollViewer>(OcrTextBox);
            if (sv != null)
            {
                sv.ScrollToVerticalOffset(sv.VerticalOffset + rect.Top - sv.ViewportHeight / 2 + rect.Height / 2);
            }
        }
        catch { }
    }

    private void RefreshSearchMatches(bool keepCurrentMatch)
    {
        var previousStart = keepCurrentMatch && _currentMatchIndex >= 0 && _currentMatchIndex < _searchMatchStarts.Count
            ? _searchMatchStarts[_currentMatchIndex]
            : -1;

        _searchMatchStarts.Clear();
        _currentMatchIndex = -1;

        var query = SearchTextBox.Text ?? "";
        if (query.Length < SearchHighlightMinLength)
        {
            MatchCountText.Text = "";
            UpdateSearchNavigationButtons();
            OcrSearchHighlightCanvas.Children.Clear();
            return;
        }

        var text = OcrTextBox.Text ?? "";
        var idx = 0;
        while (idx <= text.Length - query.Length)
        {
            var pos = text.IndexOf(query, idx, StringComparison.CurrentCultureIgnoreCase);
            if (pos < 0) break;
            _searchMatchStarts.Add(pos);
            idx = pos + 1;
        }

        if (_searchMatchStarts.Count > 0)
        {
            _currentMatchIndex = previousStart >= 0
                ? Math.Max(0, _searchMatchStarts.FindIndex(start => start >= previousStart))
                : 0;
            if (_currentMatchIndex >= _searchMatchStarts.Count)
                _currentMatchIndex = _searchMatchStarts.Count - 1;
            ScrollTextBoxToMatch(_currentMatchIndex);
        }

        UpdateSearchStatus();
        RedrawSearchHighlights();
    }

    private void UpdateSearchStatus()
    {
        MatchCountText.Text = _searchMatchStarts.Count == 0
            ? (SearchTextBox.Text.Length >= SearchHighlightMinLength ? "0/0" : "")
            : $"{_currentMatchIndex + 1}/{_searchMatchStarts.Count}";
        UpdateSearchNavigationButtons();
    }

    private void UpdateSearchNavigationButtons()
    {
        var visibility = _searchMatchStarts.Count > 1 ? Visibility.Visible : Visibility.Hidden;
        PrevMatchBtn.Visibility = visibility;
        NextMatchBtn.Visibility = visibility;
    }

    private void HookOcrTextScrollViewer()
    {
        if (_ocrTextScrollViewer != null)
            return;

        _ocrTextScrollViewer = FindVisualChild<ScrollViewer>(OcrTextBox);
        if (_ocrTextScrollViewer != null)
            _ocrTextScrollViewer.ScrollChanged += OcrTextScrollViewer_ScrollChanged;
    }

    private void OcrTextScrollViewer_ScrollChanged(object sender, ScrollChangedEventArgs e)
    {
        Dispatcher.BeginInvoke(RedrawSearchHighlights, DispatcherPriority.Background);
    }

    private void RedrawSearchHighlights()
    {
        OcrSearchHighlightCanvas.Children.Clear();

        var queryLength = SearchTextBox.Text.Length;
        if (queryLength < SearchHighlightMinLength || _searchMatchStarts.Count == 0)
            return;

        OcrTextBox.UpdateLayout();
        for (var i = 0; i < _searchMatchStarts.Count; i++)
        {
            foreach (var rect in GetSearchHighlightRects(_searchMatchStarts[i], queryLength))
            {
                var highlight = new System.Windows.Shapes.Rectangle
                {
                    Width = rect.Width,
                    Height = rect.Height,
                    RadiusX = 2,
                    RadiusY = 2,
                    Fill = i == _currentMatchIndex ? _activeSearchHighlightBrush : _searchHighlightBrush
                };
                Canvas.SetLeft(highlight, rect.Left);
                Canvas.SetTop(highlight, rect.Top);
                OcrSearchHighlightCanvas.Children.Add(highlight);
            }
        }
    }

    private IEnumerable<Rect> GetSearchHighlightRects(int start, int length)
    {
        var textLength = OcrTextBox.Text?.Length ?? 0;
        if (length <= 0 || start < 0 || start >= textLength)
            yield break;

        var end = Math.Min(start + length, textLength);
        var segmentStart = start;
        while (segmentStart < end)
        {
            Rect highlightRect;
            try
            {
                var startRect = OcrTextBox.GetRectFromCharacterIndex(segmentStart);
                var segmentEnd = Math.Min(end, GetLineEndCharacterIndex(segmentStart));
                var endRect = OcrTextBox.GetRectFromCharacterIndex(segmentEnd - 1, trailingEdge: true);
                if (startRect.IsEmpty || endRect.IsEmpty)
                    yield break;

                highlightRect = new Rect(
                    startRect.Left,
                    startRect.Top + 1,
                    Math.Max(2, endRect.Right - startRect.Left),
                    Math.Max(2, startRect.Height - 2));

                segmentStart = segmentEnd;
            }
            catch
            {
                yield break;
            }

            yield return highlightRect;
        }
    }

    private int GetLineEndCharacterIndex(int characterIndex)
    {
        var lineIndex = OcrTextBox.GetLineIndexFromCharacterIndex(characterIndex);
        var lineStart = OcrTextBox.GetCharacterIndexFromLineIndex(lineIndex);
        return Math.Max(characterIndex + 1, lineStart + OcrTextBox.GetLineLength(lineIndex));
    }

    private static T? FindVisualChild<T>(DependencyObject parent) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is T typedChild) return typedChild;
            var result = FindVisualChild<T>(child);
            if (result != null) return result;
        }
        return null;
    }
}
