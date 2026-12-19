using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using CyberSnap.Helpers;
using CyberSnap.Models;
using CyberSnap.Native;
using CyberSnap.Services;
using Forms = System.Windows.Forms;
using WpfButton = System.Windows.Controls.Button;
using WpfKeyEventArgs = System.Windows.Input.KeyEventArgs;
using WpfTextBox = System.Windows.Controls.TextBox;
using WpfOrientation = System.Windows.Controls.Orientation;
using WpfHorizontalAlignment = System.Windows.HorizontalAlignment;
using WpfFontFamily = System.Windows.Media.FontFamily;
using MediaColor = System.Windows.Media.Color;

namespace CyberSnap.UI;

public partial class ShortcutsWindow : Window
{
    private const double DesignCardWidth = 596;
    private const double DesignCardHeight = 576;

    private readonly SettingsService _settingsService;
    private IReadOnlyList<ShortcutGroup> _groups = Array.Empty<ShortcutGroup>();
    private bool _suppressSearchChange;
    private bool _hostActive;
    private Rect _hostBounds;

    public ShortcutsWindow(SettingsService settingsService, Window? owner = null, IntPtr ownerHandle = default)
    {
        _settingsService = settingsService;
        InitializeComponent();
        CyberSnapWindowChrome.Apply(this);
        if (owner is not null || ownerHandle != IntPtr.Zero)
            ConfigureHost(owner, ownerHandle);
        Theme.Refresh();
        Theme.ApplyTo(Resources);
        if (Application.Current is { } app)
            Theme.ApplyTo(app.Resources);
        Theme.ModeChanged += OnThemeModeChanged;
        ApplyThemeColors();
        ApplyLocalization();
        _groups = ShortcutsCatalog.Build(_settingsService.Settings);
        RenderGroups(string.Empty);
        Closed += (_, _) => Theme.ModeChanged -= OnThemeModeChanged;
    }

    internal void ConfigureHost(Window? owner, IntPtr ownerHandle)
    {
        var bounds = ResolveHostBounds(owner, ownerHandle);
        _hostActive = true;
        _hostBounds = bounds;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Left = bounds.Left;
        Top = bounds.Top;
        Width = Math.Max(260, bounds.Width);
        Height = Math.Max(240, bounds.Height);
        MinWidth = 0;
        MinHeight = 0;
        CardFrame.Margin = new Thickness(0);
    }

    private static Rect ResolveHostBounds(Window? owner, IntPtr ownerHandle)
    {
        var handle = ownerHandle;
        if (handle == IntPtr.Zero && owner is { IsVisible: true })
            handle = new WindowInteropHelper(owner).Handle;
        if (handle != IntPtr.Zero && User32.GetWindowRect(handle, out var native))
        {
            var rect = native.ToRectangle();
            if (rect.Width >= 120 && rect.Height >= 120)
            {
                var screen = Forms.Screen.FromHandle(handle);
                var center = new System.Drawing.Point(
                    screen.Bounds.Left + screen.Bounds.Width / 2,
                    screen.Bounds.Top + screen.Bounds.Height / 2);
                return PopupWindowHelper.PhysicalPixelsToDips(rect, center);
            }
        }
        if (owner is { IsVisible: true } && owner.ActualWidth >= 120 && owner.ActualHeight >= 120)
            return new Rect(owner.Left, owner.Top, owner.ActualWidth, owner.ActualHeight);
        return PopupWindowHelper.ScreenWorkingAreaToDips(Forms.Screen.FromPoint(Forms.Cursor.Position));
    }

    internal void FocusSearch()
    {
        SearchBox.Focus();
        Keyboard.Focus(SearchBox);
    }

    internal void ApplyThemeColors()
    {
        Theme.Refresh();
        Theme.ApplyTo(Resources);
        if (Application.Current is { } app)
            Theme.ApplyTo(app.Resources);
        OuterBorder.Background = Theme.Brush(Theme.BgPrimary);
        OuterBorder.BorderBrush = Theme.Brush(Theme.WindowBorder);
        var alpha = (byte)Math.Round(ModalBackdrop.DimAlpha * 255);
        Veil.Background = new SolidColorBrush(MediaColor.FromArgb(alpha, 0, 0, 0));
        Icon = WindowIcons.Wpf(WindowIconKind.Main);
        Foreground = Theme.Brush(Theme.TextPrimary);
        UiScale.ApplyToWindow(this, CardFrame, scaleWindowBounds: !_hostActive);
        if (_hostActive)
        {
            Left = _hostBounds.Left;
            Top = _hostBounds.Top;
            Width = Math.Max(260, _hostBounds.Width);
            Height = Math.Max(240, _hostBounds.Height);
            MinWidth = 0;
            MinHeight = 0;
            CardFrame.Margin = new Thickness(0);
            ApplyHostCardSize();
        }
        else
        {
            CardFrame.Margin = new Thickness(12);
            CardFrame.Width = DesignCardWidth;
            CardFrame.Height = DesignCardHeight;
        }
    }

    private void ApplyHostCardSize()
    {
        if (!_hostActive)
            return;
        var scale = UiScale.Normalize(UiScale.Current);
        var maxBaseWidth = Math.Max(220, (_hostBounds.Width - 32) / scale);
        var maxBaseHeight = Math.Max(200, (_hostBounds.Height - 32) / scale);
        CardFrame.Width = Math.Min(DesignCardWidth, maxBaseWidth);
        CardFrame.Height = Math.Min(DesignCardHeight, maxBaseHeight);
    }

    private void OnThemeModeChanged()
    {
        Dispatcher.BeginInvoke(new Action(ApplyThemeColors), DispatcherPriority.Background);
    }

    internal void ApplyLocalization()
    {
        var language = _settingsService.Settings.InterfaceLanguage;
        LocalizationService.ApplyCurrentCulture(language);
        LocalizationService.ApplyTo(this, language);
        WindowTitles.ApplyTaskbar(this, WindowTitles.Shortcuts, language);
        HeaderIcon.ToolTip = HotkeyToolTipContent.WithShortcut(
            LocalizationService.Translate("Open the keyboard shortcuts sheet"), "Ctrl+/");
        AutomationProperties.SetName(SearchBox, LocalizationService.Translate("Search shortcuts..."));
        AutomationProperties.SetName(ClearSearchBtn, LocalizationService.Translate("Clear search"));
        AutomationProperties.SetName(CloseBtn, LocalizationService.Translate("Close"));
        AutomationProperties.SetName(FooterCloseBtn, LocalizationService.Translate("Close"));
    }

    private void Window_Loaded(object sender, RoutedEventArgs e)
    {
        if (!_hostActive)
            FitToWorkArea(ResolveTargetScreen());
        Dispatcher.BeginInvoke(new Action(() =>
        {
            if (IsLoaded)
                FocusSearch();
        }), DispatcherPriority.Input);
    }

    private Forms.Screen ResolveTargetScreen()
    {
        if (Owner is { IsVisible: true } owner)
        {
            var handle = new WindowInteropHelper(owner).Handle;
            if (handle != IntPtr.Zero)
                return Forms.Screen.FromHandle(handle);
        }

        var helper = new WindowInteropHelper(this);
        if (helper.Owner != IntPtr.Zero)
            return Forms.Screen.FromHandle(helper.Owner);
        return Forms.Screen.FromPoint(Forms.Cursor.Position);
    }

    internal void FitToWorkArea(Forms.Screen screen)
    {
        var work = PopupWindowHelper.ScreenWorkingAreaToDips(screen);
        const double gap = 24;
        var maxWidth = Math.Max(260, work.Width - gap);
        var maxHeight = Math.Max(240, work.Height - gap);
        MinWidth = Math.Min(MinWidth, maxWidth);
        MinHeight = Math.Min(MinHeight, maxHeight);
        Width = Math.Min(Width, maxWidth);
        Height = Math.Min(Height, maxHeight);
        var scale = UiScale.Normalize(UiScale.Current);
        CardFrame.Width = Math.Min(DesignCardWidth, Math.Max(220, (Width - 24) / scale));
        CardFrame.Height = Math.Min(DesignCardHeight, Math.Max(200, (Height - 24) / scale));
        Left = work.Left + Math.Max(0, (work.Width - Width) / 2);
        Top = work.Top + Math.Max(0, (work.Height - Height) / 2);

        var bounds = screen.Bounds;
        PopupWindowHelper.CenterWindowOnPhysicalMonitor(this, new System.Drawing.Point(
            bounds.Left + bounds.Width / 2,
            bounds.Top + bounds.Height / 2));
    }

    private void Window_PreviewKeyDown(object sender, WpfKeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            if (!string.IsNullOrEmpty(SearchBox.Text))
                ClearSearch(focusField: true);
            else
                Close();
            return;
        }

        if (e.Key == Key.Tab)
        {
            var focusables = new List<UIElement> { SearchBox };
            if (ClearSearchBtn.Visibility == Visibility.Visible)
                focusables.Add(ClearSearchBtn);
            focusables.Add(CloseBtn);
            focusables.Add(FooterCloseBtn);
            var focused = FocusManager.GetFocusedElement(this) as UIElement;
            var index = focused is null ? -1 : focusables.IndexOf(focused);
            var delta = (Keyboard.Modifiers & ModifierKeys.Shift) != 0 ? -1 : 1;
            var next = index < 0 ? 0 : (index + delta + focusables.Count) % focusables.Count;
            focusables[next].Focus();
            if (focusables[next] is WpfTextBox)
                Keyboard.Focus(focusables[next]);
            e.Handled = true;
        }
    }

    private void Veil_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left)
            return;
        e.Handled = true;
        Close();
    }

    private void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (_hostActive)
            return;
        if (e.ChangedButton != MouseButton.Left || e.Handled)
            return;
        if (e.OriginalSource is DependencyObject source && FindButtonAncestor(source) != null)
            return;
        if (e.ButtonState != MouseButtonState.Pressed)
            return;
        try { DragMove(); }
        catch { }
    }

    private static WpfButton? FindButtonAncestor(DependencyObject source)
    {
        var current = source;
        while (current is not null)
        {
            if (current is WpfButton button)
                return button;
            current = current is Visual or System.Windows.Media.Media3D.Visual3D
                ? VisualTreeHelper.GetParent(current)
                : LogicalTreeHelper.GetParent(current);
        }
        return null;
    }

    private void CloseBtn_Click(object sender, RoutedEventArgs e) => Close();

    private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_suppressSearchChange)
            return;
        UpdateSearchChrome();
        RenderGroups(SearchBox.Text ?? string.Empty);
        if (!string.IsNullOrEmpty(SearchBox.Text))
            GroupsScroll.ScrollToTop();
    }

    private void ClearSearchBtn_Click(object sender, RoutedEventArgs e) => ClearSearch(focusField: true);

    internal void ClearSearch(bool focusField)
    {
        _suppressSearchChange = true;
        SearchBox.Text = string.Empty;
        _suppressSearchChange = false;
        UpdateSearchChrome();
        RenderGroups(string.Empty);
        if (focusField)
        {
            SearchBox.Focus();
            SearchBox.SelectAll();
        }
    }

    private void UpdateSearchChrome()
    {
        var hasText = !string.IsNullOrEmpty(SearchBox.Text);
        SearchPlaceholder.Visibility = hasText ? Visibility.Collapsed : Visibility.Visible;
        ClearSearchBtn.Visibility = hasText ? Visibility.Visible : Visibility.Collapsed;
    }

    private void RenderGroups(string query)
    {
        var filtered = ShortcutsCatalog.Filter(_groups, query);
        GroupsPanel.Children.Clear();
        var empty = filtered.Count == 0;
        EmptyText.Visibility = empty ? Visibility.Visible : Visibility.Collapsed;
        GroupsScroll.Visibility = empty ? Visibility.Collapsed : Visibility.Visible;
        if (empty)
            return;

        var firstGroup = true;
        foreach (var group in filtered)
        {
            var header = new TextBlock
            {
                Text = group.Label,
                FontSize = 12,
                FontWeight = FontWeights.Bold,
                Margin = new Thickness(0, firstGroup ? 6 : 14, 0, 5)
            };
            header.SetResourceReference(TextBlock.ForegroundProperty, "ThemeAccentBrush");
            GroupsPanel.Children.Add(header);
            firstGroup = false;

            foreach (var row in group.Rows)
                GroupsPanel.Children.Add(BuildRow(row));
        }
    }

    private Border BuildRow(ShortcutRow entry)
    {
        var line = new Grid { Margin = new Thickness(0, 7, 0, 7) };
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var label = new TextBlock
        {
            Text = entry.Label,
            FontSize = 12.5,
            TextWrapping = TextWrapping.Wrap,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 14, 0)
        };
        label.SetResourceReference(TextBlock.ForegroundProperty, "ThemeTextPrimaryBrush");
        Grid.SetColumn(label, 0);
        line.Children.Add(label);

        var trail = new WrapPanel
        {
            Orientation = WpfOrientation.Horizontal,
            HorizontalAlignment = WpfHorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center
        };
        if (entry.Chords.Count == 0)
        {
            var empty = new TextBlock
            {
                Text = entry.EmptyLabel ?? string.Empty,
                FontSize = 11.5,
                VerticalAlignment = VerticalAlignment.Center
            };
            empty.SetResourceReference(TextBlock.ForegroundProperty, "ThemeTextSecondaryBrush");
            trail.Children.Add(empty);
        }
        else
        {
            for (var i = 0; i < entry.Chords.Count; i++)
            {
                if (i > 0)
                {
                    var separator = new TextBlock
                    {
                        Text = "/",
                        FontSize = 10,
                        VerticalAlignment = VerticalAlignment.Center,
                        Margin = new Thickness(5, 0, 5, 0)
                    };
                    separator.SetResourceReference(TextBlock.ForegroundProperty, "ThemeTextSecondaryBrush");
                    trail.Children.Add(separator);
                }
                trail.Children.Add(BuildChip(entry.Chords[i]));
            }
        }
        Grid.SetColumn(trail, 1);
        line.Children.Add(trail);

        var chips = entry.Chords.Count > 0
            ? string.Join(" / ", entry.Chords)
            : entry.EmptyLabel ?? string.Empty;
        AutomationProperties.SetName(line, string.IsNullOrEmpty(chips) ? entry.Label : $"{entry.Label}, {chips}");

        var row = new Border
        {
            BorderThickness = new Thickness(0, 0, 0, 1),
            Padding = new Thickness(0, 1, 0, 1),
            Child = line
        };
        row.SetResourceReference(Border.BorderBrushProperty, "ThemeSeparatorBrush");
        return row;
    }

    private Border BuildChip(string chord)
    {
        var chip = new Border { Style = (Style)FindResource("ShortcutKeyChip") };
        var text = new TextBlock
        {
            Text = chord,
            FontFamily = new WpfFontFamily("Cascadia Mono, Consolas"),
            FontSize = 10.5,
            FontWeight = FontWeights.SemiBold,
            HorizontalAlignment = WpfHorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        text.SetResourceReference(TextBlock.ForegroundProperty, "ThemeTextPrimaryBrush");
        chip.Child = text;
        return chip;
    }
}
