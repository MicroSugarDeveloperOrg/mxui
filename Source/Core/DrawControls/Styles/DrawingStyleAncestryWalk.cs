namespace MicroSugar.Mxui.DrawControls;

/// <summary>Empty scratch storage only: parents and selector results are always read live.</summary>
internal static class DrawingStyleAncestryWalk
{
    [ThreadStatic] private static Stack<HashSet<IStyleable>>? _available;

    internal static Lease Borrow()
    {
        var pool = _available ??= new(4);
        return new(pool, pool.Count == 0 ? new HashSet<IStyleable>() : pool.Pop());
    }

    // Synchronous and stack-bound. Reentrant selectors take a different set;
    // using returns it on early matches, missing scopes and throwing getters.
    internal readonly ref struct Lease
    {
        private readonly Stack<HashSet<IStyleable>> _pool;
        internal HashSet<IStyleable> Seen { get; }
        internal Lease(Stack<HashSet<IStyleable>> pool, HashSet<IStyleable> seen)
        { _pool = pool; Seen = seen; }

        public void Dispose()
        {
            var retain = Seen.Count <= 256 && _pool.Count < 4;
            Seen.Clear();
            if (retain) _pool.Push(Seen);
        }
    }
}
