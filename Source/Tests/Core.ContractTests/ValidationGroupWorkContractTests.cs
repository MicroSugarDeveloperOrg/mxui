using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class ValidationGroupWorkContractTests
{
    public TestContext TestContext { get; set; } = null!;
    IMxuiApplication? _application;
    [TestInitialize] public void Isolate() { _application = MxuiApplication.SharedApplication; MxuiApplication.SharedApplication = null!; }
    [TestCleanup] public void Restore() => MxuiApplication.SharedApplication = _application!;

    sealed class Host : IAsyncDataValidationHost
    {
        EventHandler? _errors, _state;
        public IReadOnlyList<DataValidationError> Errors = Array.Empty<DataValidationError>();
        public bool Pending;
        public DataValidationStatus Status = DataValidationStatus.Valid;
        public int ErrorReads, PendingReads, StatusReads;
        public Action? Reading, AddingErrors, RemovingErrors, AddingState, RemovingState;
        public bool ThrowOnAdd, ThrowOnRemove;
        public int ErrorSubscribers => _errors?.GetInvocationList().Length ?? 0;
        public int StateSubscribers => _state?.GetInvocationList().Length ?? 0;
        // Deliberately false: the group must still read the actual error list.
        public bool HasValidationErrors => false;
        public IReadOnlyList<DataValidationError> ValidationErrors
        { get { ErrorReads++; var result = Errors; Reading?.Invoke(); return result; } }
        public string? ValidationMessage => null;
        public bool IsValidationPending { get { PendingReads++; return Pending; } }
        public DataValidationStatus ValidationStatus { get { StatusReads++; return Status; } }
        public long ValidationVersion => 0;
        public Task WaitForValidationAsync(CancellationToken token = default) => Task.CompletedTask;
        public event EventHandler? ValidationErrorsChanged
        {
            add { _errors += value; AddingErrors?.Invoke(); if (ThrowOnAdd) throw new IOException("subscribe"); }
            remove { _errors -= value; RemovingErrors?.Invoke(); if (ThrowOnRemove) throw new IOException("unsubscribe"); }
        }
        public event EventHandler? ValidationStateChanged
        {
            add { _state += value; AddingState?.Invoke(); }
            remove { _state -= value; RemovingState?.Invoke(); }
        }
        public void NotifyErrors() => _errors?.Invoke(this, EventArgs.Empty);
        public void NotifyState() => _state?.Invoke(this, EventArgs.Empty);
    }

    [TestCategory("Performance")]
    [TestMethod]
    [DataRow(false)] [DataRow(true)]
    public void RepeatedNotificationsReuseStorageButStillReadEveryHostAndAdvanceEveryVersion(bool nonempty)
    {
        using var form = new DataValidationGroup(static action => action());
        var hosts = Enumerable.Range(0, 16).Select(i => new Host
        { Errors = nonempty ? new[] { new DataValidationError($"error {i}") } : Array.Empty<DataValidationError>() }).ToArray();
        foreach (var host in hosts) form.Add(host);
        var states = 0; var errors = 0;
        form.ValidationStateChanged += (_, _) => states++;
        form.ValidationErrorsChanged += (_, _) => errors++;
        for (var i = 0; i < 50; i++) hosts[0].NotifyState();
        foreach (var host in hosts) host.ErrorReads = 0;
        states = 0; errors = 0;
        var snapshot = form.ValidationErrors; var version = form.ValidationVersion;
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 1000; i++) hosts[0].NotifyState();
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.IsLessThan(1024L, allocated);
        Assert.IsTrue(hosts.All(host => host.ErrorReads == 1000));
        Assert.AreEqual(version + 1000, form.ValidationVersion); Assert.AreEqual(1000, states);
        Assert.AreEqual(0, errors); Assert.AreSame(snapshot, form.ValidationErrors);
        TestContext.WriteLine($"1,000 {(nonempty ? "stable nonempty" : "empty")} notifications / 16 hosts: {allocated} bytes, 16,000 live error reads; not device frame time.");
    }

    [TestMethod]
    public void AggregatePreservesReferenceDeduplicationMessageKindOrderAndImmutableSnapshots()
    {
        using var form = new DataValidationGroup(static action => action());
        var shared = new DataValidationError("same", DataValidationErrorKind.Model);
        var equal = new DataValidationError("same", DataValidationErrorKind.Model);
        var different = new DataValidationError("same", DataValidationErrorKind.Conversion);
        var source = new List<DataValidationError> { shared, equal, different };
        var first = new Host { Errors = source }; var second = new Host { Errors = new[] { shared, new DataValidationError("last") } };
        form.Add(first); form.Add(second); var snapshot = form.ValidationErrors;
        Assert.AreEqual(4, snapshot.Count); Assert.AreSame(shared, snapshot[0]); Assert.AreSame(equal, snapshot[1]);
        Assert.AreEqual("same\nlast", form.ValidationMessage);
        source.Clear(); Assert.AreEqual(4, snapshot.Count);
        first.NotifyErrors(); Assert.AreEqual(2, form.ValidationErrors.Count); Assert.AreEqual(4, snapshot.Count);
        first.Errors = new[] { new DataValidationError("same", DataValidationErrorKind.SourceWrite) }; first.NotifyErrors();
        Assert.AreEqual(DataValidationErrorKind.SourceWrite, form.ValidationErrors[0].Kind);
        second.Errors = Array.Empty<DataValidationError>(); second.NotifyErrors();
        first.Errors = Array.Empty<DataValidationError>(); first.NotifyErrors();
        Assert.AreSame(Array.Empty<DataValidationError>(), form.ValidationErrors); Assert.IsNull(form.ValidationMessage);
    }

    [TestMethod]
    public void EqualMessageAndKindReplacementsKeepPublicSnapshotWhileDistinctInstancesStillRemainDistinct()
    {
        using var form = new DataValidationGroup(); var host = new Host { Errors = new[] { new DataValidationError("same") } };
        form.Add(host); var snapshot = form.ValidationErrors; var publications = 0;
        form.ValidationErrorsChanged += (_, _) => publications++;
        host.Errors = new[] { new DataValidationError("same") }; host.NotifyErrors();
        Assert.AreSame(snapshot, form.ValidationErrors); Assert.AreEqual(0, publications);
        host.Errors = new[] { new DataValidationError("same"), new DataValidationError("same") }; host.NotifyErrors();
        Assert.AreEqual(2, form.ValidationErrors.Count); Assert.AreEqual("same", form.ValidationMessage);
        Assert.AreEqual(1, publications);
    }

    [TestMethod]
    public void GetterReentrancyPublishesOnlyTheLatestErrorsBeforeStateNotifications()
    {
        using var form = new DataValidationGroup(); var host = new Host(); form.Add(host);
        host.Errors = new[] { new DataValidationError("old") };
        host.Reading = () => { host.Reading = null; host.Errors = new[] { new DataValidationError("latest") }; host.NotifyErrors(); };
        var messages = new List<string?>(); var states = new List<string?>();
        form.ValidationErrorsChanged += (_, _) => messages.Add(form.ValidationMessage);
        form.ValidationStateChanged += (_, _) => states.Add(form.ValidationMessage);
        var version = form.ValidationVersion; host.NotifyErrors();
        CollectionAssert.AreEqual(new[] { "latest" }, messages.ToArray());
        CollectionAssert.AreEqual(new[] { "latest", "latest" }, states.ToArray());
        Assert.AreEqual(version + 2, form.ValidationVersion);
    }

    [TestMethod]
    public void MembershipChangeDuringAGetterDoesNotEnumerateOrPublishRemovedHosts()
    {
        using var form = new DataValidationGroup(); var first = new Host(); var removed = new Host { Errors = new[] { new DataValidationError("removed") } };
        var added = new Host { Errors = new[] { new DataValidationError("added") } };
        form.Add(first); form.Add(removed);
        first.Reading = () => { first.Reading = null; form.Remove(removed); form.Add(added); };
        first.NotifyState(); Assert.AreEqual("added", form.ValidationMessage);
        var version = form.ValidationVersion; removed.NotifyErrors(); Assert.AreEqual(version, form.ValidationVersion);
        Assert.AreEqual(0, removed.ErrorSubscribers); Assert.AreEqual(0, removed.StateSubscribers);
    }

    [TestMethod]
    public void ErrorPublicationReentrancyConvergesWithoutAliasingTheOldPublicSnapshot()
    {
        using var form = new DataValidationGroup(); var host = new Host(); form.Add(host);
        IReadOnlyList<DataValidationError>? old = null; var once = false;
        form.ValidationErrorsChanged += (_, _) =>
        {
            if (once) return; once = true; old = form.ValidationErrors;
            host.Errors = new[] { new DataValidationError("latest") }; host.NotifyErrors();
        };
        host.Errors = new[] { new DataValidationError("first") }; host.NotifyErrors();
        Assert.AreEqual("latest", form.ValidationMessage); Assert.AreEqual("first", old![0].Message);
    }

    [TestMethod]
    public void DisposalFromGetterClearsAggregateAndAllSubscriptionsWithoutPublishingStaleErrors()
    {
        var form = new DataValidationGroup(); var first = new Host(); var second = new Host(); form.Add(first); form.Add(second);
        first.Errors = new[] { new DataValidationError("old") }; first.NotifyErrors();
        first.Reading = form.Dispose; first.NotifyState();
        Assert.IsFalse(form.HasValidationErrors); Assert.AreEqual(DataValidationStatus.Canceled, form.ValidationStatus);
        Assert.AreEqual(0, first.ErrorSubscribers); Assert.AreEqual(0, first.StateSubscribers);
        Assert.AreEqual(0, second.ErrorSubscribers); Assert.AreEqual(0, second.StateSubscribers);
        var version = form.ValidationVersion; first.NotifyErrors(); second.NotifyState(); Assert.AreEqual(version, form.ValidationVersion);
    }

    [TestMethod]
    [DataRow(false)] [DataRow(true)]
    public void RemovalOrDisposalDuringSubscriptionCannotRestoreTheOldLease(bool dispose)
    {
        using var form = new DataValidationGroup(); var host = new Host();
        host.AddingErrors = () => { if (dispose) form.Dispose(); else form.Remove(host); };
        form.Add(host);
        Assert.AreEqual(0, host.ErrorSubscribers); Assert.AreEqual(0, host.StateSubscribers);
        var version = form.ValidationVersion; host.NotifyErrors(); Assert.AreEqual(version, form.ValidationVersion);
        if (!dispose) { host.AddingErrors = null; form.Add(host); Assert.AreEqual(1, host.ErrorSubscribers); }
    }

    [TestMethod]
    public void RemovalDuringPendingSubscriptionDoesNotLeaveAnEventHandler()
    {
        using var form = new DataValidationGroup(); var host = new Host(); host.AddingState = () => form.Remove(host);
        form.Add(host); Assert.AreEqual(0, host.ErrorSubscribers); Assert.AreEqual(0, host.StateSubscribers);
    }

    [TestMethod]
    public void SubscriptionFailureRollsBackAndCanBeRetried()
    {
        using var form = new DataValidationGroup(); var host = new Host { ThrowOnAdd = true, Errors = new[] { new DataValidationError("failed") } };
        Assert.ThrowsExactly<IOException>(() => form.Add(host));
        Assert.AreEqual(0, host.ErrorSubscribers); Assert.IsFalse(form.HasValidationErrors);
        host.ThrowOnAdd = false; form.Add(host); Assert.AreEqual(1, host.ErrorSubscribers); Assert.AreEqual("failed", form.ValidationMessage);
    }

    [TestMethod]
    public void ReaddingFromRemovalAccessorKeepsOnlyTheNewLease()
    {
        using var form = new DataValidationGroup(); var host = new Host(); form.Add(host);
        var removedState = 0; host.RemovingState = () => removedState++;
        host.RemovingErrors = () => { host.RemovingErrors = null; form.Add(host); };
        form.Remove(host); Assert.AreEqual(1, host.ErrorSubscribers); Assert.AreEqual(1, host.StateSubscribers);
        Assert.AreEqual(1, removedState);
        var version = form.ValidationVersion; host.NotifyState(); Assert.AreEqual(version + 1, form.ValidationVersion);
    }

    [TestMethod]
    public void DisposeAttemptsEverySubscriptionEvenWhenOneAccessorThrows()
    {
        var form = new DataValidationGroup(); var first = new Host(); var second = new Host(); form.Add(first); form.Add(second);
        first.ThrowOnRemove = true;
        Assert.ThrowsExactly<IOException>(form.Dispose);
        Assert.AreEqual(0, first.ErrorSubscribers); Assert.AreEqual(0, first.StateSubscribers);
        Assert.AreEqual(0, second.ErrorSubscribers); Assert.AreEqual(0, second.StateSubscribers); form.Dispose();
    }

    [TestMethod]
    public void GetterExceptionLeavesThePreviousSnapshotAndAllowsLaterRecovery()
    {
        using var form = new DataValidationGroup(); var host = new Host { Errors = new[] { new DataValidationError("first") } }; form.Add(host);
        var snapshot = form.ValidationErrors;
        host.Reading = () => throw new IOException("getter"); Assert.ThrowsExactly<IOException>(host.NotifyState);
        Assert.AreSame(snapshot, form.ValidationErrors);
        host.Reading = null; host.Errors = new[] { new DataValidationError("recovered") }; host.NotifyState();
        Assert.AreEqual("recovered", form.ValidationMessage);
    }

    [TestMethod]
    public void ContinuouslyReentrantGetterIsBoundedAndCanRecover()
    {
        using var form = new DataValidationGroup(); var host = new Host(); form.Add(host);
        host.Reading = host.NotifyState;
        Assert.ThrowsExactly<InvalidOperationException>(host.NotifyState);
        host.Reading = null; host.Errors = new[] { new DataValidationError("recovered") }; host.NotifyState();
        Assert.AreEqual("recovered", form.ValidationMessage);
    }

    [TestMethod]
    public void StatePublicationReentrancyIsBoundedAndRecoversAfterTheLoopIsRemoved()
    {
        using var form = new DataValidationGroup(); var host = new Host(); form.Add(host);
        EventHandler feedback = (_, _) => host.NotifyState(); form.ValidationStateChanged += feedback;
        Assert.ThrowsExactly<InvalidOperationException>(host.NotifyState);
        form.ValidationStateChanged -= feedback; host.Errors = new[] { new DataValidationError("recovered") }; host.NotifyErrors();
        Assert.AreEqual("recovered", form.ValidationMessage);
    }

    sealed class ReentrantErrors : IReadOnlyList<DataValidationError>
    {
        internal Action? ReadingCount, ReadingItem;
        public int Count { get { ReadingCount?.Invoke(); return 1; } }
        public DataValidationError this[int index] { get { ReadingItem?.Invoke(); return new DataValidationError("old"); } }
        public IEnumerator<DataValidationError> GetEnumerator() => throw new AssertFailedException("Indexed validation lists should not allocate enumerators.");
        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    }

    [TestMethod]
    [DataRow(false)] [DataRow(true)]
    public void CustomErrorListReentrancyCannotCommitAStaleAggregate(bool duringIndex)
    {
        using var form = new DataValidationGroup(); var host = new Host(); form.Add(host); var errors = new ReentrantErrors();
        Action replace = () => { errors.ReadingCount = errors.ReadingItem = null; host.Errors = new[] { new DataValidationError("latest") }; host.NotifyErrors(); };
        if (duringIndex) errors.ReadingItem = replace; else errors.ReadingCount = replace;
        host.Errors = errors; host.NotifyErrors(); Assert.AreEqual("latest", form.ValidationMessage);
    }

    [TestMethod]
    public void FiniteBatchesOverTheConvergenceLimitStillDeliverEveryStateNotification()
    {
        using var form = new DataValidationGroup(); var host = new Host(); form.Add(host); var once = false; var states = 0;
        form.ValidationErrorsChanged += (_, _) => { if (once) return; once = true; for (var i = 0; i < 200; i++) host.NotifyState(); };
        form.ValidationStateChanged += (_, _) => states++;
        host.Errors = new[] { new DataValidationError("batch") }; var version = form.ValidationVersion; host.NotifyErrors();
        Assert.AreEqual(201, states); Assert.AreEqual(version + 201, form.ValidationVersion);
    }

    [TestMethod]
    public async Task MultipleWaitersShareWakeupsAndObserveRepeatedPendingGenerations()
    {
        // Serialize the pending check and wakeup subscription against updates, as on a UI dispatcher.
        var gate = new object();
        void Dispatch(Action action)
        {
            lock (gate) action();
        }

        using var form = new DataValidationGroup(Dispatch);
        var host = new Host();
        void SetPending(bool value) => Dispatch(() =>
        {
            host.Pending = value;
            host.NotifyState();
        });

        Dispatch(() => { host.Pending = true; form.Add(host); });
        using var cancel = new CancellationTokenSource();
        var first = form.WaitForValidationAsync();
        var second = form.WaitForValidationAsync();
        var canceled = form.WaitForValidationAsync(cancel.Token);
        Dispatch(host.NotifyState);
        cancel.Cancel();
        try { await canceled.WaitAsync(TimeSpan.FromSeconds(5)); Assert.Fail("Expected cancellation."); } catch (OperationCanceledException) { }
        Assert.IsFalse(first.IsCompleted);
        Assert.IsFalse(second.IsCompleted);
        Dispatch(() => Assert.IsTrue(host.Pending));
        SetPending(false);
        await Task.WhenAll(first, second).WaitAsync(TimeSpan.FromSeconds(5));

        SetPending(true);
        var next = form.WaitForValidationAsync();
        Assert.IsFalse(next.IsCompleted);
        SetPending(false);
        await next.WaitAsync(TimeSpan.FromSeconds(5));
    }

    [TestMethod]
    public async Task SubmissionCancellationReentrancyPublishesLatestErrorsAndRetainsBusyGate()
    {
        using var form = new DataValidationGroup(static action => action()); var host = new Host(); form.Add(host);
        var work = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var calls = 0;
        var submission = form.SubmitAsync(token =>
        {
            token.Register(() => { calls++; host.Errors = new[] { new DataValidationError("canceled") }; host.NotifyErrors(); });
            return work.Task;
        });
        host.NotifyState(); Assert.AreEqual(1, calls); Assert.AreEqual("canceled", form.ValidationMessage);
        Assert.AreEqual(DataFormSubmitResult.Busy, await form.SubmitAsync(_ => Task.CompletedTask));
        work.SetResult(true); Assert.AreEqual(DataFormSubmitResult.Changed, await submission.WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.IsFalse(form.IsSubmitting);
    }

    [TestMethod]
    public async Task ValidFieldEditsStillCancelSubmissionAndUnrelatedPropertiesRemainIgnored()
    {
        using var field = new DrawingTextBox(); using var form = new DataValidationGroup(static action => action());
        form.Add(field, DrawingTextBox.TextProperty); var work = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        CancellationToken token = default;
        var submission = form.SubmitAsync(current => { token = current; return work.Task; });
        var version = form.ValidationVersion; field.Width = 300; Assert.AreEqual(version, form.ValidationVersion);
        field.Text = "edited"; Assert.IsTrue(token.IsCancellationRequested); Assert.IsTrue(form.ValidationVersion > version);
        work.SetResult(true); Assert.AreEqual(DataFormSubmitResult.Changed, await submission.WaitAsync(TimeSpan.FromSeconds(5)));
        form.Dispose(); Assert.IsFalse(field.IsDisposed);
    }
}
