using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using CyberSnap.Models;
using CyberSnap.Services;
using CyberSnap.UI;

internal static partial class Program
{
    /// <summary>
    /// Walks the real visual tree of the themed dialogs in every theme and
    /// measures each piece of text against the background it is actually
    /// painted on (composited through transparent layers). Disabled controls are
    /// skipped: WCAG exempts them, and their dimmed ink is intentional.
    /// </summary>
    private static void CheckDialogThemeContrast(SettingsService settings, string? renderDirectory)
    {
        try
        {
            foreach (var mode in new[] { AppThemeMode.Dark, AppThemeMode.Grayscale, AppThemeMode.Light })
            {
                Theme.SetMode(mode);
                // The real app installs the palette into its resources at startup;
                // without this the XAML DynamicResources stay unresolved and the
                // windows render with default black text on a transparent shell.
                Theme.ApplyTo(Application.Current.Resources);

                WalkAndRender(CreateConfirmDialog(), $"confirm dialog ({mode})", renderDirectory, $"confirm-{mode}.png");
                WalkAndRender(CreatePdfExportDialog(), $"PDF export dialog ({mode})", renderDirectory, $"pdf-export-{mode}.png");
                WalkAndRender(CreateUpdateNotice(), $"update notice ({mode})", renderDirectory, $"update-notice-{mode}.png");
                WalkAndRender(CreatePinSourceWindow(), $"pin source window ({mode})", renderDirectory, $"pin-source-{mode}.png");
                WalkAndRender(OcrResultWindow.ShowResult("E2E sample OCR text", settings),
                    $"OCR result window ({mode})", renderDirectory, $"ocr-result-{mode}.png");
                WalkAndRender(QrResultWindow.ShowResult("https://cybergems.example", ZXing.BarcodeFormat.QR_CODE, settings),
                    $"QR result window ({mode})", renderDirectory, $"qr-result-{mode}.png");
            }
        }
        finally
        {
            Theme.SetMode(AppThemeMode.Dark);
            Theme.ApplyTo(Application.Current.Resources);
        }
    }

    private static void WalkAndRender(Window window, string context, string? renderDirectory, string fileName)
    {
        try
        {
            // Render first: the capture is also the evidence when the check fails.
            Render(window, renderDirectory, fileName);
            AssertTextContrast(window, context);
        }
        finally
        {
            window.Close();
            Pump();
        }
    }

    private static Window CreatePinSourceWindow()
    {
        var window = new PinSourceWindow();
        window.Show();
        Pump();
        return window;
    }

    private static Window CreateUpdateNotice()
    {
        var notice = new UpdateNoticeWindow { Width = 320 };
        var phaseType = typeof(UpdateNoticeWindow).Assembly.GetType("CyberSnap.UpdateNoticePhase", throwOnError: true)!;
        var render = typeof(UpdateNoticeWindow).GetMethod("Render",
            BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)!;
        var release = new UpdateCheckResult(new Version(1, 0), new Version(2, 0), "v2.0.0",
            "https://github.com/CyberGems/CyberSnap/releases", null, DateTimeOffset.UtcNow,
            "### Highlights\n- One change\n- Another change");
        render.Invoke(notice, [release, Enum.Parse(phaseType, "Available"), new UpdateDownloadProgress(0, null), false, null]);
        notice.Show();
        Pump();
        return notice;
    }

    private static Window CreateConfirmDialog()
    {
        var type = typeof(ThemedConfirmDialog);
        var kindType = type.GetNestedType("Kind", BindingFlags.NonPublic)!;
        var constructor = type.GetConstructor(
            BindingFlags.NonPublic | BindingFlags.Instance,
            binder: null,
            [typeof(string), typeof(string), typeof(string), typeof(string), kindType,
             typeof(string), typeof(bool), typeof(string), typeof(string)],
            modifiers: null)!;
        var dialog = (Window)constructor.Invoke(
            ["Delete capture?", "This cannot be undone.", "Delete", "Cancel",
             Enum.Parse(kindType, "Danger"), null, false, null, null]);
        dialog.Show();
        Pump();
        return dialog;
    }

    private static Window CreatePdfExportDialog()
    {
        var constructor = typeof(ThemedPdfExportDialog).GetConstructor(
            BindingFlags.NonPublic | BindingFlags.Instance, binder: null,
            [typeof(System.Drawing.Bitmap)], modifiers: null)!;
        var dialog = (Window)constructor.Invoke([null]);
        dialog.Show();
        Pump();
        return dialog;
    }

    private static void AssertTextContrast(Window window, string context)
    {
        // The dialogs are transparent windows with a panel inside, so the
        // backdrop starts at the app background and layers composite over it.
        var backdrop = window.Background is SolidColorBrush shell && shell.Color.A == 255
            ? shell.Color
            : Theme.BgPrimary;

        foreach (var element in AllVisualDescendants(window))
        {
            switch (element)
            {
                case TextBlock text when text.IsVisible && text.IsEnabled &&
                                          !string.IsNullOrWhiteSpace(text.Text) &&
                                          text.Foreground is SolidColorBrush ink:
                    if (TryGetBoundsInWindow(text, window, out _) &&
                        EffectiveBackground(text, backdrop) is { } textBackground)
                        AssertInk(context, text.Text, ink.Color, textBackground);
                    break;

                case Button button when button.IsVisible && button.IsEnabled &&
                                         button.Content is string label &&
                                         button.Foreground is SolidColorBrush buttonInk:
                    if (TryGetBoundsInWindow(button, window, out _) &&
                        EffectiveBackground(button, backdrop) is { } buttonBackground)
                        AssertInk(context, label, buttonInk.Color, buttonBackground);
                    break;
            }
        }
    }

    /// <summary>
    /// True when the element is laid out and inside the window's visible area.
    /// Template internals that are never painted report a visible state but have
    /// no real bounds, and asserting on them measures nothing.
    /// </summary>
    private static bool TryGetBoundsInWindow(FrameworkElement element, Window window, out Rect bounds)
    {
        bounds = Rect.Empty;
        if (element.ActualWidth <= 0 || element.ActualHeight <= 0)
            return false;
        try
        {
            bounds = element.TransformToAncestor(window).TransformBounds(new Rect(element.RenderSize));
        }
        catch (InvalidOperationException)
        {
            return false;
        }
        return bounds.Width > 0 && bounds.Height > 0 &&
               bounds.Right > 0 && bounds.Bottom > 0 &&
               bounds.Left < window.ActualWidth && bounds.Top < window.ActualHeight;
    }

    private static void AssertInk(string context, string text, Color ink, Color background)
    {
        var rendered = Composite(ink, background);
        var ratio = ContrastRatio(rendered, background);
        var label = text.Length > 40 ? text[..40] + "..." : text;
        Assert(ratio >= 4.5, $"{context}: '{label}' contrast is {ratio:F2}:1 (minimum 4.5:1, ink {ink}, background {background})");
    }

    private static IEnumerable<DependencyObject> AllVisualDescendants(DependencyObject root)
    {
        var count = VisualTreeHelper.GetChildrenCount(root);
        for (var index = 0; index < count; index++)
        {
            var child = VisualTreeHelper.GetChild(root, index);
            yield return child;
            foreach (var descendant in AllVisualDescendants(child))
                yield return descendant;
        }
    }

    /// <summary>
    /// Opaque colour an element's text is painted on, compositing every solid
    /// layer up to the window. Null when a gradient or other non-solid layer is
    /// involved: that cannot be measured faithfully here, so the element is
    /// skipped instead of asserted against a wrong background.
    /// </summary>
    private static Color? EffectiveBackground(DependencyObject element, Color backdrop)
    {
        var layers = new Stack<Color>();
        var current = VisualTreeHelper.GetParent(element);
        while (current is not null and not Window)
        {
            Brush? brush = current switch
            {
                Panel panel => panel.Background,
                Border border => border.Background,
                Control control => control.Background,
                _ => null
            };
            if (brush is SolidColorBrush solid)
            {
                if (solid.Color.A > 0)
                    layers.Push(solid.Color);
            }
            else if (brush is not null)
            {
                return null;
            }
            current = VisualTreeHelper.GetParent(current);
        }

        var result = backdrop;
        while (layers.Count > 0)
            result = Composite(layers.Pop(), result);
        return result;
    }
}
