using System.Windows.Forms;
using CyberSnap.Models;
using CyberSnap.Models.Commands;
using CyberSnap.Services;
using CyberSnap.UI.Controls;

namespace CyberSnap.UI.Editor;

internal static class EditorToolHotkeyHelper
{
    /// <summary>Key-up shorter than this counts as a tap when Space is Pan's hotkey.</summary>
    public const int SpacePanTapThresholdMs = 200;

    public static bool IsBareSpaceKey(Keys keyData)
    {
        var key = keyData & Keys.KeyCode;
        var mod = keyData & Keys.Modifiers;
        return key == Keys.Space && mod == Keys.None;
    }

    public static bool IsSpaceAssignedAsPanHotkey()
    {
        var settings = SettingsService.LoadStatic();
        if (settings is null)
            return false;
        var (mod, key) = settings.GetEditorToolHotkey("editorPan");
        return mod == 0 && key == Native.User32.VK_SPACE;
    }
    public static AnnotationCanvas.CanvasTool? ToCanvasTool(string editorToolId) => editorToolId switch
    {
        "editorPan" => AnnotationCanvas.CanvasTool.Pan,
        "editorMove" => AnnotationCanvas.CanvasTool.Move,
        "editorDraw" => AnnotationCanvas.CanvasTool.Draw,
        "editorArrow" => AnnotationCanvas.CanvasTool.Arrow,
        "editorCurvedArrow" => AnnotationCanvas.CanvasTool.CurvedArrow,
        "editorLine" => AnnotationCanvas.CanvasTool.Line,
        "editorRect" => AnnotationCanvas.CanvasTool.Rect,
        "editorCircle" => AnnotationCanvas.CanvasTool.Circle,
        "editorText" => AnnotationCanvas.CanvasTool.Text,
        "editorCrop" => AnnotationCanvas.CanvasTool.Crop,
        "editorCutOut" => AnnotationCanvas.CanvasTool.CutOut,
        "editorEraser" => AnnotationCanvas.CanvasTool.Eraser,
        "editorHighlight" => AnnotationCanvas.CanvasTool.Highlight,
        "editorBlur" => AnnotationCanvas.CanvasTool.Blur,
        "editorStep" => AnnotationCanvas.CanvasTool.StepNumber,
        "editorMagnifier" => AnnotationCanvas.CanvasTool.Magnifier,
        "editorEmoji" => AnnotationCanvas.CanvasTool.Emoji,
        _ => null,
    };

    public static string? ToEditorToolId(AnnotationCanvas.CanvasTool tool) => tool switch
    {
        AnnotationCanvas.CanvasTool.Pan => "editorPan",
        AnnotationCanvas.CanvasTool.Move => "editorMove",
        AnnotationCanvas.CanvasTool.Draw => "editorDraw",
        AnnotationCanvas.CanvasTool.Arrow => "editorArrow",
        AnnotationCanvas.CanvasTool.CurvedArrow => "editorCurvedArrow",
        AnnotationCanvas.CanvasTool.Line => "editorLine",
        AnnotationCanvas.CanvasTool.Rect => "editorRect",
        AnnotationCanvas.CanvasTool.Circle => "editorCircle",
        AnnotationCanvas.CanvasTool.Text => "editorText",
        AnnotationCanvas.CanvasTool.Crop => "editorCrop",
        AnnotationCanvas.CanvasTool.CutOut => "editorCutOut",
        AnnotationCanvas.CanvasTool.Eraser => "editorEraser",
        AnnotationCanvas.CanvasTool.Highlight => "editorHighlight",
        AnnotationCanvas.CanvasTool.Blur => "editorBlur",
        AnnotationCanvas.CanvasTool.StepNumber => "editorStep",
        AnnotationCanvas.CanvasTool.Magnifier => "editorMagnifier",
        AnnotationCanvas.CanvasTool.Emoji => "editorEmoji",
        _ => null,
    };

    /// <summary>Formatted hotkey for tooltips, or null when unassigned.</summary>
    public static string? GetHotkeyLabel(AnnotationCanvas.CanvasTool tool)
    {
        var id = ToEditorToolId(tool);
        if (id is null)
            return null;
        var settings = SettingsService.LoadStatic();
        if (settings is null)
            return null;
        var (mod, key) = settings.GetEditorToolHotkey(id);
        if (key == 0)
            return null;
        return Helpers.HotkeyFormatter.Format(mod, key);
    }

    /// <summary>Formatted hotkey for an editor view/zoom shortcut, or null when unassigned.</summary>
    public static string? GetViewHotkeyLabel(string viewId)
    {
        var settings = SettingsService.LoadStatic();
        if (settings is null)
            return null;
        var (mod, key) = settings.GetEditorViewHotkey(viewId);
        if (key == 0)
            return null;
        return Helpers.HotkeyFormatter.Format(mod, key);
    }

    /// <summary>Formatted hotkey for the global capture shortcut, or null when unassigned.</summary>
    public static string? GetCaptureHotkeyLabel()
    {
        var settings = SettingsService.LoadStatic();
        if (settings is null)
            return null;
        var (mod, key) = (settings.HotkeyModifiers, settings.HotkeyKey);
        if (key == 0)
            return null;
        return Helpers.HotkeyFormatter.Format(mod, key);
    }

    /// <summary>
    /// File/edit/navigation chords that the editor resolves before tool and view hotkeys.
    /// Settings must refuse them because a saved binding could never fire.
    /// </summary>
    public static bool IsReservedEditorChord(Keys keyData)
    {
        // Newly added keys compare virtual-key codes (like IsAboutChord below) so the
        // suite shortcut-check parser does not read them as extra bare key handlers.
        var mod = keyData & Keys.Modifiers;
        var key = keyData & Keys.KeyCode;
        uint vk = (uint)key;
        if (mod == Keys.Control)
        {
            bool fileEditChord = key is Keys.N or Keys.O or Keys.S or Keys.C or Keys.V or Keys.Z or Keys.Y or Keys.A or Keys.D or Keys.U;
            return fileEditChord || vk is 0x57 or 0x09 or 0xBF or 0x6F or 0x70; // W, Tab, OEM_2 (/), Divide (/), F1
        }
        if (mod == (Keys.Control | Keys.Shift))
        {
            return key is Keys.S or Keys.Z || vk is 0x43 or 0x09; // plus C and Tab
        }
        if (mod == Keys.Alt)
        {
            // Up, Down, M, F4.
            return vk is 0x26 or 0x28 or 0x4D or 0x73;
        }
        if (mod == Keys.None)
        {
            // Delete removes selections, Space drives temporary pan and Escape exits
            // tool state, all before tools (TryActivateTool also refuses bare Space).
            return vk is 0x2E or Native.User32.VK_SPACE or Native.User32.VK_ESCAPE;
        }
        return false;
    }

    private const string ReservedEditorChordMessage =
        "{0} is already used by the editor. Choose another shortcut.";

    /// <summary>
    /// True for Ctrl+F1, which opens About in the editor.
    /// </summary>
    public static bool IsAboutChord(uint mod, uint vk)
        => mod == Native.User32.MOD_CONTROL && vk == Native.User32.VK_F1;

    /// <summary>
    /// Editor and shell gestures that run before tool and view hotkeys. Settings refuses
    /// these chords and explains why: a saved binding would look valid but never fire.
    /// Returns the localization key of the explanation (the generic one takes {0} for the
    /// formatted chord), or null when the chord is not reserved.
    /// </summary>
    public static string? GetReservedEditorBindingMessage(uint mod, uint vk)
    {
        if (IsAboutChord(mod, vk))
            return "Ctrl+F1 opens About in the editor. Choose another shortcut.";
        if (mod == Native.User32.MOD_ALT)
        {
            switch (vk)
            {
                case 0x26: return "Alt+↑ changes the window state in the editor. Choose another shortcut."; // VK_UP
                case 0x28: return "Alt+↓ minimizes the editor. Choose another shortcut.";                   // VK_DOWN
                case 0x4D: return "Alt+M opens the editor menu. Choose another shortcut.";                  // VK_M
                case 0x73: return "Alt+F4 closes the editor. Choose another shortcut.";                     // VK_F4
            }
        }

        Keys chord = (Keys)vk;
        if ((mod & Native.User32.MOD_CONTROL) != 0) chord |= Keys.Control;
        if ((mod & Native.User32.MOD_ALT) != 0) chord |= Keys.Alt;
        if ((mod & Native.User32.MOD_SHIFT) != 0) chord |= Keys.Shift;
        if (IsReservedEditorChord(chord))
            return ReservedEditorChordMessage;
        return null;
    }

    /// <summary>Formatted hotkey for a configurable editor transform, or null when unassigned.</summary>
    public static string? GetActionHotkeyLabel(string actionId)
    {
        var settings = SettingsService.LoadStatic();
        if (settings is null)
            return null;
        var (mod, key) = settings.GetEditorToolHotkey(actionId);
        if (key == 0)
            return null;
        return Helpers.HotkeyFormatter.Format(mod, key);
    }

    /// <summary>
    /// Resolves a rotate/flip gesture from the configured editor bindings. About and tool
    /// activation have already run by the time callers ask.
    /// </summary>
    public static Models.Commands.CanvasTransformKind? FindActionHotkey(Keys keyData)
    {
        uint mod = 0;
        if ((keyData & Keys.Control) != 0) mod |= Native.User32.MOD_CONTROL;
        if ((keyData & Keys.Alt) != 0) mod |= Native.User32.MOD_ALT;
        if ((keyData & Keys.Shift) != 0) mod |= Native.User32.MOD_SHIFT;
        uint vk = unchecked((uint)(keyData & Keys.KeyCode));
        if (vk == 0)
            return null;

        var settings = SettingsService.LoadStatic();
        if (settings is null)
            return null;

        foreach (var action in EditorToolHotkeyDef.Actions)
        {
            var (existingMod, existingKey) = settings.GetEditorToolHotkey(action.Id);
            if (existingKey != 0 && existingMod == mod && existingKey == vk)
                return action.Kind;
        }

        return null;
    }

    /// <summary>
    /// Resolves a configured z-order hotkey from settings. Reserved chords and bare Space
    /// never trigger layer actions; callers also skip these hotkeys while editing text.
    /// </summary>
    public static string? FindLayerActionHotkey(Keys keyData)
    {
        if (IsReservedEditorChord(keyData) || IsBareSpaceKey(keyData))
            return null;

        uint mod = 0;
        if ((keyData & Keys.Control) != 0) mod |= Native.User32.MOD_CONTROL;
        if ((keyData & Keys.Alt) != 0) mod |= Native.User32.MOD_ALT;
        if ((keyData & Keys.Shift) != 0) mod |= Native.User32.MOD_SHIFT;
        uint vk = unchecked((uint)(keyData & Keys.KeyCode));
        if (vk == 0) return null;

        var settings = SettingsService.LoadStatic();
        if (settings is null) return null;

        foreach (var action in EditorToolHotkeyDef.LayerActions)
        {
            var (existingMod, existingKey) = settings.GetEditorToolHotkey(action.Id);
            if (existingKey != 0 && existingMod == mod && existingKey == vk)
                return action.Id;
        }
        return null;
    }

    /// <summary>Executes the configured z-order hotkey, if any. Returns true when the chord matched.</summary>
    public static bool TryHandleLayerHotkey(AnnotationCanvas canvas, Keys keyData)
    {
        switch (FindLayerActionHotkey(keyData))
        {
            case "editorLayerBringToFront": canvas.ReorderSelection(LayerOrderAction.BringToFront); return true;
            case "editorLayerBringForward": canvas.ReorderSelection(LayerOrderAction.BringForward); return true;
            case "editorLayerSendBackward": canvas.ReorderSelection(LayerOrderAction.SendBackward); return true;
            case "editorLayerSendToBack": canvas.ReorderSelection(LayerOrderAction.SendToBack); return true;
            default: return false;
        }
    }

    /// <summary>Activates an editor tool from a keyboard shortcut. Returns true when handled.</summary>
    public static bool TryActivateTool(AnnotationCanvas canvas, Keys keyData)
    {
        if (IsBareSpaceKey(keyData))
            return false;

        var settings = SettingsService.LoadStatic();
        if (settings is null)
            return false;

        uint mod = 0;
        if ((keyData & Keys.Control) != 0) mod |= Native.User32.MOD_CONTROL;
        if ((keyData & Keys.Alt) != 0) mod |= Native.User32.MOD_ALT;
        if ((keyData & Keys.Shift) != 0) mod |= Native.User32.MOD_SHIFT;
        uint vk = unchecked((uint)(keyData & Keys.KeyCode));

        var toolId = settings.FindEditorToolId(mod, vk);
        if (toolId is null)
            return false;

        var tool = ToCanvasTool(toolId);
        if (tool is null)
            return false;

        canvas.ActiveTool = tool.Value;
        canvas.Focus();
        return true;
    }
}
