namespace MicroSugar.Mxui.Contexts;

internal class MxuiDispatcherService : IMxuiDispatcher
{
    public MxuiDispatcherService()
    {
        _innerDispatcher = new SynchronizationContextDispatcher();
    }

    readonly SynchronizationContextDispatcher _innerDispatcher;
    IMxuiDispatcher? _dispatcher;

    IMxuiDispatcher Dispatcher
    {
        get
        {
            if (_dispatcher is null)
                return _innerDispatcher;
            else
                return _dispatcher;
        }
    }


    internal void Attach(IMxuiDispatcher? dispatcher)
    {
        lock (this)
            _dispatcher = dispatcher;
    }

    internal IMxuiDispatcher NativeDispatcher => Dispatcher;
    internal IMxuiDispatcher? ConfiguredDispatcher => _dispatcher;

    public bool IsInvokeRequired => Dispatcher.IsInvokeRequired;

    public void Invoke(Action action) => Dispatcher.Invoke(action);

    public Task InvokeAsync(Action action, CancellationToken cancellationToken = default) => Dispatcher.InvokeAsync(action, cancellationToken);

    public Task<T> InvokeAsync<T>(Func<T> action, CancellationToken cancellationToken = default) => Dispatcher.InvokeAsync(action, cancellationToken);

    public Task<T> InvokeAsync<T>(Func<Task<T>> action, CancellationToken cancellationToken = default) => Dispatcher.InvokeAsync(action, cancellationToken);
}
