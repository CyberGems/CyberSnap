using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using CyberSnap.Helpers;
using CyberSnap.Services;
using UserControl = System.Windows.Controls.UserControl;
using MouseEventArgs = System.Windows.Input.MouseEventArgs;
using Point = System.Windows.Point;

namespace CyberSnap.UI.Controls;

public partial class MediaVolumeControl : UserControl
{
    public static readonly DependencyProperty VolumeProperty =
        DependencyProperty.Register(
            nameof(Volume),
            typeof(double),
            typeof(MediaVolumeControl),
            new FrameworkPropertyMetadata(1.0, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, OnVolumeChanged));

    public static readonly DependencyProperty IsExportMutedProperty =
        DependencyProperty.Register(
            nameof(IsExportMuted),
            typeof(bool),
            typeof(MediaVolumeControl),
            new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, OnMuteChanged));

    public static readonly DependencyProperty HasAudioTrackProperty =
        DependencyProperty.Register(
            nameof(HasAudioTrack),
            typeof(bool),
            typeof(MediaVolumeControl),
            new PropertyMetadata(true, OnHasAudioTrackChanged));

    public static readonly DependencyProperty InterfaceLanguageProperty =
        DependencyProperty.Register(
            nameof(InterfaceLanguage),
            typeof(string),
            typeof(MediaVolumeControl),
            new PropertyMetadata("en", OnInterfaceLanguageChanged));

    public static readonly RoutedEvent VolumeChangedEvent =
        EventManager.RegisterRoutedEvent(
            nameof(VolumeChanged),
            RoutingStrategy.Bubble,
            typeof(RoutedEventHandler),
            typeof(MediaVolumeControl));

    public static readonly RoutedEvent ExportMuteChangedEvent =
        EventManager.RegisterRoutedEvent(
            nameof(ExportMuteChanged),
            RoutingStrategy.Bubble,
            typeof(RoutedEventHandler),
            typeof(MediaVolumeControl));

    private bool _isTrackDrag;
    private bool _isSyncingSlider;
    private Border? _trackFill;

    public MediaVolumeControl()
    {
        InitializeComponent();
        RefreshThemeBrushes();
        UpdateSpeakerIcon();
        UpdateTooltips();
        SyncSlider();
    }

    public double Volume
    {
        get => (double)GetValue(VolumeProperty);
        set => SetValue(VolumeProperty, Math.Clamp(value, 0.0, 1.0));
    }

    public bool IsExportMuted
    {
        get => (bool)GetValue(IsExportMutedProperty);
        set => SetValue(IsExportMutedProperty, value);
    }

    public bool HasAudioTrack
    {
        get => (bool)GetValue(HasAudioTrackProperty);
        set => SetValue(HasAudioTrackProperty, value);
    }

    public string InterfaceLanguage
    {
        get => (string)GetValue(InterfaceLanguageProperty);
        set => SetValue(InterfaceLanguageProperty, value);
    }

    public event RoutedEventHandler VolumeChanged
    {
        add => AddHandler(VolumeChangedEvent, value);
        remove => RemoveHandler(VolumeChangedEvent, value);
    }

    public event RoutedEventHandler ExportMuteChanged
    {
        add => AddHandler(ExportMuteChangedEvent, value);
        remove => RemoveHandler(ExportMuteChangedEvent, value);
    }

    private static void OnVolumeChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is MediaVolumeControl control)
        {
            control.UpdateSpeakerIcon();
            control.UpdateTooltips();
            control.SyncSlider();
            control.RaiseEvent(new RoutedEventArgs(VolumeChangedEvent, control));
        }
    }

    private static void OnMuteChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is MediaVolumeControl control)
        {
            control.UpdateSpeakerIcon();
            control.UpdateTooltips();
            control.SyncSlider();
            control.RaiseEvent(new RoutedEventArgs(ExportMuteChangedEvent, control));
        }
    }

    private static void OnHasAudioTrackChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is MediaVolumeControl control)
        {
            control.UpdateAvailability();
            control.SyncSlider();
        }
    }

    private static void OnInterfaceLanguageChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is MediaVolumeControl control)
            control.UpdateTooltips();
    }

    public void SetGifMode()
    {
        HasAudioTrack = false;
        ToolTip = LocalizationService.Translate(InterfaceLanguage, "GIF files do not contain audio");
    }

    public void SetNoAudioMode()
    {
        HasAudioTrack = false;
        ToolTip = LocalizationService.Translate(InterfaceLanguage, "No audio track in this file");
    }

    private void UpdateAvailability()
    {
        Visibility = HasAudioTrack ? Visibility.Visible : Visibility.Collapsed;
        IsEnabled = HasAudioTrack;
    }

    private void UpdateSpeakerIcon()
    {
        if (IsExportMuted || Volume <= 0.001)
            SpeakerIcon.Text = "\uE74F";
        else if (Volume <= 0.33)
            SpeakerIcon.Text = "\uE992";
        else if (Volume <= 0.66)
            SpeakerIcon.Text = "\uE993";
        else
            SpeakerIcon.Text = "\uE767";
    }

    public void UpdateTooltips()
    {
        if (!HasAudioTrack)
            return;

        // Single tooltip for the whole control: slider and mute button share one
        // explanation so hovering either half never shows a partial story.
        ToolTip = LocalizationService.Translate(InterfaceLanguage, "Drag to adjust volume. The speaker button mutes; muted audio is excluded from exports.");
        MuteBtn.ToolTip = null;
        PillBorder.ToolTip = null;
        VolumeSlider.ToolTip = null;
    }

    public void RefreshThemeBrushes()
    {
        Resources["VolumeTrackFillBrush"] = Theme.Brush(Theme.Accent);
        Resources["VolumeTrackBgBrush"] = Theme.Brush(Theme.AccentSubtle);
        Resources["VolumeTrackMutedFillBrush"] = Theme.Brush(Theme.MediaVolumeMutedFill);
        Resources["VolumeTrackMutedBgBrush"] = Theme.Brush(Theme.MediaVolumeMutedBackground);
        Resources["VolumeTrackHoverBrush"] = Theme.Brush(Theme.MediaVolumeHoverBackground);
    }

    private void MuteBtn_Click(object sender, RoutedEventArgs e)
    {
        IsExportMuted = !IsExportMuted;
    }
    /// <summary>
    /// Shows the thumb at the start of the track while muted or without audio,
    /// and restores the remembered Volume when audio is active again.
    /// </summary>
    private void SyncSlider()
    {
        double display = IsExportMuted || !HasAudioTrack ? 0.0 : Volume;
        if (Math.Abs(VolumeSlider.Value - display) < 1e-6)
        {
            UpdateTrackFill();
            return;
        }

        _isSyncingSlider = true;
        try
        {
            VolumeSlider.Value = display;
        }
        finally
        {
            _isSyncingSlider = false;
        }
        UpdateTrackFill();
    }

    private void VolumeSlider_ValueChanged(object sender,
        RoutedPropertyChangedEventArgs<double> e)
    {
        if (_isSyncingSlider || !HasAudioTrack)
        {
            UpdateTrackFill();
            return;
        }

        double value = VolumeSlider.Value;

        // Dragging or clicking the track while muted unmutes at that position.
        if (IsExportMuted)
        {
            if (value <= 0.001)
            {
                UpdateTrackFill();
                return;
            }

            IsExportMuted = false;
        }

        if (Math.Abs(Volume - value) > 1e-6)
            Volume = value;

        UpdateTrackFill();
    }

    private void VolumeSlider_SizeChanged(object sender, SizeChangedEventArgs e) =>
        UpdateTrackFill();

    /// <summary>
    /// Sizes the fill so it ends exactly at the thumb center: travel runs from
    /// half a thumb (12px knob) to full width minus half a thumb. Computed here
    /// instead of trusting the Track decrease rect, which stopped 6px short.
    /// </summary>
    private void UpdateTrackFill()
    {
        _trackFill ??= VolumeSlider.Template?.FindName("TrackFill", VolumeSlider) as Border;
        if (_trackFill is null)
            return;

        // Template Grid carries Margin 6,0,8,0 around the full slider width.
        double display = VolumeSlider.Value;
        double gridW = Math.Max(0, VolumeSlider.ActualWidth - 14);
        double travel = Math.Max(0, gridW - 12);
        _trackFill.Width = display <= 0 || travel <= 0 ? 0 : 6 + display * travel;
    }

    private void VolumeSlider_PreviewMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left)
            return;

        if (IsInsideThumb(e.OriginalSource as DependencyObject))
        {
            _isTrackDrag = false;
            return;
        }

        if (TrySetVolumeFromMousePosition(e.GetPosition(VolumeSlider)))
        {
            e.Handled = true;
            _isTrackDrag = true;
            VolumeSlider.CaptureMouse();
        }
    }

    private void VolumeSlider_PreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (!_isTrackDrag || e.LeftButton != MouseButtonState.Pressed)
            return;

        TrySetVolumeFromMousePosition(e.GetPosition(VolumeSlider));
        e.Handled = true;
    }

    private void VolumeSlider_PreviewMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (_isTrackDrag && VolumeSlider.IsMouseCaptured)
            VolumeSlider.ReleaseMouseCapture();

        _isTrackDrag = false;
    }

    private bool TrySetVolumeFromMousePosition(Point position)
    {
        double width = VolumeSlider.ActualWidth;
        if (width <= 1)
            return false;

        const double thumbRadius = 6;
        double trackStart = thumbRadius;
        double trackEnd = width - thumbRadius;
        double trackWidth = trackEnd - trackStart;
        if (trackWidth <= 0)
            return false;

        double ratio = Math.Clamp((position.X - trackStart) / trackWidth, 0.0, 1.0);
        VolumeSlider.Value = VolumeSlider.Minimum + ratio * (VolumeSlider.Maximum - VolumeSlider.Minimum);
        return true;
    }

    private static bool IsInsideThumb(DependencyObject? source)
    {
        while (source != null)
        {
            if (source is Thumb)
                return true;

            source = VisualTreeWalk.GetParent(source);
        }

        return false;
    }
}
