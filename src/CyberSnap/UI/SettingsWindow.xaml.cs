using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using CaptureMode = CyberSnap.Models.CaptureMode;
using CyberSnap.Helpers;
using CyberSnap.Models;
using CyberSnap.Services;
using CyberSnap.UI.Controls;
using System.Windows.Interop;
using System.Runtime.InteropServices;

namespace CyberSnap.UI;

public partial class SettingsWindow : Window
{
    private const int LocalEngineProjectOpenCooldownMs = 900;
    private static readonly (string Token, string Label)[] FileNameTokens =
    [
        ("{year}", "Year"),
        ("{month}", "Month"),
        ("{day}", "Day"),
        ("{hour}", "Hour"),
        ("{min}", "Minute"),
        ("{sec}", "Second"),
        ("{date}", "Date"),
        ("{time}", "Time"),
        ("{datetime}", "Date time"),
        ("{w}", "Width"),
        ("{h}", "Height"),
        ("{aspect}", "Aspect"),
        ("{rand}", "Random"),
    ];
    private static readonly SemaphoreSlim ThumbDecodeGate = new(4);
    private readonly SettingsService _settingsService;
    private readonly HistoryService _historyService;
    private readonly ImageSearchIndexService _imageSearchIndexService;

    private bool _suppressCaptureSavePreferenceChange;
    private bool _suppressToastPreferenceChange;
    private bool _suppressGeneralPreferenceChange;
    private bool _suppressRecordingPreferenceChange;
    private bool _suppressOcrPreferenceChange;
    private bool _suppressHistoryPreferenceChange;
    private bool _suppressAutoCopyPreferenceChange;
    private bool ImageIndexResetInProgress { get; set; }
    private bool _suppressStartWithWindowsChange;
    private bool _suppressShowSuiteChange;
    private WindowState _lastNonMinimizedState = WindowState.Normal;
    // Mixed-DPI open: capture the trigger monitor before Show(), then center with
    // SetWindowPos in physical pixels (same path as CapturePreviewDialog). DIP Left/Top
    // after a DPI change pulls the window into a corner on non-primary 150% monitors.
    private readonly System.Drawing.Point _openMonitorPoint;
    private bool _didCenterOnOpen;
    private bool _openMaximized;
    private double _lastAppliedUiScale = UiScale.Current;

    public event Action? HotkeyChanged;
    public event Action? LocalizationChanged;

    public SettingsWindow(SettingsService settingsService, HistoryService historyService, ImageSearchIndexService imageSearchIndexService)
        : this(settingsService, historyService, imageSearchIndexService, System.Windows.Forms.Cursor.Position)
    {
    }

    internal SettingsWindow(SettingsService settingsService, HistoryService historyService,
        ImageSearchIndexService imageSearchIndexService, System.Drawing.Point openMonitorPoint)
    {
        _settingsService = settingsService;
        _historyService = historyService;
        _imageSearchIndexService = imageSearchIndexService;
        _openMonitorPoint = openMonitorPoint;
        // The tray quick-panel persists section visibility through static saves that
        // bypass this instance; reload here so a later Save() cannot clobber those
        // flags with stale values (same merge-with-latest pattern as App.Capture saves).
        _settingsService.Load();
        _backupService = (Application.Current as App)?.BackupService ?? new AutomaticBackupService(_settingsService);
        _ownsBackupService = Application.Current is not App;
        _settingsService.RefreshQuickPanelPreferences();
        InitializeComponent();
        HotkeysColumnsGrid.SizeChanged += (_, _) => UpdateHotkeysColumnsLayout();
        // The assign button owns its content in code (icon + explicit target): set it here
        // so it never keeps the English XAML default, even if a later sync path is skipped.
        RefreshAssignPrtScContent();
        // Hide until post-layout physical centering finishes — avoids the visible jump
        // when the HWND resizes after the first DPI-aware move to a 150% monitor.
        Opacity = 0;
        CyberSnapWindowChrome.Apply(this);
        Theme.Refresh();
        Theme.ApplyTo(Application.Current.Resources);
        ApplyThemeColors();
        LoadFileNameTokenButtons();
        LoadSettings();
        InitializeToolsSettings();
        InitializeAutomaticBackups();
        InitializeSearch();
        UpdateWindowTitle();
        Loaded += (_, _) => ApplyMicaBackdrop();
        ContentRendered += SettingsWindow_ContentRendered;
        StateChanged += (_, _) =>
        {
            SettingsTitleBar.RefreshIcons();
            if (WindowState != WindowState.Minimized)
            {
                _lastNonMinimizedState = WindowState;
            }
        };
        LocalizationChanged += () =>
        {
            AfterCaptureOutcomeEditor?.RefreshLocalization();
            AfterCaptureOutcomeEditor?.LoadFromSettings(_settingsService.Settings);
            if (AfterCaptureOutcomeEditor != null)
                AfterCapturePresetSelector?.Refresh(AfterCaptureOutcomeEditor.State);
            VideoOutcomeEditor?.RefreshLocalization();
            VideoOutcomeEditor?.LoadFromSettings(_settingsService.Settings);
            GifOutcomeEditor?.RefreshLocalization();
            GifOutcomeEditor?.LoadFromSettings(_settingsService.Settings);
        };
        if (AfterCaptureOutcomeEditor != null)
            AfterCaptureOutcomeEditor.OutcomeChanged += AfterCaptureOutcomeEditor_OutcomeChanged;
        if (AfterCapturePresetSelector != null)
        {
            AfterCapturePresetSelector.PresetSelected += OnAfterCapturePresetSelected;
            AfterCapturePresetSelector.Refresh(AfterCaptureOutcomeEditor?.State
                ?? Helpers.AfterCaptureOutcomePresets.GetState(Helpers.AfterCapturePreset.Intermediate));
        }
        if (VideoOutcomeEditor != null)
            VideoOutcomeEditor.OutcomeChanged += VideoOutcomeEditor_OutcomeChanged;
        if (GifOutcomeEditor != null)
            GifOutcomeEditor.OutcomeChanged += GifOutcomeEditor_OutcomeChanged;
        BackgroundRuntimeJobService.Changed += BackgroundRuntimeJobService_Changed;
        SettingsService.AutoCopyPreferencesChanged += OnAutoCopyPreferencesChanged;
        _settingsService.Changed += RefreshShowCursorCheck;
        _settingsService.Changed += SyncUpdateNotifications;
        SettingsService.WidgetPreferencesChanged += OnWidgetPreferencesChanged;
        SettingsService.SettingsWritten += OnSettingsWrittenForSavedPulse;
        LocalizationChanged += SettingsWindow_LocalizationChanged;
        RefreshSavedFooterLocalization();
        Activated += (_, _) =>
        {
            ApplyThemeColors();
            RefreshQuietHoursStatus();
        };
        Closed += (_, _) =>
        {
            _backupService.Changed -= AutomaticBackups_Changed;
            if (_ownsBackupService) _backupService.Dispose();
            BackgroundRuntimeJobService.Changed -= BackgroundRuntimeJobService_Changed;
            SettingsService.AutoCopyPreferencesChanged -= OnAutoCopyPreferencesChanged;
            _settingsService.Changed -= RefreshShowCursorCheck;
            _settingsService.Changed -= SyncUpdateNotifications;
            SettingsService.WidgetPreferencesChanged -= OnWidgetPreferencesChanged;
            SettingsService.SettingsWritten -= OnSettingsWrittenForSavedPulse;
            LocalizationChanged -= SettingsWindow_LocalizationChanged;
            SaveWindowBounds();
        };
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        LoadWindowBounds();
        var source = PresentationSource.FromVisual(this) as HwndSource;
        source?.AddHook(WndProc);
    }

    private void SettingsWindow_ContentRendered(object? sender, EventArgs e)
    {
        ContentRendered -= SettingsWindow_ContentRendered;
        // Defer until layout/DPI settle — SourceInitialized GetWindowRect is still short
        // at 150% with AllowsTransparency + UiScale LayoutTransform.
        Dispatcher.BeginInvoke(
            new Action(CenterOnOpenMonitor),
            System.Windows.Threading.DispatcherPriority.ContextIdle);
    }

    private void CenterOnOpenMonitor()
    {
        if (_didCenterOnOpen)
            return;
        _didCenterOnOpen = true;

        // Mixed-DPI (e.g. primary 125% / secondary 150%): only SetWindowPos in physical
        // pixels. Setting WPF Left/Top in DIPs afterward pulls the window into a corner
        // on the non-primary monitor. First move may change DPI and grow the HWND; the
        // second pass recenters with the final physical size.
        try
        {
            UpdateLayout();
            EnsureSettingsWindowSizeFitsWorkArea();
            PopupWindowHelper.CenterWindowOnPhysicalMonitor(this, _openMonitorPoint);
        }
        catch
        {
            // Retry below.
        }

        Dispatcher.BeginInvoke(new Action(() =>
        {
            try
            {
                UpdateLayout();
                EnsureSettingsWindowSizeFitsWorkArea();
                PopupWindowHelper.CenterWindowOnPhysicalMonitor(this, _openMonitorPoint);
            }
            catch
            {
                // Keep current position.
            }

            if (_openMaximized)
                WindowState = WindowState.Maximized;

            Opacity = 1;
            FocusSearchBox();
        }), System.Windows.Threading.DispatcherPriority.ContextIdle);
    }

    private void LoadWindowBounds()
    {
        var settings = _settingsService.Settings;
        // Cap against the trigger monitor's work area (not SystemParameters.WorkArea,
        // which is the primary and drifts on mixed-DPI setups).
        var wa = PopupWindowHelper.ScreenWorkingAreaToDips(
            System.Windows.Forms.Screen.FromPoint(_openMonitorPoint));
        // Width stays at 80% so a restored window still reads as non-maximized.
        // Height may use nearly the full work area: LayoutTransform (UiScale) grows the
        // sidebar without growing the frame, and a tight 80% cap on high-DPI secondaries
        // was clipping Uploads/Achievements with no way to reach them.
        const double screenMargin = 24d;
        double maxW = Math.Max(MinWidth, wa.Width * 0.80);
        double maxH = Math.Max(MinHeight, wa.Height - screenMargin);

        // Saved bounds are stored in scale-independent layout units (the same units
        // the UI uses before the UiScale LayoutTransform) so the window keeps the
        // same usable layout area when UiScale changes between sessions.
        double scale = Math.Max(1.0, UiScale.Current);
        const double defaultW = 960;
        const double defaultH = 840;
        bool hasSaved = settings.SettingsWindowLeft != -1;
        double restoredW = hasSaved ? settings.SettingsWindowWidth : defaultW;
        double restoredH = hasSaved ? settings.SettingsWindowHeight : defaultH;
        if (double.IsNaN(restoredW) || double.IsInfinity(restoredW) || restoredW <= 0)
            restoredW = defaultW;
        if (double.IsNaN(restoredH) || double.IsInfinity(restoredH) || restoredH <= 0)
            restoredH = defaultH;
        // Legacy saved heights from the old fixed-size era map to the current default.
        if (Math.Abs(restoredH - 780) < 0.5)
            restoredH = defaultH;

        Width = Math.Min(Math.Max(restoredW * scale, MinWidth), maxW);
        Height = Math.Min(Math.Max(restoredH * scale, MinHeight), maxH);

        // Defer Maximize until after physical centering so WM_GETMINMAXINFO uses the
        // correct monitor after the DPI-aware move.
        _openMaximized = settings.SettingsWindowState == (int)WindowState.Maximized;
    }

    private void SaveWindowBounds()
    {
        if (WindowState == WindowState.Minimized)
        {
            return;
        }

        var settings = _settingsService.Settings;
        double scale = Math.Max(1.0, UiScale.Current);
        if (WindowState == WindowState.Maximized)
        {
            var bounds = RestoreBounds;
            if (double.IsNaN(bounds.Left) || double.IsInfinity(bounds.Left) ||
                double.IsNaN(bounds.Top) || double.IsInfinity(bounds.Top) ||
                double.IsNaN(bounds.Width) || double.IsInfinity(bounds.Width) ||
                double.IsNaN(bounds.Height) || double.IsInfinity(bounds.Height))
            {
                return;
            }
            settings.SettingsWindowState = (int)WindowState.Maximized;
            settings.SettingsWindowLeft = bounds.Left;
            settings.SettingsWindowTop = bounds.Top;
            settings.SettingsWindowWidth = bounds.Width / scale;
            settings.SettingsWindowHeight = bounds.Height / scale;
        }
        else
        {
            if (double.IsNaN(Left) || double.IsInfinity(Left) ||
                double.IsNaN(Top) || double.IsInfinity(Top) ||
                double.IsNaN(Width) || double.IsInfinity(Width) ||
                double.IsNaN(Height) || double.IsInfinity(Height))
            {
                return;
            }
            settings.SettingsWindowState = (int)WindowState.Normal;
            settings.SettingsWindowLeft = Left;
            settings.SettingsWindowTop = Top;
            settings.SettingsWindowWidth = Width / scale;
            settings.SettingsWindowHeight = Height / scale;
        }

        try
        {
            _settingsService.Save();
        }
        catch (Exception ex)
        {
            AppDiagnostics.LogError("settings.save-window-bounds", ex);
        }
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == 0x0024) // WM_GETMINMAXINFO
        {
            WmGetMinMaxInfo(hwnd, lParam);
            handled = true;
        }
        else if (msg == 0x0112) // WM_SYSCOMMAND
        {
            int command = wParam.ToInt32() & 0xFFF0;
            if (command == 0xF120) // SC_RESTORE
            {
                if (WindowState == WindowState.Minimized)
                {
                    Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background, new Action(() =>
                    {
                        WindowState = _lastNonMinimizedState;
                        Activate();
                    }));
                    handled = true;
                }
            }
        }
        else if (msg == 0x0006) // WM_ACTIVATE
        {
            int activateState = wParam.ToInt32() & 0xFFFF;
            if (activateState != 0 && WindowState == WindowState.Minimized)
            {
                Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background, new Action(() =>
                {
                    WindowState = _lastNonMinimizedState;
                    Activate();
                }));
                handled = true;
            }
        }
        return IntPtr.Zero;
    }

    private void WmGetMinMaxInfo(IntPtr hwnd, IntPtr lParam)
    {
        var mmi = Marshal.PtrToStructure<Native.User32.MINMAXINFO>(lParam);
        var monitor = Native.User32.MonitorFromWindow(hwnd, Native.User32.MONITOR_DEFAULTTONEAREST);
        if (monitor != IntPtr.Zero)
        {
            var monitorInfo = new Native.User32.MONITORINFO { cbSize = Marshal.SizeOf<Native.User32.MONITORINFO>() };
            Native.User32.GetMonitorInfo(monitor, ref monitorInfo);
            var rcWork = monitorInfo.rcWork;
            var rcMonitor = monitorInfo.rcMonitor;
            mmi.ptMaxPosition.X = Math.Abs(rcWork.Left - rcMonitor.Left);
            mmi.ptMaxPosition.Y = Math.Abs(rcWork.Top - rcMonitor.Top);
            mmi.ptMaxSize.X = Math.Abs(rcWork.Right - rcWork.Left);
            mmi.ptMaxSize.Y = Math.Abs(rcWork.Bottom - rcWork.Top);
        }

        // Enforce the window's minimum size while the user drags a resize border. This window uses
        // WindowStyle=None + AllowsTransparency and marks WM_GETMINMAXINFO as handled, which bypasses
        // WPF's own MinWidth/MinHeight enforcement, so we populate ptMinTrackSize (physical pixels) here.
        var dpi = System.Windows.Media.VisualTreeHelper.GetDpi(this);
        mmi.ptMinTrackSize.X = (int)Math.Ceiling(MinWidth * dpi.DpiScaleX);
        mmi.ptMinTrackSize.Y = (int)Math.Ceiling(MinHeight * dpi.DpiScaleY);

        Marshal.StructureToPtr(mmi, lParam, true);
    }

    /// <summary>Rescales a restored window when the UI scale changes at runtime.</summary>
    private void ApplyUiScaleWindowBounds()
    {
        var scale = Math.Max(1.0, UiScale.Current);
        if (Math.Abs(scale - _lastAppliedUiScale) < 0.001)
            return;
        var previousScale = Math.Max(0.01, _lastAppliedUiScale);
        _lastAppliedUiScale = scale;

        if (!IsLoaded || WindowState != WindowState.Normal)
            return;

        var handle = new WindowInteropHelper(this).Handle;
        var screen = handle != IntPtr.Zero
            ? System.Windows.Forms.Screen.FromHandle(handle)
            : System.Windows.Forms.Screen.FromPoint(_openMonitorPoint);
        var wa = PopupWindowHelper.ScreenWorkingAreaToDips(screen);
        const double screenMargin = 24d;
        var maxW = Math.Max(MinWidth, wa.Width - screenMargin);
        var maxH = Math.Max(MinHeight, wa.Height - screenMargin);
        var ratio = scale / previousScale;

        if (!double.IsNaN(Width) && !double.IsInfinity(Width) && Width > 0)
            Width = Math.Clamp(Width * ratio, MinWidth, maxW);
        if (!double.IsNaN(Height) && !double.IsInfinity(Height) && Height > 0)
            Height = Math.Clamp(Height * ratio, MinHeight, maxH);
        if (!double.IsNaN(Left) && !double.IsInfinity(Left) &&
            !double.IsNaN(Top) && !double.IsInfinity(Top))
        {
            Left = Math.Clamp(Left, wa.Left, Math.Max(wa.Left, wa.Right - Width));
            Top = Math.Clamp(Top, wa.Top, Math.Max(wa.Top, wa.Bottom - Height));
        }
    }

    /// <summary>
    /// Caps Width/Height to the open monitor's work area. Intentionally does NOT set
    /// WPF Left/Top — on mixed-DPI those DIP writes pull the window into a corner.
    /// Position is handled exclusively by <see cref="CenterOnOpenMonitor"/>.
    /// </summary>
    private void EnsureSettingsWindowSizeFitsWorkArea()
    {
        var wa = PopupWindowHelper.ScreenWorkingAreaToDips(
            System.Windows.Forms.Screen.FromPoint(_openMonitorPoint));

        const double screenMargin = 12d;
        var maxWidth = Math.Max(MinWidth, wa.Width - screenMargin * 2);
        // Match LoadWindowBounds: allow nearly full height so scaled nav can fit.
        var maxHeight = Math.Max(MinHeight, wa.Height - screenMargin * 2);
        MinWidth = Math.Min(MinWidth, maxWidth);
        MinHeight = Math.Min(MinHeight, maxHeight);
        if (Width > maxWidth)
            Width = maxWidth;
        if (Height > maxHeight)
            Height = maxHeight;
    }

    private void BackgroundRuntimeJobService_Changed(string key)
    {
    }



    private void TitleBar_CloseRequested(object? sender, EventArgs e) => Close();

    private void ApplyMicaBackdrop()
    {
        try
        {
            var hwnd = new System.Windows.Interop.WindowInteropHelper(this).Handle;
            Native.Dwm.DisableBackdrop(hwnd);
        }
        catch (Exception ex)
        {
            AppDiagnostics.LogWarning("settings.apply-backdrop", ex.Message, ex);
        }
        ApplyThemeColors();
    }

    private void AfterCaptureOutcomeEditor_OutcomeChanged()
    {
        if (!IsLoaded || _suppressGeneralPreferenceChange || _suppressAutoCopyPreferenceChange) return;
        if (AfterCaptureOutcomeEditor is null) return;

        var previous = AfterCaptureOutcomeModel.FromSettings(_settingsService.Settings);
        var selected = AfterCaptureOutcomeEditor.State;
        AfterCapturePresetSelector?.Refresh(selected);

        UpdateGeneralPreference(
            "settings.after-capture-outcome",
            "After capture",
            previous,
            selected,
            value =>
            {
                AfterCaptureOutcomeModel.ApplyToSettings(value, _settingsService.Settings);
            },
            value =>
            {
                AfterCaptureOutcomeEditor.LoadFromSettings(_settingsService.Settings);
                // If rollback, restore settings snapshot already in _settingsService from setValue(previous).
                SyncSavingSettingsAvailability();
                RefreshRecordingOutcomeEditors();
                RefreshCapturePreviewTimeoutVisibility();
                RefreshEditorPreviewState();
            },
            value =>
            {
                SyncSavingSettingsAvailability();
                RefreshRecordingOutcomeEditors();
                RefreshCapturePreviewTimeoutVisibility();
                SettingsService.PublishAutoCopyPreferences(_settingsService.Settings);
                RefreshEditorPreviewState();
            });
    }

    /// <summary>Preset card picked: push its canonical state through the editor so the
    /// normal chip persistence path (OutcomeChanged) applies it.</summary>
    private void OnAfterCapturePresetSelected(Helpers.AfterCapturePreset preset)
    {
        if (!IsLoaded || AfterCaptureOutcomeEditor is null) return;
        AfterCaptureOutcomeEditor.SetState(
            Helpers.AfterCaptureOutcomePresets.GetState(preset),
            raiseChanged: true);
    }

    private void VideoOutcomeEditor_OutcomeChanged() =>
        PersistRecordingOutcomeEditor(VideoOutcomeEditor, "settings.video-outcome", "After video");

    private void GifOutcomeEditor_OutcomeChanged() =>
        PersistRecordingOutcomeEditor(GifOutcomeEditor, "settings.gif-outcome", "After GIF");

    private void PersistRecordingOutcomeEditor(
        RecordingOutcomeEditor? editor,
        string diagnosticKey,
        string label)
    {
        if (!IsLoaded || _suppressRecordingPreferenceChange || editor is null) return;

        var previous = RecordingOutcomeModel.FromSettings(_settingsService.Settings, editor.Kind);
        var selected = editor.State;

        UpdateRecordingPreference(
            diagnosticKey,
            label,
            previous,
            selected,
            value => RecordingOutcomeModel.ApplyToSettings(value, _settingsService.Settings, editor.Kind),
            _ => editor.LoadFromSettings(_settingsService.Settings),
            _ =>
            {
                SyncSavingSettingsAvailability();
                AfterCaptureOutcomeEditor?.LoadFromSettings(_settingsService.Settings);
                SettingsService.PublishAutoCopyPreferences(_settingsService.Settings);
                RefreshEditorPreviewState();
            });
    }

    private void RefreshRecordingOutcomeEditors()
    {
        _suppressRecordingPreferenceChange = true;
        try
        {
            VideoOutcomeEditor?.LoadFromSettings(_settingsService.Settings);
            GifOutcomeEditor?.LoadFromSettings(_settingsService.Settings);
        }
        finally
        {
            _suppressRecordingPreferenceChange = false;
        }
    }

    /// <summary>
    /// Dims General Saving when no media type is set to persist to disk.
    /// </summary>
    private void SyncSavingSettingsAvailability()
    {
        if (SavingSettingsContent is null || SavingDisabledHint is null)
            return;

        var s = _settingsService.Settings;
        var anySave = s.SaveToFile || s.SaveVideoToFile || s.SaveGifToFile;
        SavingSettingsContent.Opacity = anySave ? 1.0 : 0.48;
        SavingDisabledHint.Visibility = anySave ? Visibility.Collapsed : Visibility.Visible;
    }

    private void SyncSavingSettingsFromSaveToFile() => SyncSavingSettingsAvailability();

    private void RefreshAfterCaptureOutcomeEditor()
    {
        if (AfterCaptureOutcomeEditor is null) return;
        AfterCaptureOutcomeEditor.LoadFromSettings(_settingsService.Settings);
        AfterCapturePresetSelector?.Refresh(AfterCaptureOutcomeEditor.State);
        SyncSavingSettingsAvailability();
    }

    private static AfterCaptureAction NormalizeAfterCaptureAction(AfterCaptureAction action) =>
        AfterCapturePreferences.NormalizeAction(action);

    private void DefaultCaptureModeCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded || _suppressCaptureSavePreferenceChange) return;

        var selectedIndex = DefaultCaptureModeCombo.SelectedIndex;
        var isCenter = selectedIndex == 1;
        var wasVisible = CenterAspectRatioRow.Visibility == Visibility.Visible;
        CenterAspectRatioRow.Visibility = isCenter ? Visibility.Visible : Visibility.Collapsed;
        CenterAspectRatioSeparator.Visibility = isCenter ? Visibility.Visible : Visibility.Collapsed;

        // Flash the row when it appears so new users notice the change
        if (isCenter && !wasVisible)
            AnimateHighlight(CenterAspectRatioRow);

        var previous = _settingsService.Settings.DefaultCaptureMode;
        var selected = selectedIndex switch
        {
            1 => CaptureMode.Center,
            2 => CaptureMode.Freeform,
            _ => CaptureMode.Rectangle
        };

        UpdateCaptureSavePreference(
            "settings.default-capture-mode",
            "Default capture method",
            previous,
            selected,
            value => _settingsService.Settings.DefaultCaptureMode = value,
            value => DefaultCaptureModeCombo.SelectedIndex = value switch
            {
                CaptureMode.Center => 1,
                CaptureMode.Freeform => 2,
                _ => 0
            },
            notifyHotkeyChanged: true);
    }

    private void CenterAspectRatioCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded || _suppressCaptureSavePreferenceChange) return;

        var previous = _settingsService.Settings.CenterSelectionAspectRatio;
        var selectedIndex = Math.Clamp(CenterAspectRatioCombo.SelectedIndex, 0, 5);
        var selected = (CenterSelectionAspectRatio)selectedIndex;

        UpdateCaptureSavePreference(
            "settings.center-aspect-ratio",
            "Center aspect ratio",
            previous,
            selected,
            value => _settingsService.Settings.CenterSelectionAspectRatio = value,
            value => CenterAspectRatioCombo.SelectedIndex = (int)value,
            () => CenterAspectRatioCombo.SelectedIndex = selectedIndex);
    }

    private void AskFileNameCheck_Changed(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded || _suppressCaptureSavePreferenceChange) return;

        var previous = _settingsService.Settings.AskForFileNameOnSave;
        var selected = AskFileNameCheck.IsChecked == true;
        UpdateCaptureSavePreference(
            "settings.ask-file-name",
            "Ask for file name",
            previous,
            selected,
            value => _settingsService.Settings.AskForFileNameOnSave = value,
            value => AskFileNameCheck.IsChecked = value);
    }

    private void LoadFileNameTemplate(string currentTemplate)
    {
        _suppressCaptureSavePreferenceChange = true;
        try
        {
            FileNameTemplateBox.Text = currentTemplate;
            UpdateFileNameTemplatePreview(currentTemplate);
            FileNameTemplateResetBtn.ToolTip = LocalizationService.Translate("Reset to default pattern");
            PopulateFileNamePresetCombo(currentTemplate);
        }
        finally
        {
            _suppressCaptureSavePreferenceChange = false;
        }
    }

    private void PopulateFileNamePresetCombo(string currentTemplate)
    {
        if (FileNamePresetCombo is null)
            return;

        var lang = _settingsService.Settings.InterfaceLanguage;
        FileNamePresetCombo.Items.Clear();

        var matchedIndex = -1;
        for (var i = 0; i < Helpers.FileNameTemplate.NamedPresets.Length; i++)
        {
            var (labelKey, template) = Helpers.FileNameTemplate.NamedPresets[i];
            FileNamePresetCombo.Items.Add(new ComboBoxItem
            {
                Content = LocalizationService.Translate(lang, labelKey),
                Tag = template,
                ToolTip = Helpers.FileNameTemplate.FormatExample(template) + ".png"
            });
            if (string.Equals(template, currentTemplate, StringComparison.Ordinal))
                matchedIndex = i;
        }

        FileNamePresetCombo.Items.Add(new ComboBoxItem
        {
            Content = LocalizationService.Translate(lang, "Custom"),
            Tag = "",
            ToolTip = LocalizationService.Translate(lang, "Edit the pattern with tokens below.")
        });

        FileNamePresetCombo.SelectedIndex = matchedIndex >= 0
            ? matchedIndex
            : FileNamePresetCombo.Items.Count - 1;
    }

    private void FileNamePresetCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded || _suppressCaptureSavePreferenceChange) return;
        if (FileNamePresetCombo.SelectedItem is not ComboBoxItem { Tag: string template })
            return;

        // "Custom" keeps the current editor text; open customize so the user can edit.
        if (string.IsNullOrEmpty(template))
        {
            if (FileNameCustomizeToggle.IsChecked != true)
                FileNameCustomizeToggle.IsChecked = true;
            return;
        }

        if (!string.Equals(FileNameTemplateBox.Text, template, StringComparison.Ordinal))
            FileNameTemplateBox.Text = template;
    }

    private void FileNameCustomizeToggle_Changed(object sender, RoutedEventArgs e)
    {
        if (FileNameCustomizePanel is null || FileNameCustomizeToggle is null)
            return;

        var expanded = FileNameCustomizeToggle.IsChecked == true;
        FileNameCustomizePanel.Visibility = expanded ? Visibility.Visible : Visibility.Collapsed;
        if (expanded)
            FileNameTemplateBox.Focus();
    }

    private void SyncFileNamePresetSelectionFromTemplate(string template)
    {
        if (FileNamePresetCombo is null)
            return;

        var matchedIndex = -1;
        for (var i = 0; i < FileNamePresetCombo.Items.Count; i++)
        {
            if (FileNamePresetCombo.Items[i] is ComboBoxItem { Tag: string tag }
                && !string.IsNullOrEmpty(tag)
                && string.Equals(tag, template, StringComparison.Ordinal))
            {
                matchedIndex = i;
                break;
            }
        }

        var targetIndex = matchedIndex >= 0
            ? matchedIndex
            : FileNamePresetCombo.Items.Count - 1;

        if (FileNamePresetCombo.SelectedIndex == targetIndex)
            return;

        var previousSuppress = _suppressCaptureSavePreferenceChange;
        _suppressCaptureSavePreferenceChange = true;
        try
        {
            FileNamePresetCombo.SelectedIndex = targetIndex;
        }
        finally
        {
            _suppressCaptureSavePreferenceChange = previousSuppress;
        }
    }

    private void SetSaveDirectoryPath(string path)
    {
        var value = string.IsNullOrWhiteSpace(path) ? "" : path;
        SaveDirBox.Text = value;
        UpdateSaveDirectoryHelpText(value);
    }

    private void UpdateSaveDirectoryHelpText(string? path)
    {
        if (SaveDirBox is null)
            return;
        var value = string.IsNullOrWhiteSpace(path) ? "" : path;
        AutomationProperties.SetHelpText(
            SaveDirBox,
            string.IsNullOrWhiteSpace(value)
                ? LocalizationService.Translate("No save folder selected.")
                : string.Format(LocalizationService.Translate("Current save folder: {0}"), value));
    }

    private void FileNameTemplateBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (!IsLoaded || _suppressCaptureSavePreferenceChange) return;

        var previous = _settingsService.Settings.FileNameTemplate;
        var template = FileNameTemplateBox.Text;
        UpdateCaptureSavePreference(
            "settings.file-name-template",
            "File name pattern",
            previous,
            template,
            value => _settingsService.Settings.FileNameTemplate = value,
            value =>
            {
                FileNameTemplateBox.Text = value;
                UpdateFileNameTemplatePreview(value);
                SyncFileNamePresetSelectionFromTemplate(value);
            },
            () =>
            {
                UpdateFileNameTemplatePreview(template);
                SyncFileNamePresetSelectionFromTemplate(template);
            });
    }

    private void UpdateCaptureSavePreference<T>(
        string diagnosticKey,
        string label,
        T previous,
        T current,
        Action<T> setValue,
        Action<T> restoreUi,
        Action? applyCurrentUi = null,
        bool notifyHotkeyChanged = false,
        Action? afterSave = null)
    {
        try
        {
            setValue(current);
            if (applyCurrentUi != null)
            {
                _suppressCaptureSavePreferenceChange = true;
                try
                {
                    applyCurrentUi();
                }
                finally
                {
                    _suppressCaptureSavePreferenceChange = false;
                }
            }

            _settingsService.Save();
            SetCaptureSavePreferenceStatus(string.Empty);
            if (notifyHotkeyChanged)
                HotkeyChanged?.Invoke();
            afterSave?.Invoke();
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

            _suppressCaptureSavePreferenceChange = true;
            try
            {
                restoreUi(previous);
            }
            finally
            {
                _suppressCaptureSavePreferenceChange = false;
            }

            ShowCaptureSavePreferenceFailed(label, ex);
        }
    }

    private void ShowCaptureSavePreferenceFailed(string label, Exception ex)
    {
        SetCaptureSavePreferenceStatus(string.Format(
            LocalizationService.Translate("{0} change was not saved. Previous setting restored."),
            LocalizationService.Translate(label)));
        ToastWindow.ShowError(
            string.Format(LocalizationService.Translate("{0} failed"), LocalizationService.Translate(label)),
            $"{LocalizationService.Translate("The previous setting was restored. Check Config and try again.")}\n{ex.Message}");
    }

    private void SetCaptureSavePreferenceStatus(string message)
    {
        SetToolsPreferenceStatus(message);
        if (CaptureSavePreferenceStatusText is null)
            return;

        CaptureSavePreferenceStatusText.Text = message;
        CaptureSavePreferenceStatusText.Visibility = string.IsNullOrWhiteSpace(message)
            ? Visibility.Collapsed
            : Visibility.Visible;
    }

    private void UpdateFileNameTemplatePreview(string template)
    {
        if (FileNameTemplatePreviewText is null)
            return;

        var previewLabel = LocalizationService.Translate("Preview");
        FileNameTemplatePreviewText.Text = $"{previewLabel}: {Helpers.FileNameTemplate.FormatExample(template)}.png";
    }

    private void LoadFileNameTokenButtons()
    {
        FileNameTokenPanel.Children.Clear();

        var lang = _settingsService.Settings.InterfaceLanguage;
        var tokenLabels = new Dictionary<string, string>
        {
            ["Year"] = LocalizationService.Translate(lang, "Year"),
            ["Month"] = LocalizationService.Translate(lang, "Month"),
            ["Day"] = LocalizationService.Translate(lang, "Day"),
            ["Hour"] = LocalizationService.Translate(lang, "Hour"),
            ["Minute"] = LocalizationService.Translate(lang, "Minute"),
            ["Second"] = LocalizationService.Translate(lang, "Second"),
            ["Date"] = LocalizationService.Translate(lang, "Date"),
            ["Time"] = LocalizationService.Translate(lang, "Time"),
            ["Date time"] = LocalizationService.Translate(lang, "Date time"),
            ["Width"] = LocalizationService.Translate(lang, "Width"),
            ["Height"] = LocalizationService.Translate(lang, "Height"),
            ["Aspect"] = LocalizationService.Translate(lang, "Aspect"),
            ["Random"] = LocalizationService.Translate(lang, "Random"),
        };

        foreach (var (token, label) in FileNameTokens)
        {
            var translatedLabel = tokenLabels.GetValueOrDefault(label, label);
            var button = new System.Windows.Controls.Button
            {
                Content = token,
                ToolTip = string.Format(LocalizationService.Translate(lang, "Insert {0} token"), translatedLabel),
                FontSize = 11,
                MinHeight = 28,
                Padding = new Thickness(9, 4, 9, 4),
                Margin = new Thickness(0, 0, 6, 6),
                Tag = token,
                Cursor = System.Windows.Input.Cursors.Hand
            };
            AutomationProperties.SetName(button, string.Format(LocalizationService.Translate(lang, "Insert {0} token"), translatedLabel));
            AutomationProperties.SetHelpText(button, token);
            button.Click += FileNameTokenButton_Click;
            FileNameTokenPanel.Children.Add(button);
        }
    }

    private void FileNameTokenButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not System.Windows.Controls.Button { Tag: string token })
            return;

        var box = FileNameTemplateBox;
        var text = box.Text ?? "";
        var start = Math.Clamp(box.SelectionStart, 0, text.Length);
        var length = Math.Clamp(box.SelectionLength, 0, text.Length - start);
        var insert = NeedsLeadingSeparator(text, start) ? "-" + token : token;

        box.Text = text.Remove(start, length).Insert(start, insert);
        box.Focus();
        box.SelectionStart = start + insert.Length;
        box.SelectionLength = 0;
    }

    private void FileNameTemplateBox_PreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (sender is not System.Windows.Controls.TextBox box || box.SelectionLength > 0)
            return;

        var text = box.Text ?? "";
        var caret = box.SelectionStart;
        var range = e.Key switch
        {
            Key.Back => FindTokenRangeBeforeCaret(text, caret),
            Key.Delete => FindTokenRangeAfterCaret(text, caret),
            _ => null
        };

        if (range is not { } tokenRange)
            return;

        box.Text = text.Remove(tokenRange.Start, tokenRange.Length);
        box.SelectionStart = tokenRange.Start;
        box.SelectionLength = 0;
        e.Handled = true;
    }

    private void FileNameTemplateResetBtn_Click(object sender, RoutedEventArgs e)
    {
        FileNameTemplateBox.Text = Helpers.FileNameTemplate.DefaultTemplate;
    }

    private static bool NeedsLeadingSeparator(string text, int insertionIndex)
        => insertionIndex > 0
            && !char.IsWhiteSpace(text[insertionIndex - 1])
            && text[insertionIndex - 1] is not '_' and not '-' and not '.' and not '(';

    private static RangeSpec? FindTokenRangeBeforeCaret(string text, int caret)
    {
        foreach (var (token, _) in FileNameTokens)
        {
            var start = caret - token.Length;
            if (start >= 0 && string.Equals(text.Substring(start, token.Length), token, StringComparison.OrdinalIgnoreCase))
                return new RangeSpec(start, token.Length);
        }

        return null;
    }

    private static RangeSpec? FindTokenRangeAfterCaret(string text, int caret)
    {
        foreach (var (token, _) in FileNameTokens)
        {
            if (caret + token.Length <= text.Length && string.Equals(text.Substring(caret, token.Length), token, StringComparison.OrdinalIgnoreCase))
                return new RangeSpec(caret, token.Length);
        }

        return null;
    }

    private sealed record RangeSpec(int Start, int Length);

    private void MonthlyFoldersCheck_Changed(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded || _suppressCaptureSavePreferenceChange) return;

        var previous = _settingsService.Settings.SaveInMonthlyFolders;
        var selected = MonthlyFoldersCheck.IsChecked == true;
        UpdateCaptureSavePreference(
            "settings.monthly-folders",
            "Monthly folders",
            previous,
            selected,
            value => _settingsService.Settings.SaveInMonthlyFolders = value,
            value => MonthlyFoldersCheck.IsChecked = value);
    }

    private void BrowseButton_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new System.Windows.Forms.FolderBrowserDialog
        {
            Description = "Choose save folder",
            SelectedPath = _settingsService.Settings.SaveDirectory,
            ShowNewFolderButton = true
        };
        if (dlg.ShowDialog() == System.Windows.Forms.DialogResult.OK)
        {
            var previous = _settingsService.Settings.SaveDirectory;
            var selectedPath = dlg.SelectedPath;
            UpdateCaptureSavePreference(
                "settings.save-directory",
                "Save folder",
                previous,
                selectedPath,
                value => _settingsService.Settings.SaveDirectory = value,
                SetSaveDirectoryPath,
                () => SetSaveDirectoryPath(selectedPath));
        }
    }

    private void StartWithWindowsCheck_Changed(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded || _suppressGeneralPreferenceChange || _suppressStartWithWindowsChange) return;
        bool on = StartWithWindowsCheck.IsChecked == true;
        bool previous = _settingsService.Settings.StartWithWindows;

        try
        {
            UninstallService.SetStartupEntry(on);
            if (UninstallService.IsStartupRegistered() != on)
                throw new InvalidOperationException("Windows startup registration did not match the requested state.");
            _settingsService.Settings.StartWithWindows = on;
            _settingsService.Save();
            SetStartupPreferenceStatus(string.Empty);
        }
        catch (Exception ex)
        {
            AppDiagnostics.LogError("settings.start-with-windows", ex);
            try
            {
                UninstallService.SetStartupEntry(previous);
            }
            catch (Exception rollbackEx)
            {
                AppDiagnostics.LogError("settings.start-with-windows-rollback", rollbackEx);
            }

            _settingsService.Settings.StartWithWindows = previous;
            try
            {
                _settingsService.Save();
            }
            catch (Exception rollbackEx)
            {
                AppDiagnostics.LogError("settings.start-with-windows-save-rollback", rollbackEx);
            }

            _suppressStartWithWindowsChange = true;
            try
            {
                StartWithWindowsCheck.IsChecked = previous;
                SaveHistoryCheck.IsChecked = _settingsService.Settings.SaveHistory;
            }
            finally
            {
                _suppressStartWithWindowsChange = false;
            }

            ShowStartupPreferenceFailed(ex);
        }
    }

    private void SyncUpdateNotifications()
    {
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.BeginInvoke(SyncUpdateNotifications);
            return;
        }

        UpdateNotificationsCheck.IsChecked = _settingsService.Settings.AutoCheckForUpdates;
    }

    private void UpdateNotificationsCheck_Click(object sender, RoutedEventArgs e)
    {
        var previous = _settingsService.Settings.AutoCheckForUpdates;
        try
        {
            _settingsService.Settings.AutoCheckForUpdates = UpdateNotificationsCheck.IsChecked == true;
            _settingsService.Save();
        }
        catch (Exception ex)
        {
            AppDiagnostics.LogError("settings.update-notifications", ex);
            _settingsService.Settings.AutoCheckForUpdates = previous;
            UpdateNotificationsCheck.IsChecked = previous;
        }
    }

    private void ShowSuiteRecommendationsCheck_Changed(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded || _suppressShowSuiteChange) return;
        var previous = _settingsService.Settings.ShowSuiteRecommendations;
        var selected = ShowSuiteRecommendationsCheck.IsChecked == true;
        try
        {
            _settingsService.Settings.ShowSuiteRecommendations = selected;
            _settingsService.Save();
            foreach (Window window in Application.Current.Windows)
            {
                if (window is AboutWindow about)
                    about.ApplySuiteVisibility();
            }
        }
        catch (Exception ex)
        {
            AppDiagnostics.LogError("settings.suite-recommendations", ex);
            _settingsService.Settings.ShowSuiteRecommendations = previous;
            _suppressShowSuiteChange = true;
            try { ShowSuiteRecommendationsCheck.IsChecked = previous; }
            finally { _suppressShowSuiteChange = false; }
            try { _settingsService.Save(); } catch { }
        }
    }

    private void ShowStartupPreferenceFailed(Exception ex)
    {
        SetStartupPreferenceStatus(LocalizationService.Translate("Startup setting change was not saved. Previous setting restored."));
        ToastWindow.ShowError(
                LocalizationService.Translate("Startup setting failed"),
                LocalizationService.Translate("The previous startup setting was restored. Check Config -> About and try again.") + $"\n{ex.Message}");
    }

    private void RulerCaptureAllScreensCheck_Changed(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded || _suppressToolsPreferenceChange || _suppressGeneralPreferenceChange) return;
        UpdateToolsPreference("Capture all screens", _settingsService.Settings.RulerCaptureAllScreens,
            RulerCaptureAllScreensCheck.IsChecked == true,
            value => _settingsService.Settings.RulerCaptureAllScreens = value,
            value => RulerCaptureAllScreensCheck.IsChecked = value);
    }

    private void RulerContextMenuEnabledCheck_Changed(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded || _suppressToolsPreferenceChange || _suppressGeneralPreferenceChange) return;
        UpdateToolsPreference("Enable context menu", _settingsService.Settings.RulerContextMenuEnabled,
            RulerContextMenuEnabledCheck.IsChecked == true,
            value => _settingsService.Settings.RulerContextMenuEnabled = value,
            value => RulerContextMenuEnabledCheck.IsChecked = value);
    }

    private void SetStartupPreferenceStatus(string message)
    {
        StartupPreferenceStatusText.Text = message;
        StartupPreferenceStatusText.Visibility = string.IsNullOrWhiteSpace(message)
            ? Visibility.Collapsed
            : Visibility.Visible;
    }

    private void CaptureFormatCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded || _suppressCaptureSavePreferenceChange) return;

        var previous = _settingsService.Settings.CaptureImageFormat;
        var selected = (CaptureImageFormat)CaptureFormatCombo.SelectedIndex;
        UpdateCaptureSavePreference(
            "settings.capture-format",
            "Capture format",
            previous,
            selected,
            value => _settingsService.Settings.CaptureImageFormat = value,
            value =>
            {
                CaptureFormatCombo.SelectedIndex = (int)value;
                UpdateCaptureFormatControls();
            },
            () =>
            {
                UpdateCaptureFormatControls();
            });
    }

    private void JpegQualityCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded || _suppressCaptureSavePreferenceChange) return;
        var selected = JpegQualityCombo.SelectedItem as ComboBoxItem;
        var tag = selected?.Tag?.ToString();
        var quality = int.TryParse(tag, out var value) ? value : 85;
        var previous = _settingsService.Settings.JpegQuality;
        var selectedIndex = JpegQualityCombo.SelectedIndex;
        UpdateCaptureSavePreference(
            "settings.jpeg-quality",
            "JPG quality",
            previous,
            quality,
            value => _settingsService.Settings.JpegQuality = value,
            value =>
            {
                JpegQualityCombo.SelectedIndex = value switch
                {
                    >= 95 => 0,
                    >= 90 => 1,
                    >= 85 => 2,
                    >= 75 => 3,
                    _ => 4
                };
            },
            () =>
            {
                JpegQualityCombo.SelectedIndex = selectedIndex;
            });
    }

    private void CaptureSizeCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded || _suppressCaptureSavePreferenceChange) return;
        var selected = CaptureSizeCombo.SelectedItem as ComboBoxItem;
        var tag = selected?.Tag?.ToString();
        var maxLongEdge = int.TryParse(tag, out var value) ? value : 0;
        var previous = _settingsService.Settings.CaptureMaxLongEdge;
        var selectedIndex = CaptureSizeCombo.SelectedIndex;
        UpdateCaptureSavePreference(
            "settings.capture-size",
            "Max image size",
            previous,
            maxLongEdge,
            value => _settingsService.Settings.CaptureMaxLongEdge = value,
            value => CaptureSizeCombo.SelectedIndex = value switch
            {
                2160 => 1,
                1440 => 2,
                1080 => 3,
                720 => 4,
                480 => 5,
                _ => 0
            },
            () => CaptureSizeCombo.SelectedIndex = selectedIndex);
    }
    private void SettingsAboutFooter_Click(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        ((App)Application.Current).ShowAbout();
    }

    private void SettingsAboutFooter_MouseEnter(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (SettingsFooterLogo != null)
            SettingsFooterLogo.Opacity = 1;
        if (SettingsFooterWordmark != null)
            SettingsFooterWordmark.Opacity = 1;
        if (SettingsFooterVersionText != null)
        {
            SettingsFooterVersionText.Opacity = 1;
            SettingsFooterVersionText.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "ThemeTextPrimaryBrush");
        }
        if (SettingsFooterCopyrightText != null)
        {
            SettingsFooterCopyrightText.Opacity = 1;
            SettingsFooterCopyrightText.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "ThemeTextPrimaryBrush");
        }
    }

    private void SettingsAboutFooter_MouseLeave(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (SettingsFooterLogo != null)
            SettingsFooterLogo.Opacity = 0.85;
        if (SettingsFooterWordmark != null)
            SettingsFooterWordmark.Opacity = 0.85;
        if (SettingsFooterVersionText != null)
        {
            SettingsFooterVersionText.Opacity = 1;
            SettingsFooterVersionText.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "ThemeTextSecondaryBrush");
        }
        if (SettingsFooterCopyrightText != null)
        {
            SettingsFooterCopyrightText.Opacity = 1;
            SettingsFooterCopyrightText.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "ThemeMutedBrush");
        }
    }

    public void RunSetupWizard()
    {
        var wizard = CreateSetupWizard();
        wizard.Owner = this;
        ModalBackdrop.ShowModal(wizard);

        // Reload all settings panels so any changes made in the wizard are reflected live
        LoadSettings();
        ((App)Application.Current).RegisterHotkeys(showReadyNotification: false);
    }

    /// <summary>
    /// Builds the wizard and forwards its language changes to the app-wide
    /// handler, which refreshes the windows open behind the modal.
    /// </summary>
    internal SetupWizard CreateSetupWizard()
    {
        var wizard = new SetupWizard(_settingsService);
        wizard.LanguageChanged += () => LocalizationChanged?.Invoke();
        return wizard;
    }

    private void OpenWinSettingsBtn_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("ms-settings:easeofaccess-keyboard") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            AppDiagnostics.LogWarning("settings.open-windows-keyboard-settings", ex.Message, ex);
        }
    }

    private void OpenTrayIconSettingsBtn_Click(object sender, RoutedEventArgs e)
    {
        WindowsNotificationArea.OpenIconSettings();
    }

    private void OpenSetupWizardBtn_Click(object sender, RoutedEventArgs e)
    {
        RunSetupWizard();
    }

    private void ClosePrtScWarnBanner_Click(object sender, RoutedEventArgs e)
    {
        _settingsService.Settings.HidePrtScBanner = true;
        try { _settingsService.Save(); } catch { }
        PrtScWarnBanner.Visibility = Visibility.Collapsed;
        PrtScInfoBtn.Visibility = Visibility.Visible;
    }

    private void PrtScInfoBtn_Click(object sender, RoutedEventArgs e)
    {
        _settingsService.Settings.HidePrtScBanner = false;
        try { _settingsService.Save(); } catch { }
        PrtScWarnBanner.Visibility = Visibility.Visible;
        PrtScInfoBtn.Visibility = Visibility.Collapsed;
    }

    private void AssignPrtScBtn_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var app = Application.Current as App;
            bool canReg = true;
            if (app is not null)
            {
                app.UnregisterAllHotkeys();
                canReg = Services.HotkeyConflictProbe.CanRegister(0, Native.User32.VK_SNAPSHOT);
            }
            var interceptors = Services.HotkeyConflictProbe.DetectPrintScreenInterceptors();

            string assignTitle = string.Format(
                LocalizationService.Translate("Assign PrtSc to {0}"),
                LocalizationService.Translate("Area Capture"));
            if (!canReg)
            {
                // Another app owns PrtSc: refuse so no dead hotkey is persisted
                // (and no failing registration is attempted). Previous setup stays live.
                if (app is not null)
                    HotkeyChanged?.Invoke();
                ToastWindow.ShowError(
                    assignTitle,
                    LocalizationService.Translate("This hotkey is registered by another application."));
                return;
            }

            _settingsService.Settings.SetToolHotkey("rect", 0, Native.User32.VK_SNAPSHOT);
            _settingsService.Save();
            if (app is not null)
                HotkeyChanged?.Invoke();
            else
                app?.RegisterHotkeys(showReadyNotification: false);

            if (interceptors.Count > 0)
            {
                ToastWindow.Show(
                    assignTitle,
                    string.Format(
                        LocalizationService.Translate("Print Screen assigned, but {0} may intercept it. Close it or change its shortcut."),
                        string.Join(", ", interceptors)));
            }
            else
            {
                ToastWindow.Show(
                    assignTitle,
                    HotkeyFormatter.Format(0, Native.User32.VK_SNAPSHOT));
            }
        }
        catch (Exception ex)
        {
            AppDiagnostics.LogError("settings.assign-prtsc", ex);
        }
    }

    // ── Suite-standard sidebar footer: Esc close + "Saved" pulse ──────────────

    private DispatcherTimer? _savedPulseTimer;

    private void SettingsWindow_LocalizationChanged()
    {
        RefreshSavedFooterLocalization();
        UpdateSaveDirectoryHelpText(SaveDirBox?.Text);
    }

    private void RefreshSavedFooterLocalization()
    {
        if (SettingsSavedPillText != null)
            SettingsSavedPillText.Text = LocalizationService.Translate("Saved");
        if (SettingsCloseButtonText != null)
            SettingsCloseButtonText.Text = LocalizationService.Translate("Close");
    }

    private void SettingsCloseButton_Click(object sender, RoutedEventArgs e) => Close();

    private void SettingsWindow_PreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key != Key.Escape || e.Handled)
            return;
        // Esc clears an active search from anywhere in the window first; with no
        // query it closes the window like in the other suite apps.
        if (_isSearching || !string.IsNullOrWhiteSpace(SettingsSearchBox.Text))
        {
            e.Handled = true;
            ClearSearch();
            FocusSearchBox();
            return;
        }
        e.Handled = true;
        Close();
    }

    private void OnSettingsWrittenForSavedPulse()
    {
        // FlushPendingWrites runs on a timer thread; the animation must be on the UI thread.
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.BeginInvoke(ShowSavedPulse);
            return;
        }
        ShowSavedPulse();
    }

    private void ShowSavedPulse()
    {
        // Expand the pill slot: 0 → pill height (+ its 12px gap to the close button).
        SettingsSavedPill.Measure(new System.Windows.Size(double.PositiveInfinity, double.PositiveInfinity));
        double target = Math.Ceiling(SettingsSavedPill.DesiredSize.Height) + 12d;
        var expand = new DoubleAnimation(target, TimeSpan.FromMilliseconds(250))
        {
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut },
        };
        SettingsSavedPillHost.BeginAnimation(HeightProperty, expand);

        // Fade + slide the pill in (replayed on every write, like the suite's key remount).
        var fade = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(200))
        {
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut },
        };
        var slide = new DoubleAnimation(3, 0, TimeSpan.FromMilliseconds(200))
        {
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut },
        };
        SettingsSavedPill.BeginAnimation(OpacityProperty, fade);
        SettingsSavedPillSlide.BeginAnimation(TranslateTransform.YProperty, slide);

        // Flash the sidebar hairline green: rise fast, fade slow (1.4s total).
        var pulse = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromMilliseconds(1400) };
        pulse.KeyFrames.Add(new LinearDoubleKeyFrame(0, TimeSpan.Zero));
        pulse.KeyFrames.Add(new LinearDoubleKeyFrame(1, TimeSpan.FromMilliseconds(350)));
        pulse.KeyFrames.Add(new LinearDoubleKeyFrame(0, TimeSpan.FromMilliseconds(1400)));
        SettingsSavedSeparatorPulse.BeginAnimation(OpacityProperty, pulse);

        _savedPulseTimer ??= new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(2200) };
        _savedPulseTimer.Tick -= SavedPulseTimer_Tick;
        _savedPulseTimer.Tick += SavedPulseTimer_Tick;
        _savedPulseTimer.Stop();
        _savedPulseTimer.Start();
    }

    private void SavedPulseTimer_Tick(object? sender, EventArgs e)
    {
        _savedPulseTimer?.Stop();

        var collapse = new DoubleAnimation(0, TimeSpan.FromMilliseconds(250))
        {
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseIn },
        };
        SettingsSavedPillHost.BeginAnimation(HeightProperty, collapse);
        SettingsSavedPill.BeginAnimation(OpacityProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(120)));
    }

}
