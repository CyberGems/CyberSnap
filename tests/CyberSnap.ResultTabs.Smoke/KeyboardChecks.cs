using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Input;
using CyberSnap.Services;
using CyberSnap.UI;
using CyberSnap.UI.Controls;
using CyberSnap.UI.Editor;
using Forms = System.Windows.Forms;
using Bitmap = System.Drawing.Bitmap;

// Keyboard Everywhere pilot for CyberSnap (runtime layer, in-process WPF/
// WinForms style like the neighboring checks; see SUITE-KEYBOARD.md). The
// harness cancels real OS input, so keys are delivered the house way:
// direct handler invocation for the WPF preview and real WM_KEYDOWN
// messages for the WinForms editor. Assertions read final state (tool
// activation, dialog visibility, pinned flag, default bindings), matching
// the keyboard contract the suite standard defines for .NET surfaces:
// global hotkeys keep two modifiers, editor locals keep at most one (or a
// documented function key such as the F6 tools), Escape closes layers,
// and focus-visible state survives keyboard-only use.
internal static partial class Program
{
    private static int ModifierBitCount(uint modifiers)
    {
        var count = 0;
        while (modifiers != 0)
        {
            count += (int)(modifiers & 1);
            modifiers >>= 1;
        }
        return count;
    }

    private static bool IsFunctionKey(uint virtualKey) => virtualKey is >= 0x70 and <= 0x87;

    private static void CheckDefaultHotkeyScope(SettingsService settings)
    {
        var globals = new List<(string Id, uint Mod, uint Key)>
        {
            ("main capture", settings.Settings.HotkeyModifiers, settings.Settings.HotkeyKey),
        };
        foreach (string id in new[]
        {
            "_standaloneOcr", "_standaloneColorPicker", "_standaloneScan",
            "_standaloneRuler", "_standaloneZoom", "_standalonePin", "_scrollCapture",
        })
        {
            var binding = settings.Settings.GetToolHotkey(id);
            globals.Add((id, binding.mod, binding.key));
        }

        var seen = new Dictionary<(uint, uint), string>();
        foreach (var global in globals)
        {
            if (global.Key == 0) continue;
            Assert(ModifierBitCount(global.Mod) >= 2 || IsFunctionKey(global.Key),
                $"global hotkey {global.Id} default breaks the scope rule (fewer than two modifiers and not a function key): mods=0x{global.Mod:X}, key=0x{global.Key:X}");
            Assert(seen.TryAdd((global.Mod, global.Key), global.Id),
                $"global hotkey defaults collide: {global.Id} shares its chord with {seen.GetValueOrDefault((global.Mod, global.Key))}");
        }

        foreach (string id in new[]
        {
            "editorPan", "editorMove", "editorDraw", "editorArrow", "editorCurvedArrow",
            "editorLine", "editorRect", "editorCircle", "editorText", "editorCrop",
            "editorCutOut", "editorEraser", "editorHighlight", "editorBlur",
            "editorStep", "editorMagnifier", "editorEmoji",
        })
        {
            var (mod, key) = settings.Settings.GetEditorToolHotkey(id);
            if (key == 0) continue;
            Assert(ModifierBitCount(mod) <= 1 || IsFunctionKey(key),
                $"editor local hotkey {id} default uses more than one modifier: mods=0x{mod:X}, key=0x{key:X}");
        }
    }

    private static void PressPreviewKey(CapturePreviewDialog preview, Key key)
    {
        var args = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(preview),
            Environment.TickCount, key) { RoutedEvent = Keyboard.PreviewKeyDownEvent };
        Call(preview, "Window_PreviewKeyDown", preview, args);
        Pump();
    }

    private static void CheckPreviewKeyboard(string temp)
    {
        using var settings = new SettingsService(Path.Combine(temp, "keyboard-preview.json"));
        settings.Settings.InterfaceLanguage = "en";
        settings.Settings.CapturePreviewTimeoutSeconds = 0;
        settings.Settings.SaveToFile = true;
        settings.Save();
        settings.FlushPendingWrites();

        var pixels = new Bitmap(320, 240);
        using (var graphics = System.Drawing.Graphics.FromImage(pixels))
        {
            graphics.Clear(System.Drawing.Color.SteelBlue);
        }
        string savedPath = Path.Combine(temp, "keyboard-preview.png");
        CaptureOutputService.SavePng(pixels, savedPath);

        var preview = new CapturePreviewDialog(pixels, settings, savedFilePath: savedPath, clipboardAlreadyCopied: true);
        try
        {
            preview.Show();
            AwaitCondition(() => preview.Opacity == 1, "Preview did not finish opening", 6000);

            // P toggles the pinned state from the keyboard alone.
            bool pinnedBefore = (bool)Field(preview, "_isPinned");
            PressPreviewKey(preview, Key.P);
            Assert((bool)Field(preview, "_isPinned") != pinnedBefore, "P did not toggle the preview pinned state");
            PressPreviewKey(preview, Key.P);
            Assert((bool)Field(preview, "_isPinned") == pinnedBefore, "P did not toggle the preview pinned state back");

            // Escape closes a saved, already-copied preview without a prompt.
            PressPreviewKey(preview, Key.Escape);
            AwaitCondition(() => !preview.IsVisible, "Escape did not close the preview", 6000);
        }
        finally
        {
            preview.CloseFromReplace();
            Pump();
        }
    }

    private static void CheckEditorKeyboard(CyberSnap.App app)
    {
        using var bitmap = new Bitmap(128, 128);
        using var editor = new EditorForm(bitmap);
        var instance = typeof(EditorForm).GetField("_instance", BindingFlags.Static | BindingFlags.NonPublic)!;
        instance.SetValue(null, editor);
        try
        {
            editor.Show();
            AwaitCondition(() => editor.Visible && editor.Opacity == 1, "Editor did not finish opening");
            editor.Activate();
            AwaitCondition(() => GetForegroundWindow() == editor.Handle, "The fixture could not activate the Editor", 5000);

            // _canvas is a computed property over the active document.
            var canvas = (AnnotationCanvas)typeof(EditorForm)
                .GetProperty("_canvas", BindingFlags.Instance | BindingFlags.NonPublic)!
                .GetValue(editor)!;
            var initialTool = canvas.ActiveTool;

            // F6 activates its configured tool through the real message
            // path: the key goes to the canvas window, whose messages the
            // form's IMessageFilter routes into TryProcessEditorKeyPreview.
            SendMessageW(canvas.Handle, 0x0100, (IntPtr)(int)Forms.Keys.F6, IntPtr.Zero);
            Pump();
            Assert(canvas.ActiveTool != initialTool,
                $"F6 did not activate a tool (still {canvas.ActiveTool})");

            // Escape deselects back to the idle Move (select) tool.
            SendMessageW(canvas.Handle, 0x0100, (IntPtr)(int)Forms.Keys.Escape, IntPtr.Zero);
            Pump();
            Assert(canvas.ActiveTool == AnnotationCanvas.CanvasTool.Move,
                $"Escape did not deselect the tool (still {canvas.ActiveTool}, initial {initialTool})");

            CheckEditorInlineTextEditing(editor, canvas);
            CheckEditorGuideHistory(canvas);
            CheckEditorEmojiVisualBounds(canvas);
            CheckEditorLayerOrder(editor, canvas);
            CheckEditorLayerReferenceSelection();
            CheckEditorAnnotationLimit();
            CheckEditorExportNonDestructive(editor, canvas);
            CheckEditorTextWrapWidth(canvas);
            CheckEditorImeComposition(editor, canvas);
            CheckEditorUntitledTabTitles(editor);
        }
        finally
        {
            instance.SetValue(null, null);
            Pump();
        }
    }

    private static void CheckEditorInlineTextEditing(EditorForm editor, AnnotationCanvas canvas)
    {
        // Start a live inline text annotation through the same private entry the canvas uses.
        canvas.ActiveTool = AnnotationCanvas.CanvasTool.Text;
        var begin = typeof(AnnotationCanvas).GetMethod("BeginInlineText", BindingFlags.Instance | BindingFlags.NonPublic)!;
        begin.Invoke(canvas, new object[] { new System.Drawing.Point(20, 20), null! });
        Pump();
        Assert(canvas.IsEditingText, "the editor enters inline text editing");
        var box = (Forms.TextBox)Field(canvas, "_inlineTextBox")!;

        // Standard text-editing chords must fall through to the focused TextBox instead of
        // copying the canvas, selecting all annotations, or switching tools.
        var processCmdKey = typeof(EditorForm).GetMethod("ProcessCmdKey", BindingFlags.Instance | BindingFlags.NonPublic)!;
        foreach (var chord in new[] { Forms.Keys.Control | Forms.Keys.C, Forms.Keys.Control | Forms.Keys.V,
                     Forms.Keys.Control | Forms.Keys.A, Forms.Keys.Control | Forms.Keys.Z })
        {
            var msg = new Forms.Message();
            bool handled = (bool)processCmdKey.Invoke(editor, new object[] { msg, chord })!;
            Assert(!handled, $"the editor does not hijack {chord} while typing text");
        }
        var processKeyPreview = typeof(EditorForm).GetMethod("ProcessKeyPreview", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var digitMsg = new Forms.Message { Msg = 0x0100, WParam = (IntPtr)(int)Forms.Keys.D1 };
        bool digitHandled = (bool)processKeyPreview.Invoke(editor, new object[] { digitMsg })!;
        Assert(!digitHandled && canvas.ActiveTool == AnnotationCanvas.CanvasTool.Text && canvas.IsEditingText,
            "Text editing chords and digit tool shortcuts keep the inline field and Text tool active");

        // The inline box and the emoji search field get the suite-styled context menu.
        var menu = box.ContextMenuStrip;
        Assert(menu is not null, "the inline text box has the Cybersnap context menu");
        var items = new List<Forms.ToolStripMenuItem>();
        foreach (Forms.ToolStripItem item in menu!.Items)
            if (item is Forms.ToolStripMenuItem menuItem)
                items.Add(menuItem);
        var expected = new[] { "Undo", "Redo", "Cut", "Copy", "Paste", "Select all", "Delete" };
        foreach (string key in expected)
        {
            string label = LocalizationService.Translate(key);
            Forms.ToolStripMenuItem? found = null;
            foreach (var item in items)
                if (item.Text == label) { found = item; break; }
            Assert(found is not null && found.Image is not null, $"the text context menu includes {key} with an icon");
        }
        box.Text = "hello world";
        box.SelectionStart = 0;
        box.SelectionLength = 5;
        menu.Show(box, new System.Drawing.Point(0, 0));
        Pump();
        Forms.ToolStripMenuItem Item(string key)
        {
            string label = LocalizationService.Translate(key);
            foreach (var item in items)
                if (item.Text == label) return item;
            throw new InvalidOperationException($"missing menu item {key}");
        }
        Assert(Item("Cut").Enabled && Item("Copy").Enabled && Item("Delete").Enabled && Item("Select all").Enabled,
            "selection enables Cut, Copy, Delete and Select all in the text menu");
        Assert(!Item("Redo").Enabled, "Redo is disabled with no redo history");
        menu.Close();
        Item("Select all").PerformClick();
        Assert(box.SelectionLength == box.TextLength, "Select all acts on the field that opened the menu");
        Item("Delete").PerformClick();
        Assert(box.TextLength == 0, "Delete clears the selected field text");

        // Menu Undo and Redo both work on a plain WinForms TextBox (which ignores EM_REDO).
        Item("Undo").PerformClick();
        Assert(box.Text == "hello world" && Item("Redo").Enabled,
            "context menu Undo restores the deleted inline text and enables Redo");
        Item("Redo").PerformClick();
        Assert(box.Text.Length == 0 && !Item("Redo").Enabled && Item("Undo").Enabled,
            "context menu Redo re-applies the inline text deletion");

        // Keyboard shortcuts share the same history instead of native EDIT undo/redo.
        box.Text = "typed with keyboard";
        var inlineUndoKey = new Forms.KeyEventArgs(Forms.Keys.Control | Forms.Keys.Z);
        Call(box, "OnKeyDown", inlineUndoKey);
        Assert(inlineUndoKey.Handled && box.Text.Length == 0,
            "Ctrl+Z in the inline field runs the shared undo history");
        var inlineRedoKey = new Forms.KeyEventArgs(Forms.Keys.Control | Forms.Keys.Y);
        Call(box, "OnKeyDown", inlineRedoKey);
        Assert(inlineRedoKey.Handled && box.Text == "typed with keyboard",
            "Ctrl+Y in the inline field runs the shared redo history");

        // Committing pending text before output/close turns the painted edit into a real annotation.
        box.Text = "Saved note";
        bool committed = canvas.CommitPendingText();
        Pump();
        Assert(committed && !canvas.IsEditingText && canvas.Annotations.Count == 1
            && canvas.Annotations[0] is CyberSnap.Models.TextAnnotation { Text: "Saved note" } && canvas.IsDirty,
            "pending inline text commits into an annotation and marks the document dirty");

        // RenderFinal (copy/share/export paths) also flushes typed-but-uncommitted text.
        canvas.ActiveTool = AnnotationCanvas.CanvasTool.Text;
        begin.Invoke(canvas, new object[] { new System.Drawing.Point(60, 60), null! });
        Pump();
        var renderBox = (Forms.TextBox)Field(canvas, "_inlineTextBox")!;
        renderBox.Text = "Rendered note";
        using (var rendered = canvas.RenderFinal())
            Assert(rendered.Width == 128 && rendered.Height == 128 && canvas.Annotations.Count == 2
                && canvas.Annotations[1] is CyberSnap.Models.TextAnnotation { Text: "Rendered note" },
                "RenderFinal flushes pending text before copying or exporting");

        using var emoji = new CyberSnap.UI.Editor.EmojiPickerPopup(canvas);
        var emojiSearch = (Forms.TextBox)Field(emoji, "_search")!;
        Assert(emojiSearch.ContextMenuStrip is not null,
            "the emoji search field uses the same Cybersnap text context menu");

        Forms.ToolStripMenuItem EmojiMenuItem(string key)
        {
            string label = LocalizationService.Translate(key);
            foreach (Forms.ToolStripItem item in emojiSearch.ContextMenuStrip.Items)
                if (item is Forms.ToolStripMenuItem mi && mi.Text == label) return mi;
            throw new InvalidOperationException($"missing emoji search menu item {key}");
        }

        emojiSearch.Text = "heart";
        emojiSearch.Text = "heart eyes";
        EmojiMenuItem("Undo").PerformClick();
        Assert(emojiSearch.Text == "heart", "emoji search menu Undo restores the previous query");
        EmojiMenuItem("Redo").PerformClick();
        Assert(emojiSearch.Text == "heart eyes", "emoji search menu Redo restores the next query");
        var emojiUndoKey = new Forms.KeyEventArgs(Forms.Keys.Control | Forms.Keys.Z);
        Call(emojiSearch, "OnKeyDown", emojiUndoKey);
        Assert(emojiUndoKey.Handled && emojiSearch.Text == "heart",
            "emoji search Ctrl+Z runs the shared undo history");
        var emojiRedoKey = new Forms.KeyEventArgs(Forms.Keys.Control | Forms.Keys.Shift | Forms.Keys.Z);
        Call(emojiSearch, "OnKeyDown", emojiRedoKey);
        Assert(emojiRedoKey.Handled && emojiSearch.Text == "heart eyes",
            "emoji search Ctrl+Shift+Z runs the shared redo history");
    }

    private static void CheckEditorGuideHistory(AnnotationCanvas canvas)
    {
        var imageToScreen = typeof(AnnotationCanvas)
            .GetMethod("ImageToScreenF", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var onMouseMove = typeof(AnnotationCanvas)
            .GetMethod("OnMouseMove", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var onMouseDown = typeof(AnnotationCanvas)
            .GetMethod("OnMouseDown", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var onMouseUp = typeof(AnnotationCanvas)
            .GetMethod("OnMouseUp", BindingFlags.Instance | BindingFlags.NonPublic)!;
        System.Drawing.Point ClientForImage(float x, float y)
        {
            var mapped = (System.Drawing.PointF)imageToScreen.Invoke(canvas, [new System.Drawing.PointF(x, y)])!;
            return System.Drawing.Point.Round(mapped);
        }

        canvas.ActiveTool = AnnotationCanvas.CanvasTool.Move;
        canvas.AcceptSavedProjectState();
        Assert(!canvas.IsDirty && canvas.HorizontalGuides.Count == 0 && canvas.VerticalGuides.Count == 0,
            "the guide history fixture starts clean");

        canvas.AddHorizontalGuide(30f);
        Assert(canvas.HorizontalGuides.Count == 1
            && Math.Abs(canvas.HorizontalGuides[0] - 30f) < 0.01f
            && canvas.IsDirty,
            "adding a guide marks the document dirty");
        canvas.AddHorizontalGuide(31f);
        canvas.AddVerticalGuide(40f);
        Assert(canvas.HorizontalGuides.Count == 1 && canvas.VerticalGuides.Count == 1,
            "guide duplicates within 2 px are ignored");

        canvas.Undo();
        Assert(canvas.HorizontalGuides.Count == 1 && canvas.VerticalGuides.Count == 0,
            "undo removes the most recently added guide");
        canvas.Undo();
        Assert(canvas.HorizontalGuides.Count == 0 && canvas.VerticalGuides.Count == 0,
            "undo removes the remaining added guide");
        canvas.Redo();
        canvas.Redo();
        Assert(canvas.HorizontalGuides.Count == 1 && canvas.VerticalGuides.Count == 1,
            "redo restores added guides in order");

        // Drag the horizontal guide to a new image row and check both undo directions.
        float oldY = canvas.HorizontalGuides[0];
        var root = ClientForImage(64f, oldY);
        var target = ClientForImage(64f, 70f);
        float expectedY = canvas.PointFromScreenToImage(target).Y;
        Assert(Math.Abs(expectedY - oldY) > 5f, "the guide drag fixture spans a visible distance");
        onMouseMove.Invoke(canvas, [new Forms.MouseEventArgs(Forms.MouseButtons.None, 0, root.X, root.Y, 0)]);
        onMouseDown.Invoke(canvas, [new Forms.MouseEventArgs(Forms.MouseButtons.Left, 1, root.X, root.Y, 0)]);
        onMouseMove.Invoke(canvas, [new Forms.MouseEventArgs(Forms.MouseButtons.Left, 0, target.X, target.Y, 0)]);
        onMouseUp.Invoke(canvas, [new Forms.MouseEventArgs(Forms.MouseButtons.Left, 1, target.X, target.Y, 0)]);
        Assert(canvas.HorizontalGuides.Count == 1
            && Math.Abs(canvas.HorizontalGuides[0] - expectedY) < 0.01f,
            "dragging a guide moves it and records an undoable edit");
        canvas.Undo();
        Assert(Math.Abs(canvas.HorizontalGuides[0] - oldY) < 0.01f,
            "undo restores the dragged guide position");
        canvas.Redo();
        Assert(Math.Abs(canvas.HorizontalGuides[0] - expectedY) < 0.01f,
            "redo re-applies the dragged guide position");

        canvas.RemoveHorizontalGuideAt(0);
        Assert(canvas.HorizontalGuides.Count == 0 && canvas.VerticalGuides.Count == 1,
            "removing a guide updates the canvas");
        canvas.Undo();
        Assert(canvas.HorizontalGuides.Count == 1
            && Math.Abs(canvas.HorizontalGuides[0] - expectedY) < 0.01f
            && canvas.VerticalGuides.Count == 1,
            "undo restores a removed guide");

        canvas.ClearAllGuides();
        Assert(canvas.HorizontalGuides.Count == 0 && canvas.VerticalGuides.Count == 0,
            "clearing guides removes both orientations");
        canvas.Undo();
        Assert(canvas.HorizontalGuides.Count == 1 && canvas.VerticalGuides.Count == 1,
            "undo restores cleared guides");
        canvas.Redo();
        Assert(canvas.HorizontalGuides.Count == 0 && canvas.VerticalGuides.Count == 0,
            "redo clears guides again");
        canvas.Undo();

        // Dropping a guide outside the canvas removes it through the same undo history.
        root = ClientForImage(64f, expectedY);
        onMouseMove.Invoke(canvas, [new Forms.MouseEventArgs(Forms.MouseButtons.None, 0, root.X, root.Y, 0)]);
        onMouseDown.Invoke(canvas, [new Forms.MouseEventArgs(Forms.MouseButtons.Left, 1, root.X, root.Y, 0)]);
        onMouseUp.Invoke(canvas, [new Forms.MouseEventArgs(Forms.MouseButtons.Left, 1, root.X, -10, 0)]);
        Assert(canvas.HorizontalGuides.Count == 0 && canvas.VerticalGuides.Count == 1,
            "dragging a guide off the canvas removes it");
        canvas.Undo();
        Assert(canvas.HorizontalGuides.Count == 1
            && Math.Abs(canvas.HorizontalGuides[0] - expectedY) < 0.01f,
            "undo restores a guide removed by dragging it off the canvas");
    }

    private static void CheckEditorEmojiVisualBounds(AnnotationCanvas canvas)
    {
        // The selection/hover box must hug the painted emoji glyph: Pos top-left with
        // the renderer's (size * 1.4) + 4 tile, not a centered Size x Size square.
        var visualBounds = typeof(AnnotationCanvas)
            .GetMethod("GetAnnotationVisualBounds", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var emojiBounds = (System.Drawing.RectangleF)visualBounds.Invoke(canvas,
            [new CyberSnap.Models.EmojiAnnotation(new System.Drawing.Point(10, 20), "\U0001F600", 30f)])!;
        float expectedSide = (int)(30f * 1.4f) + 4;
        Assert(emojiBounds.X == 10f && emojiBounds.Y == 20f
            && (int)emojiBounds.Width == (int)expectedSide && (int)emojiBounds.Height == (int)expectedSide,
            $"the emoji visual bounds match the painted tile (got {emojiBounds})");
    }

    private static void CheckEditorTextWrapWidth(AnnotationCanvas canvas)
    {
        float originalMaxWidth = canvas.TextMaxWidth;
        int initialAnnotations = canvas.Annotations.Count;
        try
        {
            canvas.TextMaxWidth = 0f;
            canvas.ActiveTool = AnnotationCanvas.CanvasTool.Text;
            var begin = typeof(AnnotationCanvas).GetMethod("BeginInlineText", BindingFlags.Instance | BindingFlags.NonPublic)!;
            begin.Invoke(canvas, new object[] { new System.Drawing.Point(20, 20), null! });
            Pump();
            Assert(canvas.IsEditingText, "wrap width check enters inline text editing");

            string url = "https://example.com/" + new string('w', 120);
            var box = (Forms.TextBox)Field(canvas, "_inlineTextBox")!;
            box.Text = url;

            void PaintToolbarRects()
            {
                using var bmp = new Bitmap(1200, 800);
                using var g = System.Drawing.Graphics.FromImage(bmp);
                Call(canvas, "RenderInlineTextToolbar", g);
            }

            static System.Drawing.Point Center(System.Drawing.RectangleF r) =>
                new((int)MathF.Round(r.X + r.Width / 2f), (int)MathF.Round(r.Y + r.Height / 2f));

            PaintToolbarRects();
            var minusRect = (System.Drawing.RectangleF)Field(canvas, "_textMaxWidthMinusBtnRect")!;
            var valueRect = (System.Drawing.RectangleF)Field(canvas, "_textMaxWidthValueBtnRect")!;
            var plusRect = (System.Drawing.RectangleF)Field(canvas, "_textMaxWidthPlusBtnRect")!;
            Assert(!minusRect.IsEmpty && !valueRect.IsEmpty && !plusRect.IsEmpty
                && minusRect.Width > 0 && valueRect.Width >= 40,
                "the inline text toolbar paints wrap width minus, value and plus controls");

            Assert((bool)Call(canvas, "HandleTextToolbarMouseDown", Center(valueRect))! && canvas.TextMaxWidth > 0f,
                "clicking the Auto wrap value turns wrapping on");
            float enabledWidth = canvas.TextMaxWidth;

            PaintToolbarRects();
            Assert((bool)Call(canvas, "HandleTextToolbarMouseDown", Center(plusRect))! && canvas.TextMaxWidth > enabledWidth,
                "wrap plus increases the maximum line width");
            PaintToolbarRects();
            Assert((bool)Call(canvas, "HandleTextToolbarMouseDown", Center(minusRect))! && canvas.TextMaxWidth == enabledWidth,
                "wrap minus decreases the maximum line width back");

            canvas.SetTextMaxWidth(40f);
            Assert(canvas.TextMaxWidth >= 80f, "SetTextMaxWidth clamps a non-zero width to the toolbar minimum");

            canvas.SetTextMaxWidth(0f);
            Assert(canvas.TextMaxWidth == 0f, "SetTextMaxWidth(0) restores Auto wrapping");
            PaintToolbarRects();
            Assert((bool)Call(canvas, "HandleTextToolbarMouseDown", Center(minusRect))! && canvas.TextMaxWidth > 0f,
                "wrap minus from Auto starts a manual width");

            canvas.SetTextMaxWidth(160f);
            Assert((bool)Call(canvas, "HandleTextToolbarMouseDown", Center(valueRect))! && canvas.TextMaxWidth == 0f,
                "clicking the numeric wrap value returns to Auto");
            canvas.SetTextMaxWidth(160f);

            Assert(canvas.CommitPendingText() && !canvas.IsEditingText, "wrapped inline text commits");
            Assert(canvas.Annotations.Count == initialAnnotations + 1
                && canvas.Annotations[^1] is CyberSnap.Models.TextAnnotation { MaxWidth: 160f } matched
                && matched.Text == url,
                "committed text annotation keeps the toolbar wrap width in MaxWidth");
            var committed = (CyberSnap.Models.TextAnnotation)canvas.Annotations[^1];

            var font = CyberSnap.Helpers.TextAnnotationPainter.GetFont(
                committed.FontFamily, committed.FontSize, committed.Bold, committed.Italic);
            using var measureBmp = new Bitmap(1, 1);
            using var measureG = System.Drawing.Graphics.FromImage(measureBmp);
            var wrappedLines = CyberSnap.Helpers.TextAnnotationPainter.LayoutLines(committed.Text, font, committed.MaxWidth);
            Assert(wrappedLines.Count > 1 && wrappedLines.All(l =>
                measureG.MeasureString(l.Length > 0 ? l : " ", font).Width <= committed.MaxWidth),
                "committed MaxWidth wraps the long URL into lines that fit the width");

            canvas.Undo();
            Assert(canvas.Annotations.Count == initialAnnotations,
                "undo removes the wrapped text annotation and restores the prior canvas state");
        }
        finally
        {
            if (canvas.IsEditingText)
                Call(canvas, "CommitOrCancelInlineText", false);
            canvas.TextMaxWidth = originalMaxWidth;
            Pump();
        }
    }

    private static void CheckEditorUntitledTabTitles(EditorForm editor)
    {
        var docs = (System.Collections.IList)Field(editor, "_documents");
        var openBlankTab = typeof(EditorForm).GetMethod("OpenBlankTab", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var closeDocumentAt = typeof(EditorForm).GetMethod("CloseDocumentAt", BindingFlags.Instance | BindingFlags.NonPublic)!;

        string Expected(int n) => string.Format(LocalizationService.Translate("Untitled {0}"), n);
        string TitleOf(object doc) => (string)doc.GetType().GetProperty("TabTitle")!.GetValue(doc)!;
        void NewBlank() => openBlankTab.Invoke(editor, new object?[] { null });

        int baseCount = docs.Count;
        object firstDoc = docs[0]!;
        Assert(NumberOf(firstDoc) == 1 && TitleOf(firstDoc) == Expected(1),
            "the initial unsaved document is numbered Untitled 1");

        NewBlank();
        object secondDoc = docs[docs.Count - 1]!;
        NewBlank();
        object thirdDoc = docs[docs.Count - 1]!;
        Assert(docs.Count == baseCount + 2
            && TitleOf(secondDoc) == Expected(2) && TitleOf(thirdDoc) == Expected(3) && TitleOf(firstDoc) == Expected(1),
            "consecutive new untitled tabs receive Untitled 2 and Untitled 3");

        int secondIndex = docs.IndexOf(secondDoc);
        bool closed = (bool)closeDocumentAt.Invoke(editor, [secondIndex])!;
        Assert(closed && docs.Count == baseCount + 1
            && TitleOf(firstDoc) == Expected(1) && TitleOf(thirdDoc) == Expected(3),
            "closing Untitled 2 leaves the other tabs' numbers stable");

        NewBlank();
        object reused = docs[docs.Count - 1]!;
        Assert(TitleOf(reused) == Expected(2) && TitleOf(thirdDoc) == Expected(3),
            "a new tab reuses the freed number 2 without renaming Untitled 3");

        // Saving a document to a file path switches its title to the file name and frees its number.
        var savedProp = thirdDoc.GetType().GetProperty("SavedFilePath")!;
        savedProp.SetValue(thirdDoc, Path.Combine(Path.GetTempPath(), "numbered-title-saved.csnp"));
        NewBlank();
        object afterSaveNew = docs[docs.Count - 1]!;
        Assert(TitleOf(thirdDoc) == "numbered-title-saved.csnp" && TitleOf(afterSaveNew) == Expected(3),
            "saving an untitled document shows its file name and frees its number for the next tab");

        var untitledTitles = new List<string>();
        foreach (var doc in docs)
        {
            string? saved = (string?)savedProp.GetValue(doc);
            if (string.IsNullOrWhiteSpace(saved)) untitledTitles.Add(TitleOf(doc));
        }
        Assert(untitledTitles.Count == untitledTitles.Distinct(StringComparer.Ordinal).Count(),
            "open unsaved tabs never share an untitled title");

        int lastIndex = docs.Count - 1;
        string activeTitle = TitleOf(docs[lastIndex]!);
        string captionText = (string)typeof(EditorForm).GetField("_titleFileNameText", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(editor)!;
        Assert(captionText.StartsWith(activeTitle, StringComparison.Ordinal),
            "the editor title bar filename label matches the active tab title");

        int NumberOf(object doc) => (int)doc.GetType().GetProperty("UntitledNumber")!.GetValue(doc)!;
    }

    private static void CheckEditorLayerOrder(EditorForm editor, AnnotationCanvas canvas)
    {
        var frontKind = CyberSnap.Models.Commands.LayerOrderAction.BringToFront;
        var backKind = CyberSnap.Models.Commands.LayerOrderAction.SendToBack;

        var bottom = new CyberSnap.Models.RectShapeAnnotation(new System.Drawing.Rectangle(10, 10, 16, 16), System.Drawing.Color.Red, 2f);
        var middle = new CyberSnap.Models.RectShapeAnnotation(new System.Drawing.Rectangle(40, 40, 16, 16), System.Drawing.Color.Blue, 2f);
        var top = new CyberSnap.Models.RectShapeAnnotation(new System.Drawing.Rectangle(70, 70, 16, 16), System.Drawing.Color.Green, 2f);
        canvas.Push(new CyberSnap.Models.Commands.AddAnnotationCommand(bottom));
        canvas.Push(new CyberSnap.Models.Commands.AddAnnotationCommand(middle));
        canvas.Push(new CyberSnap.Models.Commands.AddAnnotationCommand(top));

        Assert(canvas.Annotations.Count >= 3 && ReferenceEquals(canvas.Annotations[^1], top),
            "layer fixture added three annotations in known stack order");

        var selectedField = typeof(AnnotationCanvas).GetField("_selectedAnnotationIndex", BindingFlags.Instance | BindingFlags.NonPublic)!;
        int SelIdx() => (int)selectedField.GetValue(canvas)!;
        void SelectOnly(CyberSnap.Models.Annotation item)
        {
            ((HashSet<int>)Field(canvas, "_multiSelectedIndices")).Clear();
            selectedField.SetValue(canvas, canvas.Annotations.IndexOf(item));
        }
        void AssertOrder(IReadOnlyList<CyberSnap.Models.Annotation> expected, string message)
        {
            bool same = expected.Count == canvas.Annotations.Count;
            if (same)
            {
                for (int i = 0; i < expected.Count; i++)
                {
                    if (!ReferenceEquals(expected[i], canvas.Annotations[i])) { same = false; break; }
                }
            }
            Assert(same, message);
        }

        SelectOnly(middle);
        var beforeBring = canvas.Annotations.ToList();
        int undoBefore = ((System.Collections.IList)Field(canvas, "_undoStack")).Count;
        canvas.ReorderSelection(frontKind);
        Assert(ReferenceEquals(canvas.Annotations[^1], middle) && SelIdx() == canvas.Annotations.Count - 1,
            "Bring to front moves the selected annotation to the top and keeps it selected");
        Assert(!canvas.CanReorderSelection(frontKind) && canvas.CanReorderSelection(backKind),
            "layer boundary availability matches position in stack");

        int undoAfterMove = ((System.Collections.IList)Field(canvas, "_undoStack")).Count;
        Assert(undoAfterMove == undoBefore + 1, "an effective z-order move pushes exactly one undo entry");
        canvas.ReorderSelection(frontKind);
        Assert(((System.Collections.IList)Field(canvas, "_undoStack")).Count == undoAfterMove,
            "a no-op z-order move at the boundary does not push history");

        canvas.Undo();
        AssertOrder(beforeBring, "Undo restores the previous layer order");
        Assert(SelIdx() >= 0 && ReferenceEquals(canvas.Annotations[SelIdx()], middle),
            "Undo restores the selection snapshot from before the move");
        canvas.Redo();
        Assert(ReferenceEquals(canvas.Annotations[^1], middle) && SelIdx() == canvas.Annotations.Count - 1,
            "Redo re-applies the layer order and the post-move selection");
        canvas.Undo();
        AssertOrder(beforeBring, "second Undo returns the fixture to its baseline order");

        // Keyboard shortcut routed through EditorForm.ProcessCmdKey (Ctrl+Home default).
        SelectOnly(middle);
        var processCmdKey = typeof(EditorForm).GetMethod("ProcessCmdKey", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var keyMsg = new Forms.Message();
        bool handled = (bool)processCmdKey.Invoke(editor,
            [keyMsg, Forms.Keys.Control | Forms.Keys.Home])!;
        Assert(handled && ReferenceEquals(canvas.Annotations[^1], middle),
            "the configured Ctrl+Home shortcut brings the selection to front");
        canvas.Undo();

        // Context menu entries carry localized labels, icons, current shortcut hints and enabled states.
        SelectOnly(middle); // middle is not at the top after Undo
        var buildMenu = typeof(EditorForm).GetMethod("BuildEditorAnnotationContextMenu", BindingFlags.Instance | BindingFlags.NonPublic)!;
        using var menu = (Forms.ContextMenuStrip)buildMenu.Invoke(editor, null)!;
        Forms.ToolStripMenuItem MenuItem(string key)
        {
            string label = LocalizationService.Translate(key);
            foreach (Forms.ToolStripItem item in menu.Items)
                if (item is Forms.ToolStripMenuItem mi && mi.Text == label) return mi;
            throw new InvalidOperationException($"missing layer menu item {key}");
        }

        var front = MenuItem("Bring to front");
        var forward = MenuItem("Bring forward");
        var backward = MenuItem("Send backward");
        var back = MenuItem("Send to back");
        Assert(front.Image is not null && forward.Image is not null && backward.Image is not null && back.Image is not null,
            "all layer order context menu items have icons");
        Assert(front.Enabled && forward.Enabled && backward.Enabled && back.Enabled,
            "a middle-layer selection enables all four z-order actions");
        Assert(front.ShortcutKeyDisplayString == CyberSnap.Helpers.HotkeyFormatter.Format(0x2, 0x24),
            "Bring to front shows its configured shortcut in the context menu");

        SelectOnly(top);
        using var topMenu = (Forms.ContextMenuStrip)buildMenu.Invoke(editor, null)!;
        foreach (Forms.ToolStripItem item in topMenu.Items)
        {
            if (item is not Forms.ToolStripMenuItem mi) continue;
            if (mi.Text == LocalizationService.Translate("Bring to front") || mi.Text == LocalizationService.Translate("Bring forward"))
                Assert(!mi.Enabled, $"top-layer item disables {mi.Text}");
            if (mi.Text == LocalizationService.Translate("Send backward") || mi.Text == LocalizationService.Translate("Send to back"))
                Assert(mi.Enabled, $"top-layer item enables {mi.Text}");
        }
    }

    private static void CheckEditorExportNonDestructive(EditorForm editor, AnnotationCanvas canvas)
    {
        // Export writes a copy: annotations, undo history, dirty state and the project path survive.
        int annotationsBeforeExport = canvas.Annotations.Count;
        int undoCountBeforeExport = ((System.Collections.IList)Field(canvas, "_undoStack")).Count;
        Assert(annotationsBeforeExport > 0 && canvas.IsDirty && undoCountBeforeExport > 0,
            "the export fixture starts with annotations, undo history and a dirty document");

        var savedPathProp = typeof(EditorForm)
            .GetProperty("_savedFilePath", BindingFlags.Instance | BindingFlags.NonPublic)!;
        string? originalSavedPath = (string?)savedPathProp.GetValue(editor);
        savedPathProp.SetValue(editor, Path.Combine(Path.GetTempPath(), "editor-export-fixture.csnp"));

        string exportPath = Path.Combine(Path.GetTempPath(),
            "editor-export-fixture-" + Guid.NewGuid().ToString("N") + ".png");
        try
        {
            using var rendered = canvas.RenderFinal();
            // Production export writes the rendered file first (SaveRenderedBitmap or
            // SaveAsPdf) and then runs FinishSuccessfulSave for notifications/history.
            typeof(EditorForm).GetMethod("SaveRenderedBitmap", BindingFlags.Static | BindingFlags.NonPublic)!
                .Invoke(null, [rendered, exportPath]);
            var finish = typeof(EditorForm).GetMethod("FinishSuccessfulSave",
                BindingFlags.Instance | BindingFlags.NonPublic)!;
            finish.Invoke(editor, [rendered, exportPath]);
            Pump();

            Assert(File.Exists(exportPath) && new FileInfo(exportPath).Length > 0,
                "the export writes its PNG copy");
            Assert(canvas.Annotations.Count == annotationsBeforeExport,
                "export keeps the vector annotations");
            Assert(canvas.IsDirty, "export does not mark the working document clean");
            Assert(((string?)savedPathProp.GetValue(editor) ?? string.Empty).EndsWith(".csnp", StringComparison.OrdinalIgnoreCase),
                "export does not rebind the project path to the exported file");
            Assert(canvas.BaseBitmap.Width == 128 && canvas.BaseBitmap.Height == 128,
                "export does not flatten the working bitmap");
            Assert(((System.Collections.IList)Field(canvas, "_undoStack")).Count == undoCountBeforeExport,
                "export keeps the undo history intact");
        }
        finally
        {
            savedPathProp.SetValue(editor, originalSavedPath);
            if (File.Exists(exportPath)) File.Delete(exportPath);
        }
    }

    private static void CheckEditorLayerReferenceSelection()
    {
        var action = CyberSnap.Models.Commands.LayerOrderAction.SendToBack;
        var rect = new System.Drawing.Rectangle(8, 8, 8, 8);

        // Two equal-value annotations: IndexOf would resolve the unselected twin.
        using (var bmp = new Bitmap(64, 64))
        using (var canvas = new AnnotationCanvas((Bitmap)bmp.Clone()))
        {
            var first = new CyberSnap.Models.RectShapeAnnotation(rect, System.Drawing.Color.Red, 2f);
            var twin = first with { };
            var other = new CyberSnap.Models.RectShapeAnnotation(new System.Drawing.Rectangle(30, 30, 8, 8), System.Drawing.Color.Blue, 2f);
            Assert(first.Equals(twin) && !ReferenceEquals(first, twin),
                "the layer fixture holds two equal annotation values in separate instances");
            canvas.Push(new CyberSnap.Models.Commands.AddAnnotationCommand(first));
            canvas.Push(new CyberSnap.Models.Commands.AddAnnotationCommand(twin));
            canvas.Push(new CyberSnap.Models.Commands.AddAnnotationCommand(other));

            var selectedField = typeof(AnnotationCanvas).GetField("_selectedAnnotationIndex", BindingFlags.Instance | BindingFlags.NonPublic)!;
            selectedField.SetValue(canvas, 1);
            canvas.ReorderSelection(action);
            Assert(ReferenceEquals(canvas.Annotations[0], twin) && (int)selectedField.GetValue(canvas)! == 0,
                "single selection follows the moved annotation by reference, not by value");
        }

        // Multi selection: the moved equal annotation ends after its unselected twin.
        using (var bmp = new Bitmap(64, 64))
        using (var canvas = new AnnotationCanvas((Bitmap)bmp.Clone()))
        {
            var first = new CyberSnap.Models.RectShapeAnnotation(rect, System.Drawing.Color.Red, 2f);
            var twin = first with { };
            var other = new CyberSnap.Models.RectShapeAnnotation(new System.Drawing.Rectangle(30, 30, 8, 8), System.Drawing.Color.Blue, 2f);
            canvas.Push(new CyberSnap.Models.Commands.AddAnnotationCommand(other));
            canvas.Push(new CyberSnap.Models.Commands.AddAnnotationCommand(twin));
            canvas.Push(new CyberSnap.Models.Commands.AddAnnotationCommand(first));

            var selectedField = typeof(AnnotationCanvas).GetField("_selectedAnnotationIndex", BindingFlags.Instance | BindingFlags.NonPublic)!;
            var multi = (HashSet<int>)Field(canvas, "_multiSelectedIndices");
            selectedField.SetValue(canvas, -1);
            multi.Add(1);
            multi.Add(2);
            canvas.ReorderSelection(action);
            Assert(ReferenceEquals(canvas.Annotations[0], twin) && ReferenceEquals(canvas.Annotations[1], first)
                && ReferenceEquals(canvas.Annotations[2], other),
                "send to back moves both selected annotations to the bottom in order");
            Assert(multi.SetEquals(new[] { 0, 1 }),
                "multi-selection follows the moved annotations by reference, not by value");
        }
    }

    private static void CheckEditorAnnotationLimit()
    {
        var rect = new System.Drawing.Rectangle(8, 8, 8, 8);
        using var bmp = new Bitmap(64, 64);
        using var canvas = new AnnotationCanvas((Bitmap)bmp.Clone());
        for (int i = 0; i < 200; i++)
        {
            canvas.Push(new CyberSnap.Models.Commands.AddAnnotationCommand(
                new CyberSnap.Models.RectShapeAnnotation(rect, System.Drawing.Color.Red, 2f)));
        }
        Assert(canvas.Annotations.Count == 200, "the annotation fixture reaches the 200 cap");

        var selectedField = typeof(AnnotationCanvas).GetField("_selectedAnnotationIndex", BindingFlags.Instance | BindingFlags.NonPublic)!;
        selectedField.SetValue(canvas, 0);
        int undoBefore = ((System.Collections.IList)Field(canvas, "_undoStack")).Count;
        canvas.DuplicateSelectionInternal();
        Assert(canvas.Annotations.Count == 200 && (int)selectedField.GetValue(canvas)! == 0,
            "duplicating at the 200 cap adds nothing and keeps the selection");
        Assert(((System.Collections.IList)Field(canvas, "_undoStack")).Count == undoBefore,
            "a rejected duplicate does not push undo history");

        canvas.Undo();
        Assert(canvas.Annotations.Count == 199, "undo frees one annotation slot");
        canvas.Push(new CyberSnap.Models.Commands.AddMultipleAnnotationsCommand(new[]
        {
            new CyberSnap.Models.RectShapeAnnotation(rect, System.Drawing.Color.Blue, 2f),
            new CyberSnap.Models.RectShapeAnnotation(rect, System.Drawing.Color.Green, 2f),
        }));
        Assert(canvas.Annotations.Count == 199,
            "a duplicate batch that would pass the 200 cap is rejected as a whole");
        canvas.Push(new CyberSnap.Models.Commands.AddMultipleAnnotationsCommand(new[]
        {
            new CyberSnap.Models.RectShapeAnnotation(rect, System.Drawing.Color.Blue, 2f),
        }));
        Assert(canvas.Annotations.Count == 200, "a batch that exactly fills the 200 cap is accepted");
    }
}
