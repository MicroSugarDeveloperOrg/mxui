namespace MicroSugar.Mxui.DrawControls;

/// <summary>UI-thread style transactions; tree ownership and input notifications remain immediate.</summary>
internal sealed class DrawingStyleUpdateBatch : IDisposable
{
    [ThreadStatic] private static DrawingStyleUpdateBatch? _current;
    private readonly DrawingStyleUpdateBatch? _previous;
    // Public scopes are never reused: an old IDisposable must remain harmless.
    // Only empty scratch storage returns to this UI thread's bounded pool.
    [ThreadStatic] private static Stack<Work>? _available;
    private Work? _work;
    private Dictionary<IDrawingElement, Action>? _afterStyles;
    private sealed class Work
    {
        internal readonly Dictionary<object, Action> Pending = new();
        internal Queue<object>[]? Queues;
        internal readonly Dictionary<object, int> Passes = new();
        internal BindableInheritedReadScope? Reads;
        internal bool Oversized, Queued;
        internal void Clear()
        {
            Pending.Clear(); Passes.Clear(); Queued = false;
            if (Queues is not null) foreach (var queue in Queues) queue.Clear();
        }
    }
    private Work Storage => _work ??= _available is { Count: > 0 } pool ? pool.Pop() : new();
    private object? _flushingKey;
    private bool _disposed;

    internal DrawingStyleUpdateBatch()
    { _previous = _current; _current = this; }

    internal static bool IsActive => _current is not null;

    internal static void Forget(object key)
    {
        for (var batch = _current; batch is not null; batch = batch._previous) batch._work?.Pending.Remove(key);
    }

    internal static bool Defer(object key, Action refresh)
    {
        if (_current is not { } batch) return false;
        if (ReferenceEquals(batch._flushingKey, key)) return false;
        batch.Enqueue(key, refresh);
        return true;
    }

    // Opening an already requested popup on a newly mounted anchor must not
    // drain the style work of the half-attached page.
    internal static bool DeferUntilSettled(IDrawingElement key, Action action)
    {
        if (_current is not { } batch) return false;
        while (batch._previous is { } outer) batch = outer;
        (batch._afterStyles ??= new(DrawingElementIdentityComparer.Instance))[key] = action;
        return true;
    }

    // These are framework input publishers, not theme/control-specific rules.
    // Third-party selectors, templates and value callbacks use the same final wave.
    private static int Phase(object key) => key switch
    {
        DrawingStyleHost => 0,
        DrawingControlThemeSession => 1,
        DrawingControl => 2,
        DrawingStyleCascade => 4,
        DrawingStylePresentationUpdate => 5,
        DrawingScene => 6,
        _ => 3
    };
    private void Enqueue(object key, Action refresh)
    {
        var work = Storage;
        if (work.Queued && !work.Pending.ContainsKey(key))
        {
            var queue = work.Queues![Phase(key)];
            queue.Enqueue(key);
            if (queue.Count > 4096) work.Oversized = true;
        }
        work.Pending[key] = refresh;
        if (work.Pending.Count > 4096) work.Oversized = true;
    }

    private void TransferTo(DrawingStyleUpdateBatch destination, bool keepExisting)
    {
        if (_work is not { } work) return;
        foreach (var entry in work.Pending)
            if (!keepExisting || destination._work?.Pending.ContainsKey(entry.Key) != true)
                destination.Enqueue(entry.Key, entry.Value);
        work.Pending.Clear(); work.Queued = false;
        if (work.Queues is not null) foreach (var queue in work.Queues) queue.Clear();
    }

    // A popup must publish settled templates before its synchronous placement.
    // Preparation and mounting can still share one transaction up to this point.
    internal static void FlushPending()
    {
        if (_current is not { } current) return;
        for (var batch = current; batch is not null; batch = batch._previous)
            if (batch._flushingKey is not null) return;
        for (var parent = current._previous; parent is not null; parent = parent._previous)
            parent.TransferTo(current, keepExisting: true);
        var notifications = new DrawingNotificationBatch();
        try { current.Flush(notifications); }
        finally { current._flushingKey = null; }
        notifications.ThrowIfAny();
    }

    /// <summary>Applies the collected style changes and lets a nested wait style its own.</summary>
    internal static Action? Suspend()
    {
        if (_current is not { } suspended) return null;
        FlushPending();
        _current = null;
        return () => _current = suspended;
    }

    private void Flush(DrawingNotificationBatch notifications)
    {
        if (_work is not { Pending.Count: > 0 } work) return;
        using var reads = BindableInheritedReadScope.Current is null ? (work.Reads ??= new()).Enter() : null;
        var pending = work.Pending;
        // A reused workspace has empty queues; seed them for this flush. Explicit
        // popup flushes can reuse the same workspace more than once per scope.
        var queues = work.Queues ??= [new(), new(), new(), new(), new(), new(), new()];
        if (!work.Queued)
            foreach (var key in pending.Keys) queues[Phase(key)].Enqueue(key);
        work.Queued = true;
        var passes = work.Passes;
        passes.Clear();
        while (pending.Count > 0)
        {
            // Settle existing membership, theme and state inputs before values.
            // Work introduced by a callback joins the next wave for that phase;
            // don't repeatedly preempt a wide cascade with its ancestor's state.
            for (var phase = 0; phase < queues.Length; phase++)
            {
                // Content/template observers can publish more membership, theme
                // or state work. Settle that entire input wave before evaluating
                // values, rather than styling an intermediate ancestor tree.
                if (phase >= 4 && HasPendingBefore(queues, phase)) break;
                for (var remaining = queues[phase].Count; remaining > 0; remaining--)
                {
                    var key = queues[phase].Dequeue();
                    if (!pending.TryGetValue(key, out var refresh)) continue; // Retired while queued.
                    pending.Remove(key);
                    passes.TryGetValue(key, out var count);
                    if (count >= 32)
                        throw new InvalidOperationException("Batched styles did not settle after 32 passes.");
                    passes[key] = count + 1;
                    if (passes.Count > 4096) work.Oversized = true;
                    _flushingKey = key;
                    using var callbackTiming = MicroSugar.Mxui.Rendering.RenderPerformanceDiagnostics.Begin("Styles.Batch.Callback", key.GetType().Name);
                    notifications.Run(refresh);
                }
            }
        }
    }

    private static bool HasPendingBefore(Queue<object>[] queues, int boundary)
    {
        for (var phase = 0; phase < boundary; phase++)
            if (queues[phase].Count > 0) return true;
        return false;
    }

    public void Dispose()
    {
        if (_disposed) return;
        if (!ReferenceEquals(_current, this))
            throw new InvalidOperationException("Style update scopes must be disposed in reverse order.");
        _disposed = true;
        DrawingNotificationBatch? notifications = null;
        using var timing = _previous is null && _work is { Pending.Count: > 0 }
            ? MicroSugar.Mxui.Rendering.RenderPerformanceDiagnostics.Begin("Styles.Batch.Flush", nameof(DrawingStyleUpdateBatch)) : default;

        try
        {
            if (_previous is not null)
                TransferTo(_previous, keepExisting: false);
            else if (_work is { Pending.Count: > 0 }) Flush(notifications = new());
        }
        finally
        {
            _flushingKey = null;
            if (_work is { } work)
            {
                _work = null;
                work.Clear(); // Clear delegates, keys and all queue/pass references even on failure.
                var pool = _available ??= new(4);
                if (!work.Oversized && pool.Count < 4) pool.Push(work);
            }
            _current = _previous;
        }
        if (_afterStyles is { } afterStyles)
        {
            _afterStyles = null;
            notifications ??= new();
            foreach (var action in afterStyles.Values) notifications.Run(action);
        }
        notifications?.ThrowIfAny();
    }
}
