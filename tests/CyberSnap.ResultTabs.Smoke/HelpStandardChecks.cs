using System.Globalization;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using CyberSnap.Helpers;
using CyberSnap.Models;
using CyberSnap.Services;
using CyberSnap.UI;
using CyberSnap.UI.Controls;
using CyberSnap.UI.Editor;
using Drawing = System.Drawing;
using Forms = System.Windows.Forms;

internal static partial class Program
{
    private static readonly string[] HelpStandardLanguages = ["en", "es", "de", "fr", "it", "pt-BR"];
    private static readonly AppThemeMode[] HelpStandardThemes = [AppThemeMode.Dark, AppThemeMode.Grayscale, AppThemeMode.Light];

    private sealed record HelpExpectedNode(bool IsSeparator, string Label, string IconId);

    private static void HelpAssert(bool condition, string message) => Assert(condition, message, false);

    private static void CheckHelpStandard(SettingsService settings, string temp, string? renderDirectory)
    {
        string originalLanguage = LocalizationService.CurrentLanguageCode;
        string originalLanguageSetting = settings.Settings.InterfaceLanguage;
        AppThemeMode originalTheme = settings.Settings.ThemeMode;
        double originalUiScale = UiScale.Current;
        try
        {
            UiScale.Set(UiScale.Default);
            HelpAssert(HelpMenuCatalog.Tray.Select(entry => entry.LabelKey).SequenceEqual(
                [
                    "Keyboard shortcuts", "Online documentation", "FAQ", "Changelog", "Report an issue",
                    "Copy diagnostic info", "Star on GitHub", "Official website", "Donate",
                    "Keep visible in tray...", "Check for updates...", "About CyberSnap..."
                ]), "the tray Help catalog follows the fixed suite order");
            HelpAssert(HelpMenuCatalog.Tray.Count(entry => entry.SeparatorBefore) == 3,
                "the tray Help catalog has exactly three separators");
            HelpAssert(HelpMenuCatalog.More.All(entry => entry.Action != HelpMenuAction.Donate),
                "the in-app Help catalog omits Donate");
            HelpAssert(HelpMenuCatalog.More.Count(entry => entry.SeparatorBefore) == 3,
                "the in-app Help catalog has exactly three separators");
            HelpAssert(HelpMenuCatalog.Tray.Single(entry => entry.Action == HelpMenuAction.OfficialWebsite).IconId == "gem",
                "the website row uses the suite diamond glyph");
            HelpAssert(HelpMenuCatalog.Tray.All(entry => FluentIcons.HasIcon(entry.IconId)),
                "every standard Help icon exists in the shared catalog");
            var closedProbe = new Window { Width = 120, Height = 80, ShowInTaskbar = false };
            closedProbe.Show();
            Pump();
            closedProbe.Close();
            Pump();
            HelpAssert(DiagnosticReportService.Build(settings.Settings, closedProbe)
                    .StartsWith("CyberSnap diagnostic report", StringComparison.Ordinal),
                "diagnostic info still builds after its owner window closed");

            foreach (string language in HelpStandardLanguages)
            {
                LocalizationService.ApplyCurrentCulture(language);
                foreach (var entry in HelpMenuCatalog.Tray)
                    HelpAssert(!string.IsNullOrWhiteSpace(LocalizationService.Translate(entry.LabelKey)),
                        $"Help label {entry.LabelKey} is translated in {language}");
                HelpAssert(!string.IsNullOrWhiteSpace(LocalizationService.Translate("Help")),
                    "the Help trigger is translated in " + language);
                CheckAboutDiagnosticLabel(language, settings);
            }

            foreach (var theme in HelpStandardThemes)
            foreach (string language in HelpStandardLanguages)
            {
                ApplyHelpFixture(theme, language);
                string context = $"{theme}/{language}";
                CheckHelpCatalogLayout(context);
                CheckTrayHelpLayout(language, theme, context, renderDirectory);
                CheckTitleBarHelpLayout(language, theme, context, renderDirectory);
                CheckWidgetHelpLayout(temp, language, theme, context, renderDirectory);
                CheckEditorHelpLayout(language, theme, context, renderDirectory);
            }
        }
        finally
        {
            UiScale.Set(originalUiScale);
            settings.Settings.InterfaceLanguage = originalLanguageSetting;
            settings.Settings.ThemeMode = originalTheme;
            LocalizationService.ApplyCurrentCulture(originalLanguage);
            Theme.SetMode(originalTheme);
            Theme.ApplyTo(Application.Current.Resources);
        }
    }

    private static void ApplyHelpFixture(AppThemeMode theme, string language)
    {
        Theme.SetMode(theme);
        Theme.ApplyTo(Application.Current.Resources);
        LocalizationService.ApplyCurrentCulture(language);
    }

    private static void CheckHelpCatalogLayout(string context)
    {
        foreach (var entry in HelpMenuCatalog.Tray)
        {
            string label = LocalizationService.Translate(entry.LabelKey);
            HelpAssert(!string.IsNullOrWhiteSpace(label), $"{context}: missing translation for {entry.LabelKey}");
            HelpAssert(!label.Contains("...", StringComparison.Ordinal) || entry.LabelKey.EndsWith("...", StringComparison.Ordinal),
                $"{context}: unexpected ellipsis in {entry.LabelKey}");
        }
        HelpAssert(HelpMenuCatalog.Tray[0].Shortcut == "Ctrl+/", context + ": Keyboard shortcuts keeps Ctrl+/");
    }

    private static List<HelpExpectedNode> ExpectedHelpNodes(IReadOnlyList<HelpMenuEntry> entries,
        string? extraLabelKey = null, string? extraIconId = null)
    {
        var nodes = new List<HelpExpectedNode>();
        if (extraLabelKey is not null)
        {
            nodes.Add(new HelpExpectedNode(false, LocalizationService.Translate(extraLabelKey), extraIconId ?? "question"));
            nodes.Add(new HelpExpectedNode(true, "", ""));
        }
        foreach (var entry in entries)
        {
            if (entry.SeparatorBefore)
                nodes.Add(new HelpExpectedNode(true, "", ""));
            nodes.Add(new HelpExpectedNode(false, LocalizationService.Translate(entry.LabelKey), entry.IconId));
        }
        return nodes;
    }

    private static void CheckAboutDiagnosticLabel(string language, SettingsService settings)
    {
        string expected = LocalizationService.Translate(language, "Copy diagnostic info");
        settings.Settings.InterfaceLanguage = language;
        var window = new AboutWindow(settings);
        try
        {
            var button = (Button)window.FindName("AboutFooterDiagBtn");
            HelpAssert((string)button.ToolTip == expected,
                $"About uses the canonical diagnostic label in {language}: {(string)button.ToolTip}");
            HelpAssert(AutomationProperties.GetName(button) == expected,
                $"About exposes the canonical diagnostic label to assistive tech in {language}");
        }
        finally
        {
            window.Close();
            Pump();
        }
    }

    private static void CheckTrayHelpLayout(string language, AppThemeMode theme, string context, string? renderDirectory)
    {
        var tray = new TrayContextMenuWindow(null!, new Drawing.Point(400, 400))
        {
            IsHitTestVisible = false
        };
        tray.Deactivated -= (EventHandler)Delegate.CreateDelegate(typeof(EventHandler), tray,
            typeof(TrayContextMenuWindow).GetMethod("Window_Deactivated", BindingFlags.Instance | BindingFlags.NonPublic)!);
        try
        {
            tray.Show();
            Pump();
            Call(tray, "PanelMenu_Click", tray, new RoutedEventArgs());
            Pump();
            var panelPopup = (Popup)Field(tray, "_panelPopup");
            HelpAssert(panelPopup.IsOpen, context + ": tray More opens");
            var panelShell = (Border)panelPopup.Child;
            var rows = (StackPanel)panelShell.Child;
            var helpRow = (Button)rows.Children[^1];
            HelpAssert(AutomationProperties.GetName(helpRow) == LocalizationService.Translate("Help"),
                context + ": tray More exposes the localized Help trigger");
            HelpAssert(helpRow.ToolTip is null, context + ": tray Help trigger has no redundant tooltip");
            helpRow.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Pump();

            var helpPopup = (Popup)Field(tray, "_panelHelpPopup");
            HelpAssert(helpPopup.IsOpen, context + ": tray Help opens as a side flyout");
            var helpShell = (Border)helpPopup.Child;
            var helpItems = (StackPanel)helpShell.Child;
            HelpAssert(helpShell.IsVisible, context + ": tray Help flyout is visible");
            helpShell.UpdateLayout();

            var expected = ExpectedHelpNodes(HelpMenuCatalog.Tray);
            HelpAssert(helpItems.Children.Count == expected.Count,
                $"{context}: tray Help row count {helpItems.Children.Count}, expected {expected.Count}");
            for (int index = 0; index < expected.Count; index++)
            {
                var child = helpItems.Children[index];
                var node = expected[index];
                if (node.IsSeparator)
                {
                    HelpAssert(child is Border { Height: 1 } divider && divider.ActualWidth > 0,
                        $"{context}: tray Help separator {index} is a divider");
                    continue;
                }
                HelpAssert(child is Button, $"{context}: tray Help row {index} is a button");
                var button = (Button)child;
                HelpAssert(AutomationProperties.GetName(button) == node.Label,
                    $"{context}: tray Help row {index} accessible name {AutomationProperties.GetName(button)} != {node.Label}");
                HelpAssert(button.ToolTip is null, $"{context}: tray Help row {node.Label} has no tooltip");
                HelpAssert(button.Content is StackPanel content && content.Children.Count == 2
                    && content.Children[0] is Image { Source: not null }
                    && content.Children[1] is TextBlock,
                    $"{context}: tray Help row {node.Label} keeps its icon and label");
                var contentStack = (StackPanel)button.Content;
                var icon = (Image)contentStack.Children[0];
                var label = (TextBlock)contentStack.Children[1];
                HelpAssert(label.Text == node.Label, $"{context}: tray Help row text is {node.Label}");
                HelpAssert(label.TextTrimming == TextTrimming.None && label.TextWrapping == TextWrapping.NoWrap
                    && double.IsPositiveInfinity(label.MaxWidth),
                    $"{context}: tray Help row {node.Label} never wraps, trims or caps its width");
                double needed = MeasureUnconstrainedText(label);
                HelpAssert(label.ActualWidth + 1 >= needed,
                    $"{context}: tray Help label '{node.Label}' needs {needed:0.#}px but has {label.ActualWidth:0.#}px");
                var bounds = button.TransformToAncestor(helpShell).TransformBounds(new Rect(button.RenderSize));
                HelpAssert(bounds.Left >= -0.5 && bounds.Right <= helpShell.ActualWidth + 1,
                    $"{context}: tray Help row '{node.Label}' stays inside the flyout ({bounds.Right:0.#} > {helpShell.ActualWidth:0.#})");
                HelpAssert(icon.ActualWidth > 0 && icon.ActualHeight > 0,
                    $"{context}: tray Help row {node.Label} paints its icon");
            }
            HelpAssert(double.IsPositiveInfinity(helpShell.MaxWidth) || helpShell.MaxWidth >= helpShell.ActualWidth,
                context + ": tray Help flyout has no fixed maximum width");
            HelpAssert(helpShell.ActualWidth > 180, context + ": tray Help flyout grows for its localized labels");
            if (renderDirectory is not null)
                Render(helpShell, renderDirectory, $"help-tray-{theme}-{language}.png");
        }
        finally
        {
            tray.Close();
            Pump();
        }
    }

    private static double MeasureUnconstrainedText(TextBlock reference)
    {
        var probe = new TextBlock
        {
            Text = reference.Text,
            FontFamily = reference.FontFamily,
            FontSize = reference.FontSize,
            FontStretch = reference.FontStretch,
            FontStyle = reference.FontStyle,
            FontWeight = reference.FontWeight,
            TextWrapping = TextWrapping.NoWrap,
        };
        probe.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        return probe.DesiredSize.Width;
    }

    private static void CheckTitleBarHelpLayout(string language, AppThemeMode theme, string context, string? renderDirectory)
    {
        var titleBar = new CyberSnapTitleBar();
        var host = new Window
        {
            Width = 260, Height = 120, Left = 80, Top = 80, ShowInTaskbar = false,
            WindowStyle = WindowStyle.None, AllowsTransparency = true,
            Background = Brushes.Transparent, Content = titleBar,
        };
        var menu = new ContextMenu();
        if (titleBar.Resources["HistoryActionsMenuStyle"] is Style menuStyle)
            menu.Style = menuStyle;
        if (titleBar.Resources["HistoryActionsMenuItem"] is Style itemStyle)
            menu.Resources["HistoryActionsMenuItem"] = itemStyle;
        var buildHelp = typeof(CyberSnapTitleBar).GetMethod("CreateHelpSubmenu", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var help = (MenuItem)buildHelp.Invoke(titleBar, new object?[] { menu })!;
        menu.Items.Add(help);
        try
        {
            host.Show();
            Pump();
            menu.PlacementTarget = titleBar;
            menu.IsOpen = true;
            Pump();
            help.IsSubmenuOpen = true;
            Pump();
            HelpAssert(menu.IsOpen && help.IsSubmenuOpen, context + ": titlebar Help submenu opens");
            help.UpdateLayout();
            Pump();

            var expected = ExpectedHelpNodes(HelpMenuCatalog.More);
            HelpAssert(help.Items.Count == expected.Count,
                $"{context}: titlebar Help item count {help.Items.Count}, expected {expected.Count}");
            for (int index = 0; index < expected.Count; index++)
            {
                var node = expected[index];
                if (node.IsSeparator)
                {
                    HelpAssert(help.Items[index] is Separator,
                        $"{context}: titlebar Help separator {index} is a Separator");
                    continue;
                }
                HelpAssert(help.Items[index] is MenuItem item, $"{context}: titlebar Help row {index} is a MenuItem");
                var menuItem = (MenuItem)help.Items[index];
                HelpAssert((string)menuItem.Header == node.Label,
                    $"{context}: titlebar Help row {index} label is {node.Label}");
                HelpAssert(menuItem.Icon is Image { Source: not null },
                    $"{context}: titlebar Help row {node.Label} has an icon");
                HelpAssert(menuItem.ToolTip is null, $"{context}: titlebar Help row {node.Label} has no tooltip");
                if (node.Label == LocalizationService.Translate("Keyboard shortcuts"))
                    HelpAssert(menuItem.InputGestureText == "Ctrl+/",
                        context + ": titlebar Keyboard shortcuts keeps its Ctrl+/ gesture");
                var textBlock = VisualDescendants(menuItem).OfType<TextBlock>()
                    .FirstOrDefault(text => text.Text == node.Label);
                HelpAssert(textBlock is not null && textBlock.ActualWidth > 0,
                    $"{context}: titlebar Help row {node.Label} rendered its label");
                HelpAssert(textBlock!.TextTrimming == TextTrimming.None
                    && textBlock.TextWrapping == TextWrapping.NoWrap,
                    $"{context}: titlebar Help row {node.Label} never wraps or trims");
                double needed = MeasureUnconstrainedText(textBlock);
                HelpAssert(textBlock.ActualWidth + 1 >= needed,
                    $"{context}: titlebar label '{node.Label}' needs {needed:0.#}px but has {textBlock.ActualWidth:0.#}px");
                HelpAssert(menuItem.ActualWidth + 1 >= textBlock.ActualWidth,
                    $"{context}: titlebar row {node.Label} does not clip its label");
            }
            if (renderDirectory is not null)
                CaptureTitlebarHelp(help, renderDirectory, $"help-titlebar-{theme}-{language}.png");
        }
        finally
        {
            menu.IsOpen = false;
            host.Close();
            Pump();
        }
    }

    private static void CaptureTitlebarHelp(MenuItem help, string directory, string name)
    {
        if (help.ActualWidth <= 0 || help.ActualHeight <= 0) return;
        var visual = VisualTreeHelper.GetParent(help) is null ? null : (Visual)help;
        if (visual is null) return;
        var dpi = VisualTreeHelper.GetDpi(visual);
        var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap(
            (int)Math.Ceiling(help.ActualWidth * dpi.DpiScaleX),
            (int)Math.Ceiling(help.ActualHeight * dpi.DpiScaleY),
            96 * dpi.DpiScaleX, 96 * dpi.DpiScaleY, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        Directory.CreateDirectory(directory);
        using var file = File.Create(Path.Combine(directory, name));
        var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
        encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
        encoder.Save(file);
    }

    private static void CheckWidgetHelpLayout(string temp, string language, AppThemeMode theme, string context, string? renderDirectory)
    {
        using var settings = new SettingsService(Path.Combine(temp, $"help-widget-{theme}-{language}.json"));
        settings.Settings.InterfaceLanguage = language;
        settings.Settings.ThemeMode = theme;
        settings.Settings.DisableAnimations = true;
        settings.Save();
        var widget = new CaptureWidgetWindow(settings) { IsHitTestVisible = false };
        try
        {
            widget.Show();
            GetField<DispatcherTimer>(widget, "_activeMonitorTimer").Stop();
            Call(widget, "ExpandWidget");
            AwaitCondition(() => !widget.HasAnimatedProperties, "widget expansion did not settle (" + context + ")");
            Pump();
            var menu = (Forms.ContextMenuStrip)Call(widget, "BuildMoreMenu")!;
            KeepVisibleForMeasurement(menu);
            Call(widget, "ShowThemedMenu", menu, true);
            Pump();
            HelpAssert(menu.Visible, context + ": widget More menu opens");
            HelpAssert(menu.Items[0] is Forms.ToolStripMenuItem donate && donate.Text == LocalizationService.Translate("Donate")
                && donate.Image is not null && menu.Items[1] is Forms.ToolStripSeparator,
                context + ": widget More keeps Donate as its first row, separated from the rest");
            var rootLabels = menu.Items.OfType<Forms.ToolStripMenuItem>().Select(item => item.Text).ToArray();
            string[] expectedRoot =
            [
                "Donate", "Widget", "Image capture", "Scrolling capture", "Video (MP4)", "GIF", "OCR",
                "Color picker", "QR and Barcodes", "Achievements...", "Configuration...", "Help"
            ];
            HelpAssert(rootLabels.SequenceEqual(expectedRoot.Select(LocalizationService.Translate)),
                context + ": widget More root order: " + string.Join(", ", rootLabels));
            HelpAssert(menu.Items[^1] is Forms.ToolStripMenuItem helpRoot
                && helpRoot.Text == LocalizationService.Translate("Help"),
                context + ": widget Help is the last More row");
            var help = (Forms.ToolStripMenuItem)menu.Items[^1];
            help.ShowDropDown();
            KeepVisibleForMeasurement(help.DropDown);
            Pump();
            HelpAssert(help.DropDown.Visible, context + ": widget Help submenu opens");
            var expected = ExpectedHelpNodes(HelpMenuCatalog.More, "Widget guide", "question");
            AssertWinFormsHelpNodes(help.DropDownItems, expected, context + " widget", showImages: true);
            var work = WidgetStatic<Drawing.Rectangle>("GetPhysicalWorkingArea",
                Forms.Screen.FromHandle(new WindowInteropHelper(widget).Handle));
            HelpAssert(work.Contains(help.DropDown.Bounds),
                $"{context}: widget Help submenu stays on its monitor ({help.DropDown.Bounds} in {work})");
            if (renderDirectory is not null)
            {
                using var image = new Drawing.Bitmap(help.DropDown.Width, help.DropDown.Height);
                help.DropDown.DrawToBitmap(image, new Drawing.Rectangle(0, 0, image.Width, image.Height));
                Directory.CreateDirectory(renderDirectory);
                image.Save(Path.Combine(renderDirectory, $"help-widget-{theme}-{language}.png"));
            }
            help.HideDropDown();
            menu.Close();
            Pump();
        }
        finally
        {
            widget.Close();
            Pump();
        }
    }

    private static void CheckEditorHelpLayout(string language, AppThemeMode theme, string context, string? renderDirectory)
    {
        using var bitmap = new Drawing.Bitmap(128, 128);
        using var editor = new EditorForm(bitmap);
        var close = typeof(EditorForm).GetMethod("OnFormClosing",
            BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)!
            .CreateDelegate<Forms.FormClosingEventHandler>(editor);
        editor.FormClosing -= close;
        using var menu = (Forms.ContextMenuStrip)Call(editor, "BuildBurgerMenu")!;
        try
        {
            HelpAssert(menu.Items[0] is Forms.ToolStripMenuItem donate && donate.Text == LocalizationService.Translate("Donate")
                && donate.Image is not null && menu.Items[1] is Forms.ToolStripSeparator,
                context + ": Editor More keeps Donate as its first row, separated from the rest");
            var help = menu.Items.OfType<Forms.ToolStripMenuItem>()
                .SingleOrDefault(item => item.Text == LocalizationService.Translate("Help"));
            HelpAssert(help is not null, context + ": Editor More contains Help");
            if (help is null)
                return;
            // BuildBurgerMenu normalizes widths eagerly; just ensure the lazy test hook is not needed here.
            var expected = ExpectedHelpNodes(HelpMenuCatalog.More, "Editor Quick Start...", "question");
            AssertWinFormsHelpNodes(help.DropDownItems, expected, context + " editor", showImages: true);
            HelpAssert(help.DropDownItems.OfType<Forms.ToolStripMenuItem>()
                .All(item => !(item.Text?.StartsWith("Wiki:", StringComparison.Ordinal) ?? false)),
                context + ": Editor Help has no per-window wiki rows");
            if (renderDirectory is not null)
            {
                using var image = new Drawing.Bitmap(help.DropDown.Width, help.DropDown.Height);
                help.DropDown.DrawToBitmap(image, new Drawing.Rectangle(0, 0, image.Width, image.Height));
                Directory.CreateDirectory(renderDirectory);
                image.Save(Path.Combine(renderDirectory, $"help-editor-{theme}-{language}.png"));
            }
        }
        finally
        {
            menu.Dispose();
        }
    }

    private static void AssertWinFormsHelpNodes(Forms.ToolStripItemCollection items, List<HelpExpectedNode> expected,
        string context, bool showImages)
    {
        HelpAssert(items.Count == expected.Count,
            $"{context}: Help row count {items.Count}, expected {expected.Count}");
        for (int index = 0; index < expected.Count; index++)
        {
            var node = expected[index];
            var item = items[index];
            if (node.IsSeparator)
            {
                HelpAssert(item is Forms.ToolStripSeparator, $"{context}: Help separator {index} is a separator");
                continue;
            }
            HelpAssert(item is Forms.ToolStripMenuItem, $"{context}: Help row {index} is a menu item");
            var menuItem = (Forms.ToolStripMenuItem)item;
            HelpAssert(menuItem.Text == node.Label,
                $"{context}: Help row {index} label '{menuItem.Text}' != '{node.Label}'");
            HelpAssert(menuItem.Image is not null && menuItem.ImageScaling == Forms.ToolStripItemImageScaling.None,
                $"{context}: Help row '{node.Label}' has its unscaled icon");
            HelpAssert(string.IsNullOrEmpty(menuItem.ToolTipText),
                $"{context}: Help row '{node.Label}' has no tooltip");
            HelpAssert(!menuItem.AutoSize && menuItem.Width > 0,
                $"{context}: Help row '{node.Label}' has an explicit width");
            if (node.Label == LocalizationService.Translate("Keyboard shortcuts"))
                HelpAssert(menuItem.ShortcutKeyDisplayString == "Ctrl+/",
                    context + ": Keyboard shortcuts keeps Ctrl+/");
            var font = menuItem.Font ?? menuItem.Owner?.Font ?? Forms.Control.DefaultFont;
            int textWidth = Forms.TextRenderer.MeasureText(menuItem.Text, font, Drawing.Size.Empty,
                Forms.TextFormatFlags.NoPadding | Forms.TextFormatFlags.SingleLine | Forms.TextFormatFlags.NoPrefix).Width;
            int shortcutWidth = string.IsNullOrEmpty(menuItem.ShortcutKeyDisplayString) ? 0
                : Forms.TextRenderer.MeasureText(menuItem.ShortcutKeyDisplayString, font).Width + 18;
            int left = (showImages ? 43 : 14) + menuItem.Padding.Left;
            int available = menuItem.Width - left - shortcutWidth - 12;
            HelpAssert(textWidth <= available + 2,
                $"{context}: Help row '{node.Label}' needs {textWidth}px but has {available}px "
                + $"(width={menuItem.Width}, font={font.Size}pt/{font.Height}px)");
        }
    }
}
