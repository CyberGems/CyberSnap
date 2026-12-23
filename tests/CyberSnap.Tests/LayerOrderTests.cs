using System.Drawing;
using System.IO;
using CyberSnap.Helpers;
using CyberSnap.Models;
using CyberSnap.Models.Commands;
using CyberSnap.Services;
using CyberSnap.UI;
using CyberSnap.UI.Editor;

namespace CyberSnap.Tests;

public class LayerOrderTests
{
    private sealed class TestContext : IEditorContext, IDisposable
    {
        public Bitmap BaseBitmap { get; set; } = new(16, 16);
        public List<Annotation> Annotations { get; } = new();
        public int Invalidations { get; private set; }
        public void Invalidate() => Invalidations++;
        public void Dispose() => BaseBitmap.Dispose();
    }

    private static RectShapeAnnotation Shape(int x) =>
        new(new Rectangle(x, 10, 8, 8), Color.Red, 2f);

    [Fact]
    public void ComputeOrderMovesSingleItemInFourDirections()
    {
        // Stack [a, b, c, d]: indices 0..3, last index is painted on top.
        Assert.Equal(new[] { 0, 2, 3, 1 },
            ReorderAnnotationsCommand.ComputeOrder(4, [1], LayerOrderAction.BringToFront));
        Assert.Equal(new[] { 0, 2, 1, 3 },
            ReorderAnnotationsCommand.ComputeOrder(4, [1], LayerOrderAction.BringForward));
        Assert.Equal(new[] { 1, 0, 2, 3 },
            ReorderAnnotationsCommand.ComputeOrder(4, [1], LayerOrderAction.SendBackward));
        Assert.Equal(new[] { 1, 0, 2, 3 },
            ReorderAnnotationsCommand.ComputeOrder(4, [1], LayerOrderAction.SendToBack));
    }

    [Fact]
    public void ComputeOrderReturnsNullAtBoundariesAndForEmptySelection()
    {
        Assert.Null(ReorderAnnotationsCommand.ComputeOrder(4, [3], LayerOrderAction.BringToFront));
        Assert.Null(ReorderAnnotationsCommand.ComputeOrder(4, [3], LayerOrderAction.BringForward));
        Assert.Null(ReorderAnnotationsCommand.ComputeOrder(4, [0], LayerOrderAction.SendBackward));
        Assert.Null(ReorderAnnotationsCommand.ComputeOrder(4, [0], LayerOrderAction.SendToBack));
        Assert.Null(ReorderAnnotationsCommand.ComputeOrder(4, Array.Empty<int>(), LayerOrderAction.BringToFront));
        Assert.Null(ReorderAnnotationsCommand.ComputeOrder(4, [-2, 9], LayerOrderAction.BringForward));
        Assert.Null(ReorderAnnotationsCommand.ComputeOrder(1, [0], LayerOrderAction.BringForward));
    }

    [Fact]
    public void MultiSelectionMovesPreserveRelativeOrder()
    {
        // Selected items 1 and 3 in [0, 1, 2, 3, 4].
        Assert.Equal(new[] { 0, 2, 4, 1, 3 },
            ReorderAnnotationsCommand.ComputeOrder(5, [3, 1], LayerOrderAction.BringToFront));
        Assert.Equal(new[] { 1, 3, 0, 2, 4 },
            ReorderAnnotationsCommand.ComputeOrder(5, [3, 1], LayerOrderAction.SendToBack));
        Assert.Equal(new[] { 0, 2, 1, 4, 3 },
            ReorderAnnotationsCommand.ComputeOrder(5, [3, 1], LayerOrderAction.BringForward));
        Assert.Equal(new[] { 1, 0, 3, 2, 4 },
            ReorderAnnotationsCommand.ComputeOrder(5, [3, 1], LayerOrderAction.SendBackward));

        // Adjacent block [3, 4] is already the top block: no-op for front moves.
        Assert.Null(ReorderAnnotationsCommand.ComputeOrder(5, [3, 4], LayerOrderAction.BringToFront));
        Assert.Null(ReorderAnnotationsCommand.ComputeOrder(5, [3, 4], LayerOrderAction.BringForward));
        // Adjacent block moves one slot as a unit, never interleaved.
        Assert.Equal(new[] { 0, 1, 4, 2, 3 },
            ReorderAnnotationsCommand.ComputeOrder(5, [2, 3], LayerOrderAction.BringForward));
    }

    [Fact]
    public void CommandApplyRevertAndRedoRestoreExactReferences()
    {
        var a = Shape(1);
        var b = Shape(2);
        var c = Shape(3);
        var d = Shape(4);
        using var ctx = new TestContext();
        ctx.Annotations.AddRange([a, b, c, d]);

        using var command = new ReorderAnnotationsCommand([1], LayerOrderAction.BringToFront);
        command.Apply(ctx);
        Assert.Equal(4, ctx.Annotations.Count);
        Assert.Same(a, ctx.Annotations[0]);
        Assert.Same(b, ctx.Annotations[3]);
        Assert.Same(d, ctx.Annotations[2]);

        command.Revert(ctx);
        Assert.Same(b, ctx.Annotations[1]);
        Assert.Same(c, ctx.Annotations[2]);
        Assert.Same(d, ctx.Annotations[3]);

        // Redo uses the cached after-list, not a recompute on the restored list.
        command.Apply(ctx);
        Assert.Same(a, ctx.Annotations[0]);
        Assert.Same(c, ctx.Annotations[1]);
        Assert.Same(d, ctx.Annotations[2]);
        Assert.Same(b, ctx.Annotations[3]);
    }

    [Fact]
    public void NoOpCommandLeavesContextUntouched()
    {
        var a = Shape(1);
        var b = Shape(2);
        using var ctx = new TestContext();
        ctx.Annotations.AddRange([a, b]);
        using var command = new ReorderAnnotationsCommand([1], LayerOrderAction.BringToFront);
        command.Apply(ctx);
        Assert.Equal(2, ctx.Annotations.Count);
        Assert.Same(b, ctx.Annotations[1]);
        Assert.Equal(0, ctx.Invalidations);
        command.Revert(ctx);
        Assert.Same(b, ctx.Annotations[1]);
    }

    [Fact]
    public void LayerHotkeyDefaultsUseOneModifierAndDoNotConflict()
    {
        var settings = new AppSettings();
        var expected = new Dictionary<string, (uint mod, uint key, string label)>
        {
            ["editorLayerBringToFront"] = (0x2, 0x24, "Ctrl+Home"),
            ["editorLayerBringForward"] = (0x2, 0xDD, "Ctrl+]"),
            ["editorLayerSendBackward"] = (0x2, 0xDB, "Ctrl+["),
            ["editorLayerSendToBack"] = (0x2, 0x23, "Ctrl+End"),
        };

        var allEditorDefaults = new HashSet<(uint, uint)>();
        foreach (var (id, _, _) in EditorToolHotkeyDef.Tools)
            Assert.True(allEditorDefaults.Add(settings.GetEditorToolHotkey(id)));
        foreach (var (id, _, _) in EditorViewHotkeyDef.Shortcuts)
            Assert.True(allEditorDefaults.Add(settings.GetEditorViewHotkey(id)));
        foreach (var (id, _, _, _) in EditorToolHotkeyDef.Actions)
            Assert.True(allEditorDefaults.Add(settings.GetEditorToolHotkey(id)));

        foreach (var (id, label, _) in EditorToolHotkeyDef.LayerActions)
        {
            var (mod, key) = settings.GetEditorToolHotkey(id);
            Assert.Equal(expected[id].mod, mod);
            Assert.Equal(expected[id].key, key);
            Assert.True(mod != 0 && (mod & (mod - 1)) == 0, $"{id} must use one modifier");
            Assert.True(allEditorDefaults.Add((mod, key)), $"{id} shares default chord with another editor binding");
            Assert.Null(EditorToolHotkeyHelper.GetReservedEditorBindingMessage(mod, key));
            Assert.Equal(expected[id].label, HotkeyFormatter.Format(mod, key));
            Assert.Null(ToolListBuilder.FindHotkeyConflict(settings, id, mod, key));
        }

        var conflict = ToolListBuilder.FindHotkeyConflict(settings, null, 0x2, 0x24);
        Assert.NotNull(conflict);
        Assert.Equal("editorLayerBringToFront", conflict!.ToolId);

        var sheetRows = ShortcutsCatalog.Build(settings).SelectMany(g => g.Rows).ToList();
        foreach (var (id, label, _) in EditorToolHotkeyDef.LayerActions)
            Assert.Contains(sheetRows, r => r.Id == id && r.Chords.Contains(expected[id].label) && r.Label == LocalizationService.Translate(label));
    }

    [Fact]
    public void ReorderedAnnotationsRoundTripThroughCsnpInNewOrder()
    {
        string directory = Path.Combine(Path.GetTempPath(), "CyberSnap-layer-project-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            string path = Path.Combine(directory, "layers.csnp");
            var a = new TextAnnotation(new Point(5, 5), "bottom", 14f, Color.Black, false, false, false, false, false, "Segoe UI");
            var b = new TextAnnotation(new Point(5, 25), "middle", 14f, Color.Black, false, false, false, false, false, "Segoe UI");
            var c = new TextAnnotation(new Point(5, 45), "top", 14f, Color.Black, false, false, false, false, false, "Segoe UI");

            using var ctx = new TestContext();
            ctx.Annotations.AddRange([a, b, c]);
            using var cmd = new ReorderAnnotationsCommand([0], LayerOrderAction.BringToFront);
            cmd.Apply(ctx);

            using var bitmap = new Bitmap(64, 64);
            CanvasProjectService.SaveProject(path, bitmap, ctx.Annotations, [12f], [18f]);
            var (loadedBitmap, loadedData) = CanvasProjectService.LoadProject(path);
            using (loadedBitmap)
            {
                Assert.Equal(3, loadedData.Annotations.Count);
                var texts = loadedData.Annotations.OfType<TextAnnotation>().Select(t => t.Text).ToArray();
                Assert.Equal(new[] { "middle", "top", "bottom" }, texts);
            }
            Assert.Equal([path], Directory.GetFiles(directory));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }
}
