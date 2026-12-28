namespace MicroSugar.Mxui.Data;

public enum DataValidationStatus { NotValidated, Pending, Valid, Invalid, Canceled, Failed }

/// <summary>Optional status contract. No errors is not evidence of completed validation.
/// State and notifications are UI-thread affine; waits do not cancel shared validation.</summary>
public interface IDataValidationPendingHost
{
    bool IsValidationPending { get; }
    event EventHandler? ValidationStateChanged;
}
public interface IAsyncDataValidationHost : IDataValidationHost, IDataValidationPendingHost
{
    DataValidationStatus ValidationStatus { get; }
    long ValidationVersion { get; }
    Task WaitForValidationAsync(CancellationToken cancellationToken = default);
}

internal static class DataValidationTasks
{
    internal static TaskCompletionSource<bool> Signal() => new(TaskCreationOptions.RunContinuationsAsynchronously);
    internal static async Task WaitAsync(Task task, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (task.IsCompleted) { await task.ConfigureAwait(false); return; }
        var canceled = Signal();
        using (token.Register(() => canceled.TrySetCanceled()))
        {
            if (await Task.WhenAny(task, canceled.Task).ConfigureAwait(false) != task)
            {
                // A non-cooperative provider may finish/fault after its caller stops waiting.
                _ = task.ContinueWith(static t => { _ = t.Exception; }, CancellationToken.None,
                    TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
                token.ThrowIfCancellationRequested();
            }
            await task.ConfigureAwait(false);
        }
    }
}

/// <summary>Latest-value-wins business validation. Owns a distinct field-error contribution,
/// not the borrowed field. Call ValidateAsync on each relevant edit (including cross-field edits).
/// A failed/canceled check is never considered a valid result. Dispose before releasing the field.</summary>
public sealed class AsyncDataValidator<T> : IAsyncDataValidationHost, IDisposable
{
    private readonly BindableObject _target;
    private readonly BindableProperty _property;
    private readonly Func<T, CancellationToken, Task<IReadOnlyList<DataValidationError>>> _validate;
    private readonly Action<Action> _dispatch;
    private readonly bool _canDispatch;
    private readonly object _contributor = new();
    private CancellationTokenSource? _run;
    private TaskCompletionSource<bool> _changed = DataValidationTasks.Signal();
    private bool _disposed;
    public AsyncDataValidator(BindableObject target, BindableProperty property,
        Func<T, CancellationToken, Task<IReadOnlyList<DataValidationError>>> validate, Action<Action>? dispatch = null)
    {
        _target = target ?? throw new ArgumentNullException(nameof(target));
        _property = property ?? throw new ArgumentNullException(nameof(property)); property.ValidateOwner(target);
        _validate = validate ?? throw new ArgumentNullException(nameof(validate));
        if (target is DrawControls.IDrawingElement element)
        {
            if (element.IsDisposed) throw new ObjectDisposedException(nameof(target));
            element.Disposed += TargetDisposed;
        }
        var dispatcher = MxuiApplication.SharedApplication?.Dispatcher;
        var context = SynchronizationContext.Current;
        _canDispatch = dispatch is not null || dispatcher is not null || context is not null;
        _dispatch = dispatch ?? (dispatcher is not null ? action =>
            { if (dispatcher.IsInvokeRequired) dispatcher.Invoke(action); else action(); } :
            context is not null ? action => context.Post(static state => ((Action)state!)(), action) : action => action());
    }
    public DataValidationStatus ValidationStatus { get; private set; }
    public long ValidationVersion { get; private set; }
    public bool IsValidating => ValidationStatus == DataValidationStatus.Pending;
    public bool IsValidationPending => IsValidating;
    public Exception? ValidationException { get; private set; }
    public bool HasValidationErrors => ValidationErrors.Count != 0;
    public IReadOnlyList<DataValidationError> ValidationErrors { get; private set; } = Array.Empty<DataValidationError>();
    public string? ValidationMessage => HasValidationErrors ? string.Join("\n", ValidationErrors.Select(e => e.Message).Distinct()) : null;
    public event EventHandler? ValidationErrorsChanged;
    public event EventHandler? ValidationStateChanged;
    private void TargetDisposed(object? sender, EventArgs args) => Dispose();

    public Task ValidateAsync(T value, CancellationToken cancellationToken = default)
    {
        if (_disposed) throw new ObjectDisposedException(nameof(AsyncDataValidator<T>));
        var previous = _run;
        var run = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        _run = run; var version = ++ValidationVersion;
        previous?.Cancel();
        if (_disposed || version != ValidationVersion) { run.Dispose(); return Task.CompletedTask; }
        ValidationException = null;
        Publish(DataValidationStatus.Pending, Array.Empty<DataValidationError>());
        if (_disposed || version != ValidationVersion) { run.Dispose(); return Task.CompletedTask; }
        Task<IReadOnlyList<DataValidationError>> task;
        var unavailableDispatch = false;
        try
        {
            task = _validate(value, run.Token) ?? throw new InvalidOperationException("A validator returned a null task.");
            if (!_canDispatch && !task.IsCompleted)
            {
                unavailableDispatch = true;
                _ = task.ContinueWith(static t => { _ = t.Exception; }, CancellationToken.None,
                    TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
                // Do not cancel this token until the configuration failure is
                // published; cancellation must not hide a failed check as success.
                throw new InvalidOperationException("Async validation requires an application dispatcher, a UI SynchronizationContext or an explicit dispatch callback.");
            }
        }
        catch (Exception error) { task = Task.FromException<IReadOnlyList<DataValidationError>>(error); }
        return CompleteAsync(task, run, version, unavailableDispatch);
    }

    private async Task CompleteAsync(Task<IReadOnlyList<DataValidationError>> task, CancellationTokenSource run, long version, bool cancelProvider)
    {
        IReadOnlyList<DataValidationError> errors = Array.Empty<DataValidationError>();
        Exception? failure = null; var status = DataValidationStatus.Canceled;
        try
        {
            await DataValidationTasks.WaitAsync(task, run.Token).ConfigureAwait(false);
            var result = await task.ConfigureAwait(false);
            errors = Array.AsReadOnly((result ?? throw new InvalidOperationException("A validator returned null errors.")).ToArray());
            if (errors.Any(e => e is null)) throw new InvalidOperationException("Validation errors cannot contain null.");
            status = errors.Count == 0 ? DataValidationStatus.Valid : DataValidationStatus.Invalid;
        }
        catch (OperationCanceledException) when (run.IsCancellationRequested) { }
        catch (Exception error) { failure = error; status = DataValidationStatus.Failed; errors = new[] { new DataValidationError(error.Message) }; }
        try
        {
            // Synchronous providers require no dispatcher. Incomplete providers have
            // already been rejected above unless a UI dispatch path was captured.
            if (_disposed || version != ValidationVersion) return;
            var applied = DataValidationTasks.Signal();
            void Apply()
            {
                try
                {
                    if (!_disposed && version == ValidationVersion)
                    { _run = null; ValidationException = failure; Publish(status, errors); }
                    applied.TrySetResult(true);
                }
                catch (Exception error) { applied.TrySetException(error); }
            }
            if (!_canDispatch) Apply();
            else _dispatch(Apply);
            await applied.Task.ConfigureAwait(false);
        }
        finally { if (cancelProvider) run.Cancel(); run.Dispose(); }
    }

    private void Publish(DataValidationStatus status, IReadOnlyList<DataValidationError> errors)
    {
        var version = ValidationVersion;
        ValidationStatus = status; ValidationErrors = errors;
        var changed = _changed; _changed = DataValidationTasks.Signal(); changed.TrySetResult(true);
        if (status == DataValidationStatus.Pending) _target.SetValidationPending(_contributor, true);
        if (_disposed || version != ValidationVersion) return;
        _target.SetValidationErrors(_property, _contributor, errors);
        if (_disposed || version != ValidationVersion) return;
        if (status != DataValidationStatus.Pending) _target.SetValidationPending(_contributor, false);
        if (_disposed || version != ValidationVersion) return;
        ValidationErrorsChanged?.Invoke(this, EventArgs.Empty);
        ValidationStateChanged?.Invoke(this, EventArgs.Empty);
    }
    public async Task WaitForValidationAsync(CancellationToken cancellationToken = default)
    {
        while (!_disposed && IsValidating)
            await DataValidationTasks.WaitAsync(_changed.Task, cancellationToken).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
    }
    public void Cancel()
    {
        if (_disposed) return;
        var version = ++ValidationVersion; var run = _run; _run = null; run?.Cancel();
        if (_disposed || version != ValidationVersion) return;
        ValidationException = null;
        Publish(DataValidationStatus.Canceled, Array.Empty<DataValidationError>());
    }
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true; ++ValidationVersion; var run = _run; _run = null; run?.Cancel();
        if (_target is DrawControls.IDrawingElement element) element.Disposed -= TargetDisposed;
        ValidationStatus = DataValidationStatus.Canceled; ValidationErrors = Array.Empty<DataValidationError>();
        _target.SetValidationPending(_contributor, false);
        _changed.TrySetResult(true); _target.ClearValidationErrors(_property, _contributor);
        ValidationErrorsChanged?.Invoke(this, EventArgs.Empty); ValidationStateChanged?.Invoke(this, EventArgs.Empty);
        ValidationErrorsChanged = null; ValidationStateChanged = null;
    }
}
