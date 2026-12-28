namespace MicroSugar.Mxui.DrawControls;

public sealed partial class DrawingScene
{
    // Scenes with an open update on this thread. A scene keeps the list it was added to.
    [ThreadStatic] private static List<DrawingScene>? _openUpdates;
    private List<DrawingScene>? _openUpdateList;

    private void TrackOpenUpdate()
    {
        if (_openUpdateList is not null) return;
        (_openUpdateList = _openUpdates ??= new()).Add(this);
    }

    private void UntrackOpenUpdate() { _openUpdateList?.Remove(this); _openUpdateList = null; }

    /// <summary>
    /// Closes the scene's update and layout batches for the time of a nested wait. An input handler runs inside such a batch;
    /// without this, nothing it or the wait changes would reach the screen before the handler returns.
    /// </summary>
    private Action SuspendUpdates()
    {
        var updates = _updateDepth; var layouts = _layoutBatchDepth;
        _updateDepth = _layoutBatchDepth = 0;
        UntrackOpenUpdate();
        var damage = _damage.SuspendUpdate(this);
        return () =>
        {
            damage?.Invoke();
            _layoutBatchDepth += layouts;
            _updateDepth += updates;
            if (_updateDepth > 0) TrackOpenUpdate();
        };
    }

    /// <summary>What the drawing layer does around a nested wait; see <see cref="DispatcherNestedWait"/>.</summary>
    private static class NestedWait
    {
        static NestedWait()
        {
            // Style changes invalidate, so they are applied before the scenes publish.
            DispatcherNestedWait.Register(DrawingStyleUpdateBatch.Suspend);
            DispatcherNestedWait.Register(DrawingTree.SuspendMountErrors);
            DispatcherNestedWait.Register(DrawingPresentationScope.Suspend);
            DispatcherNestedWait.Register(SuspendScenes);
        }

        internal static void Register() { }

        private static Action? SuspendScenes()
        {
            if (_openUpdates is not { Count: > 0 } open) return null;
            var scenes = open.ToArray();
            var resume = new Action[scenes.Length];
            for (var index = 0; index < scenes.Length; index++) resume[index] = scenes[index].SuspendUpdates();
            try { foreach (var scene in scenes) scene.PublishUpdate(); }
            catch { Resume(); throw; }
            return Resume;

            void Resume() { foreach (var action in resume) action(); }
        }
    }
}
