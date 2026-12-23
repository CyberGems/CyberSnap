using System.Runtime.InteropServices;
using System.Windows.Forms;
using CyberSnap.Helpers;
using CyberSnap.Services;

namespace CyberSnap.UI;

/// <summary>
/// Suite-standard styled context menu for WinForms text fields. Mirrors the WPF
/// <see cref="TextFieldContextMenu"/>: Undo, Redo, Cut, Copy, Paste, Select all
/// and Delete, localized, themed with the shared menu renderer, and acting on
/// the field that opened the menu.
/// Plain TextBox controls use the Win32 EDIT class, which supports EM_UNDO but not
/// EM_REDO (a RichEdit message). Both Undo and Redo therefore run on a per-field
/// bounded snapshot history shared by the menu items and Ctrl+Z / Ctrl+Y, so menu
/// and keyboard actions never diverge or silently do nothing.
/// </summary>
internal static class WinFormsTextFieldContextMenu
{
    private const int HistoryCapacity = 100;
    private static readonly TimeSpan TypingCoalesceWindow = TimeSpan.FromMilliseconds(800);

    public static void Attach(TextBoxBase field)
    {
        if (field is null || field.ContextMenuStrip is not null)
            return;

        var history = new HistoryState(SnapshotOf(field));
        var menu = Build(field, history);
        field.ContextMenuStrip = menu;

        field.KeyDown += (_, e) => TrackHistoryKey(field, history, e);
        field.TextChanged += (_, _) => history.OnTextChanged(field);
        field.Disposed += (_, _) =>
        {
            history.Clear();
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

        void UpdateStates()
        {
            bool hasSelection = field.SelectionLength > 0;
            undo.Enabled = !field.ReadOnly && history.CanUndo;
            redo.Enabled = !field.ReadOnly && history.CanRedo;
            cut.Enabled = !field.ReadOnly && hasSelection;
            copy.Enabled = hasSelection;
            paste.Enabled = !field.ReadOnly && HasClipboardText();
            selectAll.Enabled = field.TextLength > 0;
            delete.Enabled = !field.ReadOnly && hasSelection;
        }

        undo.Click += (_, _) => { history.Undo(field); UpdateStates(); };
        redo.Click += (_, _) => { history.Redo(field); UpdateStates(); };
        cut.Click += (_, _) =>
        {
            if (field.ReadOnly || field.SelectionLength == 0) return;
            field.Focus();
            field.Cut();
        };
        copy.Click += (_, _) =>
        {
            if (field.SelectionLength == 0) return;
            field.Focus();
            field.Copy();
        };
        paste.Click += (_, _) =>
        {
            if (field.ReadOnly || !HasClipboardText()) return;
            field.Focus();
            field.Paste();
        };
        selectAll.Click += (_, _) =>
        {
            field.Focus();
            if (field.TextLength > 0) field.SelectAll();
        };
        delete.Click += (_, _) =>
        {
            if (field.ReadOnly || field.SelectionLength == 0) return;
            field.Focus();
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

        menu.Opening += (_, _) => UpdateStates();
        return menu;
    }

    private static void TrackHistoryKey(TextBoxBase field, HistoryState history, KeyEventArgs e)
    {
        if (!e.Control) return;

        bool isUndo = e.KeyCode == Keys.Z && !e.Shift;
        bool isRedo = e.KeyCode == Keys.Y || (e.KeyCode == Keys.Z && e.Shift);
        if (!isUndo && !isRedo) return;

        // Always claim the chord while this handler owns the field's history:
        // letting native EDIT undo also run would apply a second, untracked step.
        e.Handled = true;
        e.SuppressKeyPress = true;
        if (field.ReadOnly) return;
        if (isUndo) history.Undo(field);
        else history.Redo(field);
    }

    private static TextSnapshot SnapshotOf(TextBoxBase field) =>
        new(field.Text, field.SelectionStart, field.SelectionLength);

    private static bool HasClipboardText()
    {
        try { return !string.IsNullOrEmpty(Clipboard.GetText()); }
        catch (ExternalException) { return false; }
    }

    private sealed record TextSnapshot(string Text, int SelectionStart, int SelectionLength);

    private sealed class HistoryState
    {
        private readonly List<TextSnapshot> _undo = new();
        private readonly List<TextSnapshot> _redo = new();
        private TextSnapshot _current;
        private bool _applying;
        private DateTime _lastEditUtc = DateTime.MinValue;

        public HistoryState(TextSnapshot initial) => _current = initial;

        public bool CanUndo => _undo.Count > 0;
        public bool CanRedo => _redo.Count > 0;

        public void OnTextChanged(TextBoxBase field)
        {
            if (_applying) return;

            var now = DateTime.UtcNow;
            int lengthDelta = Math.Abs(field.TextLength - _current.Text.Length);
            bool continuousTyping = _undo.Count > 0
                && now - _lastEditUtc < TypingCoalesceWindow
                && lengthDelta <= 1
                && field.SelectionLength == 0
                && _current.SelectionLength == 0
                && Math.Abs(field.SelectionStart - _current.SelectionStart) <= 1;

            // Continuous typing shares one undo entry whose text is the start of the
            // burst; larger edits (paste, cut, delete, selection replacement) get their own.
            if (!continuousTyping)
            {
                _undo.Add(_current);
                if (_undo.Count > HistoryCapacity) _undo.RemoveAt(0);
            }
            _redo.Clear();
            _current = SnapshotOf(field);
            _lastEditUtc = now;
        }

        public bool Undo(TextBoxBase field)
        {
            if (field.ReadOnly || _undo.Count == 0) return false;
            _redo.Add(_current);
            if (_redo.Count > HistoryCapacity) _redo.RemoveAt(0);
            var target = _undo[^1];
            _undo.RemoveAt(_undo.Count - 1);
            ApplySnapshot(field, target);
            return true;
        }

        public bool Redo(TextBoxBase field)
        {
            if (field.ReadOnly || _redo.Count == 0) return false;
            _undo.Add(_current);
            if (_undo.Count > HistoryCapacity) _undo.RemoveAt(0);
            var target = _redo[^1];
            _redo.RemoveAt(_redo.Count - 1);
            ApplySnapshot(field, target);
            return true;
        }

        public void Clear()
        {
            _undo.Clear();
            _redo.Clear();
        }

        private void ApplySnapshot(TextBoxBase field, TextSnapshot snapshot)
        {
            _applying = true;
            try
            {
                field.Focus();
                field.Text = snapshot.Text;
                int start = Math.Clamp(snapshot.SelectionStart, 0, field.TextLength);
                int length = Math.Clamp(snapshot.SelectionLength, 0, field.TextLength - start);
                field.SelectionStart = start;
                field.SelectionLength = length;
            }
            finally
            {
                _applying = false;
                _lastEditUtc = DateTime.MinValue;
            }
            _current = SnapshotOf(field);
        }
    }
}
