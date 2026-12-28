using System.Collections;

namespace MicroSugar.Mxui.DrawControls;

public partial class DrawingTreeView
{
    private sealed class ChildLoad(Row path)
    {
        internal readonly Row Path = path;
        internal object?[]? Children;
        internal CancellationTokenSource? Cancellation;
        internal Task<bool>? Operation;
    }
    private readonly Dictionary<object, ChildLoad> _childLoads = new(ReferenceComparer.Instance);
    private Func<object, CancellationToken, Task<IEnumerable?>>? _childLoader;
    public IMxuiDispatcher? Dispatcher { get; set; }
    public Func<object, bool>? HasUnloadedChildren { get; set; }
    public Func<object, CancellationToken, Task<IEnumerable?>>? LoadChildrenAsync
    {
        get => _childLoader;
        set { if (ReferenceEquals(_childLoader, value)) return; ResetLoads(); _childLoader = value; RefreshItems(); }
    }
    public Exception? LoadError { get; private set; }
    public event EventHandler? LoadCompleted;
    private bool HasLoadedChildren(object item) => _childLoads.TryGetValue(item, out var state) && state.Children is not null;
    private IEnumerable? LoadedChildren(object? item) => item is not null && _childLoads.TryGetValue(item, out var state) ? state.Children : null;
    private void CancelLoad(object item)
    {
        if (!_childLoads.TryGetValue(item, out var state) || state.Cancellation is null) return;
        var cancel = state.Cancellation; state.Cancellation = null; state.Operation = null;
        var cleanup = new DrawingNotificationBatch(); cleanup.Run(cancel.Cancel); cleanup.Run(cancel.Dispose); cleanup.ThrowIfAny();
    }
    private void ResetLoads()
    {
        var old = _childLoads.Values.ToArray(); _childLoads.Clear(); LoadError = null;
        var cleanup = new DrawingNotificationBatch();
        foreach (var state in old) if (state.Cancellation is { } cancel) { state.Cancellation = null; cleanup.Run(cancel.Cancel); cleanup.Run(cancel.Dispose); }
        cleanup.ThrowIfAny();
    }
    private void PruneLoads()
    {
        var cleanup = new DrawingNotificationBatch();
        foreach (var pair in _childLoads.ToArray()) if (!PathExists(pair.Value.Path))
        { cleanup.Run(() => CancelLoad(pair.Key)); _childLoads.Remove(pair.Key); }
        cleanup.ThrowIfAny();
    }
    public Task<bool> ExpandAsync(object item)
    {
        if (IsDisposed || item is null || _childLoader is null) return Task.FromResult(false);
        if (!_childLoads.TryGetValue(item, out var state))
        {
            var path = _rows.FirstOrDefault(row => ReferenceEquals(row.Item, item));
            if (path is null) return Task.FromResult(false);
            _childLoads.Add(item, state = new ChildLoad(path));
        }
        if (state.Children is not null) { if (!GetIsExpanded(item)) SetIsExpanded(item, true); return Task.FromResult(true); }
        if (state.Operation is { IsCompleted: false } operation) return operation;
        CancelLoad(item);
        state.Cancellation = new();
        return state.Operation = LoadChildren(item, state, state.Cancellation, _childLoader);
    }
    private async Task<bool> LoadChildren(object item, ChildLoad state, CancellationTokenSource cancel, Func<object, CancellationToken, Task<IEnumerable?>> loader)
    {
        var token = cancel.Token;
        var context = SynchronizationContext.Current;
        var dispatcher = Dispatcher ?? (MxuiApplication.IsInitialized ? MxuiApplication.SharedApplication.Dispatcher : null);
        var synchronous = true;
        bool Live() => !IsDisposed && !token.IsCancellationRequested && ReferenceEquals(state.Cancellation, cancel) &&
            _childLoads.TryGetValue(item, out var current) && ReferenceEquals(current, state) && PathExists(state.Path);
        async Task<bool> OnUi(Func<bool> action, bool synchronous)
        {
            if (dispatcher is not null) return await dispatcher.InvokeAsync(action).ConfigureAwait(false);
            if (synchronous) return action();
            if (context is null) return false; // Never mutate a detached/unhosted tree from a worker.
            var completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            context.Post(_ => { try { completion.TrySetResult(action()); } catch (Exception e) { completion.TrySetException(e); } }, null);
            return await completion.Task.ConfigureAwait(false);
        }
        try
        {
            var operation = loader(item, token); synchronous = operation.IsCompleted;
            var result = await operation.ConfigureAwait(false); token.ThrowIfCancellationRequested();
            var children = result?.Cast<object?>().Take(100001).ToArray() ?? Array.Empty<object?>();
            if (children.Length > 100000) throw new InvalidOperationException("Lazy children exceed the node budget.");
            return await OnUi(() =>
            {
                if (!Live()) return false;
                using var update = BeginSceneUpdate();
                using var timing = Rendering.RenderPerformanceDiagnostics.Begin("Tree.Load.Commit", nameof(DrawingTreeView));
                state.Children = children; state.Operation = null; LoadError = null;
                // SetIsExpanded already refreshes changed expansion state. A
                // user-expanded node only needs the newly loaded rows published,
                // not another expansion event and another full presenter rebuild.
                if (GetIsExpanded(item)) RefreshItems(); else SetIsExpanded(item, true);
                LoadCompleted?.Invoke(this, EventArgs.Empty); return true;
            }, synchronous).ConfigureAwait(false);
        }
        catch (OperationCanceledException) { return false; }
        catch (Exception error) { await OnUi(() => { if (Live()) LoadError = error; return false; }, synchronous).ConfigureAwait(false); return false; }
        finally
        {
            if (token.IsCancellationRequested) cancel.Dispose();
            else await OnUi(() =>
            {
                if (ReferenceEquals(state.Cancellation, cancel)) { state.Cancellation = null; cancel.Dispose(); }
                return false;
            }, synchronous).ConfigureAwait(false);
        }
    }
    public override void OnVisualRootChanged(DrawingRootChangedEventArgs e)
    { if (e.NewRoot is null) ResetLoads(); base.OnVisualRootChanged(e); }
}
