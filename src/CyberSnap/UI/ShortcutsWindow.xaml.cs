using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using CyberSnap.Helpers;
using CyberSnap.Models;
using CyberSnap.Services;
using Forms = System.Windows.Forms;
using WpfButton = System.Windows.Controls.Button;
using WpfKeyEventArgs = System.Windows.Input.KeyEventArgs;
using WpfTextBox = System.Windows.Controls.TextBox;
using WpfOrientation = System.Windows.Controls.Orientation;
using WpfHorizontalAlignment = System.Windows.HorizontalAlignment;
using WpfFontFamily = System.Windows.Media.FontFamily;

namespace CyberSnap.UI;

public partial class ShortcutsWindow : Window
{
    private readonly SettingsService _settingsService;
    private readonly Window? _anchorWindow;
    private readonly IntPtr _anchorHandle;
    private IReadOnlyList<ShortcutGroup> _groups = Array.Empty<ShortcutGroup>();
    private bool _suppressSearchChange;

    public ShortcutsWindow(SettingsService settingsService, Window? anchorWindow = null, IntPtr anchorHandle = default)
    {
        _settingsService = settingsService;
        _anchorWindow = anchorWindow;
        _anchorHandle = anchorHandle;
        InitializeComponent();
        CyberSnapWindowChrome.Apply(this);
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
        Icon = WindowIcons.Wpf(WindowIconKind.Main);
        Foreground = Theme.Brush(Theme.TextPrimary);
        UiScale.ApplyToWindow(this, OuterBorder, scaleWindowBounds: true);
    }

    private void OnThemeModeChanged()
    {
        Dispatcher.BeginInvoke(new Action(ApplyThemeColors), DispatcherPriority.Background);
    }

    internal void ApplyLocalization()
    {
        var language = _settingsService.Settings.InterfaceLanguage;
        LocalizationService.ApplyCurrentCulture(language);
        if (OuterBorder.Child is DependencyObject content)
            LocalizationService.ApplyTo(content, language);
        WindowTitles.ApplyTaskbar(this, WindowTitles.Shortcuts, language);
        AutomationProperties.SetName(SearchBox, LocalizationService.Translate("Search shortcuts..."));
        AutomationProperties.SetName(ClearSearchBtn, LocalizationService.Translate("Clear search"));
        AutomationProperties.SetName(CloseBtn, LocalizationService.Translate("Close"));
        AutomationProperties.SetName(FooterSettingsBtn, LocalizationService.Translate("Keyboard settings"));
        AutomationProperties.SetName(FooterCloseBtn, LocalizationService.Translate("Close"));
    }

    private void Window_Loaded(object sender, RoutedEventArgs e)
    {
        FitToWorkArea(ResolveTargetScreen());
        Dispatcher.BeginInvoke(new Action(() =>
        {
            if (IsLoaded)
                FocusSearch();
        }), DispatcherPriority.Input);
    }

    private Forms.Screen ResolveTargetScreen()
    {
        if (_anchorWindow is not null)
        {
            var handle = new WindowInteropHelper(_anchorWindow).Handle;
            if (handle != IntPtr.Zero)
                return Forms.Screen.FromHandle(handle);
        }

        if (_anchorHandle != IntPtr.Zero)
            return Forms.Screen.FromHandle(_anchorHandle);
        return Forms.Screen.FromPoint(Forms.Cursor.Position);
    }

    internal void FitToWorkArea(Forms.Screen screen)
    {
        var work = PopupWindowHelper.ScreenWorkingAreaToDips(screen);
        const double gap = 24;
        var maxWidth = Math.Max(360, work.Width - gap);
        var maxHeight = Math.Max(300, work.Height - gap);
        MinWidth = Math.Min(MinWidth, maxWidth);
        MinHeight = Math.Min(MinHeight, maxHeight);
        Width = Math.Min(Width, maxWidth);
        Height = Math.Min(Height, maxHeight);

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
            // The shortcut list has no focusable rows of its own; focusing the
            // scroller lets the keyboard scroll it with arrows and Page Up/Down.
            focusables.Add(GroupsScroll);
            focusables.Add(FooterSettingsBtn);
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

    private void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left || e.Handled)
            return;
        if (e.OriginalSource is DependencyObject source && FindButtonAncestor(source) != null)
            return;
        if (e.ClickCount == 2)
        {
            WindowState = WindowState == WindowState.Maximized
                ? WindowState.Normal
                : WindowState.Maximized;
            e.Handled = true;
            return;
        }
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

    private void FooterSettingsBtn_Click(object sender, RoutedEventArgs e)
    {
        if (Application.Current is CyberSnap.App app)
            app.ShowSettings("hotkeys");
    }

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
