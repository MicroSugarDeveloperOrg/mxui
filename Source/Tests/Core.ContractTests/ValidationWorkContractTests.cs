using System.Collections;
using System.ComponentModel;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class ValidationWorkContractTests
{
    IMxuiApplication? _application;
    [TestInitialize]
    public void IsolateDispatcher() { _application = MxuiApplication.SharedApplication; MxuiApplication.SharedApplication = null!; }
    [TestCleanup]
    public void RestoreDispatcher() => MxuiApplication.SharedApplication = _application!;
    public TestContext TestContext { get; set; } = null!;

    private class PlainModel : INotifyPropertyChanged
    {
        private PropertyChangedEventHandler? _changed;
        public string Text { get; set; } = "value";
        internal int ValueReads, PropertyAdds, PropertyRemoves;
        public event PropertyChangedEventHandler? PropertyChanged
        { add { PropertyAdds++; _changed += value; } remove { PropertyRemoves++; _changed -= value; } }
        internal void NotifyValue() => _changed?.Invoke(this, new(nameof(Text)));
    }
    private sealed class Model : PlainModel, INotifyDataErrorInfo, IDataValidationPendingHost
    {
        EventHandler<DataErrorsChangedEventArgs>? _errors;
        EventHandler? _state;
        internal string[] Errors = [], GlobalErrors = [], OtherErrors = [];
        internal int ErrorReads, PendingReads, ErrorAdds, ErrorRemoves, StateAdds, StateRemoves;
        internal Action<string?>? Reading;
        internal Action? ReadingPending, Adding, Removing;
        internal bool Pending;
        public bool HasErrors => false; // Must not be used to skip the live GetErrors call.
        public IEnumerable GetErrors(string? name)
        {
            ErrorReads++;
            var snapshot = string.IsNullOrEmpty(name) ? GlobalErrors : name == "Other" ? OtherErrors : Errors;
            Reading?.Invoke(name); return snapshot;
        }
        public bool IsValidationPending { get { PendingReads++; var snapshot = Pending; ReadingPending?.Invoke(); return snapshot; } }
        public event EventHandler<DataErrorsChangedEventArgs>? ErrorsChanged
        { add { ErrorAdds++; _errors += value; Adding?.Invoke(); } remove { ErrorRemoves++; _errors -= value; Removing?.Invoke(); } }
        public event EventHandler? ValidationStateChanged
        { add { StateAdds++; _state += value; } remove { StateRemoves++; _state -= value; } }
        internal int ErrorSubscribers => _errors?.GetInvocationList().Length ?? 0;
        internal int StateSubscribers => _state?.GetInvocationList().Length ?? 0;
        internal void NotifyErrors(string? name = nameof(Text)) => _errors?.Invoke(this, new(name));
        internal void NotifyState() => _state?.Invoke(this, EventArgs.Empty);
    }
    private sealed class SynchronousModel : PlainModel, IDataErrorInfo
    {
        internal string Field = "", Global = "";
        internal int Reads;
        public string this[string columnName] { get { Reads++; return Field; } }
        public string Error { get { Reads++; return Global; } }
    }
    private sealed class PendingOnlyModel : PlainModel, IDataValidationPendingHost
    {
        internal bool Pending;
        public bool IsValidationPending => Pending;
        public event EventHandler? ValidationStateChanged;
        internal void NotifyState() => ValidationStateChanged?.Invoke(this, EventArgs.Empty);
    }
    private sealed class Host : IAsyncDataValidationHost
    {
        internal DataValidationStatus Status = DataValidationStatus.Valid;
        internal bool Pending;
        internal int StatusReads, PendingReads;
        internal IReadOnlyList<DataValidationError> Errors = Array.Empty<DataValidationError>();
        public DataValidationStatus ValidationStatus { get { StatusReads++; return Status; } }
        public bool IsValidationPending { get { PendingReads++; return Pending; } }
        public long ValidationVersion => 0;
        public bool HasValidationErrors => Errors.Count > 0;
        public IReadOnlyList<DataValidationError> ValidationErrors => Errors;
        public string? ValidationMessage => Errors.FirstOrDefault()?.Message;
        public event EventHandler? ValidationErrorsChanged;
        public event EventHandler? ValidationStateChanged;
        public Task WaitForValidationAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
        internal void Notify() { ValidationErrorsChanged?.Invoke(this, EventArgs.Empty); ValidationStateChanged?.Invoke(this, EventArgs.Empty); }
    }
    private static DrawingBindingPathSegment TextPath() => new(typeof(PlainModel), source =>
    { var model = (PlainModel)source; model.ValueReads++; return model.Text; }, nameof(PlainModel.Text));
    private static void Bind(DrawingTextBlock target, bool treeSource)
    {
        if (treeSource) target.SetSourceBinding(DrawingTextBlock.TextProperty, DrawingSourceReference.Self, null,
            new DrawingBindingPathSegment(typeof(DrawingElement), static source => ((DrawingElement)source).DataContext,
                nameof(DrawingElement.DataContext)), TextPath());
        else target.SetDataContextBinding(DrawingTextBlock.TextProperty, TextPath());
    }

    [TestCategory("Performance")]
    [TestMethod]
    public void EmptyReadsAndAbsentContributionsAllocateNoStorageButStillQueryTheModel()
    {
        var model = new Model(); using var target = new DrawingTextBlock { Theme = null };
        var token = new object(); var existing = new object();
        target.SetValidationErrors(DrawingTextBlock.TextProperty, existing, [new("conversion", DataValidationErrorKind.Conversion)]);
        var snapshot = target.ValidationErrors; var notifications = 0; target.ValidationErrorsChanged += (_, _) => notifications++;
        for (var i = 0; i < 30; i++) target.SetValidationErrors(DrawingTextBlock.TextProperty, token, DataValidationObserver.ReadErrors(model, "Text"));
        var reads = model.ErrorReads; var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 1000; i++) target.SetValidationErrors(DrawingTextBlock.TextProperty, token, DataValidationObserver.ReadErrors(model, "Text"));
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.IsLessThan(1024L, allocated); Assert.AreEqual(2000, model.ErrorReads - reads);
        Assert.AreSame(snapshot, target.ValidationErrors); Assert.AreEqual(0, notifications);
        Assert.AreSame(Array.Empty<DataValidationError>(), DataValidationObserver.ReadErrors(new object(), "Text"));
        TestContext.WriteLine($"1,000 empty field/global model reads + absent contributor updates: {allocated} allocated bytes; 2,000 live GetErrors calls (not frame time).");
    }

    [TestMethod]
    public void EqualContributionsDoNotRebuildCombinedSnapshotsAndKindsStillMatter()
    {
        using var target = new DrawingTextBlock { Theme = null }; var first = new object(); var second = new object();
        DataValidationError[] errors = [new("first", DataValidationErrorKind.Model)];
        target.SetValidationErrors(DrawingTextBlock.TextProperty, first, errors);
        target.SetValidationErrors(DrawingTextBlock.TextProperty, second, [new("second")]);
        var snapshot = target.ValidationErrors; var notifications = 0; target.ValidationErrorsChanged += (_, _) => notifications++;
        for (var i = 0; i < 20; i++) target.SetValidationErrors(DrawingTextBlock.TextProperty, first, errors);
        Assert.AreSame(snapshot, target.ValidationErrors); Assert.AreEqual(0, notifications);
        target.SetValidationErrors(DrawingTextBlock.TextProperty, first, [new("first", DataValidationErrorKind.SourceWrite)]);
        Assert.AreEqual(1, notifications); Assert.AreEqual(DataValidationErrorKind.SourceWrite, target.ValidationErrors[0].Kind);
        errors[0] = new("mutated input"); Assert.AreEqual("first", target.ValidationErrors[0].Message);
        target.SetValidationErrors(DrawingTextBlock.TextProperty, first, []);
        Assert.AreEqual("second", target.ValidationMessage);
        target.ClearValidationErrors(DrawingTextBlock.TextProperty, second); Assert.IsFalse(target.HasValidationErrors);
        Assert.Throws<ArgumentException>(() => target.SetValidationErrors(DrawingTextBlock.TextProperty, first, [null!]));
    }

    [TestMethod]
    [DataRow(nameof(BindableObject.HasValidationErrors))]
    [DataRow(nameof(BindableObject.ValidationMessage))]
    [DataRow(nameof(BindableObject.ValidationErrors))]
    public void ReentrantAggregatePublicationCannotRestoreAnObsoleteMessage(string property)
    {
        using var target = new DrawingTextBlock { Theme = null }; var token = new object(); var armed = true;
        target.PropertyChanged += (_, args) =>
        {
            if (!armed || args.PropertyName != property) return;
            armed = false; target.SetValidationErrors(DrawingTextBlock.TextProperty, token, [new("latest")]);
        };
        var notifications = 0; target.ValidationErrorsChanged += (_, _) => notifications++;
        target.SetValidationErrors(DrawingTextBlock.TextProperty, token, [new("old")]);
        Assert.AreEqual("latest", target.ValidationMessage); Assert.AreEqual("latest", target.ValidationErrors.Single().Message);
        Assert.IsTrue(target.HasValidationErrors); Assert.AreEqual(1, notifications);
    }

    [TestMethod]
    public void ReentrantPendingWritesSettleAfterTheBindableSetterReturns()
    {
        using var target = new DrawingTextBlock { Theme = null }; var token = new object(); var armed = true;
        target.PropertyChanged += (_, args) =>
        { if (!armed || args.PropertyName != nameof(BindableObject.IsValidationPending)) return; armed = false; target.SetValidationPending(token, false); };
        target.SetValidationPending(token, true); Assert.IsFalse(target.IsValidationPending);
        target.SetValidationPending(token, true); Assert.IsTrue(target.IsValidationPending);
        target.SetValidationPending(token, false); Assert.IsFalse(target.IsValidationPending);
    }

    [TestMethod]
    public void PendingClearDuringErrorPublicationWaitsForTheCurrentErrorSummary()
    {
        using var target = new DrawingTextBlock { Theme = null }; var token = new object();
        target.SetValidationPending(token, true); var stateSawCompleteError = false;
        target.PropertyChanged += (_, args) =>
        { if (args.PropertyName == nameof(BindableObject.HasValidationErrors)) target.SetValidationPending(token, false); };
        target.ValidationStateChanged += (_, _) => stateSawCompleteError = target.HasValidationErrors && target.ValidationMessage == "invalid";
        target.SetValidationErrors(DrawingTextBlock.TextProperty, token, [new("invalid")]);
        Assert.IsFalse(target.IsValidationPending); Assert.IsTrue(stateSawCompleteError);
    }

    [TestMethod]
    [DataRow(false)] [DataRow(true)]
    public void NonSettlingAggregateAndPendingNotificationsAreBoundedAndCanRecover(bool pending)
    {
        using var target = new DrawingTextBlock { Theme = null }; var token = new object(); var cycle = true; var calls = 0;
        target.PropertyChanged += (_, args) =>
        {
            if (!cycle || args.PropertyName != (pending ? nameof(BindableObject.IsValidationPending) : nameof(BindableObject.ValidationErrors))) return;
            calls++;
            if (pending) target.SetValidationPending(token, !target.IsValidationPending);
            else target.SetValidationErrors(DrawingTextBlock.TextProperty, token, [new("next " + calls)]);
        };
        if (pending) Assert.ThrowsExactly<InvalidOperationException>(() => target.SetValidationPending(token, true));
        else Assert.ThrowsExactly<InvalidOperationException>(() => target.SetValidationErrors(DrawingTextBlock.TextProperty, token, [new("start")]));
        Assert.IsTrue(calls <= 17); cycle = false;
        target.SetValidationPending(token, false); Assert.IsFalse(target.IsValidationPending);
        target.SetValidationErrors(DrawingTextBlock.TextProperty, token, [new("recovered")]); Assert.AreEqual("recovered", target.ValidationMessage);
    }

    [TestMethod]
    public void ErrorsRemainLiveDeduplicatedAndExceptionsArePublishedAsModelErrors()
    {
        var model = new Model { Errors = ["bad", " ", "bad"], GlobalErrors = ["bad", "global"] };
        var errors = DataValidationObserver.ReadErrors(model, "Text");
        CollectionAssert.AreEqual(new[] { "bad", "global" }, errors.Select(error => error.Message).ToArray());
        Assert.IsTrue(errors.All(error => error.Kind == DataValidationErrorKind.Model));
        model.Errors = ["changed"]; Assert.AreEqual("changed", DataValidationObserver.ReadErrors(model, "Text")[0].Message);
        model.Reading = _ => throw new IOException("read failed");
        Assert.AreEqual("read failed", DataValidationObserver.ReadErrors(model, "Text").Single().Message);
        var sync = new SynchronousModel { Field = "field", Global = "global" };
        Assert.AreEqual(2, DataValidationObserver.ReadErrors(sync, "Text").Count); Assert.AreEqual(2, sync.Reads);
        sync.Field = ""; sync.Global = ""; Assert.AreSame(Array.Empty<DataValidationError>(), DataValidationObserver.ReadErrors(sync, "Text"));
    }

    [TestMethod]
    public void SamePublisherChangingPropertyReusesSubscriptionsAndRejectsQueuedOldProperty()
    {
        using var target = new DrawingTextBlock { Theme = null }; var model = new Model(); var queue = new List<Action>();
        using var observer = new DataValidationObserver(target, DrawingTextBlock.TextProperty, action => queue.Add(action));
        observer.Observe(model, "Text"); model.Errors = ["stale"]; model.NotifyErrors();
        model.OtherErrors = ["other"]; observer.Observe(model, "Other"); var reads = model.ErrorReads;
        foreach (var action in queue) action(); queue.Clear(); Assert.AreEqual(reads, model.ErrorReads);
        Assert.AreEqual("other", target.ValidationMessage); Assert.AreEqual(1, model.ErrorAdds); Assert.AreEqual(1, model.StateAdds);
        Assert.AreEqual(0, model.ErrorRemoves); model.NotifyErrors("Text"); Assert.AreEqual(0, queue.Count);
        model.OtherErrors = ["latest"]; model.NotifyErrors("Other"); queue.Single()(); Assert.AreEqual("latest", target.ValidationMessage);
        observer.Dispose(); Assert.AreEqual(0, model.ErrorSubscribers); Assert.AreEqual(0, model.StateSubscribers);
    }

    [TestMethod]
    [DataRow(false)] [DataRow(true)]
    public void ReentrantReadCannotOverwriteReplacementErrorsOrPending(bool pendingGetter)
    {
        using var target = new DrawingTextBlock { Theme = null };
        var first = new Model { Errors = ["stale"], Pending = true }; var second = new Model { Errors = ["latest"] };
        using var observer = new DataValidationObserver(target, DrawingTextBlock.TextProperty, static action => action());
        void Replace() { first.Reading = null; first.ReadingPending = null; observer.Observe(second, "Text"); }
        if (pendingGetter) first.ReadingPending = Replace; else first.Reading = _ => Replace();
        observer.Observe(first, "Text"); Assert.AreEqual("latest", target.ValidationMessage); Assert.IsFalse(target.IsValidationPending);
        Assert.AreEqual(0, first.ErrorSubscribers); Assert.AreEqual(0, first.StateSubscribers);
        Assert.AreEqual(1, second.ErrorSubscribers); Assert.AreEqual(1, second.StateSubscribers);
        first.NotifyErrors(); first.NotifyState(); Assert.AreEqual("latest", target.ValidationMessage);
    }

    [TestMethod]
    [DataRow(false)] [DataRow(true)]
    public void ReentrantRegistrationCanRetargetOrDisposeWithoutLeavingOldSubscriptions(bool dispose)
    {
        using var target = new DrawingTextBlock { Theme = null }; var first = new Model(); var second = new Model { Errors = ["current"] };
        using var observer = new DataValidationObserver(target, DrawingTextBlock.TextProperty, static action => action());
        first.Adding = () => { first.Adding = null; if (dispose) observer.Dispose(); else observer.Observe(second, "Text"); };
        observer.Observe(first, "Text");
        Assert.AreEqual(0, first.ErrorSubscribers); Assert.AreEqual(0, first.StateSubscribers);
        if (dispose) { Assert.IsFalse(target.HasValidationErrors); return; }
        Assert.AreEqual("current", target.ValidationMessage); Assert.AreEqual(1, second.ErrorSubscribers); Assert.AreEqual(1, second.StateSubscribers);
    }

    [TestMethod]
    public void ReentrantUnsubscriptionCannotRestoreTheOuterReplacement()
    {
        using var target = new DrawingTextBlock { Theme = null };
        var first = new Model(); var outer = new Model { Errors = ["outer"] }; var final = new Model { Errors = ["final"] };
        using var observer = new DataValidationObserver(target, DrawingTextBlock.TextProperty, static action => action());
        observer.Observe(first, "Text"); first.Removing = () => { first.Removing = null; observer.Observe(final, "Text"); };
        observer.Observe(outer, "Text"); Assert.AreEqual("final", target.ValidationMessage);
        Assert.AreEqual(0, first.ErrorSubscribers); Assert.AreEqual(0, first.StateSubscribers); Assert.AreEqual(0, outer.ErrorSubscribers);
        Assert.AreEqual(1, final.ErrorSubscribers); Assert.AreEqual(1, final.StateSubscribers);
    }

    [TestMethod]
    public void FailedRegistrationReleasesPartialOwnershipAndCanRetryTheSameSource()
    {
        using var target = new DrawingTextBlock { Theme = null }; var model = new Model { Errors = ["current"] };
        using var observer = new DataValidationObserver(target, DrawingTextBlock.TextProperty, static action => action());
        model.Adding = () => throw new IOException("add failed");
        Assert.ThrowsExactly<IOException>(() => observer.Observe(model, "Text"));
        Assert.AreEqual(0, model.ErrorSubscribers); Assert.AreEqual(0, model.StateSubscribers);
        model.Adding = null; observer.Observe(model, "Text"); Assert.AreEqual("current", target.ValidationMessage);
        Assert.AreEqual(1, model.ErrorSubscribers); Assert.AreEqual(1, model.StateSubscribers);
    }

    [TestMethod]
    public void DrawingObserverRetirementDoesNotEraseAReentrantlyCreatedReplacement()
    {
        using var target = new DrawingTextBlock { Theme = null }; var first = new Model { Errors = ["old"] };
        var replacement = new Model { Errors = ["replacement"] };
        using var validation = new DrawingBindingValidation(target, DrawingTextBlock.TextProperty);
        validation.Observe(first, "Text"); var armed = true;
        target.ValidationErrorsChanged += (_, _) =>
        { if (!armed) return; armed = false; validation.Observe(replacement, "Text"); };
        validation.Observe(new PlainModel(), "Text");
        Assert.AreEqual("replacement", target.ValidationMessage); Assert.AreEqual(0, first.ErrorSubscribers);
        Assert.AreEqual(1, replacement.ErrorSubscribers); Assert.AreEqual(1, replacement.StateSubscribers);
        replacement.Errors = ["live"]; replacement.NotifyErrors(); Assert.AreEqual("live", target.ValidationMessage);
        validation.Dispose(); Assert.AreEqual(0, replacement.ErrorSubscribers); Assert.AreEqual(0, replacement.StateSubscribers);
    }

    [TestMethod]
    public void ObserverReplacementDuringHasErrorsNotificationRetainsItsNewMessage()
    {
        using var target = new DrawingTextBlock { Theme = null }; var first = new Model { Errors = ["old"] };
        var next = new Model { Errors = ["latest"] };
        using var validation = new DrawingBindingValidation(target, DrawingTextBlock.TextProperty);
        validation.Observe(first, "Text"); var armed = true;
        target.PropertyChanged += (_, args) =>
        { if (!armed || args.PropertyName != nameof(BindableObject.HasValidationErrors)) return; armed = false; validation.Observe(next, "Text"); };
        validation.Observe(new PlainModel(), "Text");
        Assert.AreEqual("latest", target.ValidationMessage); Assert.IsTrue(target.HasValidationErrors);
        Assert.AreEqual(0, first.ErrorSubscribers); Assert.AreEqual(1, next.ErrorSubscribers);
    }

    [TestMethod]
    public void PendingOnlyAndSynchronousValidationAreNotMistakenForPlainSources()
    {
        using var target = new DrawingTextBlock { Theme = null }; var pending = new PendingOnlyModel { Pending = true };
        target.DataContext = pending; Bind(target, false); Assert.IsTrue(target.IsValidationPending);
        pending.Pending = false; pending.NotifyState(); Assert.IsFalse(target.IsValidationPending);
        var sync = new SynchronousModel { Field = "required" }; target.DataContext = sync;
        Assert.AreEqual("required", target.ValidationMessage);
        sync.Field = ""; sync.NotifyValue(); Assert.IsFalse(target.HasValidationErrors); Assert.IsTrue(sync.Reads >= 4);
    }

    [TestMethod]
    [DataRow(false)] [DataRow(true)]
    public void StaticAndCompatibilityBindingsForPlainModelsKeepValueFlowAcrossRootChanges(bool compatibility)
    {
        using var scene = new DrawingScene(); using var target = new DrawingTextBlock { Theme = null };
        var plain = new PlainModel { Text = "one" };
        if (compatibility) target.SetBinding(DrawingTextBlock.TextProperty, new Binding(plain, nameof(PlainModel.Text)));
        else target.SetBinding(DrawingTextBlock.TextProperty, new TypedBinding<PlainModel, string>(plain,
            static model => model.Text, nameof(PlainModel.Text)));
        scene.Children.Add(target); Assert.AreEqual("one", target.Text);
        scene.Children.Remove(target); plain.Text = "two"; plain.NotifyValue(); Assert.AreEqual("two", target.Text);
        scene.Children.Add(target); plain.Text = "three"; plain.NotifyValue(); Assert.AreEqual("three", target.Text);
        Assert.IsFalse(target.HasValidationErrors); Assert.IsFalse(target.IsValidationPending);
        target.ClearBinding(DrawingTextBlock.TextProperty); Assert.AreEqual(plain.PropertyAdds, plain.PropertyRemoves);
    }

    [TestMethod]
    [DataRow(false)] [DataRow(true)]
    public void RecycledVirtualCellsReleaseOldValidationAndReadCurrentModelOnReuse(bool treeSource)
    {
        var models = Enumerable.Range(0, 4).Select(i => new Model { Text = "row " + i,
            Errors = i == 1 ? [] : ["error " + i], Pending = i == 1 }).ToArray();
        using var items = new DrawingSpatialItemsControl { Theme = null, ItemsSource = models, ContainerRecycleLimit = 2,
            ItemTemplate = new DrawingRecyclingDataTemplate(_ =>
            { var text = new DrawingTextBlock { Theme = null }; Bind(text, treeSource); return text; }, static (_, _) => { }, static _ => { }) };
        items.SetRealizationIndexes([0]); var container = items.ItemContainers[0]; var first = (DrawingTextBlock)container.TemplateRoot!;
        Assert.AreEqual("error 0", first.ValidationMessage);
        items.SetRealizationIndexes([1]); Assert.AreEqual(0, models[0].ErrorSubscribers); Assert.AreEqual(0, models[0].StateSubscribers);
        Assert.IsFalse(first.HasValidationErrors); Assert.IsFalse(first.IsValidationPending);
        var second = (DrawingTextBlock)items.ItemContainers[0].TemplateRoot!; Assert.IsTrue(second.IsValidationPending);
        items.SetRealizationIndexes([2]); Assert.AreSame(container, items.ItemContainers[0]); Assert.AreEqual("row 2", first.Text);
        Assert.AreEqual("error 2", first.ValidationMessage); Assert.IsFalse(first.IsValidationPending);
        models[0].Errors = ["late"]; models[0].Pending = true; models[0].NotifyErrors(); models[0].NotifyState();
        Assert.AreEqual("error 2", first.ValidationMessage); Assert.IsFalse(first.IsValidationPending);
        models[2].Errors = []; models[2].NotifyErrors(); Assert.IsFalse(first.HasValidationErrors);
        items.Dispose(); Assert.IsTrue(models.All(model => model.ErrorSubscribers == 0 && model.StateSubscribers == 0));
    }

    [TestMethod]
    public void ReentrantNotificationSettlesInTheSameCallAndNonSettlingBusinessLoopsAreBounded()
    {
        using var target = new DrawingTextBlock { Theme = null }; var model = new Model { Errors = ["old"] };
        using var observer = new DataValidationObserver(target, DrawingTextBlock.TextProperty, static action => action());
        model.Reading = _ => { model.Reading = null; model.Errors = ["new"]; model.NotifyErrors(); };
        observer.Observe(model, "Text"); Assert.AreEqual("new", target.ValidationMessage); Assert.AreEqual(1, model.ErrorAdds);
        var reads = model.ErrorReads; model.Reading = name => { if (name == "Text") model.NotifyErrors(); };
        Assert.ThrowsExactly<InvalidOperationException>(observer.Refresh); Assert.IsTrue(model.ErrorReads - reads <= 34);
        model.Reading = null; model.Errors = []; observer.Refresh(); Assert.IsFalse(target.HasValidationErrors);
    }

    [TestMethod]
    [DataRow(false)] [DataRow(true)]
    public void PlainPathSkipsObserversAndSwitchingCapabilitiesStillAttachesAndReleases(bool treeSource)
    {
        var plain = new PlainModel(); var validated = new Model { Errors = ["required"], Pending = true };
        using var target = new DrawingTextBlock { Theme = null, DataContext = plain };
        var previous = RenderPerformanceDiagnostics.Sink; var observers = 0;
        RenderPerformanceDiagnostics.Sink = (stage, _, _) => { if (stage == "Validation.Binding.Observer") observers++; };
        try
        {
            Bind(target, treeSource); for (var i = 0; i < 20; i++) plain.NotifyValue();
            Assert.AreEqual(0, observers); Assert.IsTrue(plain.ValueReads >= 21);
            target.DataContext = validated; Assert.AreEqual(1, observers); Assert.AreEqual("required", target.ValidationMessage);
            Assert.IsTrue(target.IsValidationPending);
            var adds = validated.ErrorAdds; var reads = validated.ErrorReads;
            for (var i = 0; i < 20; i++) validated.NotifyValue();
            Assert.AreEqual(adds, validated.ErrorAdds); Assert.IsTrue(validated.ErrorReads >= reads + 40);
            target.DataContext = plain; Assert.AreEqual(0, validated.ErrorSubscribers); Assert.AreEqual(0, validated.StateSubscribers);
            Assert.IsFalse(target.HasValidationErrors); Assert.IsFalse(target.IsValidationPending);
            validated.Errors = ["late"]; validated.NotifyErrors(); Assert.IsFalse(target.HasValidationErrors);
            target.ClearBinding(DrawingTextBlock.TextProperty);
        }
        finally { RenderPerformanceDiagnostics.Sink = previous; }
    }

    [TestCategory("Performance")]
    [TestMethod]
    public void GroupStatusAvoidsArraysButPreservesLiveTwoPhaseReadsAndPrecedence()
    {
        using var group = new DataValidationGroup(static action => action()); var hosts = Enumerable.Range(0, 16).Select(_ => new Host()).ToArray();
        foreach (var host in hosts) group.Add(host);
        for (var i = 0; i < 30; i++) Assert.AreEqual(DataValidationStatus.Valid, group.ValidationStatus);
        foreach (var host in hosts) { host.PendingReads = 0; host.StatusReads = 0; }
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 1000; i++) _ = group.ValidationStatus;
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.IsLessThan(1024L, allocated);
        Assert.IsTrue(hosts.All(host => host.PendingReads == 1000 && host.StatusReads == 1000));
        hosts[0].Status = DataValidationStatus.Canceled; hosts[1].Status = DataValidationStatus.Failed; hosts[2].Status = DataValidationStatus.NotValidated;
        Assert.AreEqual(DataValidationStatus.Failed, group.ValidationStatus);
        hosts[3].Status = DataValidationStatus.Pending; Assert.AreEqual(DataValidationStatus.Pending, group.ValidationStatus);
        hosts[3].Status = DataValidationStatus.Valid; hosts[1].Status = DataValidationStatus.Valid;
        Assert.AreEqual(DataValidationStatus.Canceled, group.ValidationStatus);
        hosts[0].Status = DataValidationStatus.Valid; Assert.AreEqual(DataValidationStatus.NotValidated, group.ValidationStatus);
        hosts[2].Status = DataValidationStatus.Valid; hosts[4].Errors = [new("invalid")]; hosts[4].Notify();
        Assert.AreEqual(DataValidationStatus.Invalid, group.ValidationStatus);
        hosts[0].Pending = true; var lastReads = hosts[15].StatusReads;
        Assert.AreEqual(DataValidationStatus.Pending, group.ValidationStatus); Assert.AreEqual(lastReads, hosts[15].StatusReads);
        TestContext.WriteLine($"1,000 status queries of 16 hosts: {allocated} allocated bytes; all live getters retained (not frame time).");
    }
}
