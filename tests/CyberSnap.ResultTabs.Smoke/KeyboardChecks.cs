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
        }
        finally
        {
            instance.SetValue(null, null);
            Pump();
        }
    }
}
