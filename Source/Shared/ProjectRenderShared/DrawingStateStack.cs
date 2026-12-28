using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.Rendering;

// Source-linked into platform bridges: no public backend-infrastructure API in Render.
internal sealed class DrawingStateStack
{
    private readonly Action _checkAccess;
    private readonly Stack<State> _states = new();
    private DrawingTransform _transform = DrawingTransform.Identity;
    internal DrawingTransform CurrentTransform => _transform;
    public DrawingStateStack(Action checkAccess) => _checkAccess = checkAccess;
    public IDrawingState Save(Func<Action> save)
    {
        _checkAccess();
        var state = new CallbackState(this, save(), _transform);
        _states.Push(state);
        return state;
    }
    // Ordinary save/transform calls are per-element hot paths. Typed payloads
    // let backends use cached static delegates rather than two captured closures.
    // Every call still gets a distinct lease: pooling an exposed IDisposable
    // would allow a stale lease to consume a later state.
    public IDrawingState Save<TTarget, TValue>(TTarget target, Func<TTarget, TValue> save,
        Action<TTarget, TValue> restore)
    {
        _checkAccess();
        var state = new NativeState<TTarget, TValue>(this, target, save(target), restore, _transform);
        _states.Push(state);
        return state;
    }
    // Backends whose drawing commands do not mutate transform/clip can omit a
    // native save entirely until the current scope actually changes that state.
    // Only the innermost scope needs materializing: a nested scope restores its
    // own changes before an unchanged outer scope is closed.
    public IDrawingState SaveDeferred<TTarget>(TTarget target, Action<TTarget> save, Action<TTarget> restore)
    {
        _checkAccess();
        var state = new DeferredState<TTarget>(this, target, save, restore, _transform);
        _states.Push(state);
        return state;
    }
    public void Materialize()
    {
        _checkAccess();
        MaterializeCurrent();
    }
    private void MaterializeCurrent()
    {
        if (_states.Count != 0) _states.Peek().Materialize();
    }
    public void Concat(DrawingTransform value, Action apply)
    {
        _checkAccess();
        var next = _transform.Concat(value); // Validate before touching native state.
        MaterializeCurrent();
        apply();
        _transform = next;
    }
    public void Concat<TTarget>(DrawingTransform value, TTarget target, Action<TTarget, DrawingTransform> apply)
    {
        _checkAccess();
        var next = _transform.Concat(value);
        MaterializeCurrent();
        apply(target, value);
        _transform = next;
    }
    public void Close()
    {
        List<Exception>? errors = null;
        while (_states.Count != 0)
        {
            try { Restore(_states.Peek()); }
            catch (Exception error) { (errors ??= new()).Add(error); }
        }
        if (errors != null) throw new AggregateException("Failed to restore drawing states.", errors);
    }
    private void Restore(State state)
    {
        _states.Pop();
        state.Active = false;
        _transform = state.Transform;
        state.Restore();
    }
    private abstract class State : IDrawingState
    {
        private readonly DrawingStateStack _owner;
        public readonly DrawingTransform Transform;
        public bool Active = true;
        protected State(DrawingStateStack owner, DrawingTransform transform)
        { _owner = owner; Transform = transform; }
        public abstract void Restore();
        public virtual void Materialize() { }
        public void Dispose()
        {
            if (!Active) return;
            _owner._checkAccess();
            if (!ReferenceEquals(_owner._states.Peek(), this)) throw new InvalidOperationException("Drawing states must be restored in LIFO order.");
            _owner.Restore(this);
        }
    }
    private sealed class CallbackState(DrawingStateStack owner, Action restore, DrawingTransform transform)
        : State(owner, transform)
    {
        public override void Restore() => restore();
    }
    private sealed class NativeState<TTarget, TValue>(DrawingStateStack owner, TTarget target, TValue value,
        Action<TTarget, TValue> restore, DrawingTransform transform) : State(owner, transform)
    {
        public override void Restore() => restore(target, value);
    }
    private sealed class DeferredState<TTarget>(DrawingStateStack owner, TTarget target,
        Action<TTarget> save, Action<TTarget> restore, DrawingTransform transform) : State(owner, transform)
    {
        private bool _materialized;
        public override void Materialize()
        {
            if (_materialized) return;
            save(target); // A failed save must not commit the deferred state.
            _materialized = true;
        }
        public override void Restore() { if (_materialized) restore(target); }
    }
}
