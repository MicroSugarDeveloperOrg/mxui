namespace MicroSugar.Mxui.Contexts;

internal sealed class ApplicationInitializationPlan
{
    private readonly ApplicationInitialization[] _ordered;
    private readonly List<IDisposable> _leases = new();
    public static ApplicationInitializationPlan Empty() => new(Array.Empty<ApplicationInitialization>());
    public ApplicationInitializationPlan(IEnumerable<ApplicationInitialization> registrations)
    {
        var entries = new Dictionary<string, ApplicationInitialization>(StringComparer.Ordinal);
        var keys = new List<string>();
        foreach (var entry in registrations)
        {
            if (entry is null) throw new InvalidOperationException("Null application initialization registration.");
            if (entries.TryGetValue(entry.Key, out var previous))
            {
                if (ReferenceEquals(previous, entry)) continue;
                if (entry.ConfigurationKey is null || previous.ConfigurationKey != entry.ConfigurationKey ||
                    previous.Stage != entry.Stage || !previous.Dependencies.SequenceEqual(entry.Dependencies))
                    throw new InvalidOperationException($"Conflicting initialization registration: {entry.Key}.");
                continue;
            }
            entries.Add(entry.Key, entry); keys.Add(entry.Key);
        }
        var ordered = new List<ApplicationInitialization>();
        var states = new Dictionary<string, int>(StringComparer.Ordinal);
        void Visit(string key)
        {
            if (!entries.TryGetValue(key, out var entry)) throw new InvalidOperationException($"Missing initialization dependency: {key}.");
            if (states.TryGetValue(key, out var state))
            {
                if (state == 1) throw new InvalidOperationException($"Cyclic initialization dependency: {key}.");
                return;
            }
            states[key] = 1;
            foreach (var dependency in entry.Dependencies)
            {
                if (entries.TryGetValue(dependency, out var required) && required.Stage > entry.Stage)
                    throw new InvalidOperationException($"Initialization {key} depends on a later stage: {dependency}.");
                Visit(dependency);
            }
            states[key] = 2; ordered.Add(entry);
        }
        foreach (var key in keys) Visit(key);
        _ordered = ordered.OrderBy(entry => entry.Stage).ToArray();
    }

    public Task ExecuteAsync(MxuiApplication app, ApplicationInitializationStage stage, CancellationToken cancellationToken)
    {
        if (!_ordered.Any(entry => entry.Stage == stage)) { cancellationToken.ThrowIfCancellationRequested(); return Task.CompletedTask; }
        return ApplicationInitializationExecution.ExecuteAsync(app.LifeCycle is IBlockingLifeCycle, async () =>
        {
            var thread = Environment.CurrentManagedThreadId;
            foreach (var entry in _ordered)
            {
                if (entry.Stage != stage) continue;
                cancellationToken.ThrowIfCancellationRequested();
                var context = new ApplicationInitializationContext(app, lease => _leases.Add(lease));
                try { await entry.Initialize(context, cancellationToken); }
                finally { context.Complete(); }
                if (thread != Environment.CurrentManagedThreadId)
                    throw new InvalidOperationException($"Initialization {entry.Key} did not return to its startup thread.");
            }
            cancellationToken.ThrowIfCancellationRequested();
        }, app.Dispatcher);
    }

    public void Release(Action<Exception> report)
    {
        var leases = _leases.ToArray(); _leases.Clear();
        List<Exception>? errors = null;
        for (var index = leases.Length - 1; index >= 0; index--)
            try { leases[index].Dispose(); } catch (Exception error) { (errors ??= new()).Add(error); }
        if (errors is not null)
            try { report(new AggregateException("Application initialization cleanup failed.", errors)); } catch { }
    }
}
