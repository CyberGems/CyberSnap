using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using CyberSnap.Helpers;
using CyberSnap.Models;
using CyberSnap.Services;
using Button = System.Windows.Controls.Button;
using CheckBox = System.Windows.Controls.CheckBox;
using MediaBrush = System.Windows.Media.Brush;
using MediaColor = System.Windows.Media.Color;

namespace CyberSnap.UI;

public partial class SettingsWindow
{
    private void ApplyThemeColors()
    {
        Theme.Refresh();
        Theme.ApplyTo(Resources);
        Theme.ApplyTo(Application.Current.Resources);
        Resources["ThemeTextPrimaryBrush"] = Theme.Brush(Theme.TextPrimary);
        Resources["ThemeTextSecondaryBrush"] = Theme.Brush(Theme.TextSecondary);
        Resources["ThemeMutedBrush"] = Theme.Brush(Theme.TextMuted);
        Resources["ThemeCardBrush"] = Theme.Brush(Theme.CardBg);
        Resources["ThemeTabActiveBrush"] = Theme.Brush(Theme.TabActiveBg);
        Resources["ThemeTabHoverBrush"] = Theme.Brush(Theme.TabHoverBg);
        Resources["ThemeInputBackgroundBrush"] = Theme.Brush(Theme.BgSecondary);
        Resources["ThemeInputBorderBrush"] = Theme.Brush(Theme.BorderSubtle);
        Resources["ThemeWindowBorderBrush"] = Theme.Brush(Theme.WindowBorder);
        Resources["ThemePanelBackgroundBrush"] = Theme.Brush(Theme.BgPrimary);
        Resources["ThemeAccentBrush"] = Theme.Brush(Theme.Accent);
        Resources["ThemeSeparatorBrush"] = Theme.Brush(Theme.Separator);
        OuterBorder.Background = Theme.Brush(Theme.BgPrimary);
        OuterBorder.BorderBrush = Theme.Brush(Theme.WindowBorder);
        Icon = WindowIcons.Wpf(WindowIconKind.Settings);
        Foreground = Theme.Brush(Theme.TextPrimary);
        // LoadWindowBounds, SaveWindowBounds and ApplyUiScaleWindowBounds own the
        // frame size; UiScale.ApplyToWindow only adds the content LayoutTransform.
        UiScale.ApplyToWindow(this, OuterBorder, scaleWindowBounds: false);
        ApplyUiScaleWindowBounds();

        ApplyThemeToVisualTree(OuterBorder);
        UpdateSectionIcons();
        UpdateThemeCardLayoutForScale();
        RefreshToastButtonLayoutDesigner();
    }

    // Design baseline for the unified theme and tint card (Settings at 100% scale).
    private const double ThemeCardDesignWidth = 132;
    private const double ThemeCardDesignGap = 14;
    private bool _themeCardLayoutHooked;

    /// <summary>
    /// Fits ThemeCards into the real content width under LayoutTransform.
    /// Pure inverse-scale is not enough at 140%: ScrollViewer H=Auto measured infinitely
    /// and ClipToBounds cut the right edge. We measure against a finite width and assign
    /// CardWidth/gaps from the remaining budget (capped at design visual size).
    /// </summary>
    private void UpdateThemeCardLayoutForScale()
    {
        if (ThemeDarkRadio is null)
            return;

        EnsureThemeCardLayoutHook();

        var scale = Math.Max(UiScale.Current, 0.01);

        // Layout width of the settings content column (already in pre-transform units).
        var panel = SettingsPanel;
        double contentLayoutW;
        if (panel is not null && panel.ActualWidth > 1)
            contentLayoutW = panel.ActualWidth;
        else if (ThemeSettingRow is not null && ThemeSettingRow.ActualWidth > 1)
            contentLayoutW = ThemeSettingRow.ActualWidth + (panel?.Padding.Left ?? 18) + (panel?.Padding.Right ?? 18);
        else
        {
            var winW = ActualWidth > 1 ? ActualWidth : (!double.IsNaN(Width) && Width > 0 ? Width : 960);
            // sidebar 210 + chrome/borders ~24
            contentLayoutW = Math.Max(300, winW / scale - 210 - 24);
        }

        // Inside the appearance card: panel padding + card padding (~14*2).
        var padL = panel?.Padding.Left ?? 18;
        var padR = panel?.Padding.Right ?? 18;
        var innerW = Math.Max(200, contentLayoutW - padL - padR - 28);

        // The row is centred and no longer shares space with a label column, so
        // the four cards get the full inner width up to the design visual size.
        var cardsBudget = Math.Max(160, innerW - 4);

        // 4 cards + 3 gaps, keep design gap/width ratio.
        const double gapRatio = ThemeCardDesignGap / ThemeCardDesignWidth;
        var cardW = cardsBudget / (4.0 + 3.0 * gapRatio);
        // Never larger than pure inverse of design (visual size ≤ design at 100%).
        cardW = Math.Min(cardW, ThemeCardDesignWidth / scale);
        cardW = Math.Clamp(cardW, 52, ThemeCardDesignWidth);
        var gap = Math.Clamp(cardW * gapRatio, 4, ThemeCardDesignGap);

        if (Math.Abs(ThemeDarkRadio.CardWidth - cardW) < 0.5
            && Math.Abs(ThemeDarkRadio.Margin.Right - gap) < 0.5)
            return;

        var gapMargin = new Thickness(0, 0, gap, 0);
        ThemeDarkRadio.CardWidth = cardW;
        ThemeDarkRadio.Margin = gapMargin;
        ThemeGrayscaleRadio.CardWidth = cardW;
        ThemeGrayscaleRadio.Margin = gapMargin;
        ThemeLightRadio.CardWidth = cardW;
        ThemeLightRadio.Margin = gapMargin;
        ThemeSystemRadio.CardWidth = cardW;
        ThemeSystemRadio.Margin = new Thickness(0);
    }

    private void EnsureThemeCardLayoutHook()
    {
        if (_themeCardLayoutHooked)
            return;
        _themeCardLayoutHooked = true;
        SizeChanged += (_, _) => UpdateThemeCardLayoutForScale();
        if (SettingsPanel is not null)
            SettingsPanel.SizeChanged += (_, _) => UpdateThemeCardLayoutForScale();
    }

    // Hotkeys page: keep full shortcut labels readable. Two columns only when the
    // content grid is wide enough; otherwise stack the three sections vertically.
    private const double HotkeysTwoColumnMinWidth = 800;
    private bool? _hotkeysSingleColumn;

    private void UpdateHotkeysColumnsLayout()
    {
        if (HotkeysColumnsGrid is null || GlobalShortcutsSection is null ||
            AnnotationShortcutsSection is null || EditorShortcutsSection is null)
            return;

        var width = HotkeysColumnsGrid.ActualWidth;
        if (width <= 1)
            return;

        var singleColumn = width < HotkeysTwoColumnMinWidth;
        if (_hotkeysSingleColumn == singleColumn)
            return;
        _hotkeysSingleColumn = singleColumn;

        if (singleColumn)
        {
            HotkeysColumnsGrid.ColumnDefinitions[0].Width = new GridLength(1, GridUnitType.Star);
            HotkeysColumnsGrid.ColumnDefinitions[1].Width = new GridLength(0);
            HotkeysColumnsGrid.ColumnDefinitions[2].Width = new GridLength(0);

            Grid.SetRow(GlobalShortcutsSection, 0);
            Grid.SetColumn(GlobalShortcutsSection, 0);

            Grid.SetRow(AnnotationShortcutsSection, 1);
            Grid.SetColumn(AnnotationShortcutsSection, 0);
            AnnotationShortcutsSection.Margin = new Thickness(0, 16, 0, 0);

            Grid.SetRow(EditorShortcutsSection, 2);
            Grid.SetColumn(EditorShortcutsSection, 0);
            EditorShortcutsSection.Margin = new Thickness(0, 16, 0, 0);
        }
        else
        {
            HotkeysColumnsGrid.ColumnDefinitions[0].Width = new GridLength(1, GridUnitType.Star);
            HotkeysColumnsGrid.ColumnDefinitions[1].Width = new GridLength(24);
            HotkeysColumnsGrid.ColumnDefinitions[2].Width = new GridLength(1, GridUnitType.Star);

            Grid.SetRow(GlobalShortcutsSection, 0);
            Grid.SetColumn(GlobalShortcutsSection, 0);

            Grid.SetRow(AnnotationShortcutsSection, 0);
            Grid.SetColumn(AnnotationShortcutsSection, 2);
            AnnotationShortcutsSection.Margin = new Thickness(0);

            Grid.SetRow(EditorShortcutsSection, 1);
            Grid.SetColumn(EditorShortcutsSection, 0);
            EditorShortcutsSection.Margin = new Thickness(0, 16, 0, 0);
        }
    }

    private void UpdateSectionIcons()
    {
        // Determine foreground color for icons based on theme darkness
        var foreground = Theme.IsDark ? Theme.OverlayWhite : Theme.OverlayBlack;

        var iconMap = new System.Collections.Generic.Dictionary<System.Windows.Controls.RadioButton, string>
        {
            [SettingsTab] = "\uE713", // General
            [ToastTab] = "\uEA8F", // Notifications
            [SoundsTab] = "\uE767", // Sounds
            [CaptureTab] = "\uE7C2", // Capture
            [RecordingTab] = "\uE768", // Video
            [HotkeysTab] = "\uE765", // Hotkeys
            [HistoryTab] = "\uEB9F", // History
            [UploadsTab] = "\uE898", // Uploads
            [BackupDataTab] = "\uE72C", // Backup & Data
        };

        foreach (var kvp in iconMap)
        {
            var radio = kvp.Key;
            var glyph = kvp.Value;
            // Ensure template is applied before searching for named parts
            radio.ApplyTemplate();
            if (radio.Template.FindName("Icon", radio) is TextBlock iconTextBlock)
            {
                iconTextBlock.Text = glyph;
                iconTextBlock.Foreground = new SolidColorBrush(foreground);
            }
            // The active-nav indicator glow used to be a fixed cyan; follow the tint.
            // The template's effect is frozen, so recolor a modifiable clone.
            if (radio.Template.FindName("ActiveIndicator", radio) is Border indicator
                && indicator.Effect is System.Windows.Media.Effects.DropShadowEffect indicatorGlow)
            {
                var glow = indicatorGlow.Clone();
                glow.Color = Theme.Accent;
                indicator.Effect = glow;
            }
        }
    }

    private void ApplyThemeToVisualTree(DependencyObject root)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);

            switch (child)
            {
                case System.Windows.Controls.TextBox textBox:
                    textBox.Background = (MediaBrush)Resources["ThemeInputBackgroundBrush"];
                    textBox.Foreground = (MediaBrush)Resources["ThemeTextPrimaryBrush"];
                    textBox.BorderBrush = (MediaBrush)Resources["ThemeInputBorderBrush"];
                    textBox.CaretBrush = (MediaBrush)Resources["ThemeTextPrimaryBrush"];
                    break;
                case System.Windows.Controls.ComboBox comboBox:
                    comboBox.SetResourceReference(System.Windows.Controls.Control.BackgroundProperty, "ThemeInputBackgroundBrush");
                    comboBox.SetResourceReference(System.Windows.Controls.Control.ForegroundProperty, "ThemeTextPrimaryBrush");
                    comboBox.SetResourceReference(System.Windows.Controls.Control.BorderBrushProperty, "ThemeInputBorderBrush");
                    break;
                case Button button when button.Style == null:
                    button.Background = Theme.Brush(Theme.AccentSubtle);
                    button.Foreground = (MediaBrush)Resources["ThemeTextPrimaryBrush"];
                    button.BorderBrush = (MediaBrush)Resources["ThemeInputBorderBrush"];
                    break;
                case CheckBox checkBox:
                    checkBox.Foreground = (MediaBrush)Resources["ThemeTextPrimaryBrush"];
                    break;
            }

            ApplyThemeToVisualTree(child);
        }
    }

    private void LoadSettings()
    {
        _suppressGeneralPreferenceChange = true;
        try
        {
            try { UninstallService.ReconcileStartupState(_settingsService); }
            catch (Exception ex) { AppDiagnostics.LogError("settings.startup-reconcile", ex); }
            var s = _settingsService.Settings;


            TryLoadSettingsSection("settings.load-ocr-languages", LoadOcrLanguageOptions);

            PopulateInterfaceLanguageOptions();
            SelectInterfaceLanguage(s.InterfaceLanguage);
            DefaultCaptureModeCombo.SelectedIndex = s.DefaultCaptureMode switch
            {
                CaptureMode.Center => 1,
                CaptureMode.Freeform => 2,
                _ => 0
            };
            var isCenterDefault = DefaultCaptureModeCombo.SelectedIndex == 1;
            CenterAspectRatioRow.Visibility = isCenterDefault ? Visibility.Visible : Visibility.Collapsed;
            CenterAspectRatioSeparator.Visibility = isCenterDefault ? Visibility.Visible : Visibility.Collapsed;
            CenterAspectRatioCombo.SelectedIndex = Enum.IsDefined(typeof(CenterSelectionAspectRatio), s.CenterSelectionAspectRatio)
                ? (int)s.CenterSelectionAspectRatio
                : 0;

            AfterCaptureOutcomeEditor?.LoadFromSettings(s);
            if (AfterCaptureOutcomeEditor != null)
                AfterCapturePresetSelector?.Refresh(AfterCaptureOutcomeEditor.State);
            RefreshCapturePreviewTimeoutVisibility();
            ApplyAutoCopyControlsFromSettings(s);

            AskFileNameCheck.IsChecked = s.AskForFileNameOnSave;
            CaptureFormatCombo.SelectedIndex = (int)s.CaptureImageFormat;
            JpegQualityCombo.SelectedIndex = s.JpegQuality switch
            {
                >= 95 => 0,
                >= 90 => 1,
                >= 85 => 2,
                >= 75 => 3,
                _ => 4
            };
            CaptureSizeCombo.SelectedIndex = s.CaptureMaxLongEdge switch
            {
                2160 => 1,
                1440 => 2,
                1080 => 3,
                720 => 4,
                480 => 5,
                _ => 0
            };
            SetSaveDirectoryPath(s.SaveDirectory);
            SyncSavingSettingsFromSaveToFile();
            StartWithWindowsCheck.IsChecked = s.StartWithWindows;
            UpdateNotificationsCheck.IsChecked = s.AutoCheckForUpdates;
            _suppressShowSuiteChange = true;
            try { ShowSuiteRecommendationsCheck.IsChecked = s.ShowSuiteRecommendations; }
            finally { _suppressShowSuiteChange = false; }
            RulerCaptureAllScreensCheck.IsChecked = s.RulerCaptureAllScreens;
            RulerContextMenuEnabledCheck.IsChecked = s.RulerContextMenuEnabled;
            ApplyZoomControls();

            SaveHistoryCheck.IsChecked = s.SaveHistory;
            SaveStandaloneToHistoryCheck.IsChecked = s.SaveStandaloneToHistory;
            HistoryRetentionCombo.SelectedIndex = (int)s.HistoryRetention;
            HistoryCountLimitCombo.SelectedIndex = s.HistoryCountLimit switch
            {
                50 => 1,
                100 => 2,
                250 => 3,
                500 => 4,
                1000 => 5,
                _ => 0
            };
            HistoryDeleteOriginalOnPruneCheck.IsChecked = s.HistoryDeleteOriginalOnPrune;
            HistoryClickActionCombo.SelectedIndex = (int)s.HistoryClickAction;
            ShowImageSearchBarCheck.IsChecked = s.ShowImageSearchBar;
            AutoIndexImagesCheck.IsChecked = s.AutoIndexImages;
            UpdateImageIndexVisibility(s.AutoIndexImages);
            DisableAnimationsCheck.IsChecked = !s.DisableAnimations; // inverted: checked = enabled
            ShowToolBannersCheck.IsChecked = s.ShowToolBanners;
            ConfirmBeforeExitCheck.IsChecked = s.ConfirmBeforeExit;
            SelectAppTheme(s.ThemeMode);
            BuildTintSwatches();
            SelectUiScale(s.UiScale);
            CrosshairGuidesCheck.IsChecked = s.ShowCrosshairGuides;
            ShowCaptureMagnifierCheck.IsChecked = s.ShowCaptureMagnifier;
            ShowSelectionSizeCheck.IsChecked = s.ShowSelectionSize;
            ConfirmRegionCheck.IsChecked = s.ConfirmRegionBeforeCapture;
            OverlayAllMonitorsCheck.IsChecked = s.OverlayCaptureAllMonitors;
            MonthlyFoldersCheck.IsChecked = s.SaveInMonthlyFolders;
            LoadFileNameTemplate(s.FileNameTemplate);
            SelectToastPositionUi(s.ToastPosition);
            PopulateToastMonitorOptions();
            SelectToastMonitor(s.ToastMonitorIndex);
            CaptureDockSideCombo.SelectedIndex = Math.Clamp((int)s.CaptureDockSide, 0, 3);
            ScrollingCaptureModeCombo.SelectedIndex = s.ScrollingCaptureMode switch
            {
                ScrollingCaptureMode.AssistAutoscroll => 1,
                ScrollingCaptureMode.Manual => 1,
                _ => 0
            };
            ScrollCaptureModeIcon.Source = Helpers.FluentIcons.RenderWpf("scrollCapture",
                System.Drawing.Color.FromArgb(Theme.TextPrimary.A, Theme.TextPrimary.R, Theme.TextPrimary.G, Theme.TextPrimary.B), 22);
            WindowDetectionCheck.IsChecked = s.WindowDetection != WindowDetectionMode.Off;
            ShowCursorCheck.IsChecked = s.ShowCursor;
            AnnotationStrokeShadowCheck.IsChecked = s.AnnotationStrokeShadow;
            CaptureDelayCombo.SelectedIndex = s.CaptureDelaySeconds switch { 3 => 1, 5 => 2, 10 => 3, _ => 0 };
            NotificationsEnabledCheck.IsChecked = s.NotificationsEnabled;
            SystemNotificationsCheck.IsChecked = s.SystemNotificationsEnabled;
            CelebrationsCheck.IsChecked = s.CelebrationsEnabled;
            QuietHoursEnabledCheck.IsChecked = s.QuietHoursEnabled;
            EnsureQuietHoursTimeOptions();
            SelectQuietHoursTime(QuietHoursStartCombo, QuietHours.Normalize(s.QuietHoursStart, QuietHours.DefaultStart));
            SelectQuietHoursTime(QuietHoursEndCombo, QuietHours.Normalize(s.QuietHoursEnd, QuietHours.DefaultEnd));
            RefreshQuietHoursStatus();
            UpdateNotificationsDependentState(s.NotificationsEnabled);
            MuteSoundsCheck.IsChecked = !s.MuteSounds; // activator: checked = all sounds on
            PopulateSoundCustomizationPanel();
            ShowCaptureWidgetCheck.IsChecked = s.ShowCaptureWidget;
            WidgetCaptureCursorCheck.IsChecked = s.ShowCursor;
            VideoOutcomeEditor?.LoadFromSettings(s);
            GifOutcomeEditor?.LoadFromSettings(s);
            WidgetDockEdgeCombo.SelectedIndex = (int)s.WidgetDockEdge;
            SelectWidgetHoverDelay(s.WidgetHoverDelayMs);
            PopulateWidgetMonitors();
            WidgetAlwaysOnTopCheck.IsChecked = s.WidgetAlwaysOnTop;
            WidgetHideDuringCaptureCheck.IsChecked = s.WidgetHideDuringCapture;
            UpdateWidgetOptionsVisibility(s.ShowCaptureWidget);
            EditorFitCheck.IsChecked = s.EditorFitToWindowOnOpen;
            EditorShowFrameCheck.IsChecked = s.EditorShowFrame;
            EditorShowBannersCheck.IsChecked = s.EditorShowBanners;
            EditorShowWelcomeBannerCheck.IsChecked = s.EditorShowWelcomeBanner;
            EditorShowHintsCheck.IsChecked = s.EditorShowHints;
            EditorShowCoordinatesCheck.IsChecked = s.EditorShowCoordinates;
            EditorShowTooltipsCheck.IsChecked = s.EditorShowTooltips;
            EditorShowRulersCheck.IsChecked = s.EditorShowRulers;
            EditorAutoCropCheck.IsChecked = s.EditorAutoCropControls;
            EditorShowResizeHandlesCheck.IsChecked = s.EditorShowResizeHandles;
            EditorResizeScaleContentCheck.IsChecked = s.EditorResizeHandlesScaleContent;
            EditorPanModeLockCheck.IsChecked = s.EditorPanModeLockObjects;
            SelectUndoLimit(s.EditorUndoLimit);
            EditorExportFormatCombo.SelectedIndex = s.EditorExportFormat;
            RecordingQualityCombo.SelectedIndex = (int)s.RecordingQuality;
            SelectRecordingFps(s.RecordingFps);
            SelectGifFps(s.GifFps);
            if (VideoShowCursorCheck != null)
                VideoShowCursorCheck.IsChecked = s.VideoShowCursor;
            if (GifShowCursorCheck != null)
                GifShowCursorCheck.IsChecked = s.GifShowCursor;
            RecordMicCheck.IsChecked = s.RecordMicrophone;
            RecordDesktopAudioCheck.IsChecked = s.RecordDesktopAudio;
            TryLoadSettingsSection("settings.populate-audio-devices", PopulateAudioDevices);

            SelectCapturePreviewTimeout(s.CapturePreviewTimeoutSeconds);
            RefreshCapturePreviewTimeoutVisibility();
            double sysDur = s.SystemToastDurationSeconds;
            SelectSystemToastDuration(sysDur);
            double fadeDur = s.ToastFadeOutSeconds;
            int fadeDurIdx = fadeDur switch { 1.0 => 0, 2.0 => 1, 3.0 => 2, 5.0 => 3, _ => 2 };
            ToastFadeDurationCombo.SelectedIndex = fadeDurIdx;
            LoadToastButtonLayoutDesigner();

            RefreshSettingsFooterVersion();
            LoadAutomaticBackupSettings();

            TryLoadSettingsSection("settings.populate-tool-toggles", PopulateToolToggles);
            TryLoadSettingsSection("settings.update-capture-format-controls", UpdateCaptureFormatControls);
            ApplyLocalization();
        }
        finally
        {
            _suppressGeneralPreferenceChange = false;
        }
    }

    private static void TryLoadSettingsSection(string logKey, Action action)
    {
        try
        {
            action();
        }
        catch (Exception ex)
        {
            AppDiagnostics.LogError(logKey, ex);
        }
    }

    internal static readonly (string id, string label, char icon)[] ExtraTools =
        ToolListBuilder.ExtraTools;

    private void PopulateToolToggles() =>
        ToolListBuilder.Build(CaptureToolsPanel, AnnotationToolsPanel, _settingsService, this, () => { HotkeyChanged?.Invoke(); SyncPrtScBannerVisibility(); }, EditorToolsPanel);

    private void SyncPrtScBannerVisibility()
    {
        // Dismissal wins; otherwise the banner only earns its space while PrtSc is
        // actually held by something else (Snipping Tool, interceptors, another owner).
        if (_settingsService.Settings.HidePrtScBanner)
        {
            PrtScWarnBanner.Visibility = Visibility.Collapsed;
            PrtScInfoBtn.Visibility = Visibility.Visible;
            return;
        }

        var (rectMod, rectKey) = _settingsService.Settings.GetToolHotkey("rect");
        bool occupied;
        try
        {
            occupied = Services.HotkeyConflictProbe.IsPrtScOccupiedElsewhere(rectMod, rectKey);
        }
        catch
        {
            occupied = true;
        }

        PrtScWarnBanner.Visibility = occupied ? Visibility.Visible : Visibility.Collapsed;
        PrtScInfoBtn.Visibility = occupied ? Visibility.Collapsed : Visibility.Visible;
        if (occupied)
        {
            try
            {
                SyncPrtScBannerCause(rectMod, rectKey);
            }
            catch (Exception ex)
            {
                AppDiagnostics.LogError("settings.prtsc-cause", ex);
            }
        }
        RefreshAssignPrtScContent();
    }

    /// <summary>
    /// Names the assignment target explicitly (with brackets and its row icon so the row
    /// label reads at a glance even when truncated). Kept in its own method so it can run
    /// both at construction and on every sync: the button must never keep its XAML default.
    /// </summary>
    private void RefreshAssignPrtScContent()
    {
        try
        {
            var assignContent = new StackPanel
            {
                Orientation = System.Windows.Controls.Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center,
            };
            var assignIcon = new System.Windows.Shapes.Path
            {
                Data = FluentIcons.GetGeometry("captureRect"),
                Stretch = Stretch.Uniform,
                Width = 14,
                Height = 14,
                Margin = new Thickness(0, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
            };
            assignIcon.SetBinding(System.Windows.Shapes.Shape.FillProperty,
                new System.Windows.Data.Binding(nameof(Button.Foreground)) { Source = AssignPrtScBtn });
            // Icon inside the brackets as a centered block (not an inline run, whose
            // baseline sits low): [ icon name ].
            string prefix = string.Format(
                LocalizationService.Translate("Assign PrtSc to {0}"),
                "").TrimEnd();
            string areaName = LocalizationService.Translate("Area Capture");
            var assignLabel = new StackPanel
            {
                Orientation = System.Windows.Controls.Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center,
            };
            assignLabel.Children.Add(new TextBlock
            {
                Text = prefix + " [ ",
                VerticalAlignment = VerticalAlignment.Center,
            });
            assignLabel.Children.Add(assignIcon);
            assignLabel.Children.Add(new TextBlock
            {
                Text = " " + areaName + " ]",
                VerticalAlignment = VerticalAlignment.Center,
            });
            assignContent.Children.Add(assignLabel);
            AssignPrtScBtn.Content = assignContent;
        }
        catch (Exception ex)
        {
            AppDiagnostics.LogError("settings.assign-prtsc-content", ex);
        }
    }

    /// <summary>
    /// Points the finger at the right occupant: Snipping Tool keeps its specific
    /// guidance, other apps get a generic text naming them when known.
    /// </summary>
    private void SyncPrtScBannerCause(uint rectMod, uint rectKey)
    {
        bool snipping;
        System.Collections.Generic.IReadOnlyList<string> interceptors =
            System.Array.Empty<string>();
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
            LocalizationService.SetSourceText(PrtScBannerTitle, "How to unbind Snipping Tool from the PrtSc key?");
            LocalizationService.SetSourceText(PrtScBannerDesc, "Open Windows Settings > Accessibility > Keyboard and turn off the option that opens Snipping Tool with Print Screen.");
            LocalizationService.ApplyTo(PrtScWarnBanner, _settingsService.Settings.InterfaceLanguage);
            OpenWinSettingsBtn.Visibility = Visibility.Visible;
            return;
        }

        LocalizationService.SetSourceText(PrtScBannerTitle, "How to free the Print Screen key?");
        PrtScBannerTitle.Text = LocalizationService.Translate("How to free the Print Screen key?");
        if (interceptors.Count > 0)
        {
            PrtScBannerDesc.Text = string.Format(
                LocalizationService.Translate("These apps may be holding the Print Screen key: {0}. Close them or change their shortcuts."),
                string.Join(", ", interceptors));
        }
        else
        {
            PrtScBannerDesc.Text = LocalizationService.Translate("Another application is holding the Print Screen key. Close it or change its shortcut to free the key.");
        }
        OpenWinSettingsBtn.Visibility = Visibility.Collapsed;
    }

    private void PopulateInterfaceLanguageOptions()
    {
        _languageItemSources.Clear();
        InterfaceLanguageCombo.Items.Clear();

        var autoLabel = "Auto (system language)";
        var autoToolTip = "Uses Windows language when CyberSnap has translations for it.";
        var autoAutomationName = "Auto interface language";
        var autoAutomationHelp = "Use the Windows language when CyberSnap has app translations for it.";
        _languageItemSources[LocalizationService.AutoLanguageCode] =
            (autoLabel, autoToolTip, null, autoAutomationName, autoAutomationHelp);

        var autoLanguageItem = new ComboBoxItem
        {
            Content = autoLabel,
            Tag = LocalizationService.AutoLanguageCode,
            ToolTip = autoToolTip,
        };
        AutomationProperties.SetName(autoLanguageItem, autoAutomationName);
        AutomationProperties.SetHelpText(autoLanguageItem, autoAutomationHelp);

        foreach (var language in LocalizationService.Languages)
        {
            bool available = LocalizationService.HasInterfaceTranslations(language.Code);
            var label = $"{language.NativeName} - {language.EnglishName}";
            var contentLabel = available ? label : $"{label} (not translated yet)";
            // Store the tooltip template key and label separately so RefreshLanguageComboDisplay
            // can re-translate and re-format the tooltip when the language changes.
            var toolTipTemplate = available
                ? "Use {0} for the CyberSnap interface."
                : "This language is recognized, but CyberSnap does not have app translations for it yet.";
            var toolTip = available
                ? string.Format(LocalizationService.Translate(toolTipTemplate), label)
                : LocalizationService.Translate(toolTipTemplate);
            var automationName = $"{label} interface language";
            var automationHelp = available
                ? $"Use {label} for CyberSnap menus, settings, and prompts."
                : $"{label} is recognized, but CyberSnap does not have app translations for it yet.";
            _languageItemSources[language.Code] = (contentLabel, toolTipTemplate, label, automationName, automationHelp);

            var item = new ComboBoxItem
            {
                Content = contentLabel,
                Tag = language.Code,
                IsEnabled = available,
                ToolTip = toolTip,
            };
            AutomationProperties.SetName(item, automationName);
            AutomationProperties.SetHelpText(item, automationHelp);
            InterfaceLanguageCombo.Items.Add(item);
        }

        // Auto always goes first, then all languages in native-name alphabetical order.
        InterfaceLanguageCombo.Items.Insert(0, autoLanguageItem);
    }

    private readonly Dictionary<string, (string Label, string ToolTipTemplate, string? LanguageLabel, string AutomationName, string AutomationHelp)> _languageItemSources = new();

    private void RefreshLanguageComboDisplay()
    {
        foreach (var item in InterfaceLanguageCombo.Items.OfType<ComboBoxItem>())
        {
            var code = item.Tag?.ToString();
            if (code == null || !_languageItemSources.TryGetValue(code, out var info))
                continue;

            item.Content = LocalizationService.Translate(info.Label);

            // Re-translate and re-format the tooltip using the stored template and language label.
            var translatedTemplate = LocalizationService.Translate(info.ToolTipTemplate);
            item.ToolTip = info.LanguageLabel != null
                ? string.Format(translatedTemplate, info.LanguageLabel)
                : translatedTemplate;

            AutomationProperties.SetName(item, LocalizationService.Translate(info.AutomationName));
            AutomationProperties.SetHelpText(item, LocalizationService.Translate(info.AutomationHelp));
        }

        // The ComboBox selection box caches the selected item's content as a snapshot
        // taken at selection time; mutating item.Content above does not refresh it.
        // Re-assign the selection (under the suppress guard so the handler is a no-op)
        // to force the closed combo to display the freshly translated label.
        var selected = InterfaceLanguageCombo.SelectedItem;
        if (selected != null)
        {
            var wasSuppressed = _suppressGeneralPreferenceChange;
            _suppressGeneralPreferenceChange = true;
            try
            {
                InterfaceLanguageCombo.SelectedItem = null;
                InterfaceLanguageCombo.SelectedItem = selected;
            }
            finally
            {
                _suppressGeneralPreferenceChange = wasSuppressed;
            }
        }
    }

    private void SelectInterfaceLanguage(string languageCode)
    {
        var normalized = LocalizationService.NormalizeLanguageSetting(languageCode);
        foreach (var item in InterfaceLanguageCombo.Items.OfType<ComboBoxItem>())
        {
            if (string.Equals(item.Tag?.ToString(), normalized, StringComparison.OrdinalIgnoreCase))
            {
                InterfaceLanguageCombo.SelectedItem = item;
                return;
            }
        }

        InterfaceLanguageCombo.SelectedIndex = 0;
    }

    private void InterfaceLanguageCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded || _suppressGeneralPreferenceChange) return;
        var selected = InterfaceLanguageCombo.SelectedItem as ComboBoxItem;
        var languageCode = selected?.Tag?.ToString() ?? LocalizationService.AutoLanguageCode;
        if (!string.Equals(languageCode, LocalizationService.AutoLanguageCode, StringComparison.OrdinalIgnoreCase) &&
            !LocalizationService.HasInterfaceTranslations(languageCode))
        {
            ToastWindow.Show(LocalizationService.Translate("Language not available"), LocalizationService.Translate("CyberSnap does not have translations for that language yet."));
            SelectInterfaceLanguage(_settingsService.Settings.InterfaceLanguage);
            return;
        }

        var previous = _settingsService.Settings.InterfaceLanguage;
        var normalized = LocalizationService.NormalizeLanguageSetting(languageCode);
        UpdateGeneralPreference(
            "settings.interface-language",
            "Interface language",
            previous,
            normalized,
            value => _settingsService.Settings.InterfaceLanguage = value,
            SelectInterfaceLanguage,
            _ =>
            {
                ApplyLocalization();
                LocalizationChanged?.Invoke();
            });
    }

    private void PopulateToastMonitorOptions()
    {
        while (ToastMonitorCombo.Items.Count > 1)
            ToastMonitorCombo.Items.RemoveAt(1);

        var screens = PopupWindowHelper.GetSortedScreens();
        for (int i = 0; i < screens.Length; i++)
        {
            var s = screens[i];
            var label = string.Format(
                LocalizationService.Translate("Monitor {0} ({1})"),
                i + 1,
                $"{s.Bounds.Width}x{s.Bounds.Height}");
            if (s.Primary) label += $" [{LocalizationService.Translate("Primary")}]";
            ToastMonitorCombo.Items.Add(new ComboBoxItem { Content = label, Tag = i.ToString() });
        }
    }

    private void SelectToastMonitor(int index)
    {
        foreach (var item in ToastMonitorCombo.Items.OfType<ComboBoxItem>())
        {
            if (string.Equals(item.Tag?.ToString(), index.ToString(), StringComparison.OrdinalIgnoreCase))
            {
                ToastMonitorCombo.SelectedItem = item;
                return;
            }
        }
        ToastMonitorCombo.SelectedIndex = 0;
    }

    private void ToastMonitorCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded || _suppressGeneralPreferenceChange) return;
        var selected = ToastMonitorCombo.SelectedItem as ComboBoxItem;
        if (selected?.Tag is not string tag || !int.TryParse(tag, out var index))
            index = -1;

        var previous = _settingsService.Settings.ToastMonitorIndex;
        UpdateGeneralPreference(
            "settings.toast-monitor",
            "Toast monitor",
            previous,
            index,
            value =>
            {
                _settingsService.Settings.ToastMonitorIndex = value;
                ToastWindow.SetMonitorIndex(value);
            },
            SelectToastMonitor);
    }

    private void ApplyLocalization()
    {
        LocalizationService.ApplyCurrentCulture(_settingsService.Settings.InterfaceLanguage);
        LocalizationService.ApplyTo(this, _settingsService.Settings.InterfaceLanguage);
        TrayOverflowText.Set(TrayPinDescription, LocalizationService.Translate(
            "Windows hides new tray icons behind the overflow (^). Drag CyberSnap onto the taskbar, or pin it in Windows Settings."));
        RefreshToolShortcut();
        // ApplyTo caches the already-translated title-bar tooltips as their source;
        // re-apply them from the clean "Close"/"Minimize"/"Maximize" keys.
        SettingsTitleBar?.RefreshLocalization();
        // Re-apply the default theme tooltip after ApplyTo re-translates it from SourceToolTip.
        ThemeDarkRadio?.ApplyDefaultTooltip();
        RefreshLanguageComboDisplay();
        // ApplyTo caches the already-translated text of code-populated lists as
        // their source, so these lists are rebuilt from the catalog instead.
        RefreshCodePopulatedLists();
        PopulateToolToggles();
        SyncPrtScBannerVisibility();
        PopulateSoundCustomizationPanel();
        LoadFileNameTokenButtons();
        LoadFileNameTemplate(_settingsService.Settings.FileNameTemplate);
        UpdateFileNameTemplatePreview(_settingsService.Settings.FileNameTemplate);
        SyncSavingSettingsFromSaveToFile();
        AfterCaptureOutcomeEditor?.RefreshLocalization();
        AfterCapturePresetSelector?.RefreshLocalization();
        if (AfterCaptureOutcomeEditor != null)
            AfterCapturePresetSelector?.Refresh(AfterCaptureOutcomeEditor.State);
        VideoOutcomeEditor?.RefreshLocalization();
        GifOutcomeEditor?.RefreshLocalization();
        UpdateWindowTitle();
        RefreshSettingsFooterVersion();
        RefreshQuietHoursStatus();

        foreach (Window w in Application.Current.Windows)
        {
            if (w == this || !w.IsLoaded) continue;
            try
            {
                if (w is QrResultWindow qrWin)
                    qrWin.RefreshLocalization();
                if (w is OcrResultWindow ocrWin)
                    ocrWin.RefreshLocalization();
                if (w is AchievementsWindow achWin)
                    achWin.RefreshLocalization();
                if (w is AboutWindow aw)
                    aw.RefreshLocalization();
            }
            catch (Exception ex)
            {
                Services.AppDiagnostics.LogWarning("settings.lang-refresh-window", $"Failed to refresh {w.GetType().Name}", ex);
            }
        }

        if (CyberSnap.UI.Editor.EditorForm.ActiveInstance is { } editor)
        {
            try
            {
                editor.RefreshLocalization();
            }
            catch (Exception ex)
            {
                Services.AppDiagnostics.LogWarning("settings.lang-refresh-editor", "Failed to refresh EditorForm localization", ex);
            }
        }
    }

    private void RefreshCodePopulatedLists()
    {
        if (_ocrTabLoaded)
        {
            var ocrSuppressed = _suppressOcrPreferenceChange;
            _suppressOcrPreferenceChange = true;
            try
            {
                LoadOcrLanguageOptions();
                LoadTranslateLanguageCombos();
            }
            finally
            {
                _suppressOcrPreferenceChange = ocrSuppressed;
            }
        }

        var generalSuppressed = _suppressGeneralPreferenceChange;
        _suppressGeneralPreferenceChange = true;
        try
        {
            PopulateToastMonitorOptions();
            SelectToastMonitor(_settingsService.Settings.ToastMonitorIndex);
        }
        finally
        {
            _suppressGeneralPreferenceChange = generalSuppressed;
        }

        var recordingSuppressed = _suppressRecordingPreferenceChange;
        _suppressRecordingPreferenceChange = true;
        try
        {
            PopulateAudioDevices();
        }
        finally
        {
            _suppressRecordingPreferenceChange = recordingSuppressed;
        }
    }

    private void RefreshSettingsFooterVersion()
    {
        var label = UpdateService.GetCurrentVersionLabel();
        var display = label.StartsWith('v') ? label[1..] : label;
        if (SettingsFooterVersionText != null)
            SettingsFooterVersionText.Text = display;
    }

    private void UpdateWindowTitle()
    {
        var configLabel = LocalizationService.Translate(WindowTitles.Settings);
        SettingsTitleBar.Title = configLabel;
        WindowTitles.ApplyTaskbar(this, WindowTitles.Settings, _settingsService.Settings.InterfaceLanguage);
    }

    private void SelectUiScale(double scale)
    {
        var normalized = UiScale.Normalize(scale);
        foreach (var item in UiScaleCombo.Items.OfType<ComboBoxItem>())
        {
            if (item.Tag is string tag &&
                double.TryParse(tag, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var itemScale) &&
                Math.Abs(itemScale - normalized) < 0.001)
            {
                UiScaleCombo.SelectedItem = item;
                return;
            }
        }

        SelectComboByTag(UiScaleCombo, "1.1");
    }

    private void SelectAppTheme(Models.AppThemeMode mode)
    {
        ThemeSystemRadio.IsChecked = mode == Models.AppThemeMode.System;
        ThemeDarkRadio.IsChecked = mode == Models.AppThemeMode.Dark;
        ThemeLightRadio.IsChecked = mode == Models.AppThemeMode.Light;
        ThemeGrayscaleRadio.IsChecked = mode == Models.AppThemeMode.Grayscale;
    }

    private bool _tintSwatchesBuilt;

    /// <summary>
    /// Builds the accent row once. Each swatch carries its tint id in Tag and
    /// joins GroupName "AppTint", so the existing RadioButton pattern applies:
    /// clicking one unchecks the others, and the Checked handler saves it.
    /// </summary>
    private void BuildTintSwatches()
    {
        if (_tintSwatchesBuilt) return;
        _tintSwatchesBuilt = true;

        foreach (var tint in UI.Tints.All)
        {
            var swatch = new UI.Controls.TintSwatch
            {
                TintId = tint.Id,
                GroupName = "AppTint",
                IsChecked = string.Equals(tint.Id, _settingsService.Settings.AccentTint, StringComparison.OrdinalIgnoreCase),
                Tag = tint.Id,
            };
            // A swatch shows colour only, so the shared tooltip and the accessible
            // name both carry the localized tint name (cached catalog key included).
            swatch.RefreshLocalization();
            swatch.Checked += TintSwatch_Checked;
            TintSwatchHost.Children.Add(swatch);
        }
        UpdateTintAvailability();
    }

    /// <summary>Keeps all tint swatches interactive across Dark, Grayscale and Light.</summary>
    private void UpdateTintAvailability()
    {
        foreach (var child in TintSwatchHost.Children)
        {
            if (child is UI.Controls.TintSwatch swatch)
            {
                swatch.IsEnabled = true;
                swatch.SetAvailable(true);
            }
        }
        if (TintSettingHint is not null)
            TintSettingHint.Opacity = 1.0;
    }

    private void TintSwatch_Checked(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded || _suppressGeneralPreferenceChange) return;
        if (sender is not UI.Controls.TintSwatch { Tag: string id }) return;

        var previous = _settingsService.Settings.AccentTint;
        if (string.Equals(id, previous, StringComparison.OrdinalIgnoreCase)) return;

        UpdateGeneralPreference(
            "settings.accent-tint",
            "Accent tint",
            previous,
            id,
            value => _settingsService.Settings.AccentTint = value,
            SelectAccentTint,
            value =>
            {
                UI.Theme.SetTint(value);
                UI.Theme.ApplyTo(Application.Current.Resources);
                ApplyThemeColors();

                foreach (Window w in Application.Current.Windows)
                {
                    if (w == this || !w.IsLoaded) continue;
                    try
                    {
                        UI.Theme.ApplyTo(Application.Current.Resources);
                        w.InvalidateVisual();
                        if (w is HistoryWindow hw && hw.IsLoaded) hw.ApplyThemeColors();
                        if (w is AboutWindow aw && aw.IsLoaded) aw.ApplyThemeColors();
                    }
                    catch (Exception ex)
                    {
                        AppDiagnostics.LogError("settings.accent-tint-refresh", ex);
                    }
                }
            });
    }

    private void SelectAccentTint(string id)
    {
        foreach (var child in TintSwatchHost.Children)
        {
            if (child is UI.Controls.TintSwatch swatch)
                swatch.IsChecked = string.Equals(swatch.TintId, id, StringComparison.OrdinalIgnoreCase);
        }
    }

    private void AppThemeRadio_Changed(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded || _suppressGeneralPreferenceChange) return;

        var selected = ThemeDarkRadio.IsChecked == true ? Models.AppThemeMode.Dark
            : ThemeLightRadio.IsChecked == true ? Models.AppThemeMode.Light
            : ThemeGrayscaleRadio.IsChecked == true ? Models.AppThemeMode.Grayscale
            : Models.AppThemeMode.System;

        var previous = _settingsService.Settings.ThemeMode;
        if (selected == previous) return;

        UpdateGeneralPreference(
            "settings.app-theme",
            "App theme",
            previous,
            selected,
            value => _settingsService.Settings.ThemeMode = value,
            SelectAppTheme,
            value =>
            {
                Theme.SetMode(value);
                Theme.ApplyTo(Application.Current.Resources);

                ApplyThemeColors();
                // Accent swatches stay available in every theme; refresh their state.
                UpdateTintAvailability();

                // Live-refresh all open windows.
                foreach (Window w in Application.Current.Windows)
                {
                    if (w == this || !w.IsLoaded) continue;
                    try
                    {
                        Theme.ApplyTo(Application.Current.Resources);
                        w.InvalidateVisual();

                        if (w is HistoryWindow hw && hw.IsLoaded)
                            hw.ApplyThemeColors();

                        if (w is AboutWindow aw && aw.IsLoaded)
                            aw.ApplyThemeColors();

                        if (w is CaptureWidgetWindow cww && cww.IsLoaded)
                            cww.RefreshLayout();

                        if (w is VideoTrimmerWindow vtw && vtw.IsLoaded)
                            vtw.ApplyTheme();

                        if (w is AchievementsWindow achWin && achWin.IsLoaded)
                        {
                            achWin.ApplyThemeColors();
                            achWin.RefreshAchievementContent(revealRail: false);
                        }

                        if (w is QrResultWindow qrWin && qrWin.IsLoaded)
                            qrWin.ApplyTheme();

                        if (w is OcrResultWindow ocrWin && ocrWin.IsLoaded)
                            ocrWin.ApplyTheme();

                        if (w is CapturePreviewDialog preview && preview.IsLoaded)
                            preview.ApplyTheme();

                        if (w is ColorDetailWindow colorDetail)
                            colorDetail.RefreshLiveState();
                    }
                    catch (Exception ex)
                    {
                        Services.AppDiagnostics.LogWarning("settings.theme-refresh-window", $"Failed to refresh {w.GetType().Name}", ex);
                    }
                }
            });
    }

    private void TabChanged(object sender, RoutedEventArgs e)
    {
        if (_isSearching)
        {
            // Leaving search-results mode when the user picks a nav tab
            ClearSearch();
        }
        else
        {
            ApplyMainTabSelection();
        }
    }

    private void ApplyMainTabSelection()
    {
        if (_isSearching)
        {
            SettingsPanel.Visibility = Visibility.Collapsed;
            SoundsPanel.Visibility = Visibility.Collapsed;
            ToastPanel.Visibility = Visibility.Collapsed;
            HotkeysPanel.Visibility = Visibility.Collapsed;
            CapturePanel.Visibility = Visibility.Collapsed;
            WidgetPanel.Visibility = Visibility.Collapsed;
            EditorPanel.Visibility = Visibility.Collapsed;
            RecordingPanel.Visibility = Visibility.Collapsed;
            ToolsPanel.Visibility = Visibility.Collapsed;
            HistoryPanel.Visibility = Visibility.Collapsed;
            UploadsPanel.Visibility = Visibility.Collapsed;
            BackupDataPanel.Visibility = Visibility.Collapsed;
            SearchResultsPanel.Visibility = Visibility.Visible;

            PageTitleText.Text = LocalizationService.Translate("Search Results");
            PageSubtitleText.Visibility = Visibility.Collapsed;
            UpdateSettingsSearchChrome();
        }
        else
        {
            SettingsPanel.Visibility = SettingsTab.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
            SoundsPanel.Visibility = SoundsTab.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
            ToastPanel.Visibility = ToastTab.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
            HotkeysPanel.Visibility = HotkeysTab.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
            CapturePanel.Visibility = CaptureTab.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
            WidgetPanel.Visibility = WidgetTab.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
            EditorPanel.Visibility = EditorTab.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
            RecordingPanel.Visibility = RecordingTab.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
            ToolsPanel.Visibility = ToolsTab.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
            HistoryPanel.Visibility = HistoryTab.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
            UploadsPanel.Visibility = UploadsTab.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
            BackupDataPanel.Visibility = BackupDataTab.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
            SearchResultsPanel.Visibility = Visibility.Collapsed;

            PageTitleText.Text = LocalizationService.Translate(GetSelectedSettingsPageTitle());
            PageSubtitleText.Text = LocalizationService.Translate(GetSelectedSettingsPageDescription());
            PageSubtitleText.Visibility = Visibility.Visible;
            UpdateSettingsSearchChrome();

            if (ToolsTab.IsChecked == true)
                ApplyToolsSelection();

            if (UploadsTab.IsChecked == true)
                LoadUploadsTab();
        }
    }

    private void UpdateSettingsSearchChrome()
    {
        SettingsSearchBar.Visibility = Visibility.Visible;
    }

    private void ResetHotkeysBtn_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            _settingsService.Settings.ResetToDefaultHotkeys();
            _settingsService.Save();
            PopulateToolToggles();
            SyncPrtScBannerVisibility();
            HotkeyChanged?.Invoke();
            ToastWindow.Show(LocalizationService.Translate("Hotkeys reset"), LocalizationService.Translate("All hotkeys have been reset to defaults."));
        }
        catch (Exception ex)
        {
            AppDiagnostics.LogError("settings.reset-hotkeys", ex);
            ToastWindow.ShowError(LocalizationService.Translate("Reset failed"), string.Format(LocalizationService.Translate("Failed to reset hotkeys:\n{0}"), ex.Message));
        }
    }

    private string GetSelectedSettingsPageTitle()
    {
        if (ToastTab.IsChecked == true) return "Notifications";
        if (SoundsTab.IsChecked == true) return "Sounds";
        if (CaptureTab.IsChecked == true) return "Capture";
        if (WidgetTab.IsChecked == true) return "Widget";
        if (EditorTab.IsChecked == true) return "Editor";
        if (RecordingTab.IsChecked == true) return "Video & GIF";
        if (ToolsTab.IsChecked == true) return "Tools";
        if (HotkeysTab.IsChecked == true) return "Hotkeys";
        if (HistoryTab.IsChecked == true) return "Gallery";
        if (UploadsTab.IsChecked == true) return "Uploads";
        if (BackupDataTab.IsChecked == true) return "Backup & Data";
        return "General";
    }

    private string GetSelectedSettingsPageDescription()
    {
        if (ToastTab.IsChecked == true) return "Placement and on-screen time for notifications.";
        if (SoundsTab.IsChecked == true) return "Sound effects for captures, errors, and actions.";
        if (CaptureTab.IsChecked == true) return "Selection, capture behavior, image output, and scrolling capture.";
        if (WidgetTab.IsChecked == true) return "Position, size, and behavior of the floating widget.";
        if (EditorTab.IsChecked == true) return "Annotation appearance, performance, export, and dialogs.";
        if (RecordingTab.IsChecked == true) return "Recording format, audio, and GIF options.";
        if (ToolsTab.IsChecked == true) return "OCR, color picker, QR codes, ruler, zoom, and pin.";
        if (HotkeysTab.IsChecked == true) return "Global shortcuts and annotation shortcuts.";
        if (HistoryTab.IsChecked == true) return "Storage, retention, interaction, and search.";
        if (UploadsTab.IsChecked == true) return "Share defaults and upload destinations.";
        if (BackupDataTab.IsChecked == true) return "Automatic and manual backups, storage, and recovery.";
        return "Language, theme, saving options, and system behavior.";
    }

    private void EditorFitCheck_Changed(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded || _suppressGeneralPreferenceChange) return;
        var previous = _settingsService.Settings.EditorFitToWindowOnOpen;
        var selected = EditorFitCheck.IsChecked == true;
        UpdateGeneralPreference(
            "settings.editor-fit",
            "Editor fit to window on open",
            previous,
            selected,
            value => _settingsService.Settings.EditorFitToWindowOnOpen = value,
            value => EditorFitCheck.IsChecked = value);
    }

    private void EditorShowFrameCheck_Changed(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded || _suppressGeneralPreferenceChange) return;
        var previous = _settingsService.Settings.EditorShowFrame;
        var selected = EditorShowFrameCheck.IsChecked == true;
        UpdateGeneralPreference(
            "settings.editor-show-frame",
            "Editor show frame",
            previous,
            selected,
            value => _settingsService.Settings.EditorShowFrame = value,
            value => EditorShowFrameCheck.IsChecked = value);
    }

    private void EditorShowBannersCheck_Changed(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded || _suppressGeneralPreferenceChange) return;
        var previous = _settingsService.Settings.EditorShowBanners;
        var selected = EditorShowBannersCheck.IsChecked == true;
        UpdateGeneralPreference(
            "settings.editor-show-banners",
            "Editor show banners",
            previous,
            selected,
            value => _settingsService.Settings.EditorShowBanners = value,
            value => EditorShowBannersCheck.IsChecked = value);
    }

    private void EditorShowWelcomeBannerCheck_Changed(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded || _suppressGeneralPreferenceChange) return;
        var previous = _settingsService.Settings.EditorShowWelcomeBanner;
        var selected = EditorShowWelcomeBannerCheck.IsChecked == true;
        UpdateGeneralPreference(
            "settings.editor-show-welcome-banner",
            "Editor show welcome banner",
            previous,
            selected,
            value => _settingsService.Settings.EditorShowWelcomeBanner = value,
            value => EditorShowWelcomeBannerCheck.IsChecked = value,
            applyRuntime: value => CyberSnap.UI.Editor.EditorForm.ActiveInstance?.SetShowWelcomeBanner(value));
    }

    private void EditorShowHintsCheck_Changed(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded || _suppressGeneralPreferenceChange) return;
        var previous = _settingsService.Settings.EditorShowHints;
        var selected = EditorShowHintsCheck.IsChecked == true;
        UpdateGeneralPreference(
            "settings.editor-show-hints",
            "Editor show hints",
            previous,
            selected,
            value => _settingsService.Settings.EditorShowHints = value,
            value => EditorShowHintsCheck.IsChecked = value);
    }

    private void EditorShowCoordinatesCheck_Changed(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded || _suppressGeneralPreferenceChange) return;
        var previous = _settingsService.Settings.EditorShowCoordinates;
        var selected = EditorShowCoordinatesCheck.IsChecked == true;
        UpdateGeneralPreference(
            "settings.editor-show-coordinates",
            "Editor show coordinates",
            previous,
            selected,
            value => _settingsService.Settings.EditorShowCoordinates = value,
            value => EditorShowCoordinatesCheck.IsChecked = value,
            applyRuntime: value => CyberSnap.UI.Editor.EditorForm.ActiveInstance?.SetShowCoordinates(value));
    }

    private void EditorShowTooltipsCheck_Changed(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded || _suppressGeneralPreferenceChange) return;
        var previous = _settingsService.Settings.EditorShowTooltips;
        var selected = EditorShowTooltipsCheck.IsChecked == true;
        UpdateGeneralPreference(
            "settings.editor-show-tooltips",
            "Editor show tooltips",
            previous,
            selected,
            value => _settingsService.Settings.EditorShowTooltips = value,
            value => EditorShowTooltipsCheck.IsChecked = value,
            applyRuntime: value => CyberSnap.UI.Editor.EditorForm.ActiveInstance?.SetShowTooltips(value));
    }

    private void EditorShowRulersCheck_Changed(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded || _suppressGeneralPreferenceChange) return;
        var previous = _settingsService.Settings.EditorShowRulers;
        var selected = EditorShowRulersCheck.IsChecked == true;
        UpdateGeneralPreference(
            "settings.editor-show-rulers",
            "Editor show rulers",
            previous,
            selected,
            value => _settingsService.Settings.EditorShowRulers = value,
            value => EditorShowRulersCheck.IsChecked = value,
            applyRuntime: value => CyberSnap.UI.Editor.EditorForm.ActiveInstance?.ToggleRulers(value));
    }

    private void EditorAutoCropCheck_Changed(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded || _suppressGeneralPreferenceChange) return;
        var previous = _settingsService.Settings.EditorAutoCropControls;
        var selected = EditorAutoCropCheck.IsChecked == true;
        UpdateGeneralPreference(
            "settings.editor-auto-crop",
            "Editor auto-crop controls",
            previous,
            selected,
            value => _settingsService.Settings.EditorAutoCropControls = value,
            value => EditorAutoCropCheck.IsChecked = value);
    }

    private void EditorShowResizeHandlesCheck_Changed(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded || _suppressGeneralPreferenceChange) return;
        var previous = _settingsService.Settings.EditorShowResizeHandles;
        var selected = EditorShowResizeHandlesCheck.IsChecked == true;
        UpdateGeneralPreference(
            "settings.editor-resize-handles",
            "Editor resize handles",
            previous,
            selected,
            value => _settingsService.Settings.EditorShowResizeHandles = value,
            value => EditorShowResizeHandlesCheck.IsChecked = value);
    }

    private void EditorResizeScaleContentCheck_Changed(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded || _suppressGeneralPreferenceChange) return;
        var previous = _settingsService.Settings.EditorResizeHandlesScaleContent;
        var selected = EditorResizeScaleContentCheck.IsChecked == true;
        UpdateGeneralPreference(
            "settings.editor-resize-scale",
            "Editor resize scales content",
            previous,
            selected,
            value => _settingsService.Settings.EditorResizeHandlesScaleContent = value,
            value => EditorResizeScaleContentCheck.IsChecked = value);
    }

    private void EditorPanModeLockCheck_Changed(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded || _suppressGeneralPreferenceChange) return;
        var previous = _settingsService.Settings.EditorPanModeLockObjects;
        var selected = EditorPanModeLockCheck.IsChecked == true;
        UpdateGeneralPreference(
            "settings.editor-pan-lock-objects",
            "Editor pan lock objects",
            previous,
            selected,
            value => _settingsService.Settings.EditorPanModeLockObjects = value,
            value => EditorPanModeLockCheck.IsChecked = value);
    }

    private void EditorUndoLimitCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded || _suppressGeneralPreferenceChange) return;
        if (EditorUndoLimitCombo.SelectedItem is not ComboBoxItem item) return;
        if (item.Tag is not string tagStr || !int.TryParse(tagStr, out int limit)) return;
        var previous = _settingsService.Settings.EditorUndoLimit;
        UpdateGeneralPreference(
            "settings.editor-undo-limit",
            "Editor undo limit",
            previous,
            limit,
            value => _settingsService.Settings.EditorUndoLimit = value,
            value =>
            {
                for (int i = 0; i < EditorUndoLimitCombo.Items.Count; i++)
                {
                    if (EditorUndoLimitCombo.Items[i] is ComboBoxItem cbi && cbi.Tag is string t && int.TryParse(t, out int v) && v == value)
                    {
                        EditorUndoLimitCombo.SelectedIndex = i;
                        return;
                    }
                }
            });
    }

    private void EditorExportFormatCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded || _suppressGeneralPreferenceChange) return;
        var previous = _settingsService.Settings.EditorExportFormat;
        var selected = EditorExportFormatCombo.SelectedIndex;
        if (selected < 0) return;
        UpdateGeneralPreference(
            "settings.editor-export-format",
            "Editor export format",
            previous,
            selected,
            value => _settingsService.Settings.EditorExportFormat = value,
            value => EditorExportFormatCombo.SelectedIndex = value);
    }

    private void ResetSuppressedDialogsButton_Click(object sender, RoutedEventArgs e)
    {
        _settingsService.Settings.EditorSuppressResizeConfirm = false;
        _settingsService.Settings.EditorSuppressPasteConfirm = false;
        _settingsService.Settings.EditorSuppressTransformFlattenConfirm = false;
        _settingsService.Settings.UploadSuppressThirdPartyConfirm = false;
        _settingsService.Settings.PreviewSuppressCloseAllConfirm = false;
        _settingsService.Settings.RecordingSuppressSettingsExitConfirm = false;
        try { _settingsService.Save(); }
        catch (Exception ex) { AppDiagnostics.LogError("settings.reset-suppressed-dialogs", ex); }
        var original = ResetSuppressedDialogsButton.Content?.ToString() ?? "Reset";
        ResetSuppressedDialogsButton.Content = Services.LocalizationService.Translate("Suppressed dialogs restored");
        var timer = new System.Windows.Threading.DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(2)
        };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            ResetSuppressedDialogsButton.Content = original;
        };
        timer.Start();
    }

    private void SelectUndoLimit(int limit)
    {
        for (int i = 0; i < EditorUndoLimitCombo.Items.Count; i++)
        {
            if (EditorUndoLimitCombo.Items[i] is ComboBoxItem item &&
                item.Tag is string tag && int.TryParse(tag, out int val) && val == limit)
            {
                EditorUndoLimitCombo.SelectedIndex = i;
                return;
            }
        }
        EditorUndoLimitCombo.SelectedIndex = 4; // default to 100
    }
}
