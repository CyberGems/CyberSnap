using System.Runtime.InteropServices;
using System.Windows.Forms;
using CyberSnap.Helpers;
using CyberSnap.Services;

namespace CyberSnap.UI;

/// <summary>
/// Suite-standard styled context menu for WinForms text fields. Mirrors the WPF
/// <see cref="TextFieldContextMenu"/>: Undo, Redo, Cut, Copy, Paste, Select all
/// and Delete, localized, themed with the shared menu renderer, and acting on
/// the field that opened the menu. Keyboard shortcuts keep working natively.
/// </summary>
internal static class WinFormsTextFieldContextMenu
{
    private const int EmRedo = 0x0454;

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

    public static void Attach(TextBoxBase field)
    {
        if (field is null || field.ContextMenuStrip is not null)
            return;

        var history = new HistoryState();
        var menu = Build(field, history);
        field.ContextMenuStrip = menu;

        field.KeyDown += (_, e) => TrackHistoryKey(field, history, e);
        field.TextChanged += (_, _) => history.OnTextChanged();
        field.Disposed += (_, _) =>
        {
            try { menu.Dispose(); } catch { /* field already tearing down */ }
        };
    }

    private static ContextMenuStrip Build(TextBoxBase field, HistoryState history)
    {
        var menu = WindowsMenuRenderer.Create(showImages: true, minWidth: 220);

        var undo = WindowsMenuRenderer.Item("Undo", shortcut: "Ctrl+Z", iconId: "undo");
        var redo = WindowsMenuRenderer.Item("Redo", shortcut: "Ctrl+Y", iconId: "redo");
        var cut = WindowsMenuRenderer.Item("Cut", shortcut: "Ctrl+X", iconId: "cut");
        var copy = WindowsMenuRenderer.Item("Copy", shortcut: "Ctrl+C", iconId: "copy");
        var paste = WindowsMenuRenderer.Item("Paste", shortcut: "Ctrl+V", iconId: "paste");
        var selectAll = WindowsMenuRenderer.Item("Select all", shortcut: "Ctrl+A", iconId: "select");
        var delete = WindowsMenuRenderer.Item("Delete", shortcut: "Del", iconId: "trash", danger: true, dangerIconOnly: true);

        undo.Click += (_, _) =>
        {
            if (!field.CanUndo) return;
            history.BeginAction();
            field.Undo();
            history.EndAction(field is RichTextBox rtb ? rtb.CanRedo : true);
        };
        redo.Click += (_, _) =>
        {
            if (field is RichTextBox rtb)
            {
                if (!rtb.CanRedo) return;
                history.BeginAction();
                rtb.Redo();
                history.EndAction(rtb.CanRedo);
                return;
            }
            if (!history.CanRedo) return;
            history.BeginAction();
            SendMessage(field.Handle, EmRedo, IntPtr.Zero, IntPtr.Zero);
            history.EndAction(false);
        };
        cut.Click += (_, _) => { if (!field.ReadOnly && field.SelectionLength > 0) field.Cut(); };
        copy.Click += (_, _) => { if (field.SelectionLength > 0) field.Copy(); };
        paste.Click += (_, _) => { if (!field.ReadOnly && HasClipboardText()) field.Paste(); };
        selectAll.Click += (_, _) => { if (field.TextLength > 0) field.SelectAll(); };
        delete.Click += (_, _) =>
        {
            if (!field.ReadOnly && field.SelectionLength > 0)
                field.SelectedText = string.Empty;
        };

        menu.Items.Add(undo);
        menu.Items.Add(redo);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(cut);
        menu.Items.Add(copy);
        menu.Items.Add(paste);
        menu.Items.Add(selectAll);
        menu.Items.Add(delete);
        WindowsMenuRenderer.NormalizeItemWidths(menu, 220);

        menu.Opening += (_, _) =>
        {
            bool hasSelection = field.SelectionLength > 0;
            undo.Enabled = field.CanUndo;
            redo.Enabled = field is RichTextBox rich ? rich.CanRedo : history.CanRedo;
            cut.Enabled = !field.ReadOnly && hasSelection;
            copy.Enabled = hasSelection;
            paste.Enabled = !field.ReadOnly && HasClipboardText();
            selectAll.Enabled = field.TextLength > 0;
            delete.Enabled = !field.ReadOnly && hasSelection;
        };
        return menu;
    }

    private static void TrackHistoryKey(TextBoxBase field, HistoryState history, KeyEventArgs e)
    {
        if (!e.Control) return;
        if (e.KeyCode == Keys.Z && !e.Shift)
        {
            if (!field.CanUndo) return;
            history.BeginAction();
            field.BeginInvoke(new Action(() =>
            {
                if (field.IsDisposed) return;
                history.EndAction(field is RichTextBox rtb ? rtb.CanRedo : true);
            }));
            return;
        }
        if (e.KeyCode != Keys.Y) return;
        if (field is RichTextBox rich)
        {
            if (!rich.CanRedo) return;
            history.BeginAction();
            field.BeginInvoke(new Action(() =>
            {
                if (field.IsDisposed) return;
                history.EndAction(rich.CanRedo);
            }));
            return;
        }
        if (!history.CanRedo) return;
        history.BeginAction();
        SendMessage(field.Handle, EmRedo, IntPtr.Zero, IntPtr.Zero);
        history.EndAction(false);
        e.Handled = true;
        e.SuppressKeyPress = true;
    }

    private static bool HasClipboardText()
    {
        try { return !string.IsNullOrEmpty(Clipboard.GetText()); }
        catch (ExternalException) { return false; }
    }

    private sealed class HistoryState
    {
        private bool _actionInProgress;
        public bool CanRedo { get; private set; }

        public void BeginAction() => _actionInProgress = true;

        public void EndAction(bool canRedo)
        {
            _actionInProgress = false;
            CanRedo = canRedo;
        }

        public void OnTextChanged()
        {
            if (!_actionInProgress)
                CanRedo = false;
        }
    }
}
