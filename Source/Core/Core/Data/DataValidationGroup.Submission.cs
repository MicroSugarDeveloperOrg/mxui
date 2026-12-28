namespace MicroSugar.Mxui.Data;

public enum DataFormSubmitResult { Submitted, ValidationRejected, Canceled, Changed, Busy }

public sealed partial class DataValidationGroup
{
    // A signal is needed only while someone is actually waiting for pending state.
    private TaskCompletionSource<bool>? _stateChanged;
    private readonly CancellationTokenSource _lifetime = new();
    private CancellationTokenSource? _activeSubmit;
    private CancellationTokenSource? _submissionOperation;
    private readonly Action<Action>? _dispatch;
    private readonly int _uiThread = Thread.CurrentThread.ManagedThreadId;
    public DataValidationGroup() : this(null) { }
    public DataValidationGroup(Action<Action>? dispatch)
    {
        var dispatcher = MxuiApplication.SharedApplication?.Dispatcher;
        var context = SynchronizationContext.Current;
        _dispatch = dispatch ?? (dispatcher is not null ? action =>
            { if (dispatcher.IsInvokeRequired) dispatcher.Invoke(action); else action(); } :
            context is not null ? action => context.Post(static state => ((Action)state!)(), action) : null);
    }
    public long ValidationVersion { get; private set; }
    public DataValidationStatus ValidationStatus
    {
        get
        {
            if (_disposed) return DataValidationStatus.Canceled;
            foreach (var host in _hosts)
                if (host.Host is IDataValidationPendingHost pending && pending.IsValidationPending) return DataValidationStatus.Pending;
            var pendingStatus = false; var failed = false; var canceled = false; var unvalidated = false;
            // Keep the original two-phase, live getter evaluation order. Read all
            // async statuses before applying precedence; never cache business state.
            foreach (var host in _hosts)
                if (host.Host is IAsyncDataValidationHost asynchronous)
                    switch (asynchronous.ValidationStatus)
                    {
                        case DataValidationStatus.Pending: pendingStatus = true; break;
                        case DataValidationStatus.Failed: failed = true; break;
                        case DataValidationStatus.Canceled: canceled = true; break;
                        case DataValidationStatus.NotValidated: unvalidated = true; break;
                    }
            if (pendingStatus) return DataValidationStatus.Pending;
            if (failed) return DataValidationStatus.Failed;
            if (canceled) return DataValidationStatus.Canceled;
            if (unvalidated) return DataValidationStatus.NotValidated;
            return HasValidationErrors ? DataValidationStatus.Invalid : DataValidationStatus.Valid;
        }
    }
    public bool IsValidating => ValidationStatus == DataValidationStatus.Pending;
    public bool IsValidationPending => IsValidating;
    public bool IsSubmitting { get; private set; }
    public bool CanSubmit => !_disposed && !IsSubmitting && ValidationStatus == DataValidationStatus.Valid;
    public Exception? SubmissionException { get; private set; }
    public event EventHandler? ValidationStateChanged;
    /// <summary>Cancel a waiting/running submit, without canceling shared field validation.</summary>
    public void CancelSubmission() => _submissionOperation?.Cancel();

    private Task OnUi(Action action)
    {
        if (Thread.CurrentThread.ManagedThreadId == _uiThread) { action(); return Task.CompletedTask; }
        if (_dispatch is null) throw new InvalidOperationException("Async form submission requires a UI dispatcher or SynchronizationContext.");
        var completion = DataValidationTasks.Signal();
        _dispatch(() => { try { action(); completion.TrySetResult(true); } catch (Exception error) { completion.TrySetException(error); } });
        return completion.Task;
    }
    public async Task WaitForValidationAsync(CancellationToken cancellationToken = default)
    {
        while (true)
        {
            Task? pending = null;
            await OnUi(() => { if (IsValidating) pending = (_stateChanged ??= DataValidationTasks.Signal()).Task; }).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            if (pending is null) return;
            if (_dispatch is null) throw new InvalidOperationException("Waiting for async form validation requires a UI dispatcher or SynchronizationContext.");
            await DataValidationTasks.WaitAsync(pending, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>Waits for the latest pending checks, then checks ALL error contributors.
    /// Rejects duplicate submissions. An edit during the callback cancels its token and
    /// returns Changed; the business callback must honor cancellation or use its own
    /// transactional/idempotent server protocol. This cannot undo remote side effects.</summary>
    public async Task<DataFormSubmitResult> SubmitAsync(Func<CancellationToken, Task> submit,
        CancellationToken cancellationToken = default)
    {
        if (_disposed) throw new ObjectDisposedException(nameof(DataValidationGroup));
        if (submit is null) throw new ArgumentNullException(nameof(submit));
        cancellationToken.ThrowIfCancellationRequested();
        if (IsSubmitting) return DataFormSubmitResult.Busy;
        IsSubmitting = true; SubmissionException = null;
        using var operation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _lifetime.Token);
        _submissionOperation = operation;
        var result = DataFormSubmitResult.ValidationRejected;
        var started = false; long version = 0;
        try
        {
            ValidationStateChanged?.Invoke(this, EventArgs.Empty);
            while (true)
            {
                await WaitForValidationAsync(operation.Token).ConfigureAwait(false);
                var retry = false; Task? work = null;
                await OnUi(() =>
                {
                    operation.Token.ThrowIfCancellationRequested();
                    if (IsValidating) { retry = true; return; }
                    if (ValidationStatus != DataValidationStatus.Valid) return;
                    version = ValidationVersion; started = true; _activeSubmit = operation;
                    work = submit(operation.Token) ?? throw new InvalidOperationException("A submit callback returned null.");
                    if (_dispatch is null && !work.IsCompleted)
                    {
                        operation.Cancel();
                        _ = work.ContinueWith(static task => { _ = task.Exception; }, CancellationToken.None,
                            TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
                        throw new InvalidOperationException("Async form submission requires a UI dispatcher or SynchronizationContext.");
                    }
                }).ConfigureAwait(false);
                if (retry) continue;
                if (work is not null)
                {
                    // Do not release the duplicate-submit gate until the business
                    // callback really exits, even if it ignores cancellation.
                    await work.ConfigureAwait(false);
                    await OnUi(() => result = _disposed || cancellationToken.IsCancellationRequested ? DataFormSubmitResult.Canceled :
                        version != ValidationVersion ? DataFormSubmitResult.Changed :
                        operation.IsCancellationRequested ? DataFormSubmitResult.Canceled : DataFormSubmitResult.Submitted).ConfigureAwait(false);
                }
                return result;
            }
        }
        catch (OperationCanceledException) when (operation.IsCancellationRequested)
        {
            await OnUi(() => result = !_disposed && !cancellationToken.IsCancellationRequested && started && version != ValidationVersion
                ? DataFormSubmitResult.Changed : DataFormSubmitResult.Canceled).ConfigureAwait(false);
            return result;
        }
        catch (Exception error)
        { await OnUi(() => SubmissionException = error).ConfigureAwait(false); throw; }
        finally
        {
            await OnUi(() =>
            {
                _activeSubmit = null; _submissionOperation = null; IsSubmitting = false;
                if (!_disposed) ValidationStateChanged?.Invoke(this, EventArgs.Empty);
            }).ConfigureAwait(false);
        }
    }
}
