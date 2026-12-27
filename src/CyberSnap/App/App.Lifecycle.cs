using System.IO;
using System.Runtime;
using System.Windows;
using System.Windows.Threading;
using CyberSnap.Models;
using CyberSnap.Native;
using CyberSnap.Services;
using CyberSnap.UI;

namespace CyberSnap;

public partial class App
{
    private const long IdleTrimPrivateBytesThreshold = 384L * 1024 * 1024;
    private static readonly TimeSpan MinimumIdleTrimInterval = TimeSpan.FromMinutes(2);

    public void ShowSettings(string? navigateTo = null)
    {
        if (navigateTo == "about")
        {
            ShowAbout();
            return;
        }

        if (navigateTo is "achievements" or "logros")
        {
            ShowAchievements();
            return;
        }

        if (_settingsWindow is { IsVisible: true })
        {
            _settingsWindow.Activate();
            NavigateSettingsTo(_settingsWindow, navigateTo);
            return;
        }

        if (Interlocked.CompareExchange(ref _settingsWindowOpening, 1, 0) != 0)
            return;

        var openMonitorPoint = System.Windows.Forms.Cursor.Position;

        // STA-thread splash (own message loop) — stays smooth while Settings builds on the UI thread.
        WindowStartupSplash? splash = null;
        try
        {
            splash = WindowStartupSplash.Show(
                LocalizationService.Translate("Configuration"),
                Helpers.WindowIconKind.Settings,
                LocalizationService.Translate("Preparing the workspace…"));
        }
        catch (Exception ex)
        {
            AppDiagnostics.LogWarning("lifecycle.settings-splash", ex.Message, ex);
        }

        _ = Task.Run(() =>
        {
            try
            {
                var historyService = EnsureHistoryService();
                var imageSearchIndexService = EnsureImageSearchIndexService();
                _ = Dispatcher.BeginInvoke(() =>
                {
                    try
                    {
                        if (_settingsWindow is { IsVisible: true })
                        {
                            _settingsWindow.Activate();
                            NavigateSettingsTo(_settingsWindow, navigateTo);
                            return;
                        }

                        ShowSettingsWindow(historyService, imageSearchIndexService, openMonitorPoint, navigateTo);
                    }
                    catch (Exception ex)
                    {
                        _settingsWindow = null;
                        ShowSettingsOpenFailed(ex, "lifecycle.show-settings", "lifecycle.show-settings.toast");
                    }
                    finally
                    {
                        try { splash?.Dispose(); } catch { }
                        Interlocked.Exchange(ref _settingsWindowOpening, 0);
                    }
                }, DispatcherPriority.Background);
            }
            catch (Exception ex)
            {
                _ = Dispatcher.BeginInvoke(() =>
                {
                    _settingsWindow = null;
                    try { splash?.Dispose(); } catch { }
                    ShowSettingsOpenFailed(ex, "lifecycle.show-settings.init", "lifecycle.show-settings.init.toast");
                    Interlocked.Exchange(ref _settingsWindowOpening, 0);
                }, DispatcherPriority.Background);
            }
        });
    }

    public void ShowAbout() => ShowAbout(deferOpening: true);

    internal void ShowAboutFromTitle() => ShowAbout(deferOpening: false);

    private void ShowAbout(bool deferOpening)
    {
        if (_aboutWindow is { IsVisible: true })
        {
            _aboutWindow.Activate();
            _aboutWindow.Topmost = true;
            _aboutWindow.Topmost = false;
            _aboutWindow.Focus();
            return;
        }

        if (Interlocked.CompareExchange(ref _aboutWindowOpening, 1, 0) != 0)
            return;

        if (deferOpening || !Dispatcher.CheckAccess())
            _ = Dispatcher.BeginInvoke(OpenWindow, DispatcherPriority.Background);
        else
            OpenWindow();

        void OpenWindow()
        {
            WindowStartupSplash? splash = null;
            try
            {
                if (_aboutWindow is { IsVisible: true })
                {
                    _aboutWindow.Activate();
                    return;
                }

                // STA-thread splash (own message loop) — stays smooth while About builds on the UI thread.
                try
                {
                    splash = WindowStartupSplash.Show(
                        LocalizationService.Translate("About CyberSnap"),
                        Helpers.WindowIconKind.About,
                        LocalizationService.Translate("Preparing the workspace…"));
                }
                catch (Exception ex)
                {
                    AppDiagnostics.LogWarning("lifecycle.about-splash", ex.Message, ex);
                }

                ShowAboutWindow();
            }
            catch (Exception ex)
            {
                _aboutWindow = null;
                ShowAboutOpenFailed(ex);
            }
            finally
            {
                try { splash?.Dispose(); } catch { }
                Interlocked.Exchange(ref _aboutWindowOpening, 0);
            }
        }
    }

    /// <summary>Opens the About window and runs a manual update check once it is visible.
    /// Used by the "Check for updates..." items in the burger Help submenus.</summary>
    public void ShowAboutAndCheckForUpdates()
    {
        if (HasPendingUpdate)
        {
            OpenUpdateNotice(System.Windows.Forms.Cursor.Position);
            return;
        }
        ShowAbout();
        _ = Dispatcher.BeginInvoke(async () =>
        {
            for (int i = 0; i < 20; i++)
            {
                if (_aboutWindow is { IsVisible: true })
                    break;
                await Task.Delay(100);
            }
            if (_aboutWindow is { IsVisible: true })
                await _aboutWindow.RunUpdateCheckAsync();
        }, DispatcherPriority.Background);
    }

    private void ShowAboutWindow()
    {
        var win = new AboutWindow(_settingsService!);

        var activeEditor = UI.Editor.EditorForm.ActiveInstance;
        if (activeEditor != null)
        {
            var helper = new System.Windows.Interop.WindowInteropHelper(win)
            {
                Owner = activeEditor.Handle
            };
        }

        win.Closed += (_, _) =>
        {
            _aboutWindow = null;
            Dispatcher.BeginInvoke(() => ScheduleIdleMemoryTrim(), DispatcherPriority.Background);
        };
        _aboutWindow = win;
        win.Show();
        win.Activate();
        win.Topmost = true;
        win.Topmost = false;
        win.Focus();
    }

    /// <summary>
    /// Opens the independent keyboard shortcuts window. It is modeless and unowned, so it
    /// never disables or blocks other CyberSnap windows. The anchor only selects the target
    /// monitor and carries the topmost flag for the full-screen capture overlay. Opening is
    /// deferred to the dispatcher so a menu click finishes closing its menu first.
    /// </summary>
    public void ShowShortcuts(Window? anchor = null, IntPtr anchorHandle = default, Action? closed = null)
    {
        if (closed is not null)
            _shortcutsClosedCallbacks.Add(closed);

        if (_shortcutsWindow is { IsVisible: true } open)
        {
            if (open.WindowState == WindowState.Minimized)
                open.WindowState = WindowState.Normal;
            if (ShouldOpenTopMost(anchor, anchorHandle))
                open.Topmost = true;
            open.Activate();
            open.FocusSearch();
            return;
        }

        if (Interlocked.CompareExchange(ref _shortcutsWindowOpening, 1, 0) != 0)
            return;

        _ = Dispatcher.BeginInvoke(
            new Action(() => OpenShortcutsWindow(anchor, anchorHandle)),
            DispatcherPriority.Background);
    }

    private static bool ShouldOpenTopMost(Window? anchor, IntPtr anchorHandle)
    {
        if (anchor is { IsVisible: true })
            return anchor.Topmost;
        if (anchor is not null)
            return false;
        return anchorHandle != IntPtr.Zero
            && Native.User32.IsWindowVisible(anchorHandle)
            && (Native.User32.GetWindowLongA(anchorHandle, Native.User32.GWL_EXSTYLE)
                & Native.User32.WS_EX_TOPMOST) != 0;
    }

    private void OpenShortcutsWindow(Window? anchor, IntPtr anchorHandle)
    {
        ShortcutsWindow? win = null;
        try
        {
            bool topMost = ShouldOpenTopMost(anchor, anchorHandle);
            win = new ShortcutsWindow(SettingsService, anchor, anchorHandle);
            _shortcutsWindow = win;
            if (topMost)
                win.Topmost = true;
            win.Closed += OnShortcutsWindowClosed;
            win.Show();
            if (topMost)
                win.Activate();
        }
        catch (Exception ex)
        {
            AppDiagnostics.LogError("lifecycle.show-shortcuts", ex);
            FinishShortcutsWindow(win);
        }
    }

    private void OnShortcutsWindowClosed(object? sender, EventArgs e) =>
        FinishShortcutsWindow(sender as ShortcutsWindow);

    private void FinishShortcutsWindow(ShortcutsWindow? win)
    {
        if (win is not null)
            win.Closed -= OnShortcutsWindowClosed;
        if (win is null || ReferenceEquals(_shortcutsWindow, win))
            _shortcutsWindow = null;
        Interlocked.Exchange(ref _shortcutsWindowOpening, 0);

        var callbacks = _shortcutsClosedCallbacks.ToArray();
        _shortcutsClosedCallbacks.Clear();
        foreach (var callback in callbacks)
        {
            try { callback(); }
            catch (Exception ex) { AppDiagnostics.LogError("lifecycle.show-shortcuts-closed", ex); }
        }
    }

    public void ShowAchievements()
    {
        if (_achievementsWindow is { IsVisible: true })
        {
            _achievementsWindow.Activate();
            _achievementsWindow.Topmost = true;
            _achievementsWindow.Topmost = false;
            _achievementsWindow.Focus();
            return;
        }

        if (Interlocked.CompareExchange(ref _achievementsWindowOpening, 1, 0) != 0)
            return;

        _ = Dispatcher.BeginInvoke(() =>
        {
            try
            {
                if (_achievementsWindow is { IsVisible: true })
                {
                    _achievementsWindow.Activate();
                    return;
                }

                ShowAchievementsWindow();
            }
            catch (Exception ex)
            {
                _achievementsWindow = null;
                ShowAchievementsOpenFailed(ex);
            }
            finally
            {
                Interlocked.Exchange(ref _achievementsWindowOpening, 0);
            }
        }, DispatcherPriority.Background);
    }

    public void RefreshAchievementsWindowIfOpen()
    {
        if (!Dispatcher.CheckAccess())
        {
            _ = Dispatcher.BeginInvoke(RefreshAchievementsWindowIfOpen);
            return;
        }

        if (_achievementsWindow is { IsVisible: true })
            _achievementsWindow.RefreshFromSettings();
    }

    private void ShowAchievementsWindow()
    {
        var historyService = EnsureHistoryService();
        var win = new AchievementsWindow(_settingsService!, historyService);

        var activeEditor = UI.Editor.EditorForm.ActiveInstance;
        if (activeEditor != null)
        {
            var helper = new System.Windows.Interop.WindowInteropHelper(win)
            {
                Owner = activeEditor.Handle
            };
        }

        win.Closed += (_, _) =>
        {
            _achievementsWindow = null;
            Dispatcher.BeginInvoke(() => ScheduleIdleMemoryTrim(), DispatcherPriority.Background);
        };
        _achievementsWindow = win;
        win.Show();
        win.Activate();
        win.Topmost = true;
        win.Topmost = false;
        win.Focus();
    }

    private static void ShowAchievementsOpenFailed(Exception ex)
    {
        AppDiagnostics.LogError("lifecycle.show-achievements", ex);
        try
        {
            ToastWindow.ShowError(
                LocalizationService.Translate("Error"),
                $"{LocalizationService.Translate("CyberSnap was unable to open Achievements")}\n{ex.Message}");
        }
        catch (Exception toastEx)
        {
            AppDiagnostics.LogError("lifecycle.show-achievements.toast", toastEx);
        }
    }

    private static void ShowAboutOpenFailed(Exception ex)
    {
        AppDiagnostics.LogError("lifecycle.show-about", ex);
        try
        {
            ToastWindow.ShowError(
                LocalizationService.Translate("Error"),
                $"{LocalizationService.Translate("CyberSnap was unable to launch About")}\n{ex.Message}");
        }
        catch (Exception toastEx)
        {
            AppDiagnostics.LogError("lifecycle.show-about.toast", toastEx);
        }
    }

    private static void NavigateSettingsTo(SettingsWindow win, string? navigateTo)
    {
        if (string.IsNullOrEmpty(navigateTo))
            return;
        if (navigateTo == "widget")
            win.NavigateToWidgetSettings();
        else if (navigateTo == "editor")
            win.NavigateToEditorSettings();
        else if (navigateTo == "gallery")
            win.NavigateToGallerySettings();
        else if (navigateTo is "notifications" or "toasts")
            win.NavigateToNotificationsSettings();
        else if (navigateTo is "recording" or "video-gif")
            win.NavigateToRecordingSettings();
        else if (navigateTo is "uploads" or "upload")
            win.NavigateToUploadsSettings();
        else if (navigateTo == "pin")
            win.NavigateToPinSettings();
        else if (navigateTo is "capture-confirm-pills" or "confirm-pills" or "confirm-destinations")
            win.NavigateToCaptureConfirmPills();
        else if (navigateTo == "hotkeys")
            win.NavigateToHotkeysSettings();
    }

    private static void ShowSettingsOpenFailed(Exception ex, string diagnosticKey, string toastDiagnosticKey)
    {
        AppDiagnostics.LogError(diagnosticKey, ex);
        try
        {
            ToastWindow.ShowError(
                LocalizationService.Translate("Error"),
                $"{LocalizationService.Translate("CyberSnap was unable to launch Configuration")}\n{ex.Message}");
        }
        catch (Exception toastEx)
        {
            AppDiagnostics.LogError(toastDiagnosticKey, toastEx);
        }
    }

    private void ShowSettingsWindow(HistoryService historyService, ImageSearchIndexService imageSearchIndexService,
        System.Drawing.Point openMonitorPoint, string? navigateTo)
    {
        var win = new SettingsWindow(_settingsService!, historyService, imageSearchIndexService, openMonitorPoint);

        var activeEditor = UI.Editor.EditorForm.ActiveInstance;
        if (activeEditor != null)
        {
            var helper = new System.Windows.Interop.WindowInteropHelper(win)
            {
                Owner = activeEditor.Handle
            };
        }

        Action hotkeyHandler = () => RegisterHotkeys(showReadyNotification: false);
        Action localizationHandler = () =>
        {
            _trayIcon?.RefreshLocalization();
            _widgetWindow?.RefreshLocalization();
            _aboutWindow?.RefreshLocalization();
            _updateNotice?.RefreshLocalization();
            _achievementsWindow?.RefreshLocalization();
            _historyWindow?.RefreshLocalization();
            UI.Editor.EditorForm.ActiveInstance?.RefreshLocalization();
            UI.ToastWindow.RefreshCurrentLocalization();

            // Modeless windows can be open behind Settings while the language
            // changes, so each one re-reads its own catalog strings here.
            foreach (Window w in Application.Current.Windows)
            {
                if (!w.IsLoaded) continue;
                try
                {
                    switch (w)
                    {
                        case UI.QrResultWindow qrWin: qrWin.RefreshLocalization(); break;
                        case UI.OcrResultWindow ocrWin: ocrWin.RefreshLocalization(); break;
                        case UI.PinSourceWindow pinSource: pinSource.RefreshLocalization(); break;
                        case UI.VideoTrimmerWindow trimmer: trimmer.RefreshLocalization(); break;
                        case UI.CapturePreviewDialog preview: preview.RefreshLocalization(); break;
                        case UI.TrayPinTipWindow pinTip: pinTip.RefreshLocalization(); break;
                        case Capture.RecordingControlBarWindow recordingBar: recordingBar.RefreshLocalization(); break;
                    }
                }
                catch (Exception ex)
                {
                    AppDiagnostics.LogWarning("app.lang-refresh-window", $"Failed to refresh {w.GetType().Name}", ex);
                }
            }
        };
        win.HotkeyChanged += hotkeyHandler;
        win.LocalizationChanged += localizationHandler;
        win.Closed += (_, _) =>
        {
            win.HotkeyChanged -= hotkeyHandler;
            win.LocalizationChanged -= localizationHandler;
            _settingsWindow = null;
            // Defer GC compact to avoid layout jump when History window regains focus
            Dispatcher.BeginInvoke(() => ScheduleIdleMemoryTrim(), System.Windows.Threading.DispatcherPriority.Background);
        };
        _settingsWindow = win;
        win.Show();
        // The widget collapses as Settings opens, which releases foreground; under the Windows
        // foreground lock a plain Show() can leave the window behind other apps. Force it to the
        // front with a brief Topmost flip (canonical workaround) without keeping it always-on-top.
        win.Activate();
        win.Topmost = true;
        win.Topmost = false;
        win.Focus();

        NavigateSettingsTo(win, navigateTo);
    }

    public void ShowHistory(string? navigateToFilePath = null)
    {
        if (_historyWindow is { IsVisible: true })
        {
            _historyWindow.Activate();
            if (navigateToFilePath != null)
                _historyWindow.NavigateToItem(navigateToFilePath);
            return;
        }

        if (Interlocked.CompareExchange(ref _historyWindowOpening, 1, 0) != 0)
            return;

        var openMonitorPoint = System.Windows.Forms.Cursor.Position;

        // STA-thread splash (own message loop) — stays smooth while Gallery builds on the UI thread.
        WindowStartupSplash? splash = null;
        try
        {
            splash = WindowStartupSplash.Show(
                LocalizationService.Translate("Gallery"),
                Helpers.WindowIconKind.History,
                LocalizationService.Translate("Preparing the workspace…"));
        }
        catch (Exception ex)
        {
            AppDiagnostics.LogWarning("lifecycle.gallery-splash", ex.Message, ex);
        }

        _ = Task.Run(() =>
        {
            try
            {
                var historyService = EnsureHistoryService();
                var imageSearchIndexService = EnsureImageSearchIndexService();
                _ = Dispatcher.BeginInvoke(() =>
                {
                    try
                    {
                        if (_historyWindow is { IsVisible: true })
                        {
                            _historyWindow.Activate();
                            if (navigateToFilePath != null)
                                _historyWindow.NavigateToItem(navigateToFilePath);
                            return;
                        }

                        ShowHistoryWindow(historyService, imageSearchIndexService, openMonitorPoint, navigateToFilePath);
                    }
                    catch (Exception ex)
                    {
                        _historyWindow = null;
                        ShowHistoryOpenFailed(ex);
                    }
                    finally
                    {
                        try { splash?.Dispose(); } catch { }
                        Interlocked.Exchange(ref _historyWindowOpening, 0);
                    }
                }, DispatcherPriority.Background);
            }
            catch (Exception ex)
            {
                _ = Dispatcher.BeginInvoke(() =>
                {
                    _historyWindow = null;
                    try { splash?.Dispose(); } catch { }
                    ShowHistoryOpenFailed(ex);
                    Interlocked.Exchange(ref _historyWindowOpening, 0);
                }, DispatcherPriority.Background);
            }
        });
    }

    private void ShowHistoryWindow(HistoryService historyService, ImageSearchIndexService imageSearchIndexService,
        System.Drawing.Point openMonitorPoint, string? navigateToFilePath)
    {
        var win = new HistoryWindow(_settingsService!, historyService, imageSearchIndexService, openMonitorPoint);

        win.Closed += (_, _) =>
        {
            _historyWindow = null;
            ScheduleIdleMemoryTrim();
        };
        _historyWindow = win;
        win.Show();
        win.Activate();
        if (navigateToFilePath != null)
            win.NavigateToItem(navigateToFilePath);
    }

    private static void ShowHistoryOpenFailed(Exception ex)
    {
        AppDiagnostics.LogError("lifecycle.show-history", ex);
        try
        {
            ToastWindow.ShowError(
                LocalizationService.Translate("Error"),
                LocalizationService.Translate("Gallery was unable to open.") + $"\n{ex.Message}");
        }
        catch (Exception toastEx)
        {
            AppDiagnostics.LogError("lifecycle.show-history.toast", toastEx);
        }
    }

    /// <summary>Toggles a boolean history setting by name and persists it.</summary>
    public void ToggleHistorySetting(string propertyName, bool value)
    {
        if (_settingsService is null) return;
        var prop = typeof(AppSettings).GetProperty(propertyName);
        if (prop is not null && prop.CanWrite && prop.PropertyType == typeof(bool))
        {
            prop.SetValue(_settingsService.Settings, value);
            _settingsService.Save();
            // Light refresh: only update visibility, no full reload
            _historyWindow?.RefreshVisibility();
        }
    }

    /// <summary>Returns the current app settings (never null after startup).</summary>
    public AppSettings GetSettings() => _settingsService?.Settings ?? new AppSettings();

    private HistoryService EnsureHistoryService()
    {
        lock (_historyGate)
        {
            if (_historyService is null)
            {
                _historyService = new HistoryService();
                _historyService.Load();
                HistoryService.PrimaryInstance = _historyService;
                if (!_historyChangedHooked)
                {
                    _historyService.Changed += HistoryService_Changed;
                    _historyChangedHooked = true;
                }
            }

            _historyService.HistoryCountLimit = _settingsService!.Settings.HistoryCountLimit;
            _historyService.HistoryDeleteOriginalOnPrune = _settingsService.Settings.HistoryDeleteOriginalOnPrune;
            QueueHistoryMaintenance();
            return _historyService;
        }
    }

    private ImageSearchIndexService EnsureImageSearchIndexService()
    {
        lock (_historyGate)
        {
            if (_imageSearchIndexService is null)
            {
                _imageSearchIndexService = new ImageSearchIndexService();
                ImageSearchIndexService.PrimaryInstance = _imageSearchIndexService;
                _imageSearchIndexService.Load();
                if (_historyService is not null && _settingsService!.Settings.AutoIndexImages)
                    _imageSearchIndexService.RequestSync(_historyService.ImageEntries, _settingsService!.Settings.OcrLanguageTag);
            }

            QueueHistoryMaintenance();
            return _imageSearchIndexService;
        }
    }

    private void QueueHistoryMaintenance()
    {
        lock (_historyGate)
        {
            if (_historyMaintenanceScheduled || _historyService is null || _settingsService is null)
                return;

            _historyMaintenanceScheduled = true;
        }

        _ = Task.Run(() =>
        {
            try
            {
                lock (_historyGate)
                {
                    if (_historyService is null || _settingsService is null)
                        return;

                    if (!_historyRecovered)
                    {
                        _historyService.RecoverFromDirectories(_settingsService.Settings.SaveDirectory);
                        _historyRecovered = true;
                    }

                    _historyService.PruneByRetention(_settingsService.Settings.HistoryRetention);
                    _historyService.PruneByCount(_settingsService.Settings.HistoryCountLimit, _settingsService.Settings.HistoryDeleteOriginalOnPrune);

                    if (_settingsService.Settings.AutoIndexImages && _imageSearchIndexService is not null)
                    {
                        _imageSearchIndexService.RequestSync(
                            _historyService.ImageEntries,
                            _settingsService.Settings.OcrLanguageTag);
                    }
                }
            }
            catch (Exception ex)
            {
                AppDiagnostics.LogError("lifecycle.history-maintenance", ex);
            }
            finally
            {
                lock (_historyGate)
                    _historyMaintenanceScheduled = false;
            }
        });
    }

    private void HistoryService_Changed()
    {
        QueueImageSearchIndexRefresh();
    }

    public void NotifyEditedCaptureSaved(string filePath, int width, int height)
    {
        if (!Dispatcher.CheckAccess())
        {
            _ = Dispatcher.BeginInvoke(() => NotifyEditedCaptureSaved(filePath, width, height));
            return;
        }

        try
        {
            HistoryWindow.InvalidateThumbCache(filePath);
            var historyService = EnsureHistoryService();
            historyService.RefreshExistingCapture(filePath, width, height, HistoryKind.Image);
            RefreshHistoryWindowIfOpen();
        }
        catch (Exception ex)
        {
            AppDiagnostics.LogWarning(
                "lifecycle.editor-save-history",
                $"Failed to refresh Gallery after saving {Path.GetFileName(filePath)}: {ex.Message}",
                ex);
        }
    }

    private void QueueImageSearchIndexRefresh()
    {
        if (Interlocked.Exchange(ref _historyIndexRefreshScheduled, 1) != 0)
            return;

        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(1500).ConfigureAwait(false);

                HistoryService? historyService;
                ImageSearchIndexService? imageSearchIndexService;
                SettingsService? settingsService;
                lock (_historyGate)
                {
                    historyService = _historyService;
                    imageSearchIndexService = _imageSearchIndexService;
                    settingsService = _settingsService;
                }

                if (historyService is null ||
                    imageSearchIndexService is null ||
                    settingsService is null ||
                    !settingsService.Settings.AutoIndexImages)
                {
                    return;
                }

                imageSearchIndexService.RequestSync(historyService.ImageEntries, settingsService.Settings.OcrLanguageTag);
            }
            catch (Exception ex)
            {
                AppDiagnostics.LogError("lifecycle.history-index-refresh", ex);
            }
            finally
            {
                Interlocked.Exchange(ref _historyIndexRefreshScheduled, 0);
            }
        });
    }

    private void ScheduleIdleMemoryTrim()
    {
        if (_idleTrimTimer is null)
            return;

        _idleTrimTimer.Stop();
        _idleTrimTimer.Start();
    }

    private void TrimIdleMemory()
    {
        _idleTrimTimer?.Stop();

        if (_isCapturing != 0)
        {
            ScheduleIdleMemoryTrim();
            return;
        }

        if (Interlocked.CompareExchange(ref _idleTrimInProgress, 1, 0) != 0)
        {
            ScheduleIdleMemoryTrim();
            return;
        }

        _ = Task.Run(() =>
        {
            try
            {
                var now = DateTime.UtcNow;
                if (now - _lastIdleTrimUtc < MinimumIdleTrimInterval)
                    return;

                using var process = System.Diagnostics.Process.GetCurrentProcess();
                var privateBytes = process.PrivateMemorySize64;
                HistoryWindow.TrimThumbCache(privateBytes >= IdleTrimPrivateBytesThreshold ? 64 : 96);

                if (privateBytes < IdleTrimPrivateBytesThreshold)
                {
                    _lastIdleTrimUtc = now;
                    return;
                }

                try { _imageSearchIndexService?.TrimMemory(); } catch (Exception ex) { AppDiagnostics.LogError("lifecycle.trim-idle-memory.image-search", ex); }

                GCSettings.LargeObjectHeapCompactionMode = GCLargeObjectHeapCompactionMode.CompactOnce;
                GC.Collect(GC.MaxGeneration, GCCollectionMode.Optimized, blocking: false, compacting: true);
                ProcessMemory.TrimCurrentProcessWorkingSet();
                _lastIdleTrimUtc = now;
            }
            catch (Exception ex)
            {
                AppDiagnostics.LogError("lifecycle.trim-idle-memory", ex);
            }
            finally
            {
                Interlocked.Exchange(ref _idleTrimInProgress, 0);
            }
        });
    }

    public void HandleCommandLineArgs(string[] args)
    {
        if (args == null || args.Length == 0) return;

        bool openSettings = args.Any(a => a.Equals("--settings", StringComparison.OrdinalIgnoreCase) || a.Equals("/settings", StringComparison.OrdinalIgnoreCase));
        if (openSettings)
        {
            ShowSettings();
        }

        bool openEditor = args.Any(a => a.Equals("--editor", StringComparison.OrdinalIgnoreCase) || a.Equals("/editor", StringComparison.OrdinalIgnoreCase));
        string? editorFilePath = null;
        foreach (var arg in args)
        {
            if (arg.StartsWith("-") || arg.StartsWith("/")) continue;
            if (File.Exists(arg))
            {
                editorFilePath = arg;
                break;
            }
        }

        if (openEditor || editorFilePath != null)
        {
            if (editorFilePath != null)
            {
                CyberSnap.UI.Editor.EditorForm.ShowEditorFromFile(editorFilePath);
            }
            else
            {
                CyberSnap.UI.Editor.EditorForm.ShowEditorEmptyOrPrompt();
            }
        }
    }
}
