using System.Collections;
using System.ComponentModel;

namespace MicroSugar.Mxui.DrawControls;
public sealed class DrawingTreeDataGridRowModelEventArgs(IDrawingTreeDataGridRowModel row) : EventArgs
{
    public IDrawingTreeDataGridRowModel Row { get; } = row ?? throw new ArgumentNullException(nameof(row));
}

public abstract partial class DrawingTreeDataGridSource
{
    private readonly Dictionary<DrawingTreeDataGridIndexPath, IList> _loadedChildren = new();
    private readonly Dictionary<DrawingTreeDataGridIndexPath, CancellationTokenSource> _loads = new();
    private readonly HashSet<DrawingTreeDataGridIndexPath> _expanding = new();
    public IMxuiDispatcher? Dispatcher { get; set; }
    public Func<object?, CancellationToken, Task<IEnumerable?>>? LoadChildrenAsync { get; set; }
    public Exception? LoadError { get; private set; }
    public bool IsLoading => _loads.Count > 0;

    public void Expand(DrawingTreeDataGridIndexPath index) => SetExpanded(index, true);
    public void Collapse(DrawingTreeDataGridIndexPath index) => SetExpanded(index, false);
    public bool IsExpanded(DrawingTreeDataGridIndexPath index) => TryModel(index, out var model) && (_expansion.TryGetValue(index, out var expanded) ? expanded : Expander?.GetModelIsExpanded(model) == true);
    public void ExpandAll() => ExpandCollapseRecursive(static _ => true);
    public void CollapseAll() => ExpandCollapseRecursive(static _ => false);
    public void ExpandCollapseRecursive(Func<object?, bool> predicate) => ExpandCollapseRecursiveCore(default, predicate);
    public void ExpandCollapseRecursive(IDrawingTreeDataGridRowModel row, Func<object?, bool> predicate)
    {
        if (row is null)
            throw new ArgumentNullException(nameof(row));
        ExpandCollapseRecursiveCore(row.ModelIndexPath, predicate);
    }

    private void ExpandCollapseRecursiveCore(DrawingTreeDataGridIndexPath start, Func<object?, bool> predicate)
    {
        ThrowIfDisposed();
        if (predicate is null)
            throw new ArgumentNullException(nameof(predicate));
        var desired = new List<(DrawingTreeDataGridIndexPath Path, bool Expanded)>();
        var ancestors = new HashSet<object>(ReferenceComparer.Instance);
        void Visit(IEnumerable values, DrawingTreeDataGridIndexPath parent, int depth)
        {
            if (depth > 1024)
                throw new InvalidOperationException("The hierarchy exceeds the depth budget.");
            var list = Index(values);
            for (var i = 0; i < list.Count; i++)
            {
                if (desired.Count >= 1_000_000)
                    throw new InvalidOperationException("The hierarchy exceeds the node budget.");
                var model = list[i];
                var path = parent.Append(i);
                if (model is not null && !ancestors.Add(model))
                    throw new InvalidOperationException("A cycle was found in the row hierarchy.");
                desired.Add((path, predicate(model)));
                if (Children(path, model)is { } children)
                    Visit(children, path, depth + 1);
                if (model is not null)
                    ancestors.Remove(model);
            }
        }

        if (start.Count == 0)
            Visit(_roots, default, 0);
        else if (TryModel(start, out var model))
        {
            desired.Add((start, predicate(model)));
            if (Children(start, model)is { } children)
                Visit(children, start, start.Count);
        }

        foreach (var item in desired)
            SetExpanded(item.Path, item.Expanded, false);
        Refresh();
    }

    private void SetExpanded(DrawingTreeDataGridIndexPath index, bool expanded, bool refresh = true)
    {
        ThrowIfDisposed();
        if (!IsHierarchical || !TryModel(index, out var model) || Expander is not { } column)
            return;
        if (!_expanding.Add(index))
            return;
        try
        {
            if (!expanded)
                CancelBranchLoads(index);
            if (IsExpanded(index) == expanded)
                return;
            var row = ModelIndexToRowIndex(index)is var visible && visible >= 0 ? Rows[visible] : new TreeGridRowModel(model, index, index.Count - 1, column.HasChildren(model), IsExpanded(index));
            if (expanded)
                RowExpanding?.Invoke(this, new(row));
            else
                RowCollapsing?.Invoke(this, new(row));
            if (_disposed || !TryModel(index, out var current) || !DrawingTreeDataGridSelectionModel.SameModel(current, model))
                return;
            _writingExpansion = true;
            try
            {
                if (column.IsExpandedBinding is { CanWrite: true } binding)
                    binding.Write(model, expanded);
                _expansion[index] = expanded;
            }
            finally
            {
                _writingExpansion = false;
            }

            if (refresh)
                Refresh();
            var after = ModelIndexToRowIndex(index)is var currentIndex && currentIndex >= 0 ? Rows[currentIndex] : new TreeGridRowModel(model, index, index.Count - 1, column.HasChildren(model), expanded);
            if (expanded)
                RowExpanded?.Invoke(this, new(after));
            else
                RowCollapsed?.Invoke(this, new(after));
        }
        finally
        {
            _expanding.Remove(index);
        }
    }

    public async Task<bool> ExpandAsync(DrawingTreeDataGridIndexPath index, CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();
        if (LoadChildrenAsync is not { } loader || !TryModel(index, out var model))
        {
            Expand(index);
            return IsExpanded(index);
        }

        if (_loadedChildren.ContainsKey(index))
        {
            Expand(index);
            return true;
        }

        if (_loads.ContainsKey(index))
            return false;
        var cancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        _loads.Add(index, cancellation);
        var version = _revision;
        var dispatcher = Dispatcher ?? (MxuiApplication.IsInitialized ? MxuiApplication.SharedApplication.Dispatcher : null);
        var context = SynchronizationContext.Current;
        var originThread = Environment.CurrentManagedThreadId;
        RaisePropertyChanged(nameof(IsLoading));
        LoadError = null;
        bool Live() => !_disposed && !cancellation.IsCancellationRequested && _loads.TryGetValue(index, out var pending) && ReferenceEquals(pending, cancellation) && version == _revision && TryModel(index, out var current) && DrawingTreeDataGridSelectionModel.SameModel(current, model);
        async Task<bool> OnUi(Func<bool> action)
        {
            if (dispatcher is not null)
                return await dispatcher.InvokeAsync(action).ConfigureAwait(false);
            if (context is null)
            {
                if (Environment.CurrentManagedThreadId == originThread)
                    return action();
                return false;
            }

            var result = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            context.Post(_ =>
            {
                try
                {
                    result.TrySetResult(action());
                }
                catch (Exception e)
                {
                    result.TrySetException(e);
                }
            }, null);
            return await result.Task.ConfigureAwait(false);
        }

        try
        {
            var operation = loader(model, cancellation.Token);
            if (!operation.IsCompleted && dispatcher is null && context is null)
            {
                cancellation.Cancel();
                _loads.Remove(index);
                LoadError = new InvalidOperationException("Asynchronous expansion requires a UI dispatcher or synchronization context.");
                RaisePropertyChanged(nameof(LoadError));
                _ = operation.ContinueWith(task =>
                {
                    _ = task.Exception;
                }, CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);
                return false;
            }

            var synchronous = operation.IsCompleted;
            var values = await operation.ConfigureAwait(false);
            cancellation.Token.ThrowIfCancellationRequested();
            var loaded = Index(values ?? Array.Empty<object>());
            bool Commit()
            {
                if (!Live())
                    return false;
                _loadedChildren[index] = loaded;
                _loads.Remove(index);
                Expand(index);
                RaisePropertyChanged(nameof(IsLoading));
                return true;
            }

            return synchronous && dispatcher is null ? Commit() : await OnUi(Commit).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return false;
        }
        catch (Exception error)
        {
            await OnUi(() =>
            {
                if (Live())
                {
                    LoadError = error;
                    RaisePropertyChanged(nameof(LoadError));
                }

                return false;
            }).ConfigureAwait(false);
            return false;
        }
        finally
        {
            await OnUi(() =>
            {
                if (_loads.TryGetValue(index, out var pending) && ReferenceEquals(pending, cancellation))
                    _loads.Remove(index);
                RaisePropertyChanged(nameof(IsLoading));
                return false;
            }).ConfigureAwait(false);
            cancellation.Dispose();
        }
    }

    private void CancelBranchLoads(DrawingTreeDataGridIndexPath parent)
    {
        var before = _loads.Count;
        var cleanup = new TreeGridCleanup();
        foreach (var key in _loads.Keys.Where(path => path == parent || parent.IsAncestorOf(path)).ToArray())
        {
            var operation = _loads[key];
            _loads.Remove(key);
            cleanup.Run(() => operation.Cancel());
        }

        if (before != _loads.Count)
            cleanup.Run(() => RaisePropertyChanged(nameof(IsLoading)));
        cleanup.ThrowIfAny();
    }

    private void CancelLoads()
    {
        var active = _loads.Values.ToArray();
        _loads.Clear();
        var cleanup = new TreeGridCleanup();
        foreach (var operation in active)
            cleanup.Run(() => operation.Cancel());
        if (active.Length > 0)
            cleanup.Run(() => RaisePropertyChanged(nameof(IsLoading)));
        cleanup.ThrowIfAny();
    }
}
