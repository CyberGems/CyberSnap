using System.IO;
using CyberSnap.Models;
using CyberSnap.Services;

namespace CyberSnap.Tests;

/// <summary>
/// The annotation editor opens About with Ctrl+F1, so bare F1 stays a normal tool key
/// and saved editor bindings are never rewritten while loading a profile.
/// </summary>
public class EditorHotkeyDefaultsTests
{
    [Fact]
    public void PickKeepsF1AndOnlyPickOwnsIt()
    {
        var settings = new AppSettings();

        Assert.Equal((0u, 0x70u), settings.GetEditorToolHotkey("editorMove"));
        foreach (var (id, _, _) in EditorToolHotkeyDef.Tools)
        {
            if (id == "editorMove")
                continue;
            Assert.False(settings.GetEditorToolHotkey(id) is (0, 0x70), $"{id} also defaults to F1");
        }
    }

    [Fact]
    public void AboutReservesCtrlF1AndNoToolUsesIt()
    {
        var settings = new AppSettings();

        // 0x2 is MOD_CONTROL; the editor handles Control+F1 itself, before tool hotkeys.
        foreach (var (id, _, _) in EditorToolHotkeyDef.Tools)
            Assert.False(settings.GetEditorToolHotkey(id) is (0x2u, 0x70u), $"{id} defaults to Ctrl+F1");
    }

    [Fact]
    public void TransformActionsHaveDistinctDefaults()
    {
        var settings = new AppSettings();
        var used = new HashSet<(uint, uint)>();

        foreach (var (id, _, _) in EditorToolHotkeyDef.Tools)
            used.Add(settings.GetEditorToolHotkey(id));
        foreach (var (id, _, _) in EditorViewHotkeyDef.Shortcuts)
            used.Add(settings.GetEditorViewHotkey(id));

        foreach (var (id, _, _, _) in EditorToolHotkeyDef.Actions)
        {
            var hotkey = settings.GetEditorToolHotkey(id);
            Assert.NotEqual((0u, 0u), hotkey);
            Assert.True(used.Add(hotkey), $"{id} shares the default {hotkey}");
        }
    }

    [Fact]
    public void TransformDefaultsUseOneModifierAndStayBindable()
    {
        var settings = new AppSettings();

        // Suite standard: local shortcuts take one modifier; two-modifier chords are global.
        foreach (var (id, _, _, _) in EditorToolHotkeyDef.Actions)
        {
            var (mod, key) = settings.GetEditorToolHotkey(id);
            Assert.NotEqual(0u, key);
            Assert.True(mod != 0 && (mod & (mod - 1)) == 0, $"{id} defaults to more than one modifier ({mod})");
            Assert.Null(CyberSnap.UI.Editor.EditorToolHotkeyHelper.GetReservedEditorBindingMessage(mod, key));
        }
    }

    [Fact]
    public void ProfilesWithCtrlF1OnEditorRowsAreCleaned()
    {
        string path = Path.Combine(Path.GetTempPath(), "CyberSnap-hotkeys-" + Guid.NewGuid().ToString("N"), "settings.json");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        try
        {
            using (var service = new SettingsService(path))
            {
                service.Load();
                service.Settings.EditorToolHotkeys = new Dictionary<string, uint[]>
                {
                    ["editorMove"] = new uint[] { 0x2, 0x70 },
                    ["editorRotateCw"] = new uint[] { 0x2, 0x70 },
                    ["editorEraser"] = new uint[] { 0, 0x73 }
                };
                service.Settings.EditorViewHotkeys = new Dictionary<string, uint[]>
                {
                    ["editorZoomIn"] = new uint[] { 0x2, 0x70 }
                };
                service.Save();
                service.FlushPendingWrites();
            }

            using var reloaded = new SettingsService(path);
            reloaded.Load();
            var settings = reloaded.Settings;

            Assert.DoesNotContain("editorMove", settings.EditorToolHotkeys!.Keys);
            Assert.DoesNotContain("editorRotateCw", settings.EditorToolHotkeys.Keys);
            Assert.DoesNotContain("editorZoomIn", settings.EditorViewHotkeys!.Keys);
            Assert.Equal((0u, 0x70u), settings.GetEditorToolHotkey("editorMove"));
            Assert.Equal((0x2u, 0x52u), settings.GetEditorToolHotkey("editorRotateCw"));
            Assert.Equal((0u, 0x38u), settings.GetEditorViewHotkey("editorZoomIn"));
            Assert.Equal((0u, 0x73u), settings.GetEditorToolHotkey("editorEraser"));
        }
        finally
        {
            try { Directory.Delete(Path.GetDirectoryName(path)!, recursive: true); } catch { }
        }
    }

    [Fact]
    public void AboutChordIsOnlyControlF1()
    {
        // 0x2 is MOD_CONTROL, 0x70 is VK_F1.
        Assert.True(CyberSnap.UI.Editor.EditorToolHotkeyHelper.IsAboutChord(0x2, 0x70));
        Assert.False(CyberSnap.UI.Editor.EditorToolHotkeyHelper.IsAboutChord(0, 0x70));
        Assert.False(CyberSnap.UI.Editor.EditorToolHotkeyHelper.IsAboutChord(0x2, 0x71));
        Assert.False(CyberSnap.UI.Editor.EditorToolHotkeyHelper.IsAboutChord(0x6, 0x70));
    }

    [Fact]
    public void WindowAndShellGesturesAreReservedForEditorRows()
    {
        // 0x1 is MOD_ALT; 0x26/0x28 are the arrow keys, 0x4D is M and 0x73 is F4.
        foreach (uint vk in new uint[] { 0x26, 0x28, 0x4D, 0x73 })
            Assert.NotNull(CyberSnap.UI.Editor.EditorToolHotkeyHelper.GetReservedEditorBindingMessage(0x1, vk));

        Assert.Null(CyberSnap.UI.Editor.EditorToolHotkeyHelper.GetReservedEditorBindingMessage(0x2, 0x52));
        Assert.Null(CyberSnap.UI.Editor.EditorToolHotkeyHelper.GetReservedEditorBindingMessage(0x1, 0x52));
        Assert.Null(CyberSnap.UI.Editor.EditorToolHotkeyHelper.GetReservedEditorBindingMessage(0, 0x73));
        Assert.NotNull(CyberSnap.UI.Editor.EditorToolHotkeyHelper.GetReservedEditorBindingMessage(0x2, 0x70));
    }

    [Fact]
    public void ShareChordIsReservedForEditorRows()
    {
        // Share is Ctrl+U and resolves before tool and view hotkeys, so Settings must refuse it.
        Assert.True(CyberSnap.UI.Editor.EditorToolHotkeyHelper.IsReservedEditorChord(
            System.Windows.Forms.Keys.Control | System.Windows.Forms.Keys.U));
        Assert.False(CyberSnap.UI.Editor.EditorToolHotkeyHelper.IsReservedEditorChord(
            System.Windows.Forms.Keys.Alt | System.Windows.Forms.Keys.U));
    }

    [Fact]
    public void FileEditAndNavigationChordsAreReservedForEditorRows()
    {
        // Every chord ProcessCmdKey/TryProcessEditorKeyPreview claim before tool and
        // view hotkeys must be refused in Settings, or the saved binding never fires.
        System.Windows.Forms.Keys ctrl = System.Windows.Forms.Keys.Control;
        System.Windows.Forms.Keys shift = System.Windows.Forms.Keys.Shift;
        System.Windows.Forms.Keys alt = System.Windows.Forms.Keys.Alt;

        var reserved = new[]
        {
            ctrl | System.Windows.Forms.Keys.N, ctrl | System.Windows.Forms.Keys.O,
            ctrl | System.Windows.Forms.Keys.S, ctrl | System.Windows.Forms.Keys.C,
            ctrl | System.Windows.Forms.Keys.V, ctrl | System.Windows.Forms.Keys.Z,
            ctrl | System.Windows.Forms.Keys.Y, ctrl | System.Windows.Forms.Keys.A,
            ctrl | System.Windows.Forms.Keys.D, ctrl | System.Windows.Forms.Keys.U,
            ctrl | System.Windows.Forms.Keys.W, ctrl | System.Windows.Forms.Keys.Tab,
            ctrl | shift | System.Windows.Forms.Keys.S, ctrl | shift | System.Windows.Forms.Keys.Z,
            ctrl | shift | System.Windows.Forms.Keys.C, ctrl | shift | System.Windows.Forms.Keys.Tab,
            alt | System.Windows.Forms.Keys.Up, alt | System.Windows.Forms.Keys.Down,
            alt | System.Windows.Forms.Keys.M, alt | System.Windows.Forms.Keys.F4,
            System.Windows.Forms.Keys.Delete, System.Windows.Forms.Keys.Space,
            System.Windows.Forms.Keys.Escape, ctrl | System.Windows.Forms.Keys.OemQuestion,
        };
        foreach (var chord in reserved)
            Assert.True(CyberSnap.UI.Editor.EditorToolHotkeyHelper.IsReservedEditorChord(chord), $"{chord} must be reserved");

        // Chords outside the editor-reserved set are not flagged as reserved here
        // (Settings applies its other conflict and scope checks separately).
        var free = new[]
        {
            ctrl | System.Windows.Forms.Keys.K, ctrl | System.Windows.Forms.Keys.B,
            alt | System.Windows.Forms.Keys.J, System.Windows.Forms.Keys.F5,
        };
        foreach (var chord in free)
            Assert.False(CyberSnap.UI.Editor.EditorToolHotkeyHelper.IsReservedEditorChord(chord), $"{chord} must stay free");
    }

    [Fact]
    public void ReservedChordMessageNamesTheChordForEveryEditorChordClass()
    {
        // 0x2 is MOD_CONTROL, 0x1 MOD_ALT, 0x6 MOD_CONTROL|MOD_SHIFT. The generic
        // message takes the formatted chord; About and the shell gestures keep theirs.
        const string generic = "{0} is already used by the editor. Choose another shortcut.";
        Assert.Equal(generic, CyberSnap.UI.Editor.EditorToolHotkeyHelper.GetReservedEditorBindingMessage(0x2, 0x4E)); // Ctrl+N
        Assert.Equal(generic, CyberSnap.UI.Editor.EditorToolHotkeyHelper.GetReservedEditorBindingMessage(0x6, 0x53)); // Ctrl+Shift+S
        Assert.Equal(generic, CyberSnap.UI.Editor.EditorToolHotkeyHelper.GetReservedEditorBindingMessage(0x2, 0x09)); // Ctrl+Tab
        Assert.Equal(generic, CyberSnap.UI.Editor.EditorToolHotkeyHelper.GetReservedEditorBindingMessage(0x0, 0x2E)); // Delete
        Assert.Equal(generic, CyberSnap.UI.Editor.EditorToolHotkeyHelper.GetReservedEditorBindingMessage(0x0, 0x20)); // Space
        Assert.Equal(generic, CyberSnap.UI.Editor.EditorToolHotkeyHelper.GetReservedEditorBindingMessage(0x0, 0x1B)); // Escape
        Assert.Equal(generic, CyberSnap.UI.Editor.EditorToolHotkeyHelper.GetReservedEditorBindingMessage(0x2, 0xBF)); // Ctrl+/
        Assert.Null(CyberSnap.UI.Editor.EditorToolHotkeyHelper.GetReservedEditorBindingMessage(0x2, 0x4B)); // Ctrl+K stays free
        Assert.Null(CyberSnap.UI.Editor.EditorToolHotkeyHelper.GetReservedEditorBindingMessage(0x1, 0x4A)); // Alt+J stays free
    }

    [Fact]
    public void ProfilesWithReservedChordsFallBackToDefaults()
    {
        string path = Path.Combine(Path.GetTempPath(), "CyberSnap-hotkeys-" + Guid.NewGuid().ToString("N"), "settings.json");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        try
        {
            using (var service = new SettingsService(path))
            {
                service.Load();
                service.Settings.EditorToolHotkeys = new Dictionary<string, uint[]>
                {
                    ["editorArrow"] = new uint[] { 0x2, 0x4E },  // Ctrl+N: reserved
                    ["editorLine"] = new uint[] { 0, 0x2E },     // Delete: reserved
                    ["editorPan"] = new uint[] { 0, 0x20 },      // explicit Space resets to Pan's Space default
                    ["editorDraw"] = new uint[] { 0x2, 0x4B },   // Ctrl+K: free
                    ["editorCircle"] = new uint[] { 0x1, 0x4A }  // Alt+J: free
                };
                service.Settings.EditorViewHotkeys = new Dictionary<string, uint[]>
                {
                    ["editorZoomFit"] = new uint[] { 0x6, 0x53 } // Ctrl+Shift+S: reserved
                };
                service.Save();
                service.FlushPendingWrites();
            }

            using var reloaded = new SettingsService(path);
            reloaded.Load();
            var settings = reloaded.Settings;

            Assert.DoesNotContain("editorArrow", settings.EditorToolHotkeys!.Keys);
            Assert.DoesNotContain("editorLine", settings.EditorToolHotkeys.Keys);
            Assert.DoesNotContain("editorPan", settings.EditorToolHotkeys.Keys);
            Assert.DoesNotContain("editorZoomFit", settings.EditorViewHotkeys!.Keys);
            Assert.Equal((0u, 0x20u), settings.GetEditorToolHotkey("editorPan"));   // Space default kept
            Assert.Equal((0u, 0x73u), settings.GetEditorToolHotkey("editorArrow"));  // F4
            Assert.Equal((0u, 0x74u), settings.GetEditorToolHotkey("editorLine"));   // F5
            Assert.Equal((0x2u, 0x4Bu), settings.GetEditorToolHotkey("editorDraw")); // Ctrl+K kept
            Assert.Equal((0x1u, 0x4Au), settings.GetEditorToolHotkey("editorCircle"));// Alt+J kept
            Assert.Equal((0u, 0x39u), settings.GetEditorViewHotkey("editorZoomFit"));
        }
        finally
        {
            try { Directory.Delete(Path.GetDirectoryName(path)!, recursive: true); } catch { }
        }
    }

    [Fact]
    public void SavedEditorBindingsSurviveLoad()
    {
        string path = Path.Combine(Path.GetTempPath(), "CyberSnap-hotkeys-" + Guid.NewGuid().ToString("N"), "settings.json");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        try
        {
            using (var service = new SettingsService(path))
            {
                service.Load();
                service.Settings.EditorToolHotkeys = new Dictionary<string, uint[]>
                {
                    ["editorMove"] = new uint[] { 0, 0x70 },
                    ["editorEraser"] = new uint[] { 0, 0x70 },
                    ["editorText"] = new uint[] { 0, 0x72 }
                };
                service.Settings.EditorHotkeySchemaVersion = 0;
                service.Save();
                service.FlushPendingWrites();
            }

            using var reloaded = new SettingsService(path);
            reloaded.Load();
            var settings = reloaded.Settings;

            Assert.Equal(0, settings.EditorHotkeySchemaVersion);
            Assert.Equal((0u, 0x70u), settings.GetEditorToolHotkey("editorMove"));
            Assert.Equal((0u, 0x70u), settings.GetEditorToolHotkey("editorEraser"));
            Assert.Equal((0u, 0x72u), settings.GetEditorToolHotkey("editorText"));
        }
        finally
        {
            try { Directory.Delete(Path.GetDirectoryName(path)!, recursive: true); } catch { }
        }
    }

    [Fact]
    public void ProfilesFromThePickOnVBuildKeepTheirBinding()
    {
        string path = Path.Combine(Path.GetTempPath(), "CyberSnap-hotkeys-" + Guid.NewGuid().ToString("N"), "settings.json");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        try
        {
            using (var service = new SettingsService(path))
            {
                service.Load();
                service.Settings.EditorToolHotkeys = new Dictionary<string, uint[]>
                {
                    ["editorMove"] = new uint[] { 0, 0x56 }
                };
                service.Settings.EditorHotkeySchemaVersion = 1;
                service.Save();
                service.FlushPendingWrites();
            }

            using var reloaded = new SettingsService(path);
            reloaded.Load();

            Assert.Equal((0u, 0x56u), reloaded.Settings.GetEditorToolHotkey("editorMove"));
        }
        finally
        {
            try { Directory.Delete(Path.GetDirectoryName(path)!, recursive: true); } catch { }
        }
    }
}
