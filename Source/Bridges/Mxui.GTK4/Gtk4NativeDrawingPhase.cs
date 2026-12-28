using System.Runtime.ExceptionServices;

namespace MicroSugar.Mxui.GTK4;

// GTK can still use native objects after a managed snapshot or popup key callback
// returns. Leaving the scope must never run their pending lifecycle work.
internal static class Gtk4NativeDrawingPhase
{
    private const int CallbacksPerTurn = 8;
    [ThreadStatic] private static State? _state;

    internal static bool IsDeferred => _state is { } state &&
        (state.Depth != 0 || !state.Draining && (state.Posted || state.Work.Count != 0));

    internal static Scope Enter()
    {
        var state = _state ??= new State(Gtk4MainLoopWork.Post);
        return new Scope(state, ++state.Depth);
    }

    internal static void Run(Action action)
    {
        ArgumentNullException.ThrowIfNull(action);
        var state = _state;
        if (state is null || state.Depth == 0 && (state.Draining || !state.Posted && state.Work.Count == 0))
        { action(); return; }
        state.Work.Enqueue(action);
        if (!state.Draining) PostDrain(state);
    }

    private static void PostDrain(State state, bool retryWhileDrawing = false)
    {
        if (state.Posted || state.Work.Count == 0) return;
        var version = ++state.Version;
        state.Posted = true;
        try { state.Post(() => Drain(state, version), retryWhileDrawing); }
        catch
        {
            // A host may already be retired by its caller. Keep its cleanup
            // for a later Run/draw exit; an add-then-throw callback is stale.
            state.Posted = false; state.Version++;
            throw;
        }
    }

    private static void Drain(State state, long version)
    {
        state.CheckThread();
        if (!ReferenceEquals(_state, state) || !state.Posted || state.Version != version) return;
        state.Posted = false;
        // A nested native loop must not turn an idle callback into a draw-time flush.
        if (state.Depth != 0) { PostDrain(state, retryWhileDrawing: true); return; }
        state.Draining = true;
        ExceptionDispatchInfo? error = null;
        try
        {
            for (var i = 0; i < CallbacksPerTurn && state.Depth == 0 && state.Work.Count != 0; i++)
            {
                var action = state.Work.Dequeue();
                try { action(); }
                catch (Exception failure) { error ??= ExceptionDispatchInfo.Capture(failure); }
            }
        }
        finally
        {
            state.Draining = false;
            try { PostDrain(state); }
            catch (Exception failure) { error ??= ExceptionDispatchInfo.Capture(failure); }
        }
        error?.Throw();
    }

    internal sealed class State(Action<Action, bool> post)
    {
        internal readonly Queue<Action> Work = new();
        internal readonly Action<Action, bool> Post = post;
        private readonly int _thread = Environment.CurrentManagedThreadId;
        internal int Depth;
        internal bool Posted, Draining;
        internal long Version;
        internal void CheckThread()
        {
            if (Environment.CurrentManagedThreadId != _thread)
                throw new InvalidOperationException("GTK4 native drawing work belongs to its UI thread.");
        }
    }

    internal struct Scope(State state, int depth) : IDisposable
    {
        private State? _owner = state;
        public void Dispose()
        {
            var owner = _owner; if (owner is null) return;
            owner.CheckThread();
            if (owner.Depth != depth) throw new InvalidOperationException("GTK4 drawing scopes must exit in nesting order.");
            _owner = null; owner.Depth--;
            // Retry a failed registration once at the outer draw exit. This
            // only posts: GTK can still be using native objects on this stack.
            if (owner.Depth == 0 && !owner.Draining && !owner.Posted && owner.Work.Count != 0)
                PostDrain(owner);
        }
    }

    // Scoped, thread-local test seam; production callers cannot mutate a global scheduler.
    internal static IDisposable OverridePostForTesting(Action<Action> post)
    {
        ArgumentNullException.ThrowIfNull(post);
        var previous = _state;
        if (previous is not null && (previous.Depth != 0 || previous.Draining || previous.Posted || previous.Work.Count != 0))
            throw new InvalidOperationException("Cannot replace an active GTK4 drawing scheduler.");
        var current = new State((action, _) => post(action)); _state = current;
        return new PostOverride(previous, current);
    }

    private sealed class PostOverride(State? previous, State current) : IDisposable
    {
        private bool _disposed;
        public void Dispose()
        {
            if (_disposed) return;
            current.CheckThread();
            if (!ReferenceEquals(_state, current) || current.Depth != 0 || current.Draining)
                throw new InvalidOperationException("GTK4 test schedulers must exit after their drawing scopes.");
            _disposed = true; current.Version++; current.Posted = false; current.Work.Clear(); _state = previous;
        }
    }
}
