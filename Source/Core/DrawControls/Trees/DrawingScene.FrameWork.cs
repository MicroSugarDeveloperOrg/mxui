namespace MicroSugar.Mxui.DrawControls;

public sealed partial class DrawingScene
{
    private readonly List<FrameWork> _frameWork = new();
    private FrameWork[]? _flushingFrameWork;

    public IDisposable? ScheduleBeforeRender(Action callback, Action? cancelled = null)
        => ScheduleBeforeRender(this, callback, cancelled);

    public IDisposable? ScheduleBeforeRender(IDrawingElement source, Action callback, Action? cancelled = null)
    {
        if (source is null) throw new ArgumentNullException(nameof(source));
        if (callback is null) throw new ArgumentNullException(nameof(callback));
        if (!_rendererAttached || !Owns(source)) return null;
        var work = new FrameWork(this, callback, cancelled);
        _frameWork.Add(work);
        try { RecordDamage(source); RequestContinuationFrame(); }
        catch { work.Dispose(); throw; }
        return work;
    }

    private void FlushFrameWork()
    {
        if (_frameWork.Count == 0) return;
        var work = _frameWork.ToArray(); _frameWork.Clear();
        _flushingFrameWork = work;
        var cleanup = new DrawingNotificationBatch();
        try { foreach (var entry in work) cleanup.Run(entry.Run); }
        finally { _flushingFrameWork = null; }
        cleanup.ThrowIfAny();
    }

    private void CancelFrameWork()
    {
        var work = _frameWork.ToArray(); _frameWork.Clear();
        var cleanup = new DrawingNotificationBatch();
        foreach (var entry in work) cleanup.Run(entry.Dispose);
        if (_flushingFrameWork is { } flushing)
            foreach (var entry in flushing) cleanup.Run(entry.Dispose);
        cleanup.ThrowIfAny();
    }

    private sealed class FrameWork(DrawingScene scene, Action callback, Action? cancelled) : IDisposable
    {
        private DrawingScene? _scene = scene;
        private Action? _callback = callback, _cancelled = cancelled;
        internal void Run()
        {
            if (_scene is null) return;
            _scene = null;
            var run = _callback; _callback = _cancelled = null;
            run?.Invoke();
        }
        public void Dispose()
        {
            var owner = _scene; if (owner is null) return;
            _scene = null; owner._frameWork.Remove(this);
            var cancel = _cancelled; _callback = _cancelled = null;
            cancel?.Invoke();
        }
    }
}
