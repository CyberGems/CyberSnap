using System.Windows.Threading;
using CyberSnap.Capture;
using CyberSnap.Helpers;
using CyberSnap.Models;
using CyberSnap.Services;
using CyberSnap.UI;

namespace CyberSnap;

public partial class App
{
    public void RegisterHotkeys(bool showReadyNotification = false, bool notifyConflicts = true)
    {
        _hotkeyService?.Dispose();
        _hotkeyService = new HotkeyService();
        _hotkeyService.UnregisterAll();
        _hotkeyService.HotkeyPressed += OnHotkeyPressed;
        _hotkeyService.RecordHotkeyPressed += OnRecordHotkeyPressed;
        _hotkeyService.RecordGifHotkeyPressed += OnGifHotkeyPressed;
        _hotkeyService.CenterHotkeyPressed += () => OnToolHotkeyPressed(CaptureMode.Center);
        _hotkeyService.FullscreenHotkeyPressed += OnFullscreenHotkeyPressed;
        _hotkeyService.ActiveWindowHotkeyPressed += OnActiveWindowHotkeyPressed;
        _hotkeyService.ScrollCaptureHotkeyPressed += OnScrollCaptureHotkeyPressed;
        _hotkeyService.StandaloneRulerHotkeyPressed += OnStandaloneRulerHotkeyPressed;
        _hotkeyService.StandaloneColorPickerHotkeyPressed += OnStandaloneColorPickerHotkeyPressed;
        _hotkeyService.StandaloneOcrHotkeyPressed += OnStandaloneOcrHotkeyPressed;
        _hotkeyService.StandaloneScanHotkeyPressed += OnStandaloneScanHotkeyPressed;
        _hotkeyService.StandaloneZoomHotkeyPressed += OnStandaloneZoomHotkeyPressed;
        _hotkeyService.StandalonePinHotkeyPressed += OnPinToolProxy;
        _hotkeyService.RepeatLastAreaHotkeyPressed += OnRepeatLastAreaHotkeyPressed;

        var s = _settingsService!.Settings;
        var failed = new List<string>();

        void TryRegister(bool ok, string label, uint mod, uint key)
        {
            if (!ok) failed.Add($"{LocalizationService.Translate(label)} ({HotkeyFormatter.Format(mod, key)})");
        }

        TryRegister(_hotkeyService.Register(s.HotkeyModifiers, s.HotkeyKey), "Capture", s.HotkeyModifiers, s.HotkeyKey);
        TryRegister(_hotkeyService.RegisterRecord(s.RecordHotkeyModifiers, s.RecordHotkeyKey), "Record", s.RecordHotkeyModifiers, s.RecordHotkeyKey);
        TryRegister(_hotkeyService.RegisterRecordGif(s.RecordGifHotkeyModifiers, s.RecordGifHotkeyKey), "Record GIF", s.RecordGifHotkeyModifiers, s.RecordGifHotkeyKey);
        TryRegister(_hotkeyService.RegisterCenter(s.CenterHotkeyModifiers, s.CenterHotkeyKey), "From Center", s.CenterHotkeyModifiers, s.CenterHotkeyKey);
        TryRegister(_hotkeyService.RegisterFullscreen(s.FullscreenHotkeyModifiers, s.FullscreenHotkeyKey), "Fullscreen", s.FullscreenHotkeyModifiers, s.FullscreenHotkeyKey);
        TryRegister(_hotkeyService.RegisterActiveWindow(s.ActiveWindowHotkeyModifiers, s.ActiveWindowHotkeyKey), "Active Window", s.ActiveWindowHotkeyModifiers, s.ActiveWindowHotkeyKey);
        TryRegister(_hotkeyService.RegisterRepeatLastArea(s.RepeatLastAreaHotkeyModifiers, s.RepeatLastAreaHotkeyKey), "Repeat last area", s.RepeatLastAreaHotkeyModifiers, s.RepeatLastAreaHotkeyKey);
        TryRegister(_hotkeyService.RegisterScrollCapture(s.ScrollCaptureHotkeyModifiers, s.ScrollCaptureHotkeyKey), "Scroll Capture", s.ScrollCaptureHotkeyModifiers, s.ScrollCaptureHotkeyKey);
        TryRegister(_hotkeyService.RegisterStandaloneRuler(s.StandaloneRulerHotkeyModifiers, s.StandaloneRulerHotkeyKey), "Ruler", s.StandaloneRulerHotkeyModifiers, s.StandaloneRulerHotkeyKey);
        TryRegister(_hotkeyService.RegisterStandaloneColorPicker(s.StandaloneColorPickerHotkeyModifiers, s.StandaloneColorPickerHotkeyKey), "Color Picker", s.StandaloneColorPickerHotkeyModifiers, s.StandaloneColorPickerHotkeyKey);
        TryRegister(_hotkeyService.RegisterStandaloneOcr(s.StandaloneOcrHotkeyModifiers, s.StandaloneOcrHotkeyKey), "OCR", s.StandaloneOcrHotkeyModifiers, s.StandaloneOcrHotkeyKey);
        TryRegister(_hotkeyService.RegisterStandaloneScan(s.StandaloneScanHotkeyModifiers, s.StandaloneScanHotkeyKey), "QR & Barcodes", s.StandaloneScanHotkeyModifiers, s.StandaloneScanHotkeyKey);
        TryRegister(_hotkeyService.RegisterStandaloneZoom(s.StandaloneZoomHotkeyModifiers, s.StandaloneZoomHotkeyKey), "Zoom", s.StandaloneZoomHotkeyModifiers, s.StandaloneZoomHotkeyKey);
        var (pinModifiers, pinKey) = s.GetToolHotkey("_standalonePin");
        TryRegister(_hotkeyService.RegisterStandalonePin(pinModifiers, pinKey), "Pin to screen", pinModifiers, pinKey);
        if (failed.Count > 0 && notifyConflicts)
            ToastWindow.ShowError(LocalizationService.Translate("Hotkey conflict"), string.Format(LocalizationService.Translate("{0} — already in use by another app"), string.Join(", ", failed)));
        else if (showReadyNotification)
        {
            var name = HotkeyFormatter.Format(s.HotkeyModifiers, s.HotkeyKey);
            var bodyTemplate = LocalizationService.Translate("Press {0} to capture");
            var body = string.Format(bodyTemplate, name);
            var title = string.Format(
                LocalizationService.Translate("CyberSnap {0} is ready"),
                UpdateService.GetCurrentVersionLabel());
            // Suppress toast auto-sound: Standard is IsSystemMessage (would play System).
            // Startup has its own SoundEvent — same pattern as achievements / upload.
            ToastWindow.Show(ToastSpec.Standard(title, body) with { SuppressSound = true, IsWelcomeToast = true });
            SoundService.PlayStartupSound();
        }
        _trayIcon?.RefreshTooltip();
    }

    private void OnHotkeyPressed()
    {
        if (TryCaptureFromZoom(_settingsService!.Settings.DefaultCaptureMode)) return;
        if (TrySwitchActiveOverlay(_settingsService!.Settings.DefaultCaptureMode))
            return;

        // Hide an open Preview so it is not in the new screenshot; captures stack as tabs.
        if (!TryClaimCaptureSlotAllowingPreviewReplace()) return;
        HideSettingsForCapture();
        LaunchOverlay(_settingsService!.Settings.DefaultCaptureMode);
    }

    private void OnToolHotkeyPressed(CaptureMode mode)
    {
        if (mode == CaptureMode.Ruler)
        {
            if (TrySwitchActiveOverlay(CaptureMode.Ruler))
                return;
            OnStandaloneRulerHotkeyPressed();
            return;
        }

        if (TrySwitchActiveOverlay(mode))
            return;

        if (!TryClaimCaptureSlotAllowingPreviewReplace()) return;
        HideSettingsForCapture();
        LaunchOverlay(mode);
    }

    private void OnOcrHotkeyPressed()
    {
        if (TrySwitchActiveOverlay(CaptureMode.Ocr))
            return;

        if (!TryClaimCaptureSlotAllowingPreviewReplace()) return;
        HideSettingsForCapture();
        LaunchOverlay(CaptureMode.Ocr);
    }

    private void OnPickerHotkeyPressed()
    {
        // If the area-capture overlay is already up, switching to ColorPicker closes it and
        // launches the standalone picker (same path as the capture-bar button). Otherwise
        // skip the frozen overlay entirely — both entry points sample the live desktop.
        if (TrySwitchActiveOverlay(CaptureMode.ColorPicker))
            return;

        OnStandaloneColorPickerHotkeyPressed();
    }

    private void OnRecordHotkeyPressed() => LaunchRecordingWithFormat(RecordingFormat.MP4);

    private void OnGifHotkeyPressed()
    {
        if (TrySwitchActiveOverlay(CaptureMode.RecordGif)) return;
        if (RecordingForm.Current != null)
        {
            RecordingForm.Current.RequestStop();
            return;
        }

        if (!TryClaimCaptureSlotAllowingPreviewReplace()) return;
        HideSettingsForCapture();
        LaunchGifRecording(RecordingFormat.GIF);
    }

    private void OnScrollCaptureHotkeyPressed()
    {
        if (TrySwitchActiveOverlay(CaptureMode.ScrollCapture)) return;
        if (!TryClaimCaptureSlotAllowingPreviewReplace()) return;
        HideSettingsForCapture();
        LaunchScrollingCapture();
    }


    internal void OnFullscreenHotkeyPressed()
    {
        if (RegionOverlayForm.TryRunCurrentOverlayCaptureAction("_fullscreen")) return;
        if (!TryClaimCaptureSlotAllowingPreviewReplace()) return;
        HideSettingsForCapture();
        LaunchWithDelay(() => RunAfterPreviewChromeHidden(CaptureFullscreenNow));
    }

    private void OnActiveWindowHotkeyPressed()
        => OnActiveWindowHotkeyPressed(null);

    internal IntPtr SnapshotActiveCaptureTarget() =>
        _trayIcon?.ResolveCaptureTarget(Native.User32.GetForegroundWindow()) ?? IntPtr.Zero;

    internal void OnActiveWindowHotkeyPressed(IntPtr? preferredWindow)
    {
        if (RegionOverlayForm.TryRunCurrentOverlayCaptureAction("_activeWindow")) return;
        if (!TryClaimCaptureSlotAllowingPreviewReplace()) return;
        HideSettingsForCapture();
        LaunchWithDelay(() => RunAfterPreviewChromeHidden(() => CaptureActiveWindowNow(preferredWindow)));
    }

    private void OnRepeatLastAreaHotkeyPressed()
    {
        if (RegionOverlayForm.TryRunCurrentOverlayCaptureAction("_repeatLastArea")) return;
        if (!TryClaimCaptureSlotAllowingPreviewReplace()) return;
        HideSettingsForCapture();

        if (!LastCaptureArea.TryGetScreenRect(_settingsService!.Settings, out _))
        {
            ToastWindow.Show(
                LocalizationService.Translate("Repeat last area"),
                LocalizationService.Translate("No saved capture area yet. Select a region first."));
            LaunchOverlay(CaptureMode.Rectangle);
            return;
        }

        LaunchWithDelay(CaptureRepeatLastAreaNow);
    }

    // The countdown number is formatted into the catalog template so the toast
    // reads in every shipped language instead of only English.
    private static string FormatCaptureCountdown(int seconds) =>
        string.Format(LocalizationService.Translate("Capturing in {0}..."), seconds);

    private void LaunchWithDelay(Action action)
    {
        int delay = _settingsService!.Settings.CaptureDelaySeconds;
        if (delay > 0)
        {
            int remaining = delay;
            ToastWindow.Show(FormatCaptureCountdown(remaining), "");
            var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            timer.Tick += (_, _) =>
            {
                remaining--;
                if (remaining > 0)
                    ToastWindow.Show(FormatCaptureCountdown(remaining), "");
                else
                {
                    timer.Stop();
                    ToastWindow.DismissCurrent();
                    action();
                }
            };
            timer.Start();
            return;
        }

        action();
    }

    private static bool TrySwitchActiveOverlay(CaptureMode mode) =>
        RegionOverlayForm.TrySwitchCurrentOverlayMode(mode);

    public bool IsCapturingActive() => Volatile.Read(ref _isCapturing) != 0;

    private void OnStandaloneRulerHotkeyPressed()
    {
        if (TrySwitchActiveOverlay(CaptureMode.Ruler)) return;
        if (Volatile.Read(ref _isZooming) != 0) return;
        // Dismiss tray context menu so it doesn't appear frozen in the screenshot
        _trayIcon?.CloseContextMenu();
        BeginStandaloneToolSession();

        var thread = new Thread(() =>
        {
            try
            {
                Theme.Refresh();
                using var form = new StandaloneRulerForm(onCapture: bmp =>
                {
                    Dispatcher.BeginInvoke(() =>
                    {
                        if (Interlocked.CompareExchange(ref _isCapturing, 1, 0) != 0)
                        {
                            bmp.Dispose();
                            return;
                        }

                        HideSettingsForCapture();
                        OpenStandaloneCapturePreview(bmp);
                    });
                });
                System.Windows.Forms.Application.Run(form);
            }
            catch (Exception ex)
            {
                AppDiagnostics.LogError("standalone-ruler", ex);
            }
            finally
            {
                EndStandaloneToolSession();
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.IsBackground = true;
        thread.Start();
    }

    private void OnStandaloneOcrHotkeyPressed()
    {
        if (TrySwitchActiveOverlay(CaptureMode.Ocr)) return;
        if (Volatile.Read(ref _isZooming) != 0) return;
        _trayIcon?.CloseContextMenu();
        BeginStandaloneToolSession();

        var thread = new Thread(() =>
        {
            try
            {
                Theme.Refresh();
                using var form = new StandaloneOcrForm();
                System.Windows.Forms.Application.Run(form);
            }
            catch (Exception ex)
            {
                AppDiagnostics.LogError("standalone-ocr", ex);
            }
            finally
            {
                EndStandaloneToolSession();
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.IsBackground = true;
        thread.Start();
    }

    private void OnStandaloneColorPickerHotkeyPressed()
    {
        if (TrySwitchActiveOverlay(CaptureMode.ColorPicker)) return;
        if (Volatile.Read(ref _isZooming) != 0) return;
        _trayIcon?.CloseContextMenu();
        BeginStandaloneToolSession();

        var thread = new Thread(() =>
        {
            try
            {
                Theme.Refresh();
                using var form = new StandaloneColorPickerForm();
                System.Windows.Forms.Application.Run(form);
            }
            catch (Exception ex)
            {
                AppDiagnostics.LogError("standalone-colorpicker", ex);
            }
            finally
            {
                EndStandaloneToolSession();
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.IsBackground = true;
        thread.Start();
    }

    private void OnStandaloneScanHotkeyPressed()
    {
        if (TrySwitchActiveOverlay(CaptureMode.Scan)) return;
        if (Volatile.Read(ref _isZooming) != 0) return;
        _trayIcon?.CloseContextMenu();
        BeginStandaloneToolSession();

        var thread = new Thread(() =>
        {
            try
            {
                Theme.Refresh();
                using var form = new StandaloneScanForm();
                System.Windows.Forms.Application.Run(form);
            }
            catch (Exception ex)
            {
                AppDiagnostics.LogError("standalone-scan", ex);
            }
            finally
            {
                EndStandaloneToolSession();
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.IsBackground = true;
        thread.Start();
    }

    public void OnHotkeyPressedProxy() => OnHotkeyPressed();
    public void OnOcrHotkeyPressedProxy() => OnOcrHotkeyPressed();
    public void OnGifHotkeyPressedProxy()
    {
        if (RecordingForm.Current != null)
        {
            RecordingForm.Current.RequestStop();
            return;
        }

        if (!TryClaimCaptureSlotAllowingPreviewReplace()) return;
        HideSettingsForCapture();
        LaunchGifRecording();
    }

    /// <summary>Start (or stop) a recording with an explicit format, without mutating settings.</summary>
    public void OnRecordWithFormatProxy(RecordingFormat format) => LaunchRecordingWithFormat(format);

    public void OnScrollCaptureHotkeyPressedProxy() => OnScrollCaptureHotkeyPressed();
    public void OnScanHotkeyPressedProxy() => OnToolHotkeyPressed(CaptureMode.Scan);
    public void OnCenterHotkeyPressedProxy() => OnToolHotkeyPressed(CaptureMode.Center);
    public void OnPickerHotkeyPressedProxy() => OnPickerHotkeyPressed();
    public void OnRulerHotkeyPressedProxy() => OnToolHotkeyPressed(CaptureMode.Ruler);
    public void OnRepeatLastAreaHotkeyPressedProxy() => OnRepeatLastAreaHotkeyPressed();

    // Standalone tool proxies for the Widget (bypass the capture overlay)
    public void OnStandaloneColorPickerProxy() => OnStandaloneColorPickerHotkeyPressed();
    public void OnStandaloneOcrProxy() => OnStandaloneOcrHotkeyPressed();
    public void OnStandaloneRulerProxy() => OnStandaloneRulerHotkeyPressed();
    public void OnStandaloneScanProxy() => OnStandaloneScanHotkeyPressed();

    public void UnregisterAllHotkeys() => _hotkeyService?.UnregisterAll();
}
