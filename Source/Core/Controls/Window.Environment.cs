namespace MicroSugar.Mxui;

public partial class Window : IWindowEnvironmentHost, IWindowEnvironmentSink
{
    EnvironmentService? _windowEnvironment;
    bool _windowEnvironmentClosed;
    public IWindowEnvironment WindowEnvironment
    {
        get
        {
            _windowEnvironment ??= new EnvironmentService(this);
            _windowEnvironment.EnsureConnected();
            return _windowEnvironment;
        }
    }
    void IWindowEnvironmentSink.OnWindowEnvironmentInvalidated() => _windowEnvironment?.Notify();
    protected override void OnDispose(bool disposing)
    {
        try { if (disposing) _windowEnvironment?.Dispose(); }
        finally { base.OnDispose(disposing); }
    }
    sealed class EnvironmentService : IWindowEnvironment, IDisposable
    {
        readonly Window _window;
        IViewHandler? _handler;
        IDisposable? _observation;
        long _version;
        bool _closed, _disposed, _refreshing, _pending, _draining;
        WindowEnvironmentSnapshot _current;
        public WindowEnvironmentSnapshot Current => _closed || _disposed || _window.IsDisposed ||
            !ReferenceEquals(_handler, _window.Handler) ? WindowEnvironmentSnapshot.Unknown : _current;
        public event EventHandler<WindowEnvironmentChangedEventArgs>? Changed;
        internal EnvironmentService(Window window)
        {
            _window = window;
            _closed = window._windowEnvironmentClosed;
            _disposed = window.IsDisposed;
            if (!_disposed) window.PlatformChanged += PlatformChanged;
        }
        internal void EnsureConnected()
        { if (!_disposed && !_closed && !ReferenceEquals(_handler, _window.Handler)) Notify(); }
        void PlatformChanged(object? sender, EventArgs args) => Notify();
        internal void EndWindow() { _closed = true; try { Stop(); } catch (Exception error) { Report(error); } }
        internal void ResumeWindow() { _closed = false; Notify(); }
        internal void Notify()
        {
            if (_refreshing) { _pending = true; return; }
            try { Refresh(); }
            catch (Exception error) { Report(error); }
        }
        public WindowEnvironmentSnapshot Refresh()
        {
            if (_disposed || _closed || _window.IsDisposed) return WindowEnvironmentSnapshot.Unknown;
            if (_refreshing) return Current;
            _refreshing = true;
            _pending = false;
            try { ReadCurrent(); }
            finally
            {
                _refreshing = false;
                // Replay one invalidation after an in-flight query. Do not let a
                // synchronous/misbehaving provider recurse indefinitely.
                if (_pending && !_draining)
                {
                    _pending = false; _draining = true;
                    try { Notify(); } finally { _draining = false; }
                }
            }
            return Current;
        }
        void ReadCurrent()
        {
            WindowEnvironmentRequest? request = null;
            try
            {
                var handler = _window.Handler;
                if (handler is null) { Stop(); return; }
                var attach = !ReferenceEquals(_handler, handler);
                if (attach) { Stop(); _handler = handler; }
                if (_disposed || _closed || !ReferenceEquals(_window.Handler, handler)) return;
                var version = _version;
                request = new(attach ? () =>
                {
                    if (!_disposed && !_closed && version == _version && ReferenceEquals(_window.Handler, handler)) Notify();
                } : null);
                var snapshot = handler.Invoke(WindowEnvironmentRequest.Command, request)
                    ? request.Result : WindowEnvironmentSnapshot.Unknown;
                if (_disposed || _closed || version != _version || !ReferenceEquals(_window.Handler, handler))
                { ReleaseRequest(request); return; }
                if (attach) { _observation = request.Observation; request.Observation = null; }
                else ReleaseRequest(request);
                Publish(snapshot);
            }
            catch
            {
                try { if (request is not null) ReleaseRequest(request); }
                finally { Stop(); }
                throw;
            }
        }
        static void ReleaseRequest(WindowEnvironmentRequest request)
        {
            var lease = request.Observation; request.Observation = null;
            lease?.Dispose();
        }
        void Stop()
        {
            ++_version; _handler = null;
            var lease = _observation; _observation = null;
            try { lease?.Dispose(); }
            finally { Publish(WindowEnvironmentSnapshot.Unknown); }
        }
        void Publish(WindowEnvironmentSnapshot snapshot)
        {
            if (_current == snapshot) return;
            var previous = _current; _current = snapshot;
            var version = _version;
            if (Changed is not { } handlers) return;
            var args = new WindowEnvironmentChangedEventArgs(previous, snapshot);
            foreach (EventHandler<WindowEnvironmentChangedEventArgs> handler in handlers.GetInvocationList())
            {
                if (_version != version) break;
                try { handler(this, args); } catch (Exception error) { Report(error); }
            }
        }
        static void Report(Exception error) { try { System.Diagnostics.Trace.TraceError(error.ToString()); } catch { } }
        public void Dispose()
        {
            if (_disposed) return; _disposed = true;
            _window.PlatformChanged -= PlatformChanged;
            try { Stop(); } finally { Changed = null; }
        }
    }
}
