using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using CyberSnap.Helpers;
using CyberSnap.Models;
using CyberSnap.Services;
using CyberSnap.UI;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;
using MouseEventArgs = System.Windows.Input.MouseEventArgs;
using UserControl = System.Windows.Controls.UserControl;

namespace CyberSnap.UI.Controls;

public partial class CyberSnapTitleBar : UserControl
{
    public static readonly DependencyProperty TitleProperty =
        DependencyProperty.Register(
            nameof(Title),
            typeof(string),
            typeof(CyberSnapTitleBar),
            new PropertyMetadata(string.Empty, OnTitleChanged));

    public static readonly DependencyProperty IconKindProperty =
        DependencyProperty.Register(
            nameof(IconKind),
            typeof(BrandIconKind),
            typeof(CyberSnapTitleBar),
            new PropertyMetadata(BrandIconKind.Main, OnIconKindChanged));

    public static readonly DependencyProperty ShowPinButtonProperty =
        DependencyProperty.Register(
            nameof(ShowPinButton),
            typeof(bool),
            typeof(CyberSnapTitleBar),
            new PropertyMetadata(false, OnShowPinButtonChanged));

    public static readonly DependencyProperty IsPinActiveProperty =
        DependencyProperty.Register(
            nameof(IsPinActive),
            typeof(bool),
            typeof(CyberSnapTitleBar),
            new PropertyMetadata(false, OnIsPinActiveChanged));

    public static readonly DependencyProperty CloseToolTipProperty =
        DependencyProperty.Register(
            nameof(CloseToolTip),
            typeof(string),
            typeof(CyberSnapTitleBar),
            new PropertyMetadata(null, OnCloseToolTipChanged));

    public static readonly DependencyProperty CloseShortcutProperty =
        DependencyProperty.Register(
            nameof(CloseShortcut),
            typeof(string),
            typeof(CyberSnapTitleBar),
            new PropertyMetadata("Alt+F4", OnCloseToolTipChanged));

    public event EventHandler? CloseRequested;
    public event EventHandler? PinRequested;

    private Window? _subscribedWindow;
    private readonly DispatcherTimer _titleClickTimer = new(DispatcherPriority.Input);
    private System.Windows.Point? _titlePress;
    private long _titlePressedAt;
    /// <summary>
    /// Explicit open tracking per burger menu. ContextMenu.IsOpen alone is not reliable:
    /// the popup can die silently (activation shifts, topmost overlays) without Closed
    /// firing, leaving IsOpen stale-false so the next press wrongly reopens ("refresh").
    /// These flags are set only in Opened and cleared in Closed or on our own close path,
    /// and every toggle defensively closes first so ghosts can never stack.
    /// </summary>
    private bool _burgerMenuOpen;
    private bool _actionMenuOpen;
    /// <summary>Suite gesture for the title-bar More menu, matching CyberWall/CyberManager.</summary>
    internal const string MoreMenuShortcut = "Alt+M";
    /// <summary>Suite gesture for About: the branding itself opens it, matching CyberWall/CyberManager.</summary>
    internal const string AboutShortcut = "F1";

    public CyberSnapTitleBar()
    {
        InitializeComponent();
        _titleClickTimer.Tick += (_, _) =>
        {
            _titleClickTimer.Stop();
            if (OwnerWindow is { IsActive: true })
                OpenTitleAbout();
        };
        AttachTactileFeedback();
        Loaded += (s, e) =>
        {
            if (OwnerWindow is { } window)
            {
                if (_subscribedWindow != window)
                {
                    if (_subscribedWindow != null)
                    {
                        _subscribedWindow.StateChanged -= Window_StateChanged;
                    }
                    _subscribedWindow = window;
                    _subscribedWindow.StateChanged += Window_StateChanged;
                    _subscribedWindow.PreviewKeyDown += Window_PreviewKeyDown;
                }
            }
            TitleText.Text = WindowTitles.FeatureTitle(Title);
            bool opensAbout = OwnerWindow is not AboutWindow;
            TitleAboutButton.IsHitTestVisible = opensAbout;
            TitleAboutButton.Focusable = opensAbout;
            RefreshIcons();
        };
        Unloaded += (s, e) =>
        {
            _titleClickTimer.Stop();
            if (_subscribedWindow != null)
            {
                _subscribedWindow.StateChanged -= Window_StateChanged;
                _subscribedWindow.PreviewKeyDown -= Window_PreviewKeyDown;
                _subscribedWindow = null;
            }
        };
        IsVisibleChanged += (_, _) => RefreshIcons();
    }

    private void Window_StateChanged(object? sender, EventArgs e)
    {
        RefreshIcons();
    }

    /// <summary>
    /// Alt+M opens the same More menu the title-bar button shows, so the button carries a
    /// real gesture next to its label instead of a decorative keycap.
    /// </summary>
    private void Window_PreviewKeyDown(object? sender, KeyEventArgs e)
    {
        bool altM = Keyboard.Modifiers == ModifierKeys.Alt
            && (e.Key == Key.M || (e.Key == Key.System && e.SystemKey == Key.M));
        if (altM && ToggleMoreMenuFromKeyboard())
            e.Handled = true;

        // Suite gesture for About. The About window itself has no branding action,
        // so it keeps F1 unhandled instead of reopening itself.
        bool f1 = Keyboard.Modifiers == ModifierKeys.None
            && (e.Key == Key.F1 || (e.Key == Key.System && e.SystemKey == Key.F1));
        if (f1 && OwnerWindow is not AboutWindow)
        {
            OpenTitleAbout();
            e.Handled = true;
        }

        bool shortcuts = Keyboard.Modifiers == ModifierKeys.Control
            && e.Key is Key.OemQuestion or Key.Divide;
        if (shortcuts)
        {
            (Application.Current as App)?.ShowShortcuts(OwnerWindow);
            e.Handled = true;
        }
    }

    /// <summary>Opens or closes whichever More menu this title bar hosts (burger or History's).</summary>
    private bool ToggleMoreMenuFromKeyboard()
    {
        if (BurgerBtn.Visibility == Visibility.Visible && BurgerBtn.ContextMenu is not null)
        {
            bool wasOpen = _burgerMenuOpen;
            ToggleTitleMenu(BurgerBtn.ContextMenu, BurgerBtn, ref _burgerMenuOpen);
            if (wasOpen)
                ApplyButtonHoverVisual(BurgerBtn, true);
            return true;
        }

        if (ActionBtn.Visibility == Visibility.Visible && ActionBtn.ContextMenu is not null)
        {
            bool wasOpen = _actionMenuOpen;
            ToggleTitleMenu(ActionBtn.ContextMenu, ActionBtn, ref _actionMenuOpen);
            if (wasOpen)
                ApplyButtonHoverVisual(ActionBtn, true);
            return true;
        }

        return false;
    }

    public string Title
    {
        get => (string)GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    private static void OnTitleChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is CyberSnapTitleBar { TitleText: { } text })
            text.Text = WindowTitles.FeatureTitle((string)e.NewValue);
    }

    public bool ShowPinButton
    {
        get => (bool)GetValue(ShowPinButtonProperty);
        set => SetValue(ShowPinButtonProperty, value);
    }

    public bool IsPinActive
    {
        get => (bool)GetValue(IsPinActiveProperty);
        set => SetValue(IsPinActiveProperty, value);
    }

    public string CloseToolTip
    {
        get => (string)GetValue(CloseToolTipProperty);
        set => SetValue(CloseToolTipProperty, value);
    }

    /// <summary>Keycap shown in the close tooltip. Windows that close with their own
    /// gesture (Preview uses Esc to discard) override the Alt+F4 default.</summary>
    public string CloseShortcut
    {
        get => (string)GetValue(CloseShortcutProperty);
        set => SetValue(CloseShortcutProperty, value);
    }

    private static void OnShowPinButtonChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is CyberSnapTitleBar tb && tb.PinBtn != null)
            tb.PinBtn.Visibility = (bool)e.NewValue ? Visibility.Visible : Visibility.Collapsed;
    }

    private static void OnCloseToolTipChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is CyberSnapTitleBar tb && tb.CloseBtn != null)
            tb.CloseBtn.ToolTip = ResolveCloseToolTip(tb);
    }

    private static object ResolveCloseToolTip(CyberSnapTitleBar tb)
    {
        string label = !string.IsNullOrEmpty(tb.CloseToolTip)
            ? Services.LocalizationService.Translate(tb.CloseToolTip)
            : Services.LocalizationService.Translate("Close");
        string shortcut = string.IsNullOrWhiteSpace(tb.CloseShortcut) ? "Alt+F4" : tb.CloseShortcut;
        return HotkeyToolTipContent.WithShortcut(label, shortcut);
    }

    /// <summary>
    /// Re-applies the localized title-bar button tooltips. Called by owner windows
    /// after a language switch, since LocalizationService.ApplyTo caches the
    /// already-translated tooltip strings as their translation source.
    /// </summary>
    public void RefreshTooltips()
    {
        string? aboutHint = OwnerWindow is AboutWindow ? null : LocalizationService.Translate(WindowTitles.AboutTooltip);
        TitleAboutButton.ToolTip = aboutHint is null
            ? null
            : HotkeyToolTipContent.WithShortcut(aboutHint, AboutShortcut);
        System.Windows.Automation.AutomationProperties.SetHelpText(TitleAboutButton, aboutHint ?? string.Empty);
        bool isMaximized = OwnerWindow?.WindowState == WindowState.Maximized;
        // While maximized Win+Down restores the window, so the minimize button
        // shows no shortcut chip in that state.
        MinimizeBtn.ToolTip = isMaximized
            ? Services.LocalizationService.Translate("Minimize")
            : HotkeyToolTipContent.WithShortcut(Services.LocalizationService.Translate("Minimize"), "Win+↓");
        MaximizeBtn.ToolTip = HotkeyToolTipContent.WithShortcut(
            Services.LocalizationService.Translate(isMaximized ? "Restore" : "Maximize"),
            isMaximized ? "Win+↓" : "Win+↑");
        CloseBtn.ToolTip = ResolveCloseToolTip(this);
        AnnotationBtn.ToolTip = Services.LocalizationService.Translate("Annotations Editor");
        // Menu and window controls are real buttons; give them the localized name a
        // screen reader announces (the tooltip carries a shortcut chip, not a name).
        var automation = System.Windows.Automation.AutomationProperties.NameProperty;
        MinimizeBtn.SetValue(automation, Services.LocalizationService.Translate("Minimize"));
        MaximizeBtn.SetValue(automation, Services.LocalizationService.Translate(isMaximized ? "Restore" : "Maximize"));
        CloseBtn.SetValue(automation, Services.LocalizationService.Translate("Close"));
        BurgerBtn.SetValue(automation, Services.LocalizationService.Translate("More"));
        ActionBtn.SetValue(automation, Services.LocalizationService.Translate("More"));
        AnnotationBtn.SetValue(automation, Services.LocalizationService.Translate("Annotations Editor"));
        ApplyTooltipPlacement(MinimizeBtn);
        ApplyTooltipPlacement(MaximizeBtn);
        ApplyTooltipPlacement(CloseBtn);
        ApplyTooltipPlacement(AnnotationBtn);
    }

    /// <summary>Anchor a title-bar button tooltip above the button instead of WPF's default
    /// cursor-relative placement (tips drifted under the pointer and could spill off-window
    /// on long texts).</summary>
    private static void ApplyTooltipPlacement(FrameworkElement element)
    {
        System.Windows.Controls.ToolTipService.SetPlacement(element, System.Windows.Controls.Primitives.PlacementMode.Top);
        System.Windows.Controls.ToolTipService.SetPlacementTarget(element, element);
        System.Windows.Controls.ToolTipService.SetVerticalOffset(element, -6);
    }

    private static void OnIsPinActiveChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is CyberSnapTitleBar tb) tb.RefreshPinIcon();
    }

    /// <summary>
    /// Rebuilds the localized tooltips and the action menu after an interface
    /// language change. The menus are created once in <see cref="InitializeActionBtn"/>,
    /// so a language switch has to run it again instead of only retranslating labels.
    /// </summary>
    public void RefreshLocalization() => RefreshIcons();

    private static void OnIconKindChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is CyberSnapTitleBar { TitleLogo: { } logo } && e.NewValue is BrandIconKind kind)
            logo.Kind = kind;
    }

    public BrandIconKind IconKind
    {
        get => (BrandIconKind)GetValue(IconKindProperty);
        set => SetValue(IconKindProperty, value);
    }

    public void RefreshIcons()
    {
        TitleLogo.Kind = IconKind;
        var titleIcon = TitleBarIconColor;
        DonateBtn.Visibility = Visibility.Collapsed;
        DonateSeparator.Visibility = Visibility.Collapsed;
        MinimizeIcon.Source = Helpers.FluentIcons.RenderWpf("minimize", titleIcon, 18, active: MinimizeBtn.IsMouseOver);

        bool isMaximized = OwnerWindow?.WindowState == WindowState.Maximized;
        string maxIconId = isMaximized ? "restore" : "maximize";
        // Keep the maximize glyph at its regular geometry on hover. Its filled variant
        // expands toward the viewBox edges and gets clipped at title-bar scale.
        MaximizeIcon.Source = Helpers.FluentIcons.RenderWpf(maxIconId, titleIcon, 18);
        RefreshTooltips();

        // If the pointer is still over Close, keep the high-contrast hover glyph.
        var closeIconColor = CloseBtn.IsMouseOver ? TitleBarCloseHoverIconColor : titleIcon;
        CloseIcon.Source = Helpers.FluentIcons.RenderWpf("close", closeIconColor, 18, active: CloseBtn.IsMouseOver);
        BurgerIcon.Source = Helpers.FluentIcons.RenderWpf("more", titleIcon, 18, active: BurgerBtn.IsMouseOver);
        // "Open editor" shortcut \u2014 the Fluent "Compose" icon (shared with the tray/widget menus)
        AnnotationIcon.Source = Helpers.FluentIcons.RenderWpf("compose", titleIcon, 18, active: AnnotationBtn.IsMouseOver);
        AnnotationIcon.Opacity = 1.0;

        // About is a compact info window — no maximize (same idea as Toast / widget chrome).
        // Fixed tool popups do not expose minimize/maximize actions.
        MaximizeBtn.Visibility = CanToggleMaximize ? Visibility.Visible : Visibility.Collapsed;
        MinimizeBtn.Visibility = OwnerWindow is ColorDetailWindow or PinSourceWindow
            ? Visibility.Collapsed
            : Visibility.Visible;

        RefreshPinIcon();

        InitializeActionBtn(titleIcon);
        BurgerSeparator.Visibility = BurgerBtn.Visibility == Visibility.Visible
            ? Visibility.Visible
            : Visibility.Collapsed;
        bool hasChromeBeforeWindowButtons =
            ActionBtn.Visibility == Visibility.Visible
            || AnnotationBtn.Visibility == Visibility.Visible
            || PinBtn.Visibility == Visibility.Visible;
        WindowControlsSeparator.Visibility =
            BurgerBtn.Visibility != Visibility.Visible && hasChromeBeforeWindowButtons
                ? Visibility.Visible
                : Visibility.Collapsed;

        if (BurgerBtn.IsMouseOver) ApplyButtonHoverVisual(BurgerBtn, true);
        if (AnnotationBtn.IsMouseOver) ApplyButtonHoverVisual(AnnotationBtn, true);
        if (ActionBtn.IsMouseOver) ApplyButtonHoverVisual(ActionBtn, true);
        if (PinBtn.IsMouseOver) ApplyButtonHoverVisual(PinBtn, true);
        if (MinimizeBtn.IsMouseOver) ApplyButtonHoverVisual(MinimizeBtn, true);
        if (MaximizeBtn.IsMouseOver) ApplyButtonHoverVisual(MaximizeBtn, true);
        if (CloseBtn.IsMouseOver) ApplyButtonHoverVisual(CloseBtn, true);
    }

    private void RefreshPinIcon()
    {
        if (PinIcon == null) return;
        var pinColor = IsPinActive
            ? UiChrome.ToDrawingColor(Theme.TitleBarPinActive)
            : System.Drawing.Color.FromArgb(190, Theme.TextSecondary.R, Theme.TextSecondary.G, Theme.TextSecondary.B);
        PinIcon.Source = Helpers.FluentIcons.RenderWpf("pin", pinColor, 18, active: true);
        PinBtn.ToolTip = LocalizationService.Translate(IsPinActive ? "Unpin" : "Pin");
        System.Windows.Automation.AutomationProperties.SetName(
            PinBtn, LocalizationService.Translate(IsPinActive ? "Unpin" : "Pin"));
        ApplyTooltipPlacement(PinBtn);
    }

    /// <summary>Builds the "Help" submenu: shortcuts, contextual wiki page, homepage, update check and About.</summary>
    private MenuItem CreateHelpSubmenu(ContextMenu rootMenu, string wikiPage, string wikiHeaderKey)
    {
        var helpItem = new MenuItem
        {
            Header = LocalizationService.Translate("Help"),
            Icon = Helpers.FluentIcons.CreateWpfMenuIcon("question")
        };
        helpItem.SetResourceReference(FrameworkElement.StyleProperty, "HistoryActionsMenuItem");
        helpItem.SetResourceReference(MenuItem.ItemContainerStyleProperty, "HistoryActionsMenuItem");

        var shortcutsItem = new MenuItem
        {
            Header = LocalizationService.Translate("Keyboard shortcuts"),
            Icon = Helpers.FluentIcons.CreateWpfMenuIcon("menu"),
            InputGestureText = "Ctrl+/"
        };
        shortcutsItem.Click += (_, _) =>
        {
            rootMenu.IsOpen = false;
            ((App)Application.Current).ShowShortcuts(OwnerWindow);
        };

        var wikiItem = new MenuItem
        {
            Header = LocalizationService.Translate(wikiHeaderKey),
            Icon = Helpers.FluentIcons.CreateWpfMenuIcon("question")
        };
        wikiItem.Click += (_, _) =>
        {
            rootMenu.IsOpen = false;
            WikiLinks.Open(wikiPage);
        };

        var homepageItem = new MenuItem
        {
            Header = LocalizationService.Translate("CyberGems Website..."),
            Icon = Helpers.FluentIcons.CreateWpfMenuIcon("home")
        };
        homepageItem.Click += (_, _) =>
        {
            rootMenu.IsOpen = false;
            WikiLinks.OpenUrl(WikiLinks.HomepageUrl);
        };

        var updatesItem = new MenuItem
        {
            Header = LocalizationService.Translate("Check for Updates..."),
            Icon = Helpers.FluentIcons.CreateWpfMenuIcon("redo")
        };
        updatesItem.Click += (_, _) =>
        {
            rootMenu.IsOpen = false;
            ((App)Application.Current).ShowAboutAndCheckForUpdates();
        };

        var aboutItem = new MenuItem
        {
            Header = LocalizationService.Translate("About CyberSnap..."),
            Icon = Helpers.FluentIcons.CreateWpfMenuIcon("info")
        };
        aboutItem.Click += (_, _) =>
        {
            rootMenu.IsOpen = false;
            _ = ((App)Application.Current).Dispatcher.BeginInvoke(
                System.Windows.Threading.DispatcherPriority.Background,
                () => ((App)Application.Current).ShowAbout());
        };

        var starItem = new MenuItem
        {
            Header = LocalizationService.Translate("Star on GitHub"),
            Icon = Helpers.FluentIcons.CreateWpfMenuIcon("star")
        };
        starItem.Click += async (_, _) => { rootMenu.IsOpen = false; await GitHubStarService.StarAsync(); };
        helpItem.Items.Add(starItem);
        helpItem.Items.Add(new Separator());
        helpItem.Items.Add(shortcutsItem);
        helpItem.Items.Add(wikiItem);
        helpItem.Items.Add(homepageItem);
        helpItem.Items.Add(updatesItem);
        helpItem.Items.Add(aboutItem);
        return helpItem;
    }

    private void InitializeActionBtn(System.Drawing.Color titleIcon)
    {
        if (OwnerWindow is SettingsWindow settingsWin)
        {
            // Hide old shortcuts — replaced by the burger menu
            AnnotationBtn.Visibility = Visibility.Collapsed;
            ActionBtn.Visibility = Visibility.Collapsed;

            // Burger menu with toggles + shortcuts
            BurgerBtn.Visibility = Visibility.Visible;
            BurgerBtn.ToolTip = HotkeyToolTipContent.WithShortcut(
                LocalizationService.Translate("More"), MoreMenuShortcut);
            ApplyTooltipPlacement(BurgerBtn);

            var menu = new ContextMenu();
            StyleBurgerMenu(menu);
            InsertDonateFirst(menu);

            // Editor shortcut
            var editorItem = new MenuItem
            {
                Header = WithEllipsis(LocalizationService.Translate("Annotations Editor")),
                Icon = Helpers.FluentIcons.CreateWpfMenuIcon("compose"),
            };
            editorItem.Click += (_, _) =>
            {
                menu.IsOpen = false;
                _ = ((App)Application.Current).Dispatcher.BeginInvoke(
                    System.Windows.Threading.DispatcherPriority.Background,
                    () => Editor.EditorForm.ShowEditorEmptyOrPrompt());
            };
            menu.Items.Add(editorItem);

            // Gallery shortcut
            var galleryItem = new MenuItem
            {
                Header = WithEllipsis(LocalizationService.Translate("Capture Gallery")),
                Icon = Helpers.FluentIcons.CreateWpfMenuIcon("history"),
            };
            galleryItem.Click += (_, _) =>
            {
                menu.IsOpen = false;
                _ = ((App)Application.Current).Dispatcher.BeginInvoke(
                    System.Windows.Threading.DispatcherPriority.Background,
                    () => ((App)Application.Current).ShowHistory());
            };
            menu.Items.Add(galleryItem);

            // Achievements / Logros
            var achievementsItem = new MenuItem
            {
                Header = LocalizationService.Translate("Achievements..."),
                Icon = Helpers.FluentIcons.CreateWpfMenuIcon("trophy"),
            };
            achievementsItem.Click += (_, _) =>
            {
                menu.IsOpen = false;
                _ = ((App)Application.Current).Dispatcher.BeginInvoke(
                    System.Windows.Threading.DispatcherPriority.Background,
                    () => ((App)Application.Current).ShowAchievements());
            };
            menu.Items.Add(achievementsItem);

            menu.Items.Add(new Separator());

            // Welcome guide
            var wizardItem = new MenuItem
            {
                Header = WithEllipsis(LocalizationService.Translate("Welcome guide")),
                Icon = Helpers.FluentIcons.CreateWpfMenuIcon("gear"),
            };
            wizardItem.Click += (_, _) =>
            {
                menu.IsOpen = false;
                _ = ((App)Application.Current).Dispatcher.BeginInvoke(
                    System.Windows.Threading.DispatcherPriority.Background,
                    () => settingsWin.RunSetupWizard());
            };
            menu.Items.Add(wizardItem);

            // Help (wiki / homepage / updates / about)
            menu.Items.Add(CreateHelpSubmenu(menu, WikiLinks.SettingsPage, "Wiki: Settings..."));

            ApplyMenuItemStyles(menu);

            menu.Opened += (_, _) =>
            {
                _burgerMenuOpen = true;
                ApplyButtonHoverVisual(BurgerBtn, true);
                System.Windows.Controls.ToolTipService.SetIsEnabled(BurgerBtn, false);
            };

            menu.Closed += (_, _) =>
            {
                _burgerMenuOpen = false;
                if (!BurgerBtn.IsMouseOver)
                    ApplyButtonHoverVisual(BurgerBtn, false);
                System.Windows.Controls.ToolTipService.SetIsEnabled(BurgerBtn, true);
            };

            BurgerBtn.ContextMenu = menu;
        }
        else if (OwnerWindow is HistoryWindow)
        {
            AnnotationBtn.Visibility = Visibility.Collapsed;

            ActionBtn.Visibility = Visibility.Visible;
            ActionBtn.ToolTip = HotkeyToolTipContent.WithShortcut(
                LocalizationService.Translate("More"), MoreMenuShortcut);
            ApplyTooltipPlacement(ActionBtn);
            ActionIcon.Source = Helpers.FluentIcons.RenderWpf("more", titleIcon, 18);

            var menu = new ContextMenu();
            StyleBurgerMenu(menu);
            InsertDonateFirst(menu);

            var searchToggle = new MenuItem
            {
                Header = LocalizationService.Translate("Search bar"),
                IsCheckable = true,
            };
            searchToggle.Checked += (_, _) => ToggleSetting("ShowImageSearchBar", true);
            searchToggle.Unchecked += (_, _) => ToggleSetting("ShowImageSearchBar", false);
            menu.Items.Add(searchToggle);

            menu.Opened += (_, _) =>
            {
                _actionMenuOpen = true;
                ApplyButtonHoverVisual(ActionBtn, true);
                var settings = ((App)Application.Current).GetSettings();
                searchToggle.IsChecked = settings.ShowImageSearchBar;
            };

            menu.Items.Add(new Separator());

            var configItem = new MenuItem
            {
                Header = WithEllipsis(LocalizationService.Translate("Gallery settings")),
                Icon = Helpers.FluentIcons.CreateWpfMenuIcon("gear"),
            };
            configItem.Click += (_, _) =>
            {
                menu.IsOpen = false;
                // Defer to avoid layout jump when context menu closes
                _ = ((App)Application.Current).Dispatcher.BeginInvoke(
                    System.Windows.Threading.DispatcherPriority.Background,
                    () => ((App)Application.Current).ShowSettings("gallery"));
            };
            menu.Items.Add(configItem);

            var achievementsItem = new MenuItem
            {
                Header = LocalizationService.Translate("Achievements..."),
                Icon = Helpers.FluentIcons.CreateWpfMenuIcon("trophy"),
            };
            achievementsItem.Click += (_, _) =>
            {
                menu.IsOpen = false;
                _ = ((App)Application.Current).Dispatcher.BeginInvoke(
                    System.Windows.Threading.DispatcherPriority.Background,
                    () => ((App)Application.Current).ShowAchievements());
            };
            menu.Items.Add(achievementsItem);

            menu.Items.Add(CreateHelpSubmenu(menu, WikiLinks.GalleryPage, "Wiki: Gallery..."));

            ApplyMenuItemStyles(menu);

            menu.Closed += (_, _) =>
            {
                _actionMenuOpen = false;
                if (!ActionBtn.IsMouseOver)
                    ActionBtn.Background = System.Windows.Media.Brushes.Transparent;
            };

            ActionBtn.ContextMenu = menu;
        }
        else if (OwnerWindow is AboutWindow)
        {
            AnnotationBtn.Visibility = Visibility.Collapsed;
            ActionBtn.Visibility = Visibility.Collapsed;
            BurgerBtn.Visibility = Visibility.Collapsed;
        }
        else if (OwnerWindow is ColorDetailWindow pickerWin)
        {
            // Fixed tool popup: More menu carries the picker-specific actions
            // (advanced-options collapse moved here from the old chevron).
            AnnotationBtn.Visibility = Visibility.Collapsed;
            ActionBtn.Visibility = Visibility.Collapsed;

            BurgerBtn.Visibility = Visibility.Visible;
            BurgerBtn.ToolTip = HotkeyToolTipContent.WithShortcut(
                LocalizationService.Translate("More"), MoreMenuShortcut);
            ApplyTooltipPlacement(BurgerBtn);

            var menu = new ContextMenu();
            StyleBurgerMenu(menu);
            InsertDonateFirst(menu);

            var optionsToggle = new MenuItem
            {
                Header = LocalizationService.Translate("Advanced options"),
                IsCheckable = true,
            };
            optionsToggle.Checked += (_, _) => pickerWin.SetOptionsExpanded(true);
            optionsToggle.Unchecked += (_, _) => pickerWin.SetOptionsExpanded(false);
            menu.Items.Add(optionsToggle);

            var repickItem = new MenuItem
            {
                Header = LocalizationService.Translate("Pick another color..."),
                Icon = Helpers.FluentIcons.CreateWpfMenuIcon("picker"),
            };
            repickItem.Click += (_, _) =>
            {
                menu.IsOpen = false;
                pickerWin.RequestRepick();
            };
            menu.Items.Add(repickItem);

            menu.Items.Add(new Separator());

            var configItem = new MenuItem
            {
                Header = LocalizationService.Translate("Configuration..."),
                Icon = Helpers.FluentIcons.CreateWpfMenuIcon("gear"),
            };
            configItem.Click += (_, _) =>
            {
                menu.IsOpen = false;
                _ = ((App)Application.Current).Dispatcher.BeginInvoke(
                    System.Windows.Threading.DispatcherPriority.Background,
                    () => ((App)Application.Current).ShowSettings());
            };
            menu.Items.Add(configItem);

            var achievementsItem = new MenuItem
            {
                Header = LocalizationService.Translate("Achievements..."),
                Icon = Helpers.FluentIcons.CreateWpfMenuIcon("trophy"),
            };
            achievementsItem.Click += (_, _) =>
            {
                menu.IsOpen = false;
                _ = ((App)Application.Current).Dispatcher.BeginInvoke(
                    System.Windows.Threading.DispatcherPriority.Background,
                    () => ((App)Application.Current).ShowAchievements());
            };
            menu.Items.Add(achievementsItem);

            menu.Items.Add(CreateHelpSubmenu(menu, WikiLinks.StandaloneToolsPage, "Wiki: Standalone Tools..."));

            ApplyMenuItemStyles(menu);

            menu.Opened += (_, _) =>
            {
                _burgerMenuOpen = true;
                optionsToggle.IsChecked = pickerWin.IsOptionsExpanded;
                ApplyButtonHoverVisual(BurgerBtn, true);
                System.Windows.Controls.ToolTipService.SetIsEnabled(BurgerBtn, false);
            };
            menu.Closed += (_, _) =>
            {
                _burgerMenuOpen = false;
                if (!BurgerBtn.IsMouseOver)
                    ApplyButtonHoverVisual(BurgerBtn, false);
                System.Windows.Controls.ToolTipService.SetIsEnabled(BurgerBtn, true);
            };

            BurgerBtn.ContextMenu = menu;
        }
        else if (OwnerWindow is not null)
        {
            // OCR / Trimmer / Capture Preview / Achievements / other chrome windows: About + Configuration
            AnnotationBtn.Visibility = Visibility.Collapsed;
            ActionBtn.Visibility = Visibility.Collapsed;

            BurgerBtn.Visibility = Visibility.Visible;
            BurgerBtn.ToolTip = HotkeyToolTipContent.WithShortcut(
                LocalizationService.Translate("More"), MoreMenuShortcut);
            ApplyTooltipPlacement(BurgerBtn);

            var menu = new ContextMenu();
            StyleBurgerMenu(menu);
            InsertDonateFirst(menu);

            // OCR result window: in-window parity with the color picker's
            // delivery toggles (Capture Preview's autoclose precedent).
            MenuItem? ocrShowToggle = null;
            if (OwnerWindow is OcrResultWindow ocrWin)
            {
                ocrShowToggle = new MenuItem
                {
                    Header = LocalizationService.Translate("Show the OCR result window"),
                    IsCheckable = true,
                };
                ocrShowToggle.Checked += (_, _) =>
                {
                    if (ocrShowToggle is not null)
                        ocrShowToggle.IsChecked = ocrWin.SetShowResultWindow(true);
                };
                ocrShowToggle.Unchecked += (_, _) =>
                {
                    if (ocrShowToggle is not null)
                        ocrShowToggle.IsChecked = ocrWin.SetShowResultWindow(false);
                };
                menu.Items.Add(ocrShowToggle);
                menu.Items.Add(new Separator());
            }

            // QR result window: same delivery-toggle parity as OCR.
            MenuItem? qrShowToggle = null;
            if (OwnerWindow is QrResultWindow qrWin)
            {
                qrShowToggle = new MenuItem
                {
                    Header = LocalizationService.Translate("Show the QR & Barcode result window"),
                    IsCheckable = true,
                };
                qrShowToggle.Checked += (_, _) =>
                {
                    if (qrShowToggle is not null)
                        qrShowToggle.IsChecked = qrWin.SetShowResultWindow(true);
                };
                qrShowToggle.Unchecked += (_, _) =>
                {
                    if (qrShowToggle is not null)
                        qrShowToggle.IsChecked = qrWin.SetShowResultWindow(false);
                };
                menu.Items.Add(qrShowToggle);
                menu.Items.Add(new Separator());
            }

            if (OwnerWindow is CapturePreviewDialog previewWindow)
            {
                var autoCloseToggle = new MenuItem
                {
                    Header = LocalizationService.Translate("Autoclose this window"),
                    IsCheckable = true,
                };
                autoCloseToggle.Checked += (_, _) => previewWindow.SetAutoCloseEnabled(true);
                autoCloseToggle.Unchecked += (_, _) => previewWindow.SetAutoCloseEnabled(false);
                menu.Opened += (_, _) => autoCloseToggle.IsChecked = previewWindow.IsAutoCloseEnabled;
                menu.Items.Add(autoCloseToggle);
                menu.Items.Add(new Separator());
            }

            // Trimmer: file actions and quick toggles live in the More menu so they
            // stay reachable from the title bar and the Alt+M gesture.
            if (OwnerWindow is VideoTrimmerWindow trimmerWin)
            {
                MenuItem AddTrimmerItem(string label, string iconId, Action action)
                {
                    var item = new MenuItem
                    {
                        Header = LocalizationService.Translate(label),
                        Icon = Helpers.FluentIcons.CreateWpfMenuIcon(iconId)
                    };
                    item.Click += (_, _) =>
                    {
                        menu.IsOpen = false;
                        action();
                    };
                    menu.Items.Add(item);
                    return item;
                }

                var exportAudioItem = AddTrimmerItem("Export audio...", "export", trimmerWin.ExportAudioFromMoreMenu);
                var saveAsItem = AddTrimmerItem("Save as...", "save", trimmerWin.SaveAsFromMoreMenu);
                saveAsItem.InputGestureText = "Ctrl+S";
                var trimItem = AddTrimmerItem("Trim", "cut", trimmerWin.TrimOverwriteFromMoreMenu);
                trimItem.InputGestureText = "Ctrl+T";
                menu.Items.Add(new Separator());
                var copyFileItem = AddTrimmerItem("Copy file", "copy", trimmerWin.CopyFileFromMoreMenu);
                var showInFolderItem = AddTrimmerItem("Show in folder", "folder", trimmerWin.ShowInFolderFromMoreMenu);
                var openInGalleryItem = AddTrimmerItem("Open in Gallery", "history", trimmerWin.OpenInGalleryFromMoreMenu);
                menu.Items.Add(new Separator());

                var preciseToggle = new MenuItem
                {
                    Header = LocalizationService.Translate("Precise cut"),
                    IsCheckable = true,
                    InputGestureText = "P"
                };
                preciseToggle.Click += (_, _) =>
                {
                    menu.IsOpen = false;
                    trimmerWin.SetPreciseCutFromMenu(preciseToggle.IsChecked);
                };
                menu.Items.Add(preciseToggle);

                var loopToggle = new MenuItem
                {
                    Header = LocalizationService.Translate("Loop playback"),
                    IsCheckable = true,
                    InputGestureText = "L"
                };
                loopToggle.Click += (_, _) =>
                {
                    menu.IsOpen = false;
                    trimmerWin.SetLoopFromMenu(loopToggle.IsChecked);
                };
                menu.Items.Add(loopToggle);

                menu.Items.Add(new Separator());

                menu.Opened += (_, _) =>
                {
                    exportAudioItem.IsEnabled = trimmerWin.CanExportAudioFromMenu;
                    saveAsItem.IsEnabled = trimmerWin.CanSaveAsFromMenu;
                    trimItem.IsEnabled = trimmerWin.CanTrimOverwriteFromMenu;
                    copyFileItem.IsEnabled = showInFolderItem.IsEnabled = openInGalleryItem.IsEnabled
                        = trimmerWin.CanUseFileActionsFromMenu;
                    preciseToggle.IsEnabled = loopToggle.IsEnabled = trimmerWin.CanChangeOptionsFromMenu;
                    preciseToggle.IsChecked = trimmerWin.PreciseCutFromMenu;
                    loopToggle.IsChecked = trimmerWin.LoopFromMenu;
                };
            }

            var configItem = new MenuItem
            {
                Header = LocalizationService.Translate("Configuration..."),
                Icon = Helpers.FluentIcons.CreateWpfMenuIcon("gear"),
            };
            configItem.Click += (_, _) =>
            {
                menu.IsOpen = false;
                _ = ((App)Application.Current).Dispatcher.BeginInvoke(
                    System.Windows.Threading.DispatcherPriority.Background,
                    () => ((App)Application.Current).ShowSettings());
            };
            menu.Items.Add(configItem);

            if (OwnerWindow is not AchievementsWindow)
            {
                var achievementsItem = new MenuItem
                {
                    Header = LocalizationService.Translate("Achievements..."),
                    Icon = Helpers.FluentIcons.CreateWpfMenuIcon("trophy"),
                };
                achievementsItem.Click += (_, _) =>
                {
                    menu.IsOpen = false;
                    _ = ((App)Application.Current).Dispatcher.BeginInvoke(
                        System.Windows.Threading.DispatcherPriority.Background,
                        () => ((App)Application.Current).ShowAchievements());
                };
                menu.Items.Add(achievementsItem);
            }

            // Contextual wiki page per chrome window (defaults to the wiki home).
            string wikiPage = OwnerWindow switch
            {
                OcrResultWindow => WikiLinks.OcrAndTranslationPage,
                QrResultWindow => WikiLinks.StandaloneToolsPage,
                VideoTrimmerWindow => WikiLinks.ScreenRecordingPage,
                CapturePreviewDialog => WikiLinks.CapturePreviewPage,
                AchievementsWindow => LocalizationService.CurrentLanguageCode == "es"
                    ? WikiLinks.AchievementsPage + "-es"
                    : WikiLinks.AchievementsPage,
                _ => WikiLinks.HomePage
            };
            string wikiHeaderKey = OwnerWindow switch
            {
                OcrResultWindow => "Wiki: OCR & Translation...",
                QrResultWindow => "Wiki: Standalone Tools...",
                VideoTrimmerWindow => "Wiki: Screen Recording...",
                CapturePreviewDialog => "Wiki: Capture Preview...",
                AchievementsWindow => "Wiki: Achievements...",
                _ => "Wiki: CyberSnap Help..."
            };
            menu.Items.Add(CreateHelpSubmenu(menu, wikiPage, wikiHeaderKey));

            ApplyMenuItemStyles(menu);

            menu.Opened += (_, _) =>
            {
                _burgerMenuOpen = true;
                if (ocrShowToggle is not null && OwnerWindow is OcrResultWindow ocrSync)
                    ocrShowToggle.IsChecked = ocrSync.IsShowResultWindow;
                if (qrShowToggle is not null && OwnerWindow is QrResultWindow qrSync)
                    qrShowToggle.IsChecked = qrSync.IsShowResultWindow;
                ApplyButtonHoverVisual(BurgerBtn, true);
                System.Windows.Controls.ToolTipService.SetIsEnabled(BurgerBtn, false);
            };
            menu.Closed += (_, _) =>
            {
                _burgerMenuOpen = false;
                if (!BurgerBtn.IsMouseOver)
                    ApplyButtonHoverVisual(BurgerBtn, false);
                System.Windows.Controls.ToolTipService.SetIsEnabled(BurgerBtn, true);
            };

            BurgerBtn.ContextMenu = menu;
        }
        else
        {
            AnnotationBtn.Visibility = Visibility.Collapsed;
            ActionBtn.Visibility = Visibility.Collapsed;
            BurgerBtn.Visibility = Visibility.Collapsed;
        }
    }

    private void InsertDonateFirst(ContextMenu menu)
    {
        var item = new MenuItem
        {
            Header = LocalizationService.Translate("Donate"),
            Icon = Helpers.FluentIcons.CreateWpfMenuIcon("heart", colorOverride: Theme.HeartAccent),
        };
        item.Click += (_, _) =>
        {
            menu.IsOpen = false;
            DonationLinks.Open();
        };
        menu.Items.Insert(0, new Separator());
        menu.Items.Insert(0, item);
    }

    private void StyleBurgerMenu(ContextMenu menu)
    {
        menu.SetResourceReference(ContextMenu.StyleProperty, "HistoryActionsMenuStyle");
    }

    private static void ApplyMenuItemStyles(ContextMenu menu)
    {
        foreach (var item in menu.Items.OfType<MenuItem>())
            item.SetResourceReference(FrameworkElement.StyleProperty, "HistoryActionsMenuItem");
    }

    private static string WithEllipsis(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return text;
        if (text.EndsWith("...", StringComparison.Ordinal) || text.EndsWith("…", StringComparison.Ordinal))
            return text;
        return text + "...";
    }

    /// <summary>
    /// Deterministic open/close for a title-bar menu driven by an explicit open flag
    /// (not the desync-prone IsOpen read): always closes first so ghosts can never
    /// stack, then opens only when it was not open. No timing involved.
    /// </summary>
    private void ToggleTitleMenu(ContextMenu? menu, FrameworkElement target, ref bool openFlag)
    {
        if (menu is null)
            return;

        bool wasOpen = openFlag;
        menu.IsOpen = false;
        openFlag = false;
        if (wasOpen)
            return;

        menu.PlacementTarget = target;
        menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
        menu.HorizontalOffset = 0;
        menu.VerticalOffset = 2;
        menu.IsOpen = true;
        // Opened confirms with the open flag; if opening silently fails the flag stays
        // false and the next press simply retries.
    }

    private Window? OwnerWindow => Window.GetWindow(this);

    private bool CanToggleMaximize => OwnerWindow is { ResizeMode: ResizeMode.CanResize or ResizeMode.CanResizeWithGrip } and not AboutWindow;

    private void TitleAboutButton_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2 && _titleClickTimer.IsEnabled)
        {
            _titleClickTimer.Stop();
            _titlePress = null;
            e.Handled = true;
            ToggleMaximize();
            return;
        }
        _titlePress = e.GetPosition(TitleAboutButton);
        _titlePressedAt = Environment.TickCount64;
    }

    private void TitleAboutButton_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (_titlePress is null || !TitleAboutButton.IsMouseCaptured) return;
        _titlePress = null;
        TitleAboutButton.ReleaseMouseCapture();
        e.Handled = true;
        if (!TitleAboutButton.IsMouseOver) return;

        long remaining = _titlePressedAt + System.Windows.Forms.SystemInformation.DoubleClickTime - Environment.TickCount64;
        if (CanToggleMaximize && remaining > 0)
        {
            _titleClickTimer.Stop();
            _titleClickTimer.Interval = TimeSpan.FromMilliseconds(remaining);
            _titleClickTimer.Start();
        }
        else
            OpenTitleAbout();
    }

    private void TitleAboutButton_PreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (_titlePress is not { } origin || !TitleAboutButton.IsMouseCaptured || e.LeftButton != MouseButtonState.Pressed)
            return;
        var point = e.GetPosition(TitleAboutButton);
        if (Math.Abs(point.X - origin.X) < SystemParameters.MinimumHorizontalDragDistance
            && Math.Abs(point.Y - origin.Y) < SystemParameters.MinimumVerticalDragDistance)
            return;

        _titleClickTimer.Stop();
        _titlePress = null;
        TitleAboutButton.ReleaseMouseCapture();
        e.Handled = true;
        try { OwnerWindow?.DragMove(); } catch (InvalidOperationException) { }
    }

    private void TitleAboutButton_LostMouseCapture(object sender, MouseEventArgs e) => _titlePress = null;

    private void TitleAboutButton_Click(object sender, RoutedEventArgs e) => OpenTitleAbout();

    private void OpenTitleAbout()
    {
        _titleClickTimer.Stop();
        if (OwnerWindow is not AboutWindow && System.Windows.Application.Current is App app)
            app.ShowAboutFromTitle();
    }

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left)
            return;

        if (e.ClickCount == 2)
        {
            ToggleMaximize();
            return;
        }

        try { OwnerWindow?.DragMove(); } catch { }
    }

    private void MinimizeBtn_Click(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        if (OwnerWindow is { } window)
            window.WindowState = WindowState.Minimized;
    }

    private void DonateBtn_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        DonationLinks.Open();
    }

    private void MaximizeBtn_Click(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        ToggleMaximize();
    }

    private void ToggleMaximize()
    {
        if (!CanToggleMaximize || OwnerWindow is not { } window)
            return;

        window.WindowState = window.WindowState == WindowState.Maximized
            ? WindowState.Normal
            : WindowState.Maximized;

        RefreshIcons();
    }

    private void PinBtn_Click(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        PinRequested?.Invoke(this, EventArgs.Empty);
    }

    private void CloseBtn_Click(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        CloseRequested?.Invoke(this, EventArgs.Empty);
    }

    private void TitleBtn_MouseEnter(object sender, MouseEventArgs e)
    {
        if (sender is not FrameworkElement button)
            return;

        ApplyButtonHoverVisual(button, true);
        PlayHoverPop(button, true);
    }

    private void TitleBtn_MouseLeave(object sender, MouseEventArgs e)
    {
        if (sender is not FrameworkElement button)
            return;

        if (ReferenceEquals(button, BurgerBtn) && BurgerBtn.ContextMenu?.IsOpen == true)
            return;
        if (ReferenceEquals(button, ActionBtn) && ActionBtn.ContextMenu?.IsOpen == true)
            return;

        ApplyButtonHoverVisual(button, false);
        // The pointer may leave mid-press (release happens outside); always settle.
        PlayHoverPop(button, false);
        ReleasePressScale(button, hovered: false);
    }

    private static void SetButtonBackground(FrameworkElement element, System.Windows.Media.Brush brush)
    {
        switch (element)
        {
            case Border border: border.Background = brush; break;
            case System.Windows.Controls.Control control: control.Background = brush; break;
        }
    }

    private void ApplyButtonHoverVisual(FrameworkElement element, bool hovered)
    {
        bool isClose = ReferenceEquals(element, CloseBtn);
        SetButtonBackground(element, hovered
            ? Theme.Brush(isClose ? Theme.DangerHover : Theme.BgHover)
            : System.Windows.Media.Brushes.Transparent);

        var iconColor = hovered
            ? (isClose ? TitleBarCloseHoverIconColor : TitleBarHoverIconColor)
            : TitleBarIconColor;
        bool active = hovered;

        if (ReferenceEquals(element, DonateBtn))
            DonateIcon.Source = Helpers.FluentIcons.RenderWpf("heart", iconColor, 18, active);
        else if (ReferenceEquals(element, BurgerBtn))
            BurgerIcon.Source = Helpers.FluentIcons.RenderWpf("more", iconColor, 18, active);
        else if (ReferenceEquals(element, AnnotationBtn))
            AnnotationIcon.Source = Helpers.FluentIcons.RenderWpf("compose", iconColor, 18, active);
        else if (ReferenceEquals(element, ActionBtn))
            ActionIcon.Source = Helpers.FluentIcons.RenderWpf("more", iconColor, 18, active);
        else if (ReferenceEquals(element, PinBtn))
        {
            if (hovered)
                PinIcon.Source = Helpers.FluentIcons.RenderWpf("pin", iconColor, 18, active: true);
            else
                RefreshPinIcon();
        }
        else if (ReferenceEquals(element, MinimizeBtn))
            MinimizeIcon.Source = Helpers.FluentIcons.RenderWpf("minimize", iconColor, 18, active);
        else if (ReferenceEquals(element, MaximizeBtn))
        {
            string maxIconId = OwnerWindow?.WindowState == WindowState.Maximized ? "restore" : "maximize";
            MaximizeIcon.Source = Helpers.FluentIcons.RenderWpf(maxIconId, iconColor, 18);
        }
        else if (ReferenceEquals(element, CloseBtn))
            CloseIcon.Source = Helpers.FluentIcons.RenderWpf("close", iconColor, 18, active);
    }

    #region Tactile micro-animations (visual-haptic feedback)

    // Shared by every window: all title-bar buttons live in this control, so wiring
    // press/hover scale here covers Settings, History, About, OCR, QR, Trimmer,
    // Capture Preview and Achievements at once.
    private const double PressedButtonScale = 0.88;
    private const double PressedIconScale = 0.84;
    private const double HoverIconScale = 1.1;
    private const double PressedIconOpacity = 0.7;
    private const double RestIconOpacity = 0.95;
    private const int PressMs = 90;
    private const int HoverMs = 120;
    private const int ReleaseMs = 200;

    private IEnumerable<(FrameworkElement Button, System.Windows.Controls.Image Icon)> TitleButtons()
    {
        yield return (DonateBtn, DonateIcon);
        yield return (BurgerBtn, BurgerIcon);
        yield return (AnnotationBtn, AnnotationIcon);
        yield return (ActionBtn, ActionIcon);
        yield return (PinBtn, PinIcon);
        yield return (MinimizeBtn, MinimizeIcon);
        yield return (MaximizeBtn, MaximizeIcon);
        yield return (CloseBtn, CloseIcon);
    }

    private void AttachTactileFeedback()
    {
        foreach (var (button, icon) in TitleButtons())
        {
            if (button is null || icon is null)
                continue;

            EnsureScale(button);
            EnsureScale(icon);
            icon.Opacity = RestIconOpacity;

            button.PreviewMouseLeftButtonDown += TitleBtn_Press;
            button.PreviewMouseLeftButtonUp += TitleBtn_Release;
            button.PreviewTouchDown += TitleBtn_Press;
            button.PreviewTouchUp += TitleBtn_Release;
            button.PreviewStylusDown += TitleBtn_Press;
            button.PreviewStylusUp += TitleBtn_Release;
            button.Unloaded += TitleBtn_ClearAnimations;
        }
    }

    private void TitleBtn_Press(object? sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement button)
            return;

        var icon = IconFor(button);
        AnimateScale(button, PressedButtonScale, PressMs, Motion.SmoothOut);
        if (icon is not null)
        {
            AnimateScale(icon, PressedIconScale, PressMs, Motion.SmoothOut);
            AnimateOpacity(icon, PressedIconOpacity, PressMs, Motion.SmoothOut);
        }
    }

    private void TitleBtn_Release(object? sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement button)
            return;

        ReleasePressScale(button, hovered: button.IsMouseOver);
    }

    private void TitleBtn_ClearAnimations(object? sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement button)
            return;

        button.BeginAnimation(UIElement.OpacityProperty, null);
        button.RenderTransform.BeginAnimation(ScaleTransform.ScaleXProperty, null);
        button.RenderTransform.BeginAnimation(ScaleTransform.ScaleYProperty, null);
        if (button.RenderTransform is ScaleTransform buttonScale)
            buttonScale.ScaleX = buttonScale.ScaleY = 1.0;

        var icon = IconFor(button);
        if (icon is null)
            return;
        icon.BeginAnimation(UIElement.OpacityProperty, null);
        icon.Opacity = RestIconOpacity;
        icon.RenderTransform.BeginAnimation(ScaleTransform.ScaleXProperty, null);
        icon.RenderTransform.BeginAnimation(ScaleTransform.ScaleYProperty, null);
        if (icon.RenderTransform is ScaleTransform iconScale)
            iconScale.ScaleX = iconScale.ScaleY = 1.0;
    }

    private void PlayHoverPop(FrameworkElement button, bool hovered)
    {
        var icon = IconFor(button);
        if (icon is null)
            return;

        // A gentle icon swell on hover plus a settle back on leave. Skipped while
        // pressed so the press squash wins over the hover swell.
        if (IsPressed(button))
            return;

        AnimateScale(icon, hovered ? HoverIconScale : 1.0, HoverMs, Motion.SmoothOut);
    }

    private void ReleasePressScale(FrameworkElement button, bool hovered)
    {
        var releaseEase = Motion.Disabled
            ? null
            : new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.45 };
        AnimateScale(button, 1.0, ReleaseMs, releaseEase);

        var icon = IconFor(button);
        if (icon is null)
            return;
        AnimateScale(icon, hovered ? HoverIconScale : 1.0, ReleaseMs, releaseEase);
        AnimateOpacity(icon, RestIconOpacity, ReleaseMs, Motion.SmoothOut);
    }

    private System.Windows.Controls.Image? IconFor(FrameworkElement button)
    {
        if (ReferenceEquals(button, DonateBtn)) return DonateIcon;
        if (ReferenceEquals(button, BurgerBtn)) return BurgerIcon;
        if (ReferenceEquals(button, AnnotationBtn)) return AnnotationIcon;
        if (ReferenceEquals(button, ActionBtn)) return ActionIcon;
        if (ReferenceEquals(button, PinBtn)) return PinIcon;
        if (ReferenceEquals(button, MinimizeBtn)) return MinimizeIcon;
        if (ReferenceEquals(button, MaximizeBtn)) return MaximizeIcon;
        if (ReferenceEquals(button, CloseBtn)) return CloseIcon;
        return null;
    }

    private static bool IsPressed(FrameworkElement button) =>
        Mouse.LeftButton == MouseButtonState.Pressed && button.IsMouseOver;

    private static void EnsureScale(FrameworkElement element)
    {
        if (element.RenderTransform is not ScaleTransform)
        {
            element.RenderTransformOrigin = new System.Windows.Point(0.5, 0.5);
            element.RenderTransform = new ScaleTransform(1.0, 1.0);
        }
        else if (element.RenderTransformOrigin == new System.Windows.Point(0, 0))
        {
            element.RenderTransformOrigin = new System.Windows.Point(0.5, 0.5);
        }
    }

    private static void AnimateScale(FrameworkElement element, double scale, int milliseconds, IEasingFunction? easing)
    {
        EnsureScale(element);
        if (Motion.Disabled)
        {
            element.RenderTransform.BeginAnimation(ScaleTransform.ScaleXProperty, null);
            element.RenderTransform.BeginAnimation(ScaleTransform.ScaleYProperty, null);
            if (element.RenderTransform is ScaleTransform st)
                st.ScaleX = st.ScaleY = scale;
            return;
        }

        element.RenderTransform.BeginAnimation(
            ScaleTransform.ScaleXProperty, Motion.To(scale, milliseconds, easing ?? Motion.SmoothOut));
        element.RenderTransform.BeginAnimation(
            ScaleTransform.ScaleYProperty, Motion.To(scale, milliseconds, easing ?? Motion.SmoothOut));
    }

    private static void AnimateOpacity(UIElement element, double opacity, int milliseconds, IEasingFunction? easing)
    {
        if (Motion.Disabled)
        {
            element.BeginAnimation(UIElement.OpacityProperty, null);
            element.Opacity = opacity;
            return;
        }

        element.BeginAnimation(UIElement.OpacityProperty, Motion.To(opacity, milliseconds, easing ?? Motion.SmoothOut));
    }

    #endregion

    private static System.Drawing.Color TitleBarIconColor =>
        System.Drawing.Color.FromArgb(210, Theme.TextSecondary.R, Theme.TextSecondary.G, Theme.TextSecondary.B);

    private static System.Drawing.Color TitleBarHoverIconColor =>
        System.Drawing.Color.FromArgb(255, Theme.ChromeHoverInk.R, Theme.ChromeHoverInk.G, Theme.ChromeHoverInk.B);

    private static System.Drawing.Color TitleBarCloseHoverIconColor =>
        UiChrome.ToDrawingColor(Theme.OverlayWhite);

    private void BurgerBtn_Click(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        bool wasOpen = _burgerMenuOpen;
        ToggleTitleMenu(BurgerBtn.ContextMenu, BurgerBtn, ref _burgerMenuOpen);
        // The press landed here: keep the highlight when we just closed.
        if (wasOpen)
            ApplyButtonHoverVisual(BurgerBtn, true);
    }

    private void AnnotationBtn_Click(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        if (OwnerWindow is SettingsWindow)
        {
            CyberSnap.UI.Editor.EditorForm.ShowEditorEmptyOrPrompt();
        }
    }

    private void ActionBtn_Click(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        if (OwnerWindow is SettingsWindow)
        {
            ((App)Application.Current).ShowHistory();
            return;
        }
        if (OwnerWindow is HistoryWindow)
        {
            bool wasOpen = _actionMenuOpen;
            ToggleTitleMenu(ActionBtn.ContextMenu, ActionBtn, ref _actionMenuOpen);
            if (wasOpen)
                ApplyButtonHoverVisual(ActionBtn, true);
        }
    }

    private static void ToggleSetting(string propertyName, bool value)
    {
        ((App)Application.Current).ToggleHistorySetting(propertyName, value);
    }

    /// <summary>Renders a hamburger menu icon (☰) as a WPF bitmap.</summary>
    private static System.Windows.Media.Imaging.BitmapSource RenderHamburgerIcon(System.Drawing.Color color, int size)
    {
        var text = "\u2630"; // ☰ trigram for heaven = hamburger icon
        var visual = new System.Windows.Media.DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            var typeface = new System.Windows.Media.Typeface(new System.Windows.Media.FontFamily("Segoe UI Symbol"),
                System.Windows.FontStyles.Normal, System.Windows.FontWeights.Normal, System.Windows.FontStretches.Normal);
            // Slightly translucent to match other title bar icons
            var wpfColor = System.Windows.Media.Color.FromArgb(220, color.R, color.G, color.B);
            var brush = new System.Windows.Media.SolidColorBrush(wpfColor);
            var formatted = new System.Windows.Media.FormattedText(text,
                System.Globalization.CultureInfo.InvariantCulture,
                System.Windows.FlowDirection.LeftToRight, typeface, size * 0.9, brush, 1.0);
            dc.DrawText(formatted, new System.Windows.Point(0, -2));
        }
        var renderTarget = new System.Windows.Media.Imaging.RenderTargetBitmap(size, size, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
        renderTarget.Render(visual);
        return renderTarget;
    }
}
