using System.Globalization;
using System.Text;
using CyberSnap.Capture;
using CyberSnap.Helpers;
using CyberSnap.Services;
using CyberSnap.UI;

namespace CyberSnap.Models;

public sealed record ShortcutRow(string Id, IReadOnlyList<string> Chords, string Label, string? EmptyLabel = null);

public sealed record ShortcutGroup(string Id, string Label, IReadOnlyList<ShortcutRow> Rows);

public readonly record struct GuideShortcut(string Keys, string Label);

/// <summary>
/// Single source for the keyboard shortcuts window and the contextual Quick Start guides.
/// Fixed combinations mirror the real handlers; configurable global and editor bindings
/// read live settings so the sheet never advertises a chord the app no longer listens to.
/// </summary>
public static class ShortcutsCatalog
{
    private sealed record Definition(string Id, string[] Chords, string LabelKey, string? GuideKeys = null);

    private static readonly Definition[] GeneralDefinitions =
    {
        new("general.shortcuts", new[] { "Ctrl+/" }, "Open the keyboard shortcuts window"),
        new("general.more", new[] { "Alt+M" }, "Open the More menu"),
        new("general.about", new[] { "F1" }, "Open About CyberSnap"),
        new("general.close", new[] { "Alt+F4" }, "Close window"),
        new("general.minimize", new[] { "Win+↓" }, "Minimize"),
        new("general.maximize", new[] { "Win+↑" }, "Maximize"),
    };

    private static readonly Definition[] CaptureDefinitions =
    {
        new("capture.confirm", new[] { "Enter" }, "Confirm capture"),
        new("scroll.enter", new[] { "Enter" }, "Start / Stop"),
        new("capture.cancel", new[] { "Esc" }, "Cancel"),
        new("capture.pauseRecording", new[] { "Space" }, "Pause or resume recording"),
        new("scroll.grab", new[] { "Space" }, "Grab frame"),
        new("capture.activateControl", new[] { "Space" }, "Activate focused control"),
        new("capture.navigate", new[] { "Tab", "Shift+Tab" }, "Navigate controls"),
        new("capture.newArea", new[] { "R" }, "Select a new area"),
        new("capture.preview", new[] { "P" }, "Toggle preview"),
        new("capture.destinations", new[] { "I", "O", "V", "G", "S", "Q" }, "Send capture to Image, OCR, Video, GIF, Scroll or QR"),
        new("capture.stroke", new[] { "[", "]" }, "Stroke width", "[ ]"),
        new("capture.undo", new[] { "Ctrl+Z" }, "Undo"),
        new("capture.redo", new[] { "Ctrl+Y", "Ctrl+Shift+Z" }, "Redo", "Ctrl+Y"),
        new("capture.delete", new[] { "Delete" }, "Delete annotation", "Del"),
        new("capture.duplicate", new[] { "Ctrl+D" }, "Duplicate selection"),
        new("capture.selectTool", new[] { "F1–F12", "1–3" }, "Select tool"),
    };

    private static readonly Definition[] EditorDefinitions =
    {
        new("editor.undo", new[] { "Ctrl+Z" }, "Undo", "Ctrl+Z"),
        new("editor.redo", new[] { "Ctrl+Y", "Ctrl+Shift+Z" }, "Redo", "Ctrl+Y"),
        new("editor.delete", new[] { "Delete" }, "Delete object", "Del"),
        new("editor.selectTool", new[] { "F1–F12", "1–4" }, "Select tool", "F1–F12"),
        new("editor.newCanvas", new[] { "Ctrl+N" }, "New canvas"),
        new("editor.openImage", new[] { "Ctrl+O" }, "Open image"),
        new("editor.save", new[] { "Ctrl+S" }, "Save"),
        new("editor.saveAs", new[] { "Ctrl+Shift+S" }, "Save as..."),
        new("editor.share", new[] { "Ctrl+U" }, "Share"),
        new("editor.closeDocument", new[] { "Ctrl+W" }, "Close document"),
        new("editor.copy", new[] { "Ctrl+C" }, "Copy"),
        new("editor.copyFile", new[] { "Ctrl+Shift+C" }, "Copy file"),
        new("editor.paste", new[] { "Ctrl+V" }, "Paste"),
        new("editor.selectAll", new[] { "Ctrl+A" }, "Select all annotations"),
        new("editor.duplicate", new[] { "Ctrl+D" }, "Duplicate selection"),
        new("editor.cycleTabs", new[] { "Ctrl+Tab", "Ctrl+Shift+Tab" }, "Cycle tabs"),
        new("editor.window", new[] { "Alt+↑", "Alt+↓" }, "Maximize, restore, or minimize the editor"),
        new("editor.about", new[] { "Ctrl+F1" }, "Open About from the editor"),
        new("editor.escape", new[] { "Esc" }, "Commit or cancel inline text"),
    };

    private static readonly Definition[] PreviewDefinitions =
    {
        new("preview.close", new[] { "Esc", "Enter" }, "Close preview"),
        new("preview.pin", new[] { "P" }, "Pin or unpin preview"),
        new("preview.save", new[] { "Ctrl+S" }, "Save"),
        new("preview.saveAs", new[] { "Ctrl+Shift+S" }, "Save as..."),
        new("preview.edit", new[] { "Ctrl+E" }, "Edit"),
        new("preview.viewer", new[] { "Ctrl+O" }, "Open in viewer"),
        new("preview.extract", new[] { "Ctrl+T" }, "Extract text"),
        new("preview.print", new[] { "Ctrl+P" }, "Print"),
        new("preview.copy", new[] { "Ctrl+C" }, "Copy image"),
        new("preview.zoomIn", new[] { "Ctrl+=" }, "Zoom in"),
        new("preview.zoomOut", new[] { "Ctrl+-" }, "Zoom out"),
        new("preview.toggleZoom", new[] { "Ctrl+0" }, "Toggle zoom view"),
        new("preview.actualSize", new[] { "Ctrl+1" }, "Actual size"),
        new("preview.closeTab", new[] { "Ctrl+W" }, "Close tab"),
        new("preview.cycleTabs", new[] { "Ctrl+Tab", "Ctrl+Shift+Tab" }, "Cycle tabs"),
        new("gallery.copyCard", new[] { "Ctrl+C" }, "Copy focused capture card"),
    };

    private static readonly Definition[] TrimmerDefinitions =
    {
        new("trimmer.playPause", new[] { "Space", "K" }, "Play or pause"),
        new("trimmer.seekBack", new[] { "J", "Shift+Left" }, "Seek back one second"),
        new("trimmer.seekForward", new[] { "Shift+Right" }, "Seek forward one second"),
        new("trimmer.stepBack", new[] { "Left" }, "Step Backward"),
        new("trimmer.stepForward", new[] { "Right" }, "Step Forward"),
        new("trimmer.jumpStart", new[] { "Home" }, "Jump to start"),
        new("trimmer.jumpEnd", new[] { "End" }, "Jump to end"),
        new("trimmer.setStart", new[] { "I" }, "Set trim start"),
        new("trimmer.setEnd", new[] { "O" }, "Set trim end"),
        new("trimmer.seekStart", new[] { "Shift+I" }, "Seek to trim start"),
        new("trimmer.seekEnd", new[] { "Shift+O" }, "Seek to trim end"),
        new("trimmer.loop", new[] { "L" }, "Toggle loop"),
        new("trimmer.precise", new[] { "P" }, "Precise cut"),
        new("trimmer.reset", new[] { "R" }, "Reset trim"),
        new("trimmer.saveAsNew", new[] { "Ctrl+S" }, "Save as..."),
        new("trimmer.trim", new[] { "Ctrl+T", "Ctrl+Enter" }, "Trim"),
        new("trimmer.closeSession", new[] { "Esc" }, "Close trim session"),
        new("trimmer.closeTab", new[] { "Ctrl+W" }, "Close tab"),
        new("trimmer.cycleTabs", new[] { "Ctrl+Tab", "Ctrl+Shift+Tab" }, "Cycle tabs"),
        new("trimmer.reopen", new[] { "Ctrl+Shift+T" }, "Reopen last closed tab"),
        new("results.copyClose", new[] { "Enter", "Ctrl+Enter" }, "Copy and close"),
        new("results.copyOnly", new[] { "Ctrl+Shift+C" }, "Copy result without closing"),
        new("results.close", new[] { "Esc" }, "Close window"),
        new("results.closeTab", new[] { "Ctrl+W" }, "Close tab"),
        new("results.cycleTabs", new[] { "Ctrl+Tab", "Ctrl+Shift+Tab" }, "Cycle tabs"),
        new("results.reopen", new[] { "Ctrl+Shift+T" }, "Reopen last closed tab"),
    };

    private static readonly Dictionary<string, Definition> DefinitionsById =
        new[] { GeneralDefinitions, CaptureDefinitions, EditorDefinitions, PreviewDefinitions, TrimmerDefinitions }
            .SelectMany(list => list)
            .GroupBy(def => def.Id, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);

    public static IReadOnlyList<ShortcutGroup> Build(AppSettings? settings)
    {
        settings ??= new AppSettings();
        return new[]
        {
            new ShortcutGroup("general", T("General"), BuildRows(GeneralDefinitions)),
            new ShortcutGroup("global", T("Global shortcuts"), BuildGlobalRows(settings)),
            new ShortcutGroup("capture", T("Capture and recording"), BuildRows(CaptureDefinitions)),
            new ShortcutGroup("editor", T("Annotation editor"), BuildRows(EditorDefinitions)),
            new ShortcutGroup("editor-tools", T("Editor tool shortcuts"), BuildEditorToolRows(settings)),
            new ShortcutGroup("preview", T("Preview and gallery"), BuildRows(PreviewDefinitions)),
            new ShortcutGroup("trimmer", T("Trimmer and results"), BuildRows(TrimmerDefinitions)),
        };
    }

    public static IReadOnlyList<GuideShortcut> GetGuideShortcuts(
        QuickStartGuide.GuideMode mode,
        QuickStartGuide.ConfirmationContext? context)
    {
        return mode switch
        {
            QuickStartGuide.GuideMode.Annotation => Guide(
                "editor.selectTool", "editor.undo", "editor.redo", "editor.save", "editor.copy", "editor.delete"),
            QuickStartGuide.GuideMode.Scrolling => Guide(
                "scroll.enter", "scroll.grab", "capture.cancel"),
            QuickStartGuide.GuideMode.Confirmation => BuildConfirmationGuide(context),
            _ => Guide(
                "capture.confirm", "capture.cancel", "capture.undo", "capture.redo", "capture.stroke", "capture.delete"),
        };
    }

    public static IReadOnlyList<ShortcutGroup> Filter(IReadOnlyList<ShortcutGroup> groups, string? query)
    {
        var terms = Normalize(query).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (terms.Length == 0)
            return groups;

        var filtered = new List<ShortcutGroup>();
        foreach (var group in groups)
        {
            var rows = group.Rows.Where(row =>
            {
                var haystack = Normalize(string.Join(" ",
                    group.Label,
                    row.Label,
                    row.EmptyLabel ?? string.Empty,
                    string.Join(" ", row.Chords)));
                return terms.All(term => haystack.Contains(term, StringComparison.Ordinal));
            }).ToArray();
            if (rows.Length > 0)
                filtered.Add(group with { Rows = rows });
        }

        return filtered;
    }

    public static string Normalize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return string.Empty;
        var decomposed = value.Trim().Normalize(NormalizationForm.FormD);
        var builder = new StringBuilder(decomposed.Length);
        foreach (var rune in decomposed.EnumerateRunes())
        {
            if (Rune.GetUnicodeCategory(rune) == UnicodeCategory.NonSpacingMark)
                continue;
            builder.Append(rune.ToString().ToLowerInvariant());
        }
        return builder.ToString();
    }

    private static IReadOnlyList<ShortcutRow> BuildRows(IEnumerable<Definition> definitions) =>
        definitions.Select(def => new ShortcutRow(
            def.Id,
            def.Chords,
            T(def.LabelKey))).ToArray();

    private static IReadOnlyList<ShortcutRow> BuildGlobalRows(AppSettings settings)
    {
        var rows = new List<ShortcutRow>();
        foreach (var (id, label, _) in ToolListBuilder.CaptureItems)
        {
            var (mod, key) = settings.GetToolHotkey(id);
            if (key == 0)
            {
                rows.Add(new ShortcutRow(id, Array.Empty<string>(), T(label), T("Not set")));
            }
            else
            {
                rows.Add(new ShortcutRow(id, new[] { HotkeyFormatter.Format(mod, key) }, T(label)));
            }
        }
        return rows;
    }

    private static IReadOnlyList<ShortcutRow> BuildEditorToolRows(AppSettings settings)
    {
        var rows = new List<ShortcutRow>();
        foreach (var (id, label, _) in EditorToolHotkeyDef.Tools)
            rows.Add(EditorToolRow(settings, id, label));
        foreach (var (id, label, _, _) in EditorToolHotkeyDef.Actions)
            rows.Add(EditorToolRow(settings, id, label));
        foreach (var (id, label, _) in EditorToolHotkeyDef.LayerActions)
            rows.Add(EditorToolRow(settings, id, label));
        foreach (var (id, label, _) in EditorViewHotkeyDef.Shortcuts)
            rows.Add(EditorViewRow(settings, id, label));
        return rows;
    }

    private static ShortcutRow EditorToolRow(AppSettings settings, string id, string label)
    {
        var (mod, key) = settings.GetEditorToolHotkey(id);
        return DynamicHotkeyRow(id, label, mod, key);
    }

    private static ShortcutRow EditorViewRow(AppSettings settings, string id, string label)
    {
        var (mod, key) = settings.GetEditorViewHotkey(id);
        return DynamicHotkeyRow(id, label, mod, key);
    }

    private static ShortcutRow DynamicHotkeyRow(string id, string label, uint mod, uint key) =>
        key == 0
            ? new ShortcutRow(id, Array.Empty<string>(), T(label), T("Not set"))
            : new ShortcutRow(id, new[] { HotkeyFormatter.Format(mod, key) }, T(label));

    private static IReadOnlyList<GuideShortcut> Guide(params string[] definitionIds)
    {
        var rows = new List<GuideShortcut>(definitionIds.Length);
        foreach (var id in definitionIds)
        {
            if (!DefinitionsById.TryGetValue(id, out var def))
                continue;
            rows.Add(new GuideShortcut(def.GuideKeys ?? string.Join(" / ", def.Chords), T(def.LabelKey)));
        }
        return rows;
    }

    private static IReadOnlyList<GuideShortcut> BuildConfirmationGuide(QuickStartGuide.ConfirmationContext? context)
    {
        context ??= new QuickStartGuide.ConfirmationContext(
            QuickStartGuide.ConfirmationPurpose.Capture, true, true, true);
        bool pin = context.Purpose == QuickStartGuide.ConfirmationPurpose.Pin;
        bool zoom = context.Purpose == QuickStartGuide.ConfirmationPurpose.Zoom;

        var rows = new List<GuideShortcut>
        {
            new("Enter", T(pin ? "Pin to screen" : "Confirm capture")),
            new("Esc", T(zoom ? "Return to Zoom" : "Cancel capture")),
            new("R", T("Select a new area")),
            new("Tab / Shift+Tab", T("Navigate controls")),
            new(T("Space"), T("Activate focused control")),
        };
        if (context.CanAnnotate && context.AnnotationToolbarVisible)
            rows.Add(new("Ctrl+Z / Ctrl+Y", T("Undo / redo")));
        return rows;
    }

    private static string T(string key) => LocalizationService.Translate(key);
}
