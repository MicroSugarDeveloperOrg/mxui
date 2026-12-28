namespace MicroSugar.Mxui.DrawControls;

public sealed partial class DrawingScene
{
    internal bool HasPointerInput => _captures.Count != 0 || _hovered is not null || _toolTips?.HasTargets == true ||
        _touchDrag is not null || _preparedDragSource is not null || _preparedHandle is not null ||
        _dataDropPreview is not null || _lastTap is not null;

    internal void RetireDetachedPointerInput()
        => RetirePointerInput(target => !ReferenceEquals(DrawingTree.GetVisualRoot(target), this));

    internal void RetirePointerSubtree(IDrawingElement subtree)
        => RetirePointerInput(target =>
        {
            for (var node = target; node is not null; node = node.VisualParent)
                if (ReferenceEquals(node, subtree)) return true;
            return false;
        });

    private bool CanUsePointerTarget(IDrawingElement element)
    {
        for (IDrawingElement? node = element; node is not null; node = node.VisualParent)
        {
            if (node.IsDisposed || node is DrawingElement { IsPointerInputSuspended: true }) return false;
            if (ReferenceEquals(node, this)) return true;
        }
        return false;
    }

    private void RetirePointerInput(Predicate<IDrawingElement> retire)
    {
        var captures = _captures.Where(pair => retire(pair.Value.Target)).ToArray();
        if (_touchDrag is { } touch && retire(touch.Source)) _touchDrag = null;
        if (_preparedDragSource is { } source && retire(source) || _preparedHandle is { } handle && retire(handle))
        { _preparedDragSource = null; _preparedHandle = null; _preparedDragId = default; }
        if (_lastTap is { } tap && (!tap.Target.TryGetTarget(out var last) || retire(last))) _lastTap = null;
        var cleanup = new DrawingNotificationBatch();
        foreach (var pair in captures)
            if (_captures.TryGetValue(pair.Key, out var current) && ReferenceEquals(current, pair.Value))
                cleanup.Run(pair.Key, CancelCapture);
        if (_dragTarget is { } drag && retire(drag)) _dragTarget = null;
        if (_dataDropPreview is IDrawingElement preview && retire(preview)) cleanup.Run(ClearDataDropPreview);
        if (_hovered is { } hovered && retire(hovered)) cleanup.Run(() => SetHover(IsDisposed ? null : HoverTarget(null, _cursorPosition), null));
        if (_toolTips is { } toolTips) cleanup.Run(() => toolTips.RetireTargets(retire));
        cleanup.ThrowIfAny();
    }
}
