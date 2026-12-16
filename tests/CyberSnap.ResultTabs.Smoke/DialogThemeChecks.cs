using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using CyberSnap.Models;
using CyberSnap.UI;

internal static partial class Program
{
    /// <summary>
    /// Walks the real visual tree of the themed dialogs in every theme and
    /// measures each piece of text against the background it is actually
    /// painted on (composited through transparent layers). Disabled controls are
    /// skipped: WCAG exempts them, and their dimmed ink is intentional.
    /// </summary>
    private static void CheckDialogThemeContrast()
    {
        try
        {
            foreach (var mode in new[] { AppThemeMode.Dark, AppThemeMode.Grayscale, AppThemeMode.Light })
            {
                Theme.SetMode(mode);

                var confirm = CreateConfirmDialog();
                try
                {
                    AssertTextContrast(confirm, $"confirm dialog ({mode})");
                }
                finally
                {
                    confirm.Close();
                    Pump();
                }

                var export = CreatePdfExportDialog();
                try
                {
                    AssertTextContrast(export, $"PDF export dialog ({mode})");
                }
                finally
                {
                    export.Close();
                    Pump();
                }
            }
        }
        finally
        {
            Theme.SetMode(AppThemeMode.Dark);
        }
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
                    AssertInk(context, text.Text, ink.Color, EffectiveBackground(text, backdrop));
                    break;

                case Button button when button.IsVisible && button.IsEnabled &&
                                         button.Content is string label &&
                                         button.Foreground is SolidColorBrush buttonInk:
                    AssertInk(context, label, buttonInk.Color, EffectiveBackground(button, backdrop));
                    break;
            }
        }
    }

    private static void AssertInk(string context, string text, Color ink, Color background)
    {
        var rendered = Composite(ink, background);
        var ratio = ContrastRatio(rendered, background);
        var label = text.Length > 40 ? text[..40] + "..." : text;
        Assert(ratio >= 4.5, $"{context}: '{label}' contrast is {ratio:F2}:1 (minimum 4.5:1)");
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

    /// <summary>Opaque colour an element's text is painted on, compositing every solid layer up to the window.</summary>
    private static Color EffectiveBackground(DependencyObject element, Color backdrop)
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
            if (brush is SolidColorBrush solid && solid.Color.A > 0)
                layers.Push(solid.Color);
            current = VisualTreeHelper.GetParent(current);
        }

        var result = backdrop;
        while (layers.Count > 0)
            result = Composite(layers.Pop(), result);
        return result;
    }
}
