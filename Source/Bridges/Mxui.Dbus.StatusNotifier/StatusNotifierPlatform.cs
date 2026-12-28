namespace MicroSugar.Mxui.StatusNotifier;

/// <summary>供平台 ViewHandler 持有的原生对象，负责释放会话总线连接。</summary>
public sealed class StatusNotifierPlatform : IDisposable
{
    private readonly CancellationTokenSource _disposeCancellation = new();
    private CancellationTokenSource? _connectionCancellation;
    private bool _disposed;
    public StatusNotifierHost? Host { get; private set; }

    public void Connect(ITrayIcon tray)
    {
        if (_disposed) throw new ObjectDisposedException(nameof(StatusNotifierPlatform));
        _connectionCancellation?.Cancel();
        _connectionCancellation?.Dispose();
        Host?.Dispose();
        Host = new StatusNotifierHost(tray, MxuiApplication.SharedApplication?.Dispatcher);
        _connectionCancellation = CancellationTokenSource.CreateLinkedTokenSource(_disposeCancellation.Token);
        _ = KeepConnectedAsync(Host, _connectionCancellation.Token);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _connectionCancellation?.Cancel();
        _connectionCancellation?.Dispose();
        _connectionCancellation = null;
        _disposeCancellation.Cancel();
        Host?.Dispose();
        Host = null;
        _disposeCancellation.Dispose();
    }

    private static async Task KeepConnectedAsync(StatusNotifierHost host, CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            if (await host.StartAsync().ConfigureAwait(false))
                await host.EnsureWatcherRegistrationAsync().ConfigureAwait(false);

            try { await Task.Delay(TimeSpan.FromSeconds(5), cancellationToken).ConfigureAwait(false); }
            catch (OperationCanceledException) { return; }
        }
    }
}
