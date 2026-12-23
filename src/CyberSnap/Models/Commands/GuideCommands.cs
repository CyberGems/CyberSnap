using System.Collections.Generic;

namespace CyberSnap.Models.Commands;

/// <summary>Adds a guide line to the editor canvas; Revert removes it from the same slot.</summary>
public sealed class AddGuideCommand : IEditCommand
{
    private readonly bool _horizontal;
    private readonly float _position;
    private int _appliedIndex = -1;

    public AddGuideCommand(bool horizontal, float position)
    {
        _horizontal = horizontal;
        _position = position;
    }

    public string Description => _horizontal ? "Add horizontal guide" : "Add vertical guide";

    public void Apply(IEditorContext ctx)
    {
        if (ctx is not CyberSnap.UI.Controls.AnnotationCanvas canvas) return;
        var guides = _horizontal ? canvas.HorizontalGuides : canvas.VerticalGuides;
        _appliedIndex = guides.Count;
        guides.Add(_position);
        ctx.Invalidate();
    }

    public void Revert(IEditorContext ctx)
    {
        if (ctx is not CyberSnap.UI.Controls.AnnotationCanvas canvas) return;
        var guides = _horizontal ? canvas.HorizontalGuides : canvas.VerticalGuides;
        if (_appliedIndex >= 0 && _appliedIndex < guides.Count
            && System.Math.Abs(guides[_appliedIndex] - _position) < 0.001f)
        {
            guides.RemoveAt(_appliedIndex);
            _appliedIndex = -1;
        }
        ctx.Invalidate();
    }

    public void Dispose() { }
}

/// <summary>Removes a guide line at a known slot; Revert inserts it back at the same index.</summary>
public sealed class RemoveGuideCommand : IEditCommand
{
    private readonly bool _horizontal;
    private readonly float _position;
    private readonly int _index;
    private bool _removed;

    public RemoveGuideCommand(bool horizontal, int index, float position)
    {
        _horizontal = horizontal;
        _index = index;
        _position = position;
    }

    public string Description => _horizontal ? "Remove horizontal guide" : "Remove vertical guide";

    public void Apply(IEditorContext ctx)
    {
        if (ctx is not CyberSnap.UI.Controls.AnnotationCanvas canvas) return;
        var guides = _horizontal ? canvas.HorizontalGuides : canvas.VerticalGuides;
        int idx = _index >= 0 && _index < guides.Count && System.Math.Abs(guides[_index] - _position) < 0.001f
            ? _index
            : guides.IndexOf(_position);
        if (idx >= 0 && idx < guides.Count)
        {
            guides.RemoveAt(idx);
            _removed = true;
        }
        ctx.Invalidate();
    }

    public void Revert(IEditorContext ctx)
    {
        if (!_removed || ctx is not CyberSnap.UI.Controls.AnnotationCanvas canvas) return;
        var guides = _horizontal ? canvas.HorizontalGuides : canvas.VerticalGuides;
        int idx = System.Math.Clamp(_index, 0, guides.Count);
        guides.Insert(idx, _position);
        _removed = false;
        ctx.Invalidate();
    }

    public void Dispose() { }
}

/// <summary>Moves an existing guide line; Revert returns it to its old coordinate.</summary>
public sealed class MoveGuideCommand : IEditCommand
{
    private readonly bool _horizontal;
    private readonly int _index;
    private readonly float _oldValue;
    private readonly float _newValue;

    public MoveGuideCommand(bool horizontal, int index, float oldValue, float newValue)
    {
        _horizontal = horizontal;
        _index = index;
        _oldValue = oldValue;
        _newValue = newValue;
    }

    public string Description => _horizontal ? "Move horizontal guide" : "Move vertical guide";

    public void Apply(IEditorContext ctx)
    {
        if (ctx is not CyberSnap.UI.Controls.AnnotationCanvas canvas) return;
        var guides = _horizontal ? canvas.HorizontalGuides : canvas.VerticalGuides;
        if (_index >= 0 && _index < guides.Count)
        {
            guides[_index] = _newValue;
            ctx.Invalidate();
        }
    }

    public void Revert(IEditorContext ctx)
    {
        if (ctx is not CyberSnap.UI.Controls.AnnotationCanvas canvas) return;
        var guides = _horizontal ? canvas.HorizontalGuides : canvas.VerticalGuides;
        if (_index >= 0 && _index < guides.Count)
        {
            guides[_index] = _oldValue;
            ctx.Invalidate();
        }
    }

    public void Dispose() { }
}

/// <summary>Clears all guides as a single undoable edit.</summary>
public sealed class ClearGuidesCommand : IEditCommand
{
    private readonly List<float> _horizontal;
    private readonly List<float> _vertical;

    public ClearGuidesCommand(List<float> horizontal, List<float> vertical)
    {
        _horizontal = new List<float>(horizontal);
        _vertical = new List<float>(vertical);
    }

    public string Description => "Clear guides";

    public void Apply(IEditorContext ctx)
    {
        if (ctx is not CyberSnap.UI.Controls.AnnotationCanvas canvas) return;
        canvas.HorizontalGuides.Clear();
        canvas.VerticalGuides.Clear();
        ctx.Invalidate();
    }

    public void Revert(IEditorContext ctx)
    {
        if (ctx is not CyberSnap.UI.Controls.AnnotationCanvas canvas) return;
        canvas.HorizontalGuides.Clear();
        canvas.HorizontalGuides.AddRange(_horizontal);
        canvas.VerticalGuides.Clear();
        canvas.VerticalGuides.AddRange(_vertical);
        ctx.Invalidate();
    }

    public void Dispose() { }
}
