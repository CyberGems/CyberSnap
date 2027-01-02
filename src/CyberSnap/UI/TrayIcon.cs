using System.IO;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows;
using System.Windows.Media.Imaging;
using System.Windows.Forms;
using System.Windows.Threading;
using CyberSnap.AppModel;
using CyberSnap.Capture;
using CyberSnap.Helpers;
using CyberSnap.Models;
using CyberSnap.Services;

namespace CyberSnap.UI;

public sealed class TrayIcon : IDisposable
{
    private readonly NotifyIcon _notifyIcon;
    private readonly AppSettings? _settings;
    private Icon? _defaultIcon;
    private Icon? _recordingIcon;
    private ContextMenuStrip? _menu;
    private ToolStripMenuItem? _recordItem;
    private bool _isShowingRecording;
    private bool _isRecordingPaused;
    private bool _blinkLedVisible = true;
    private DispatcherTimer? _recordingBlinkTimer;
    private TrayContextMenuWindow? _activeWpfMenu;
    private readonly Native.User32.WinEventProc _foregroundChanged;
    private IntPtr _foregroundHook;
    private IntPtr _lastCaptureWindow;
    private IntPtr _foregroundWindowBeforeMenu;

    public event Action? OnCapture;
    public event Action? OnScrollCapture;
    public event Action? OnRuler;
    public event Action? OnStandaloneColorPicker;
    public event Action? OnStandaloneOcr;
    public event Action? OnStandaloneScan;
    public event Action? OnZoom;
    public event Action? OnPin;
    public event Action? OnAnnotationEditor;
    public event Action? OnSettings;
    public event Action? OnAchievements;
    public event Action? OnFullscreen;
    public event Action<IntPtr>? OnActiveWindow;
    public event Action? OnRepeatLastArea;
    public event Action? OnAbout;
    public event Action? OnHistory;
    public event Action? OnQuit;
    public event Action<RecordingFormat>? OnRecordRequested;

    public TrayIcon(AppSettings? settings = null)
    {
        _settings = settings;
        Theme.Refresh();
        _defaultIcon = CreateDefaultIcon();
        _notifyIcon = new NotifyIcon
        {
            Text = FormatTrayTooltip(),
            Icon = _defaultIcon,
            Visible = true
        };

        _notifyIcon.MouseClick += (_, e) =>
        {
            try
            {
                if (e.Button == MouseButtons.Left)
                {
                    if (Capture.RecordingForm.Current != null)
                        Capture.RecordingForm.Current.RequestStop();
                    else
                        OnCapture?.Invoke();
                }
                else if (e.Button == MouseButtons.Right)
                    ShowMenu();
            }
            catch (Exception ex)
            {
                AppDiagnostics.LogError("tray.mouseclick", ex);
            }
        };

        _notifyIcon.MouseDoubleClick += (_, e) =>
        {
            try
            {
                if (e.Button == MouseButtons.Left)
                    OnCapture?.Invoke();
            }
            catch (Exception ex)
            {
                AppDiagnostics.LogError("tray.mousedoubleclick", ex);
            }
        };

        _menu = CreateThemedMenu();
        _notifyIcon.ContextMenuStrip = null; // Use custom WPF menu instead

        _foregroundChanged = (_, _, hwnd, _, _, _, _) =>
        {
            try { RememberCaptureWindow(hwnd); }
            catch (Exception ex) { AppDiagnostics.LogWarning("tray.foreground-window", ex.Message, ex); }
        };
        _foregroundHook = Native.User32.SetWinEventHook(Native.User32.EVENT_SYSTEM_FOREGROUND,
            Native.User32.EVENT_SYSTEM_FOREGROUND, IntPtr.Zero, _foregroundChanged, 0, 0,
            Native.User32.WINEVENT_OUTOFCONTEXT);
        if (_foregroundHook == IntPtr.Zero)
            AppDiagnostics.LogWarning("tray.foreground-hook", "Could not observe foreground-window changes.");
        RememberCaptureWindow(Native.User32.GetForegroundWindow());
    }

    public void RefreshTooltip()
    {
        if (_notifyIcon != null)
        {
            _notifyIcon.Text = FormatTrayTooltip();
        }
    }

    private string FormatTrayTooltip()
    {
        if (_isShowingRecording)
        {
            return TrayTooltipText.Format(_isRecordingPaused ? T("Recording paused") : T("Recording"));
        }
        return TrayTooltipText.Format(HotkeyHint("rect"));
    }

    /// <summary>True while the custom WPF tray context menu is on screen. Other topmost
    /// surfaces (the capture widget's watchdog) consult this so they do not re-assert
    /// themselves over the open menu.</summary>
    public bool IsContextMenuOpen => _activeWpfMenu is { IsVisible: true };

    public void CloseContextMenu()
    {
        _menu?.Close();
        try
        {
            _activeWpfMenu?.Close();
        }
        catch { }
    }

    public void UpdateRecordingState(bool isRecording, bool isPaused = false)
    {
        if (!isRecording)
            isPaused = false;

        if (isRecording == _isShowingRecording && isPaused == _isRecordingPaused)
            return;

        _isShowingRecording = isRecording;
        _isRecordingPaused = isPaused;

        if (isRecording)
        {
            _recordingIcon ??= CreateRecordingIcon();
            _notifyIcon.Text = FormatTrayTooltip();
            ApplyRecordingLedVisual();
        }
        else
        {
            StopRecordingBlink();
            _notifyIcon.Icon = _defaultIcon;
            _notifyIcon.Text = FormatTrayTooltip();
        }
    }

    private void ApplyRecordingLedVisual()
    {
        if (!_isShowingRecording)
            return;

        _recordingIcon ??= CreateRecordingIcon();

        if (_isRecordingPaused)
        {
            StopRecordingBlink();
            _blinkLedVisible = true;
            _notifyIcon.Icon = _recordingIcon;
            return;
        }

        _blinkLedVisible = true;
        _notifyIcon.Icon = _recordingIcon;
        EnsureRecordingBlinkTimer();
        _recordingBlinkTimer!.Start();
    }

    private void EnsureRecordingBlinkTimer()
    {
        if (_recordingBlinkTimer != null)
            return;

        var dispatcher = System.Windows.Application.Current?.Dispatcher ?? Dispatcher.CurrentDispatcher;
        _recordingBlinkTimer = new DispatcherTimer(DispatcherPriority.Background, dispatcher)
        {
            Interval = TimeSpan.FromMilliseconds(500)
        };
        _recordingBlinkTimer.Tick += OnRecordingBlinkTick;
    }

    private void OnRecordingBlinkTick(object? sender, EventArgs e)
    {
        if (!_isShowingRecording || _isRecordingPaused)
            return;

        _blinkLedVisible = !_blinkLedVisible;
        _notifyIcon.Icon = _blinkLedVisible
            ? (_recordingIcon ??= CreateRecordingIcon())
            : _defaultIcon;
    }

    private void StopRecordingBlink()
    {
        _recordingBlinkTimer?.Stop();
        _blinkLedVisible = true;
    }

    public void RefreshLocalization()
    {
        _notifyIcon.Text = _isShowingRecording
            ? T("CyberSnap recording - click to stop, right-click for menu")
            : T("CyberSnap - Left-click to activate / Right-click for menu");

        var oldMenu = _menu;
        _menu = CreateThemedMenu();
        _notifyIcon.ContextMenuStrip = null; // Use custom WPF menu instead
        oldMenu?.Dispose();
    }

    internal void RefreshUpdateBadge() => _activeWpfMenu?.RefreshUpdateBadge();

    private ContextMenuStrip CreateThemedMenu()
    {
        Theme.Refresh();
        var menu = WindowsMenuRenderer.Create(showImages: true, minWidth: WindowsMenuRenderer.DefaultWidth);
        bool isRec = Capture.RecordingForm.Current != null;

        var captureItem  = WindowsMenuRenderer.Item(T("Area capture"), HotkeyHint("rect"), "captureRect");
        var scrollItem   = WindowsMenuRenderer.Item(T("Scrolling capture"), HotkeyHint("_scrollCapture"), "scrollCapture");
        var ocrItem      = WindowsMenuRenderer.Item(T("Text extraction (OCR)"), HotkeyHint("_standaloneOcr"), "ocr");
        var scanItem     = WindowsMenuRenderer.Item(T("QR & Barcodes"), HotkeyHint("_standaloneScan"), "scan");
        var rulerItem    = WindowsMenuRenderer.Item(T("Ruler"), HotkeyHint("_standaloneRuler"), "ruler");
        var zoomItem     = WindowsMenuRenderer.Item(T("Zoom"), HotkeyHint("_standaloneZoom"), "zoom");
        zoomItem.Click += (_, _) => OnZoom?.Invoke();
        var pinItem = WindowsMenuRenderer.Item(T("Pin tool"), HotkeyHint("_standalonePin"), "pin");
        pinItem.Click += (_, _) => OnPin?.Invoke();

        ToolStripMenuItem? recordItem = null;
        ToolStripMenuItem? recordGifItem = null;

        if (isRec)
        {
            recordItem = WindowsMenuRenderer.Item(T("Stop recording"), null, "play", active: true, danger: true);
            recordItem.Click += (_, _) =>
            {
                if (Capture.RecordingForm.Current != null)
                    Capture.RecordingForm.Current.RequestStop();
            };
            _recordItem = recordItem;
        }
        else
        {
            recordItem = WindowsMenuRenderer.Item(T("Screen recorder (MP4)"), HotkeyHint("_record"), "record");
            recordItem.Click += (_, _) => OnRecordRequested?.Invoke(RecordingFormat.MP4);
            _recordItem = recordItem;

            recordGifItem = WindowsMenuRenderer.Item(T("Screen recorder (GIF)"), null, "recordGif");
            recordGifItem.Click += (_, _) => OnRecordRequested?.Invoke(RecordingFormat.GIF);
        }

        var annotationEditorItem = WindowsMenuRenderer.Item(T("Annotations Editor..."), iconId: "compose");
        var historyItem        = WindowsMenuRenderer.Item(T("Capture Gallery..."), iconId: "history");
        var settingsItem       = WindowsMenuRenderer.Item(T("Configuration..."), iconId: "gear");
        var quitItem           = WindowsMenuRenderer.Item(T("Exit"), iconId: "signOut", danger: true);

        captureItem.Click += (_, _) => OnCapture?.Invoke();
        ocrItem.Click     += (_, _) => OnStandaloneOcr?.Invoke();
        scanItem.Click    += (_, _) => OnStandaloneScan?.Invoke();
        rulerItem.Click   += (_, _) => OnRuler?.Invoke();
        var standaloneColorPickerItem = WindowsMenuRenderer.Item(T("Color picker"), HotkeyHint("_standaloneColorPicker"), "picker");
        standaloneColorPickerItem.Click += (_, _) => OnStandaloneColorPicker?.Invoke();

        scrollItem.Click   += (_, _) => OnScrollCapture?.Invoke();
        annotationEditorItem.Click += (_, _) => OnAnnotationEditor?.Invoke();
        historyItem.Click          += (_, _) => OnHistory?.Invoke();
        settingsItem.Click         += (_, _) => OnSettings?.Invoke();
        quitItem.Click             += (_, _) => OnQuit?.Invoke();

        // ── App header ──
        var headerLabel = new ToolStripLabel($"CyberSnap  {Services.UpdateService.GetCurrentVersionLabel()}")
        {
            ForeColor = UiChrome.SurfaceTextMuted,
            Font = UiChrome.ChromeFont(8.5f),
            Padding = new System.Windows.Forms.Padding(10, 12, 0, 2),
            AutoSize = true,
        };
        menu.Items.Add(headerLabel);
        menu.Items.Add(new ToolStripSeparator());

        menu.Items.Add(captureItem);
        menu.Items.Add(scrollItem);
        menu.Items.Add(recordItem);
        if (recordGifItem != null)
        {
            menu.Items.Add(recordGifItem);
        }
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(ocrItem);
        menu.Items.Add(scanItem);
        menu.Items.Add(standaloneColorPickerItem);
        menu.Items.Add(rulerItem);
        menu.Items.Add(zoomItem);
        menu.Items.Add(pinItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(annotationEditorItem);
        menu.Items.Add(historyItem);
        menu.Items.Add(settingsItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(quitItem);

        WindowsMenuRenderer.NormalizeItemWidths(menu);
        return menu;
    }

    private string? HotkeyHint(string toolId)
    {
        if (_settings == null) return null;
        var (mod, key) = _settings.GetToolHotkey(toolId);
        if (key == 0) return null;
        var parts = new System.Text.StringBuilder();
        if ((mod & Native.User32.MOD_CONTROL) != 0) parts.Append("Ctrl+");
        if ((mod & Native.User32.MOD_ALT) != 0) parts.Append("Alt+");
        if ((mod & Native.User32.MOD_SHIFT) != 0) parts.Append("Shift+");
        if ((mod & Native.User32.MOD_WIN) != 0) parts.Append("Win+");
        var keyName = ((System.Windows.Forms.Keys)key).ToString();
        keyName = keyName switch
        {
            "Oemtilde" or "OemTilde" => "`",
            "OemMinus" => "-",
            "Oemplus" or "OemPlus" => "=",
            "Snapshot" => "PrtSc",
            "Pause" => "Pause",
            "Cancel" => "Break",
            _ => keyName.Replace("Oem", "")
        };
        parts.Append(keyName);
        return parts.ToString();
    }

    private void RememberCaptureWindow(IntPtr hwnd)
    {
        if (_activeWpfMenu is { IsVisible: true } menu
            && new System.Windows.Interop.WindowInteropHelper(menu).Handle == hwnd)
            return;

        if (!WindowDetector.GetTrayCaptureBounds(hwnd).IsEmpty)
            _lastCaptureWindow = hwnd;
    }

    internal IntPtr ResolveCaptureTarget(IntPtr foreground)
    {
        RememberCaptureWindow(foreground);
        return WindowDetector.GetTrayCaptureBounds(_lastCaptureWindow).IsEmpty ? IntPtr.Zero : _lastCaptureWindow;
    }

    private void ShowMenu()
    {
        try
        {
            _foregroundWindowBeforeMenu = ResolveCaptureTarget(Native.User32.GetForegroundWindow());
            try
            {
                _activeWpfMenu?.Close();
            }
            catch { }

            // Capture physical cursor position immediately upon tray click
            var clickPoint = System.Windows.Forms.Cursor.Position;

            _activeWpfMenu = new TrayContextMenuWindow(this, clickPoint);
            _activeWpfMenu.Show();
        }
        catch (Exception ex)
        {
            AppDiagnostics.LogError("tray.showmenu", ex);
        }
    }

    public void TriggerCapture() => OnCapture?.Invoke();
    public void TriggerScrollCapture() => OnScrollCapture?.Invoke();
    public void TriggerRuler() => OnRuler?.Invoke();
    public void TriggerZoom() => OnZoom?.Invoke();
    public void TriggerPin() => OnPin?.Invoke();
    public void TriggerColorPicker() => OnStandaloneColorPicker?.Invoke();
    public void TriggerOcr() => OnStandaloneOcr?.Invoke();
    public void TriggerScan() => OnStandaloneScan?.Invoke();
    public void TriggerAnnotationEditor() => OnAnnotationEditor?.Invoke();
    public void TriggerSettings() => OnSettings?.Invoke();
    public void TriggerAchievements() => OnAchievements?.Invoke();
    public void TriggerFullscreen() => OnFullscreen?.Invoke();
    public void TriggerActiveWindow() => OnActiveWindow?.Invoke(_foregroundWindowBeforeMenu);
    public void TriggerRepeatLastArea() => OnRepeatLastArea?.Invoke();
    public void TriggerAbout() => OnAbout?.Invoke();
    public void TriggerHistory() => OnHistory?.Invoke();
    public void TriggerQuit() => OnQuit?.Invoke();
    public void TriggerRecord(RecordingFormat format) => OnRecordRequested?.Invoke(format);

    internal bool TryGetIconScreenRect(out System.Drawing.Rectangle rect)
        => WindowsNotificationArea.TryGetNotifyIconRect(_notifyIcon, out rect);

    private static string T(string text) => LocalizationService.Translate(text);

    // ── Tray icon ────────────────────────────────────────────────

    private static Icon CreateDefaultIcon()
    {
        Theme.Refresh();
        int size = SystemInformation.SmallIconSize.Width;
        if (size <= 0) size = 16;

        try
        {
            var icon = WindowIcons.WinForms(WindowIconKind.Main, size);
#if DEBUG
            var devIcon = DevTrayBadge.Apply(icon);
            icon.Dispose();
            return devIcon;
#else
            return icon;
#endif
        }
        catch
        {
            return CreateLogoIcon(recording: false);
        }
    }

    private static Icon CreateRecordingIcon()
    {
        Theme.Refresh();
        return CreateLogoIcon(recording: true);
    }

    private static Icon CreateLogoIcon(bool recording)
    {
        try
        {
            int size = SystemInformation.SmallIconSize.Width;
            if (size <= 0) size = 16;

            Icon baseIcon;
            try
            {
                baseIcon = WindowIcons.WinForms(WindowIconKind.Main, size);
            }
            catch
            {
                using var source = LoadTrayBitmap(size);
                baseIcon = CreateOwnedIcon(source);
            }

            var finalIcon = recording ? OverlayRecordingDot(baseIcon) : baseIcon;
#if DEBUG
            var devIcon = DevTrayBadge.Apply(finalIcon);
            finalIcon.Dispose();
            finalIcon = devIcon;
#endif
            return finalIcon;
        }
        catch
        {
            var fallback = CreateFallbackIcon(recording);
#if DEBUG
            var devFallback = DevTrayBadge.Apply(fallback);
            fallback.Dispose();
            fallback = devFallback;
#endif
            return fallback;
        }
    }

    private static Bitmap LoadTrayBitmap(int targetSize)
    {
        try
        {
            using var stream = WindowIcons.OpenIconStream(WindowIconKind.Main);
            using var buffer = new MemoryStream();
            stream.CopyTo(buffer);
            buffer.Position = 0;

            var decoder = BitmapDecoder.Create(buffer, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
            var frame = decoder.Frames
                .OrderBy(f => Math.Abs(f.PixelWidth - targetSize))
                .ThenByDescending(f => f.PixelWidth)
                .First();

            return BitmapSourceToGdiBitmap(frame, targetSize);
        }
        catch
        {
            using var source = LoadLogoBitmap();
            var target = new Bitmap(targetSize, targetSize, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using var g = Graphics.FromImage(target);
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.SmoothingMode = SmoothingMode.HighQuality;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.CompositingQuality = CompositingQuality.HighQuality;
            g.DrawImage(source, new Rectangle(0, 0, targetSize, targetSize));
            return target;
        }
    }

    private static Bitmap BitmapSourceToGdiBitmap(BitmapSource frame, int targetSize)
    {
        var converted = new FormatConvertedBitmap(frame, System.Windows.Media.PixelFormats.Bgra32, null, 0);
        int stride = converted.PixelWidth * 4;
        byte[] pixels = new byte[stride * converted.PixelHeight];
        converted.CopyPixels(pixels, stride, 0);

        var srcBmp = new Bitmap(converted.PixelWidth, converted.PixelHeight, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        var data = srcBmp.LockBits(new Rectangle(0, 0, converted.PixelWidth, converted.PixelHeight),
            System.Drawing.Imaging.ImageLockMode.WriteOnly, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        System.Runtime.InteropServices.Marshal.Copy(pixels, 0, data.Scan0, pixels.Length);
        srcBmp.UnlockBits(data);

        if (srcBmp.Width == targetSize && srcBmp.Height == targetSize)
            return srcBmp;

        var resized = new Bitmap(targetSize, targetSize, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(resized))
        {
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.SmoothingMode = SmoothingMode.HighQuality;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.CompositingQuality = CompositingQuality.HighQuality;
            g.DrawImage(srcBmp, new Rectangle(0, 0, targetSize, targetSize));
        }
        srcBmp.Dispose();
        return resized;
    }

    private static Bitmap LoadLogoBitmap()
    {
        var info = Application.GetResourceStream(new Uri("pack://application:,,,/Assets/CyberSnap_square.png", UriKind.Absolute));
        if (info == null)
            throw new InvalidOperationException("CyberSnap logo resource was not found.");

        var decoder = BitmapDecoder.Create(info.Stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
        var frame = decoder.Frames[0];
        var stride = frame.PixelWidth * 4;
        var pixels = new byte[stride * frame.PixelHeight];
        var converted = new FormatConvertedBitmap(frame, System.Windows.Media.PixelFormats.Bgra32, null, 0);
        converted.CopyPixels(pixels, stride, 0);

        var bitmap = new Bitmap(frame.PixelWidth, frame.PixelHeight, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        var data = bitmap.LockBits(new Rectangle(0, 0, frame.PixelWidth, frame.PixelHeight),
            System.Drawing.Imaging.ImageLockMode.WriteOnly, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        System.Runtime.InteropServices.Marshal.Copy(pixels, 0, data.Scan0, pixels.Length);
        bitmap.UnlockBits(data);

        return bitmap;
    }

    private static Icon OverlayRecordingDot(Icon baseIcon)
    {
        using var baseBmp = baseIcon.ToBitmap();
        var bmp = new Bitmap(baseBmp.Width, baseBmp.Height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(bmp);
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.CompositingQuality = CompositingQuality.HighQuality;
        g.DrawImage(baseBmp, 0, 0);

        int d = Math.Max(5, (int)Math.Round(Math.Min(bmp.Width, bmp.Height) * 0.34));
        int x = (bmp.Width - d) / 2;
        int y = (bmp.Height - d) / 2;
        using var white = new SolidBrush(UiChrome.OverlayWhite);
        g.FillEllipse(white, x - 1, y - 1, d + 2, d + 2);
        using var red = new SolidBrush(UiChrome.ToDrawingColor(Theme.StatusDanger));
        g.FillEllipse(red, x, y, d, d);
        var result = CreateOwnedIcon(bmp);
        baseIcon.Dispose();
        return result;
    }

    private static Icon CreateFallbackIcon(bool recording)
    {
        int size = SystemInformation.SmallIconSize.Width;
        if (size <= 0) size = 16;
        var strokeColor = Theme.IsDark ? UiChrome.OverlayWhite : UiChrome.OverlayBlack;
        var bmp = new Bitmap(size, size, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(bmp);
        g.Clear(UiChrome.Transparent);
        using var pen = new Pen(strokeColor, Math.Max(1.5f, size / 10f));
        g.SmoothingMode = SmoothingMode.AntiAlias;
        float half = size / 2f;
        g.DrawLine(pen, size * 0.18f, size * 0.12f, half, half);
        g.DrawLine(pen, size * 0.82f, size * 0.12f, half, half);
        g.DrawLine(pen, half, half, half, size * 0.88f);
        if (recording)
        {
            int d = Math.Max(5, (int)Math.Round(size * 0.34));
            int x = (size - d) / 2;
            int y = (size - d) / 2;
            using var halo = new SolidBrush(strokeColor);
            g.FillEllipse(halo, x - 1, y - 1, d + 2, d + 2);
            using var red = new SolidBrush(UiChrome.ToDrawingColor(Theme.StatusDanger));
            g.FillEllipse(red, x, y, d, d);
        }
        return CreateOwnedIcon(bmp);
    }

    private void RefreshTrayIconTheme()
    {
        _defaultIcon?.Dispose();
        _recordingIcon?.Dispose();
        _defaultIcon = CreateDefaultIcon();
        _recordingIcon = null;
        if (_isShowingRecording)
            ApplyRecordingLedVisual();
        else
            _notifyIcon.Icon = _defaultIcon;
    }

    private static Icon CreateOwnedIcon(Bitmap bitmap)
    {
        IntPtr hbmColor = bitmap.GetHbitmap(UiChrome.Transparent);
        IntPtr hbmMask = Native.Gdi32.CreateBitmap(bitmap.Width, bitmap.Height, 1, 1, IntPtr.Zero);

        var iconInfo = new Native.User32.ICONINFO
        {
            fIcon = true,
            xHotspot = 0,
            yHotspot = 0,
            hbmMask = hbmMask,
            hbmColor = hbmColor
        };

        IntPtr hIcon = Native.User32.CreateIconIndirect(ref iconInfo);

        Native.Gdi32.DeleteObject(hbmColor);
        Native.Gdi32.DeleteObject(hbmMask);

        if (hIcon == IntPtr.Zero)
        {
            var fallbackHandle = bitmap.GetHicon();
            try
            {
                return (Icon)Icon.FromHandle(fallbackHandle).Clone();
            }
            finally
            {
                Native.User32.DestroyIcon(fallbackHandle);
            }
        }

        try
        {
            return (Icon)Icon.FromHandle(hIcon).Clone();
        }
        finally
        {
            Native.User32.DestroyIcon(hIcon);
        }
    }

    public void Dispose()
    {
        if (_foregroundHook != IntPtr.Zero)
        {
            Native.User32.UnhookWinEvent(_foregroundHook);
            _foregroundHook = IntPtr.Zero;
        }
        StopRecordingBlink();
        if (_recordingBlinkTimer != null)
        {
            _recordingBlinkTimer.Tick -= OnRecordingBlinkTick;
            _recordingBlinkTimer = null;
        }
        _notifyIcon.Visible = false;
        _notifyIcon.ContextMenuStrip = null;
        _menu?.Dispose();
        try
        {
            _activeWpfMenu?.Close();
        }
        catch { }
        _notifyIcon.Dispose();
        _defaultIcon?.Dispose();
        _recordingIcon?.Dispose();
    }
}
