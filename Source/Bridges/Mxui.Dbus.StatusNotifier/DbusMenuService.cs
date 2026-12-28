namespace MicroSugar.Mxui.StatusNotifier;

/// <summary>com.canonical.dbusmenu 的服务端入口。</summary>
internal sealed class DbusMenuService
{
    private readonly DbusMenuState _state;
    private readonly IMxuiDispatcher? _dispatcher;

    internal DbusMenuService(DbusMenuState state, IMxuiDispatcher? dispatcher = null)
    {
        _state = state;
        _dispatcher = dispatcher;
    }

    public event Action<uint, int>? LayoutUpdated;
    public event Action<DbusMenuItemProperties[], DbusMenuRemovedProperties[]>? ItemsPropertiesUpdated;

    public Task<(uint revision, DbusMenuLayoutNode layout)> GetLayoutAsync(int parentId, int recursionDepth, string[] propertyNames)
        => InvokeOnUiAsync(() =>
        {
            var layout = DbusMenuProtocolModel.CreateLayout(_state, parentId, recursionDepth, propertyNames);
            return (_state.Revision, layout);
        });

    public async Task EventAsync(int id, string eventId, object data, uint timestamp)
    {
        if (string.Equals(eventId, "clicked", StringComparison.Ordinal))
            await InvokeOnUiAsync(() => _state.Activate(id)).ConfigureAwait(false);
    }

    public Task<int[]> EventGroupAsync(DbusMenuEvent[] events)
        => InvokeOnUiAsync(() =>
        {
            var errors = new List<int>();
            foreach (var menuEvent in events)
            {
                if (!_state.Contains(menuEvent.Id))
                {
                    errors.Add(menuEvent.Id);
                    continue;
                }
                if (string.Equals(menuEvent.EventId, "clicked", StringComparison.Ordinal))
                    _state.Activate(menuEvent.Id);
            }
            return errors.ToArray();
        });

    public Task<DbusMenuItemProperties[]> GetGroupPropertiesAsync(int[] ids, string[] propertyNames)
        => InvokeOnUiAsync(() => DbusMenuProtocolModel.GetGroupProperties(_state, ids, propertyNames));

    public Task<object> GetPropertyAsync(int id, string propertyName)
        => InvokeOnUiAsync(() => DbusMenuProtocolModel.GetProperty(_state, id, propertyName));

    public Task<bool> AboutToShowAsync(int id)
        => InvokeOnUiAsync(() => RefreshCore().HasChanges);

    public Task<(int[] updatesNeeded, int[] idErrors)> AboutToShowGroupAsync(int[] ids)
        => InvokeOnUiAsync(() =>
        {
            var errors = ids.Where(id => !_state.Contains(id)).ToArray();
            var refresh = RefreshCore();
            var updates = refresh.HasChanges
                ? ids.Where(id => _state.Contains(id)).ToArray()
                : Array.Empty<int>();
            return (updates, errors);
        });

    internal Task RefreshAsync() => InvokeOnUiAsync(RefreshCore);

    private DbusMenuRefresh RefreshCore()
    {
        var refresh = _state.Refresh();
        if (refresh.LayoutChanged)
            LayoutUpdated?.Invoke(refresh.Revision, 0);
        if (refresh.PropertyUpdates.Length > 0)
        {
            var updated = refresh.PropertyUpdates
                .Where(update => update.UpdatedProperties.Count > 0)
                .Select(update => new DbusMenuItemProperties(update.Id, update.UpdatedProperties))
                .ToArray();
            var removed = refresh.PropertyUpdates
                .Where(update => update.RemovedProperties.Length > 0)
                .Select(update => new DbusMenuRemovedProperties(update.Id, update.RemovedProperties))
                .ToArray();
            ItemsPropertiesUpdated?.Invoke(updated, removed);
        }
        return refresh;
    }

    private Task InvokeOnUiAsync(Action action)
    {
        if (_dispatcher is null || !_dispatcher.IsInvokeRequired)
        {
            action();
            return Task.CompletedTask;
        }
        return _dispatcher.InvokeAsync(action);
    }

    private Task<T> InvokeOnUiAsync<T>(Func<T> action)
    {
        if (_dispatcher is null || !_dispatcher.IsInvokeRequired)
            return Task.FromResult(action());
        return _dispatcher.InvokeAsync(action);
    }
}
