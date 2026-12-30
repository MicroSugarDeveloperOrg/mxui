using System.Collections.Concurrent;
using System.Diagnostics;

namespace MicroSugar.Mxui.Headless;

public sealed class HeadlessSession : IAsyncDisposable
{
    private sealed class Loop : SynchronizationContext
    {
        private readonly BlockingCollection<Action> _jobs = new();
        public override void Post(SendOrPostCallback d, object? state) => _jobs.Add(() => d(state));
        internal void Run()
        {
            foreach (var job in _jobs.GetConsumingEnumerable()) job();
        }
        internal void Drain()
        {
            while (_jobs.TryTake(out var job)) job();
        }
        internal void Stop() => _jobs.CompleteAdding();
    }

    private static readonly SemaphoreSlim Gate = new(1, 1);
    // A session that did not stop still owns the application of the process. Later sessions report it instead of waiting.
    private static HeadlessSession? _stuck;
    internal static TimeSpan StopTimeout { get; set; } = TimeSpan.FromSeconds(30);
    private Exception? _firstError;
    private static readonly TimeSpan Step = TimeSpan.FromTicks((TimeSpan.TicksPerSecond + 30) / 60);
    private readonly Loop _loop = new();
    private readonly TaskCompletionSource<bool> _ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource<bool> _ended = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly Thread _thread;
    private TimeSpan _time;
    private int _closing;
    private Task<bool>? _running;
    private MxuiApplication _application = null!;
    private HeadlessPlatform Platform => (HeadlessPlatform)_application.LifeCycle;
    public IMxuiApplication Application => _application;
    public IReadOnlyList<IWindow> Windows => Application.Windows.All;
    public HeadlessDialogs Dialogs => Platform.Dialogs;

    public static HeadlessSession Start<TApp>(Action<ApplicationBuilder>? configure = null) where TApp : MxuiApplication, new()
        => Start(() =>
        {
            var builder = ApplicationBuilder.UseMxuiApp<TApp>();
            configure?.Invoke(builder);
            return builder;
        });

    public static HeadlessSession Start(Func<ApplicationBuilder> create)
        => new(create ?? throw new ArgumentNullException(nameof(create)));

    private HeadlessSession(Func<ApplicationBuilder> create)
    {
        if (SynchronizationContext.Current is Loop) throw new InvalidOperationException("Cannot nest headless sessions.");
        _thread = new Thread(() => Run(create)) { IsBackground = true, Name = "Mxui.Headless" };
        _thread.Start();
        _ready.Task.GetAwaiter().GetResult();
    }

    private void Run(Func<ApplicationBuilder> create)
    {
        while (!Gate.Wait(100))
            if (Volatile.Read(ref _stuck) != null)
            {
                _ready.TrySetException(new InvalidOperationException("An earlier headless session of this process did not stop. See the TimeoutException of its DisposeAsync."));
                _ended.TrySetResult(true);
                return;
            }
        var previous = MxuiApplication.SharedApplication;
        Exception? failure = null;
        try
        {
            SynchronizationContext.SetSynchronizationContext(_loop);
            _loop.Post(async _ =>
            {
                try
                {
                    _application = (MxuiApplication)create().UseHeadless().Build();
                    _application.TimestampProvider = () => Stopwatch.Frequency + (long)(_time.TotalSeconds * Stopwatch.Frequency);
                    Platform.Ready = () => _ready.TrySetResult(true);
                    _running = _application.RunAsync();
                    if (!_ready.Task.IsCompleted)
                    {
                        await Task.WhenAny(_ready.Task, _running);
                        if (!_ready.Task.IsCompleted)
                        {
                            await _running;
                            throw new InvalidOperationException("Application startup declined.");
                        }
                    }
                }
                catch (Exception error) { failure = error; _loop.Stop(); }
            }, null);
            _loop.Run();
        }
        catch (Exception error) { failure = error; }
        finally
        {
            if (_application != null) _application.TimestampProvider = null;
            MxuiApplication.SharedApplication = previous;
            Interlocked.CompareExchange(ref _stuck, null, this);
            Gate.Release();
            if (failure != null)
            {
                if (!_ready.TrySetException(failure)) _ended.TrySetException(failure);
            }
            _ended.TrySetResult(true);
        }
    }

    public Task Dispatch(Func<Task> action, CancellationToken cancellationToken = default)
        => Dispatch(async () => { await action(); return true; }, cancellationToken);

    public async Task<T> Dispatch<T>(Func<Task<T>> action, CancellationToken cancellationToken = default)
    {
        if (_ended.Task.IsCompleted || Volatile.Read(ref _closing) != 0) throw new ObjectDisposedException(nameof(HeadlessSession));
        if (action == null) throw new ArgumentNullException(nameof(action));
        var result = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        _loop.Post(async _ =>
        {
            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                result.TrySetResult(await action());
            }
            catch (OperationCanceledException) { result.TrySetCanceled(); }
            catch (Exception error)
            {
                _firstError ??= error;
                result.TrySetException(error);
            }
        }, null);
        if (await Task.WhenAny(result.Task, _ended.Task).ConfigureAwait(false) == _ended.Task && !result.Task.IsCompleted)
        {
            await _ended.Task.ConfigureAwait(false);
            throw new ObjectDisposedException(nameof(HeadlessSession));
        }
        return await result.Task.ConfigureAwait(false);
    }

    public void RunJobs()
    {
        if (Thread.CurrentThread != _thread) throw new InvalidOperationException("Use Dispatch on the UI thread.");
        _loop.Drain();
    }

    public void RunFrame() => Advance(Step);
    public void Advance(TimeSpan duration)
    {
        if (duration < TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(duration));
        var end = _time + duration;
        RunJobs();
        while (_time < end)
        {
            var delta = end - _time < Step ? end - _time : Step;
            _time += delta;
            foreach (var window in Windows)
                (window.Handler as HeadlessPlatform.Handler)?.Host?.Advance(delta);
            RunJobs();
        }
    }

    public ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _closing, 1) == 0 && !_ended.Task.IsCompleted)
            _loop.Post(async _ =>
            {
                try
                {
                    var windows = Windows.ToArray();
                    Application.Windows.CloseAll(force: true);
                    foreach (var window in windows)
                        (window.Handler as HeadlessPlatform.Handler)?.DisconnectHandler();
                    Platform.RequestShutdown();
                    if (_running != null) await _running;
                }
                catch (Exception error) { _ended.TrySetException(error); }
                finally { _loop.Stop(); }
            }, null);
        return new ValueTask(WaitForEnd());
    }

    private async Task WaitForEnd()
    {
        if (!Debugger.IsAttached && await Task.WhenAny(_ended.Task, Task.Delay(StopTimeout)).ConfigureAwait(false) != _ended.Task)
        {
            Volatile.Write(ref _stuck, this);
            if (_ended.Task.IsCompleted) Interlocked.CompareExchange(ref _stuck, null, this);
            else
                throw new TimeoutException($"The application did not stop within {StopTimeout.TotalSeconds:0} seconds. " +
                    "OnStopping and OnStopped run after the message loop has ended: they must not wait for the dispatcher, nor for work that does." +
                    (_firstError == null ? "" : " The inner exception is the first error of the session."), _firstError);
        }
        await _ended.Task.ConfigureAwait(false);
    }
}
