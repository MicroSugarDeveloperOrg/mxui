namespace MicroSugar.Mxui;

/// <summary>
/// Work on the UI thread that is collected until the running callback returns, such as invalidations and style changes.
/// A nested wait keeps that callback on the stack while windows go on drawing and taking input, so each layer publishes
/// what it has collected and steps aside before the wait, and continues where it was afterwards.
/// </summary>
internal static class DispatcherNestedWait
{
    private static readonly object Gate = new();
    private static Func<Action?>[] _participants = [];

    /// <summary>Adds a layer for the life of the process. It returns what to run after the wait, or null when it held nothing.</summary>
    internal static void Register(Func<Action?> suspend) { lock (Gate) _participants = [.. _participants, suspend]; }

    internal static Scope Suspend()
    {
        var scope = new Scope();
        try
        {
            if (BindableObject.SuspendMirror() is { } mirror) scope.Add(mirror);
            foreach (var participant in Volatile.Read(ref _participants))
                if (participant() is { } resume) scope.Add(resume);
            return scope;
        }
        catch { scope.Dispose(); throw; }
    }

    internal sealed class Scope : IDisposable
    {
        private List<Action>? _resume;
        internal void Add(Action resume) => (_resume ??= new()).Add(resume);
        public void Dispose()
        {
            var resume = _resume; _resume = null;
            if (resume is null) return;
            for (var index = resume.Count - 1; index >= 0; index--) resume[index]();
        }
    }
}
