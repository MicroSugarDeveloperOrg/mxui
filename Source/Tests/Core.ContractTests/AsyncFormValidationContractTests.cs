using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class AsyncFormValidationContractTests
{
    private sealed class PendingModel : System.ComponentModel.INotifyDataErrorInfo, IDataValidationPendingHost
    {
        private EventHandler? _state;
        public int StateSubscribers;
        public bool IsValidationPending { get; private set; }
        public bool HasErrors => false;
        public System.Collections.IEnumerable GetErrors(string? propertyName) => Array.Empty<string>();
        public event EventHandler<System.ComponentModel.DataErrorsChangedEventArgs>? ErrorsChanged { add { } remove { } }
        public event EventHandler? ValidationStateChanged
        { add { _state += value; StateSubscribers++; } remove { _state -= value; StateSubscribers--; } }
        public void SetPending(bool pending) { IsValidationPending = pending; _state?.Invoke(this, EventArgs.Empty); }
    }
    private static TaskCompletionSource<IReadOnlyList<DataValidationError>> Check() => new(TaskCreationOptions.RunContinuationsAsynchronously);
    private static readonly IReadOnlyList<DataValidationError> Valid = Array.Empty<DataValidationError>();
    private static AsyncDataValidator<string> Validator(DrawingTextBox field, Func<string, CancellationToken, Task<IReadOnlyList<DataValidationError>>> check) =>
        new(field, DrawingTextBox.TextProperty, check, static action => action());

    [TestMethod]
    public async Task LatestResultWinsEvenWhenTheCanceledProviderIgnoresCancellation()
    {
        using var field = new DrawingTextBox(); var a = Check(); var b = Check(); CancellationToken old = default;
        using var validator = Validator(field, (text, token) => { if (text == "a") { old = token; return a.Task; } return b.Task; });
        var first = validator.ValidateAsync("a"); var second = validator.ValidateAsync("b");
        Assert.IsTrue(old.IsCancellationRequested); Assert.IsTrue(field.IsValidationPending);
        b.SetResult(Valid); await second; Assert.AreEqual(DataValidationStatus.Valid, validator.ValidationStatus);
        a.SetResult(new[] { new DataValidationError("stale") }); await first;
        Assert.IsFalse(field.HasValidationErrors); Assert.IsFalse(field.IsValidationPending);
    }
    [TestMethod]
    public async Task PendingChecksAreAwaitedAndDuplicateSubmitsAreRejected()
    {
        using var field = new DrawingTextBox(); using var form = new DataValidationGroup(static action => action());
        var completion = Check(); using var validator = Validator(field, (_, _) => completion.Task);
        form.Add(field); form.Add(validator); var validation = validator.ValidateAsync("name");
        var calls = 0; var business = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var entered = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var submit = form.SubmitAsync(_ => { calls++; entered.TrySetResult(true); return business.Task; });
        Assert.IsFalse(submit.IsCompleted); Assert.IsFalse(form.CanSubmit); Assert.AreEqual(0, calls);
        Assert.AreEqual(DataFormSubmitResult.Busy, await form.SubmitAsync(_ => Task.CompletedTask));
        completion.SetResult(Valid); await validation; await entered.Task;
        Assert.AreEqual(1, calls); business.SetResult(true);
        Assert.AreEqual(DataFormSubmitResult.Submitted, await submit); Assert.IsFalse(form.IsSubmitting); Assert.IsTrue(form.CanSubmit);
    }
    [TestMethod]
    public async Task ValidationFailuresAndOtherErrorContributorsBlockSubmission()
    {
        using var field = new DrawingTextBox(); using var form = new DataValidationGroup(static action => action());
        using var validator = Validator(field, (_, _) => Task.FromResult<IReadOnlyList<DataValidationError>>(new[] { new DataValidationError("invalid") }));
        form.Add(field); form.Add(validator); var calls = 0;
        Assert.AreEqual(DataFormSubmitResult.ValidationRejected, await form.SubmitAsync(_ => { calls++; return Task.CompletedTask; }));
        await validator.ValidateAsync("name");
        Assert.AreEqual(1, form.ValidationErrors.Count, "Mirrored field/validator errors must not duplicate summaries.");
        Assert.AreEqual(DataFormSubmitResult.ValidationRejected, await form.SubmitAsync(_ => { calls++; return Task.CompletedTask; }));
        var contributor = new object(); field.SetValidationErrors(DrawingTextBox.TextProperty, contributor, new[] { new DataValidationError("conversion") });
        validator.Cancel(); Assert.AreEqual(1, field.ValidationErrors.Count); Assert.AreEqual("conversion", field.ValidationMessage);
        Assert.AreEqual(0, calls);
    }
    [TestMethod]
    public async Task FailedCanceledAndUnvalidatedChecksNeverCountAsValid()
    {
        using var field = new DrawingTextBox(); using var form = new DataValidationGroup(static action => action());
        using var validator = Validator(field, (_, _) => Task.FromException<IReadOnlyList<DataValidationError>>(new IOException("offline")));
        form.Add(validator); Assert.IsFalse(form.CanSubmit);
        await validator.ValidateAsync("name"); Assert.AreEqual(DataValidationStatus.Failed, validator.ValidationStatus);
        Assert.AreEqual("offline", field.ValidationMessage); Assert.IsFalse(form.CanSubmit);
        validator.Cancel(); Assert.IsFalse(field.HasValidationErrors); Assert.IsFalse(form.CanSubmit);
        Assert.AreEqual(DataFormSubmitResult.ValidationRejected, await form.SubmitAsync(_ => Task.CompletedTask));
    }
    [TestMethod]
    public async Task WaiterCancellationDoesNotCancelTheSharedValidator()
    {
        using var field = new DrawingTextBox(); var completion = Check(); CancellationToken provider = default;
        using var validator = Validator(field, (_, token) => { provider = token; return completion.Task; });
        var validation = validator.ValidateAsync("value"); using var cancel = new CancellationTokenSource();
        var wait = validator.WaitForValidationAsync(cancel.Token); cancel.Cancel();
        try { await wait; Assert.Fail("Expected canceled wait."); } catch (OperationCanceledException) { }
        Assert.IsFalse(provider.IsCancellationRequested); Assert.IsTrue(validator.IsValidating);
        completion.SetResult(Valid); await validation;
    }
    [TestMethod]
    public async Task CallerCancellationAndDisposalReleaseWaitingSubmissions()
    {
        using var field = new DrawingTextBox(); var completion = Check();
        using var validator = Validator(field, (_, _) => completion.Task);
        using var form = new DataValidationGroup(static action => action()); form.Add(validator);
        var validation = validator.ValidateAsync("pending"); using var cancel = new CancellationTokenSource();
        var submit = form.SubmitAsync(_ => Task.CompletedTask, cancel.Token); cancel.Cancel();
        Assert.AreEqual(DataFormSubmitResult.Canceled, await submit); Assert.IsTrue(validator.IsValidating);
        submit = form.SubmitAsync(_ => Task.CompletedTask); form.Dispose();
        Assert.AreEqual(DataFormSubmitResult.Canceled, await submit);
        validator.Dispose(); await validation; Assert.IsFalse(field.IsValidationPending);
        completion.SetResult(new[] { new DataValidationError("late") }); Assert.IsFalse(field.HasValidationErrors);
    }
    [TestMethod]
    public async Task EditsDuringBusinessSubmissionCancelItAndKeepTheDuplicateGateUntilItExits()
    {
        using var field = new DrawingTextBox(); using var form = new DataValidationGroup(static action => action());
        using var validator = Validator(field, (_, _) => Task.FromResult(Valid)); form.Add(field); form.Add(validator);
        await validator.ValidateAsync("a"); var business = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        CancellationToken token = default;
        var submit = form.SubmitAsync(current => { token = current; return business.Task; });
        await validator.ValidateAsync("b"); Assert.IsTrue(token.IsCancellationRequested);
        Assert.AreEqual(DataFormSubmitResult.Busy, await form.SubmitAsync(_ => Task.CompletedTask));
        business.SetResult(true); Assert.AreEqual(DataFormSubmitResult.Changed, await submit);
        Assert.IsFalse(form.IsSubmitting);
    }
    [TestMethod]
    public async Task ProviderCompletionIsMarshaledAndQueuedOldResultsCannotRestoreDisposedErrors()
    {
        using var field = new DrawingTextBox(); var completion = Check();
        var queue = new System.Collections.Concurrent.ConcurrentQueue<Action>();
        var posted = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var validator = new AsyncDataValidator<string>(field, DrawingTextBox.TextProperty, (_, _) => completion.Task,
            action => { queue.Enqueue(action); posted.TrySetResult(true); });
        var validation = validator.ValidateAsync("name"); completion.SetResult(new[] { new DataValidationError("late") });
        await posted.Task; Assert.IsTrue(field.IsValidationPending); Assert.IsFalse(field.HasValidationErrors);
        validator.Dispose(); while (queue.TryDequeue(out var action)) action(); await validation;
        Assert.IsFalse(field.HasValidationErrors); Assert.IsFalse(field.IsValidationPending);
    }
    [TestMethod]
    public async Task MultiplePendingContributorsDoNotClearEachOther()
    {
        using var field = new DrawingTextBox(); var a = Check(); var b = Check();
        using var first = Validator(field, (_, _) => a.Task); using var second = Validator(field, (_, _) => b.Task);
        var t1 = first.ValidateAsync("a"); var t2 = second.ValidateAsync("b"); first.Cancel(); await t1;
        Assert.IsTrue(field.IsValidationPending); b.SetResult(Valid); await t2; Assert.IsFalse(field.IsValidationPending);
        a.SetResult(Valid);
    }
    [TestMethod]
    public async Task SubmitExceptionsRemainObservableAndResetTheGate()
    {
        using var form = new DataValidationGroup(static action => action());
        try { await form.SubmitAsync(_ => throw new IOException("server")); Assert.Fail("Expected submit failure."); }
        catch (IOException error) { Assert.AreEqual("server", error.Message); }
        Assert.IsNotNull(form.SubmissionException); Assert.IsFalse(form.IsSubmitting);
        Assert.AreEqual(DataFormSubmitResult.Submitted, await form.SubmitAsync(_ => Task.CompletedTask));
        Assert.IsNull(form.SubmissionException);
    }
    [TestMethod]
    public async Task ValidToValidFieldEditsInvalidateSubmissionButLayoutChangesDoNot()
    {
        using var field = new DrawingTextBox { Text = "before" }; using var form = new DataValidationGroup(static action => action());
        form.Add(field, DrawingTextBox.TextProperty); form.Add(field, DrawingTextBox.TextProperty);
        var business = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously); CancellationToken token = default;
        var submit = form.SubmitAsync(current => { token = current; return business.Task; });
        field.Width = 200; Assert.IsFalse(token.IsCancellationRequested);
        field.Text = "after"; Assert.IsTrue(token.IsCancellationRequested);
        business.SetResult(true); Assert.AreEqual(DataFormSubmitResult.Changed, await submit);
        form.Remove(field); var version = form.ValidationVersion; field.Text = "removed";
        Assert.AreEqual(version, form.ValidationVersion);
    }
    [TestMethod]
    public async Task RemovedPendingValidatorDoesNotKeepSubmissionWaiting()
    {
        using var field = new DrawingTextBox(); using var form = new DataValidationGroup(static action => action());
        var completion = Check(); using var validator = Validator(field, (_, _) => completion.Task);
        form.Add(validator); var validation = validator.ValidateAsync("pending");
        var submit = form.SubmitAsync(_ => Task.CompletedTask); Assert.IsFalse(submit.IsCompleted);
        form.Remove(validator); Assert.AreEqual(DataFormSubmitResult.Submitted, await submit);
        validator.Cancel(); await validation; completion.SetResult(Valid);
    }
    [TestMethod]
    public async Task ExplicitCancelSubmissionOnlyCancelsTheWaitingSubmit()
    {
        using var field = new DrawingTextBox(); using var form = new DataValidationGroup(static action => action());
        var completion = Check(); using var validator = Validator(field, (_, _) => completion.Task);
        form.Add(validator); var validation = validator.ValidateAsync("pending");
        var submit = form.SubmitAsync(_ => Task.CompletedTask); form.CancelSubmission();
        Assert.AreEqual(DataFormSubmitResult.Canceled, await submit); Assert.IsTrue(validator.IsValidating);
        completion.SetResult(Valid); await validation;
    }
    [TestMethod]
    public void NewValidationWhileWaitingSubmitsOnlyTheLatestCompletedValue()
    {
        // Providers finish on pool threads, but the public validation contract
        // requires one serialized UI thread. An inline dispatch lets the form
        // resume between a validator's error and state notifications instead.
        using var ui = new System.Collections.Concurrent.BlockingCollection<Action>();
        void CompleteOnUi(Task task)
        {
            // A completion marker also wakes Take when a task completes without
            // another UI callback. No sleeps or timing-based retries are needed.
            var marker = task.ContinueWith(_ => ui.Add(static () => { }), CancellationToken.None,
                TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
            while (!task.IsCompleted) ui.Take()();
            marker.GetAwaiter().GetResult(); task.GetAwaiter().GetResult();
        }
        using var field = new DrawingTextBox(); using var form = new DataValidationGroup(ui.Add);
        var first = Check(); var latest = Check(); var value = "a";
        using var validator = new AsyncDataValidator<string>(field, DrawingTextBox.TextProperty,
            (text, _) => text == "a" ? first.Task : latest.Task, ui.Add);
        form.Add(validator); var a = validator.ValidateAsync(value); var submitted = "";
        var completedNotification = false; var calls = 0; var uiThread = Environment.CurrentManagedThreadId;
        validator.ValidationStateChanged += (_, _) => completedNotification = validator.ValidationStatus == DataValidationStatus.Valid;
        var submit = form.SubmitAsync(_ =>
        {
            Assert.AreEqual(uiThread, Environment.CurrentManagedThreadId);
            Assert.IsTrue(completedNotification, "Submission must observe the completed validation publication.");
            calls++; submitted = value; return Task.CompletedTask;
        });
        value = "b"; var b = validator.ValidateAsync(value); first.SetResult(new[] { new DataValidationError("stale") }); CompleteOnUi(a);
        Assert.IsFalse(submit.IsCompleted); Assert.AreEqual(0, calls);
        latest.SetResult(Valid); CompleteOnUi(b); CompleteOnUi(submit);
        Assert.AreEqual(DataFormSubmitResult.Submitted, submit.GetAwaiter().GetResult()); Assert.AreEqual("b", submitted);
        Assert.AreEqual(1, calls);
    }
    [TestMethod]
    public async Task FieldHintsNeverObserveNoErrorsAndNotPendingBeforeInvalidCompletion()
    {
        using var field = new DrawingTextBox(); var completion = Check();
        using var validator = Validator(field, (_, _) => completion.Task); var validation = validator.ValidateAsync("pending");
        var unsafeState = false;
        field.ValidationStateChanged += (_, _) => unsafeState |= !field.IsValidationPending && !field.HasValidationErrors;
        completion.SetResult(new[] { new DataValidationError("bad") }); await validation;
        Assert.IsFalse(unsafeState); Assert.IsFalse(field.IsValidationPending); Assert.IsTrue(field.HasValidationErrors);
    }
    [TestMethod]
    public async Task ReleasingTheBorrowedDrawingFieldCancelsItsValidatorWithoutOwningTheField()
    {
        var field = new DrawingTextBox(); var completion = Check(); CancellationToken provider = default;
        using var validator = Validator(field, (_, token) => { provider = token; return completion.Task; });
        var validation = validator.ValidateAsync("pending"); field.Dispose(); await validation;
        Assert.IsTrue(provider.IsCancellationRequested); Assert.AreEqual(DataValidationStatus.Canceled, validator.ValidationStatus);
        completion.SetResult(new[] { new DataValidationError("late") }); Assert.IsFalse(field.HasValidationErrors);
    }
    [TestMethod]
    public async Task PendingStateReentrancyCannotPublishTheSupersededCheck()
    {
        using var field = new DrawingTextBox(); var calls = new List<string>();
        using var validator = Validator(field, (text, _) => { calls.Add(text); return Task.FromResult(Valid); });
        var once = false;
        field.ValidationStateChanged += (_, _) => { if (!once && field.IsValidationPending) { once = true; _ = validator.ValidateAsync("latest"); } };
        await validator.ValidateAsync("old");
        CollectionAssert.AreEqual(new[] { "latest" }, calls.ToArray()); Assert.AreEqual(DataValidationStatus.Valid, validator.ValidationStatus);
        Assert.IsFalse(field.IsValidationPending);
    }
    [TestMethod]
    public async Task MissingUiDispatchIsReportedAndDoesNotLeaveSubmissionGateLocked()
    {
        var context = SynchronizationContext.Current; var application = MxuiApplication.SharedApplication;
        SynchronizationContext.SetSynchronizationContext(null); MxuiApplication.SharedApplication = null!;
        try
        {
            using var form = new DataValidationGroup();
            var work = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            try { await form.SubmitAsync(_ => work.Task); Assert.Fail("Missing UI dispatch must be diagnosed."); }
            catch (InvalidOperationException) { }
            Assert.IsFalse(form.IsSubmitting); Assert.IsNotNull(form.SubmissionException);
            work.SetResult(true);
        }
        finally { MxuiApplication.SharedApplication = application!; SynchronizationContext.SetSynchronizationContext(context); }
    }
    [TestMethod]
    public void ModelPendingSubscriptionsRetargetAndDisposeWithoutClearingOtherContributors()
    {
        using var field = new DrawingTextBox(); var old = new PendingModel(); var current = new PendingModel();
        var queue = new Queue<Action>(); var independent = new object();
        using var observer = new DataValidationObserver(field, DrawingTextBox.TextProperty, action => queue.Enqueue(action));
        observer.Observe(old, "Value"); old.SetPending(true);
        Assert.IsFalse(field.IsValidationPending, "Model notifications must use the supplied UI dispatch path.");
        observer.Observe(current, "Value"); queue.Dequeue()(); Assert.IsFalse(field.IsValidationPending);
        Assert.AreEqual(0, old.StateSubscribers); current.SetPending(true); queue.Dequeue()(); Assert.IsTrue(field.IsValidationPending);
        field.SetValidationPending(independent, true); observer.Dispose();
        Assert.AreEqual(0, current.StateSubscribers); Assert.IsTrue(field.IsValidationPending);
        field.SetValidationPending(independent, false); Assert.IsFalse(field.IsValidationPending);
    }
    [TestMethod]
    public async Task DisposingDuringBusinessSubmissionReportsCancellationNotSuccess()
    {
        using var form = new DataValidationGroup(static action => action());
        var business = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        CancellationToken token = default;
        var submit = form.SubmitAsync(current => { token = current; return business.Task; });
        form.Dispose(); Assert.IsTrue(token.IsCancellationRequested); business.SetResult(true);
        Assert.AreEqual(DataFormSubmitResult.Canceled, await submit); Assert.IsFalse(form.IsSubmitting);
    }
    [TestMethod]
    public async Task ProviderCancellationReentrancyCannotOverwriteANewerCheckWithPending()
    {
        using var field = new DrawingTextBox(); var pending = Check(); var calls = new List<string>();
        AsyncDataValidator<string>? current = null;
        using var validator = Validator(field, (text, token) =>
        {
            calls.Add(text);
            if (text == "first") { token.Register(() => _ = current!.ValidateAsync("latest")); return pending.Task; }
            return Task.FromResult(Valid);
        });
        current = validator; var first = validator.ValidateAsync("first"); await validator.ValidateAsync("superseded"); await first;
        CollectionAssert.AreEqual(new[] { "first", "latest" }, calls.ToArray());
        Assert.AreEqual(DataValidationStatus.Valid, validator.ValidationStatus); Assert.IsFalse(field.IsValidationPending);
        pending.SetResult(Valid);
    }
}
