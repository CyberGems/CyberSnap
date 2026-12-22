using System.IO;
using System.Windows;
using System.Windows.Threading;
using CyberSnap.Services;
using CyberSnap.UI;

namespace CyberSnap;

public partial class App
{
    protected override void OnStartup(StartupEventArgs e)
    {
        if (e.Args.Any(a => a.Equals("--uninstall", StringComparison.OrdinalIgnoreCase) || a.Equals("/uninstall", StringComparison.OrdinalIgnoreCase)))
        {
            base.OnStartup(e);
            try
            {
                if (UninstallService.TryLaunchInnoSetupUninstaller())
                {
                    Shutdown();
                    return;
                }
            }
            catch (Exception ex)
            {
                AppDiagnostics.LogError("startup.uninstall.inno-setup", ex);
                Shutdown();
                return;
            }
            try { UninstallService.RemoveInstalledAppEntry(); } catch (Exception ex) { AppDiagnostics.LogError("startup.uninstall.remove-installed-entry", ex); }
            try { UninstallService.RemoveStartMenuShortcut(); } catch (Exception ex) { AppDiagnostics.LogError("startup.uninstall.remove-start-menu", ex); }
            try { UninstallService.RemoveStartupEntry(); } catch (Exception ex) { AppDiagnostics.LogError("startup.uninstall.remove-startup-entry", ex); }
            try { UninstallService.RemoveAppData(); } catch (Exception ex) { AppDiagnostics.LogError("startup.uninstall.remove-appdata", ex); }
            try { UninstallService.ScheduleInstallFolderRemoval(); } catch (Exception ex) { AppDiagnostics.LogError("startup.uninstall.schedule-folder-removal", ex); }
            Shutdown();
            return;
        }

        bool isPostInstall = e.Args.Any(a => a.Equals("--post-install", StringComparison.OrdinalIgnoreCase));
        bool openSettingsOnStartup = e.Args.Any(a => a.Equals("--settings", StringComparison.OrdinalIgnoreCase) || a.Equals("/settings", StringComparison.OrdinalIgnoreCase));

        // A test profile gets its own single-instance slot. Without this the
        // desktop E2E could not start while the user's real app is running,
        // and answering its second-instance path would drive the user's app.
        // A normal launch keeps the exact mutex name shipped today.
        _mutex = new Mutex(false, SingleInstanceIdentity.MutexName);

        bool acquired;
        try
        {
            acquired = _mutex.WaitOne(TimeSpan.FromSeconds(8), false);
        }
        catch (AbandonedMutexException)
        {
            // The previous owner died without releasing: this thread owns it now.
            acquired = true;
        }
        _mutexOwned = acquired;

        if (!acquired)
        {
            SingleInstanceIpcClient.SendArgs(e.Args);
            base.OnStartup(e);
            Shutdown();
            return;
        }

        SingleInstanceIpcServer.Start();

        base.OnStartup(e);
        WireUnhandledExceptionLogging();

        try { UninstallService.RegisterInstalledAppEntry(); } catch (Exception ex) { AppDiagnostics.LogError("startup.register-installed-entry", ex); }
        try { UninstallService.EnsureStartMenuShortcut(); } catch (Exception ex) { AppDiagnostics.LogError("startup.ensure-start-menu-shortcut", ex); }
        // Settings first: command-line handling can open windows whose background
        // work (history recovery) reads the save directory, and running it before
        // this load made that work read default settings.
        _settingsService = new SettingsService();
        _settingsService.Load();

        // Process startup arguments if there are any
        if (e.Args.Length > 0)
        {
            try { HandleCommandLineArgs(e.Args); } catch (Exception ex) { AppDiagnostics.LogError("startup.handle-args", ex); }
        }
        try { UninstallService.ApplyInstallerStartupPreference(_settingsService); } catch (Exception ex) { AppDiagnostics.LogError("startup.installer-startup-preference", ex); }
        SettingsService.AutoCopyPreferencesChanged += () =>
        {
            _settingsService?.RefreshResultDeliveryPreferences();
        };
        _settingsService.SaveFailed += message =>
        {
            _ = Dispatcher.BeginInvoke(() =>
                ToastWindow.ShowError(LocalizationService.Translate("Settings save failed"), string.IsNullOrWhiteSpace(message) ? LocalizationService.Translate("CyberSnap could not write settings.") : message));
        };
        LocalizationService.ApplyCurrentCulture(_settingsService.Settings.InterfaceLanguage);
        BackgroundRuntimeJobService.Initialize();
        StartBackgroundPreloads();

        if (isPostInstall)
            _settingsService.Settings.HasCompletedSetup = false;

        try { UninstallService.ReconcileStartupState(_settingsService); } catch (Exception ex) { AppDiagnostics.LogError("startup.reconcile-startup-registry", ex); }
        System.Windows.Forms.Application.EnableVisualStyles();
        SoundService.Muted = _settingsService.Settings.MuteSounds;
        SoundService.Initialize(_settingsService.Settings.CustomSounds, _settingsService.Settings.MutedSounds);
        UI.Motion.Disabled = _settingsService.Settings.DisableAnimations;
        Capture.StandaloneToolBanner.Enabled = _settingsService.Settings.ShowToolBanners;
        UiScale.Set(_settingsService.Settings.UiScale);
        Theme.SetMode(_settingsService.Settings.ThemeMode);
        Theme.SetTint(_settingsService.Settings.AccentTint);
        Theme.Refresh();
        Theme.ApplyTo(Resources);
        Helpers.UiChrome.DetectRefreshRate();
        ToastWindow.SetPosition(_settingsService.Settings.ToastPosition);
        ToastWindow.SetMonitorIndex(_settingsService.Settings.ToastMonitorIndex);
        ToastWindow.SetDuration(_settingsService.Settings.ToastDurationSeconds);
        ToastWindow.SetSystemDuration(_settingsService.Settings.SystemToastDurationSeconds);
        ToastWindow.SetNotificationsEnabled(_settingsService.Settings.NotificationsEnabled);
        ToastWindow.SetSystemNotificationsEnabled(_settingsService.Settings.SystemNotificationsEnabled);
        ToastWindow.SetButtonLayout(_settingsService.Settings.ToastButtons);
        ToastWindow.SetFadeOutSeconds(_settingsService.Settings.ToastFadeOutSeconds);

        _idleTrimTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(10) };
        _idleTrimTimer.Tick += (_, _) => TrimIdleMemory();
        ScheduleIdleMemoryTrim();

        WatchDesktopE2EQuitRequest();

        bool openSettingsAfterWizard = false;
        if (!_settingsService.Settings.HasCompletedSetup)
        {
            var wizard = new SetupWizard(_settingsService);
            ModalBackdrop.ShowModal(wizard);
            openSettingsAfterWizard = wizard.Tag as string == "OpenSettings";
        }

        ConfigureTrayIcon();
        RegisterHotkeys(showReadyNotification: true);
        WarmDxgiCapture();
        Helpers.FluentIcons.Preload();

        ScheduleAutoUpdateCheck();
        EnsureWidgetWindowCreated();
        ScheduleTrayPinTip();
        BackupService.Start();

        if (openSettingsAfterWizard || openSettingsOnStartup)
            ShowSettings();
    }

    /// <summary>
    /// Test-only clean shutdown. The desktop E2E has no reliable way to reach the
    /// tray menu from an unattended session, so it asks for the same path the
    /// tray Quit item uses: a background watcher that calls <see cref="Application.Shutdown()"/>
    /// once the file named by <c>CYBERSNAP_E2E_TEST_QUIT_FILE</c> appears.
    ///
    /// Inert unless that variable is set, which only the E2E does alongside
    /// <see cref="Services.AppStoragePaths.UserDataOverrideVariable"/>, so a
    /// shipped build never watches for it.
    /// </summary>
    private void WatchDesktopE2EQuitRequest()
    {
        var quitFile = Environment.GetEnvironmentVariable("CYBERSNAP_E2E_TEST_QUIT_FILE");
        if (string.IsNullOrWhiteSpace(quitFile))
            return;

        var cancellation = new System.Threading.CancellationTokenSource();
        Exit += (_, _) => cancellation.Cancel();
        _ = Task.Run(async () =>        {
            try
            {
                while (!cancellation.IsCancellationRequested)
                {
                    if (File.Exists(quitFile))
                    {
                        // Marshal to the UI thread: Shutdown must leave from it.
                        _ = Dispatcher.BeginInvoke(() =>
                        {
                            try { Shutdown(); }
                            catch (Exception ex) { AppDiagnostics.LogError("e2e.quit", ex); }
                        });
                        return;
                    }
                    await Task.Delay(150, cancellation.Token).ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException)
            {
                // Expected while the app is still running.
            }
            catch (Exception ex)
            {
                AppDiagnostics.LogError("e2e.quit-watch", ex);
            }
        });
    }

    private void WireUnhandledExceptionLogging()
    {
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
        {
            if (args.ExceptionObject is Exception ex)
                AppDiagnostics.LogError("appdomain.unhandled", ex);
            else
                AppDiagnostics.LogWarning("appdomain.unhandled", args.ExceptionObject?.ToString() ?? "Unknown unhandled exception.");
        };
        DispatcherUnhandledException += (sender, args) =>
        {
            AppDiagnostics.LogError("dispatcher.unhandled", args.Exception);
            // Defend against Win32Exception 1816 (ERROR_NOT_ENOUGH_QUOTA) in HwndTarget / DWM composition
            // or transient COM/OLE clipboard locks to avoid terminating the entire process.
            if (args.Exception is System.ComponentModel.Win32Exception w32 && w32.NativeErrorCode == 1816)
            {
                args.Handled = true;
            }
            else if (args.Exception is System.Runtime.InteropServices.COMException)
            {
                args.Handled = true;
            }
        };
        TaskScheduler.UnobservedTaskException += (_, args) =>
        {
            AppDiagnostics.LogError("tasks.unobserved", args.Exception);
            args.SetObserved();
        };
    }

    private void StartBackgroundPreloads()
    {
        _ = Task.Run(() =>
        {
            try
            {
                var historyService = EnsureHistoryService();
                HistoryWindow.WarmHistoryThumbsInBackground(historyService.ImageEntries, maxCount: 96, immediateCount: 24, batchSize: 12);
            }
            catch (Exception ex)
            {
                AppDiagnostics.LogError("startup.preload-history-search", ex);
            }
        });
    }

    private void ConfigureTrayIcon()
    {
        _trayIcon = new TrayIcon(_settingsService?.Settings);
        _trayIcon.OnCapture += OnHotkeyPressed;
        _trayIcon.OnRuler += OnStandaloneRulerHotkeyPressed;
        _trayIcon.OnZoom += OnStandaloneZoomHotkeyPressed;
        _trayIcon.OnPin += OnPinToolProxy;
        _trayIcon.OnStandaloneColorPicker += OnStandaloneColorPickerHotkeyPressed;
        _trayIcon.OnStandaloneOcr += OnStandaloneOcrHotkeyPressed;
        _trayIcon.OnStandaloneScan += OnStandaloneScanHotkeyPressed;
        _trayIcon.OnRecordRequested += LaunchRecordingWithFormat;
        _trayIcon.OnScrollCapture += OnScrollCaptureHotkeyPressed;
        _trayIcon.OnAnnotationEditor += () => UI.Editor.EditorForm.ShowEditorEmptyOrPrompt();
        _trayIcon.OnSettings += () => ShowSettings();
        _trayIcon.OnAchievements += () => ShowAchievements();
        _trayIcon.OnFullscreen += OnFullscreenHotkeyPressed;
        _trayIcon.OnActiveWindow += hwnd => OnActiveWindowHotkeyPressed(hwnd);
        _trayIcon.OnRepeatLastArea += OnRepeatLastAreaHotkeyPressed;
        _trayIcon.OnAbout += () => ShowAbout();
        _trayIcon.OnHistory += () => ShowHistory();
        _trayIcon.OnQuit += () => Shutdown();
    }

    private void ScheduleTrayPinTip()
    {
        if (_settingsService?.Settings.HasSeenTrayPinTip == true || _trayIcon is null)
            return;

        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1500) };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            try { ShowTrayPinTipIfNeeded(); }
            catch (Exception ex) { AppDiagnostics.LogWarning("startup.tray-pin-tip", ex.Message, ex); }
        };
        timer.Start();
    }

    private void ShowTrayPinTipIfNeeded()
    {
        if (_settingsService is null || _settingsService.Settings.HasSeenTrayPinTip || _trayIcon is null)
            return;
        ShowTrayPinTip(automatic: true);
    }

    /// <summary>
    /// Opens the tray pin tip on demand, from the Help menu of the tray and the
    /// widget. The one-time tip on startup goes through the same path with
    /// <paramref name="automatic"/> set, so only that pass offers to remember
    /// the dismissal.
    /// </summary>
    internal void ShowTrayPinTip(bool automatic = false)
    {
        if (_settingsService is null || _trayIcon is null)
            return;
        if (_trayPinTipWindow is { IsVisible: true })
        {
            if (!automatic)
                _trayPinTipWindow.Activate();
            return;
        }

        try
        {
            _trayPinTipWindow = new TrayPinTipWindow(_settingsService, _trayIcon, automatic);
            _trayPinTipWindow.Closed += (_, _) => _trayPinTipWindow = null;
            _trayPinTipWindow.Show();
        }
        catch (Exception ex)
        {
            AppDiagnostics.LogWarning("startup.tray-pin-tip.show", ex.Message, ex);
        }
    }

    private static void WarmDxgiCapture()
    {
        _ = Task.Run(() =>
        {
            try { CyberSnap.Capture.DxgiScreenCapture.WarmUp(); } catch (Exception ex) { AppDiagnostics.LogError("startup.dxgi-warmup", ex); }
        });
    }
}
