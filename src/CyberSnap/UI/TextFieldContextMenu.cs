using System.Windows;
using System.Windows.Controls;
using TextBoxBase = System.Windows.Controls.Primitives.TextBoxBase;
using System.Windows.Input;
using CyberSnap.Services;
using Clipboard = System.Windows.Clipboard;
using Control = System.Windows.Controls.Control;
using RichTextBox = System.Windows.Controls.RichTextBox;
using TextBox = System.Windows.Controls.TextBox;

namespace CyberSnap.UI;

internal static class TextFieldContextMenu
{
    private static bool _initialized;

    internal static void Initialize()
    {
        if (_initialized) return;
        _initialized = true;
        EventManager.RegisterClassHandler(typeof(TextBoxBase), FrameworkElement.ContextMenuOpeningEvent,
            new ContextMenuEventHandler(Open), true);
        EventManager.RegisterClassHandler(typeof(PasswordBox), FrameworkElement.ContextMenuOpeningEvent,
            new ContextMenuEventHandler(Open), true);
    }

    private const string MenuTag = "CyberSnap.TextFieldMenu";

    private static void Open(object sender, ContextMenuEventArgs e)
    {
        if (sender is not Control field) return;
        // Only replace the default WPF menu. A field that already carries the app's
        // own styled menu (the Gallery search box) keeps its richer commands.
        if (field.ContextMenu is not null && !Equals(field.ContextMenu.Tag, MenuTag))
            return;
        e.Handled = true;
        field.Focus();
        var menu = Create(field);
        menu.Tag = MenuTag;
        field.ContextMenu = menu;
        menu.IsOpen = true;
    }

    internal static ContextMenu Create(Control field)
    {
        var menu = new ContextMenu { PlacementTarget = field };
        menu.SetResourceReference(FrameworkElement.StyleProperty, "TextFieldMenu");
        menu.Opened += (_, _) => CommandManager.InvalidateRequerySuggested();
        Add("Undo", "\uE7A7", ApplicationCommands.Undo);
        Add("Redo", "\uE7A6", ApplicationCommands.Redo);
        Add("Cut", "\uE8C6", ApplicationCommands.Cut);
        Add("Copy", "\uE8C8", ApplicationCommands.Copy);
        Add("Paste", "\uE77F", ApplicationCommands.Paste, HasClipboardText());
        Add("Select all", "\uE8B3", ApplicationCommands.SelectAll,
            field is not TextBox text || text.Text.Length > 0);
        Add("Delete", "\uE74D", System.Windows.Documents.EditingCommands.Delete,
            field is TextBox box ? !box.IsReadOnly && box.SelectionLength > 0
                : field is RichTextBox rich && !rich.IsReadOnly && !rich.Selection.IsEmpty);
        return menu;

        void Add(string label, string glyph, RoutedUICommand command, bool enabled = true)
        {
            var item = new MenuItem
            {
                Header = LocalizationService.Translate(label),
                Icon = new TextBlock { Text = glyph, FontFamily = new System.Windows.Media.FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets") },
                Command = command,
                CommandTarget = field,
                IsEnabled = enabled
            };
            item.SetResourceReference(FrameworkElement.StyleProperty, "TextFieldMenuItem");
            menu.Items.Add(item);
        }
    }

    private static bool HasClipboardText()
    {
        try { return !string.IsNullOrEmpty(Clipboard.GetText()); }
        catch (System.Runtime.InteropServices.ExternalException) { return false; }
    }
}
