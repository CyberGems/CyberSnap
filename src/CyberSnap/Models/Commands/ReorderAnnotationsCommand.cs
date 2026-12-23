namespace CyberSnap.Models.Commands;

/// <summary>Relative z-order move of one or more selected annotations.</summary>
public enum LayerOrderAction
{
    BringToFront,
    BringForward,
    SendBackward,
    SendToBack,
}

/// <summary>
/// Reorders annotations in the document list (list order = paint order, so the last
/// item is drawn on top). Stores before and after snapshots on first Apply so Undo
/// and Redo always restore the exact item sequence and relative selection order.
/// </summary>
public sealed class ReorderAnnotationsCommand : IEditCommand
{
    private readonly HashSet<int> _selectedIndices;
    private readonly LayerOrderAction _action;
    private List<Annotation>? _beforeItems;
    private List<Annotation>? _afterItems;
    private bool _noOp;

    public ReorderAnnotationsCommand(IReadOnlyCollection<int> selectedIndices, LayerOrderAction action)
    {
        _selectedIndices = new HashSet<int>(selectedIndices);
        _action = action;
    }

    public string Description => _action switch
    {
        LayerOrderAction.BringToFront => "Bring selection to front",
        LayerOrderAction.BringForward => "Bring selection forward",
        LayerOrderAction.SendBackward => "Send selection backward",
        LayerOrderAction.SendToBack => "Send selection to back",
        _ => "Reorder annotations",
    };

    /// <summary>
    /// Returns the new order as an array of original indices, or null when the move
    /// is invalid or changes nothing (already at that layer position).
    /// </summary>
    public static int[]? ComputeOrder(
        int itemCount, IReadOnlyCollection<int> selectedIndices, LayerOrderAction action)
    {
        if (itemCount < 2)
            return null;

        var selected = new HashSet<int>(selectedIndices.Where(i => i >= 0 && i < itemCount));
        if (selected.Count == 0)
            return null;

        List<int> order = Enumerable.Range(0, itemCount).ToList();
        switch (action)
        {
            case LayerOrderAction.BringToFront:
                order = order.Where(i => !selected.Contains(i))
                    .Concat(order.Where(selected.Contains))
                    .ToList();
                break;
            case LayerOrderAction.SendToBack:
                order = order.Where(selected.Contains)
                    .Concat(order.Where(i => !selected.Contains(i)))
                    .ToList();
                break;
            case LayerOrderAction.BringForward:
                // Descend so each item moves at most one slot past an unselected neighbor;
                // adjacent selected items move together as a block.
                for (int pos = order.Count - 2; pos >= 0; pos--)
                {
                    if (selected.Contains(order[pos]) && !selected.Contains(order[pos + 1]))
                        (order[pos], order[pos + 1]) = (order[pos + 1], order[pos]);
                }
                break;
            case LayerOrderAction.SendBackward:
                for (int pos = 1; pos < order.Count; pos++)
                {
                    if (selected.Contains(order[pos]) && !selected.Contains(order[pos - 1]))
                        (order[pos], order[pos - 1]) = (order[pos - 1], order[pos]);
                }
                break;
        }

        for (int i = 0; i < itemCount; i++)
        {
            if (order[i] != i)
                return order.ToArray();
        }
        return null;
    }

    public void Apply(IEditorContext ctx)
    {
        if (_beforeItems is null)
        {
            var order = ComputeOrder(ctx.Annotations.Count, _selectedIndices, _action);
            if (order is null)
            {
                _noOp = true;
                return;
            }
            _beforeItems = ctx.Annotations.ToList();
            _afterItems = order.Select(i => _beforeItems[i]).ToList();
        }

        if (_noOp || _beforeItems is null || _afterItems is null)
            return;

        ctx.Annotations.Clear();
        ctx.Annotations.AddRange(_afterItems);
        ctx.Invalidate();
    }

    public void Revert(IEditorContext ctx)
    {
        if (_noOp || _beforeItems is null)
            return;

        ctx.Annotations.Clear();
        ctx.Annotations.AddRange(_beforeItems);
        ctx.Invalidate();
    }

    public void Dispose() { }
}
