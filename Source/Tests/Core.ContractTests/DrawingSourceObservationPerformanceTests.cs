using System.ComponentModel;
using System.Collections.ObjectModel;
using System.Runtime.CompilerServices;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingSourceObservationPerformanceTests
{
    [TestMethod, DataRow(false), DataRow(true)]
    public void ExternalPathSourceDoesNotRetainAnAbandonedTargetAndLiveBindingsRemainSubscribed(bool treeRelative)
    {
        var source = new Source(); var abandoned = AbandonPathTarget(source, treeRelative);
        Assert.AreEqual(1, source.Subscribers);
        Collect(); Assert.IsFalse(abandoned.TryGetTarget(out _));
        source.Publish(null); Assert.AreEqual(0, source.Subscribers);
        using var live = CreatePathTarget(source, treeRelative);
        Collect(); source.Value = "Live"; Assert.AreEqual("Live", live.Content);
        source.SetSilently("Null sender"); source.PublishWithNullSender("Value"); Assert.AreEqual("Null sender", live.Content);
        var replacement = new Source { Value = "Replacement" };
        live.DataContext = replacement;
        Assert.AreEqual(0, source.Subscribers); Assert.AreEqual(1, replacement.Subscribers);
        Assert.AreEqual("Replacement", live.Content);
        live.Dispose(); Assert.AreEqual(0, replacement.Subscribers);
        GC.KeepAlive(source); GC.KeepAlive(replacement);
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference<DrawingButton> AbandonPathTarget(Source source, bool treeRelative)
        => new(CreatePathTarget(source, treeRelative));
    private static DrawingButton CreatePathTarget(Source source, bool treeRelative)
    {
        var target = new DrawingButton { Theme = null, DataContext = source };
        var value = new DrawingBindingPathSegment(typeof(Source), static item => ((Source)item).Value, "Value");
        if (treeRelative)
            target.SetBinding(DrawingButton.ContentProperty, new DrawingSourceBinding(DrawingSourceReference.Self, null,
                new DrawingBindingPathSegment(typeof(DrawingElement), static item => ((DrawingElement)item).DataContext, nameof(DrawingElement.DataContext)), value));
        else target.SetDataContextBinding(DrawingButton.ContentProperty, value);
        return target;
    }
    [TestMethod]
    public void PublisherDoesNotRetainAnAbandonedBindingButLiveLeasesSurviveCollection()
    {
        var source = new Source(); var abandoned = AbandonBinding(source);
        Collect(); Assert.IsFalse(abandoned.TryGetTarget(out _));
        source.Publish(null); Assert.AreEqual(0, source.Subscribers);
        using var live = new Listener(source); Collect();
        source.Publish("Value"); Assert.AreEqual(1, live.Calls);
        live.Dispose(); source.Publish("Value"); Assert.AreEqual(1, live.Calls);
        Assert.AreEqual(0, source.Subscribers); GC.KeepAlive(source);
    }
    [TestMethod]
    public void ExternalModelDoesNotOwnAnAbandonedDataGridRow()
    {
        var source = new Source(); using var grid = new DrawingDataGrid { Theme = null };
        var row = AbandonRow(grid, source); Assert.AreEqual(1, source.Subscribers);
        Collect(); Assert.IsFalse(row.TryGetTarget(out _));
        source.Publish(null); Assert.AreEqual(0, source.Subscribers);
        GC.KeepAlive(grid); GC.KeepAlive(source);
    }
    [TestMethod]
    public void ExternalCollectionAndColumnDoNotOwnAnAbandonedGrid()
    {
        var source = new ObservableCollection<object>(); var column = new DrawingDataGridTextColumn();
        var grid = AbandonGrid(source, column); Collect();
        Assert.IsFalse(grid.TryGetTarget(out _));
        source.Add(new object()); column.Header = "Changed after collection";
        GC.KeepAlive(source); GC.KeepAlive(column);
    }
    [TestMethod]
    public void RetainedGroupAndGenericEventPublisherDoNotOwnTheirSubscribers()
    {
        var grouped = AbandonGroupedGrid(); Collect();
        Assert.IsFalse(grouped.Grid.TryGetTarget(out _));
        grouped.Group.IsExpanded = false;
        var publisher = new Publisher(); var sink = AbandonEventSink(publisher);
        Assert.AreEqual(1, publisher.Subscribers);
        Collect(); Assert.IsFalse(sink.TryGetTarget(out _));
        publisher.Publish(); Assert.AreEqual(0, publisher.Subscribers);
        using var live = new EventSink(publisher); Collect();
        publisher.Publish(); Assert.AreEqual(1, live.Calls);
        live.Dispose(); live.Dispose(); Assert.AreEqual(0, publisher.Subscribers);
        publisher.Publish(); Assert.AreEqual(1, live.Calls);
        GC.KeepAlive(grouped.Group); GC.KeepAlive(publisher);
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static (WeakReference<DrawingDataGrid> Grid, DrawingDataGridGroup Group) AbandonGroupedGrid()
    {
        var grid = new DrawingDataGrid { Theme = null, ItemsSource = new[] { 1, 2, 3 } };
        grid.GroupBy(new[] { new DrawingDataGridGroupDescription(new DrawingDataGridValueAccessor<int, int>(static item => item % 2)) });
        return (new(grid), grid.Groups[0]);
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference<EventSink> AbandonEventSink(Publisher publisher) => new(new EventSink(publisher));
    private sealed class Publisher
    {
        private EventHandler<EventArgs>? _changed;
        public int Subscribers;
        public event EventHandler<EventArgs> Changed
        { add { Subscribers++; _changed += value; } remove { Subscribers--; _changed -= value; } }
        public void Publish() => _changed?.Invoke(this, EventArgs.Empty);
    }
    private sealed class EventSink : IDisposable
    {
        private readonly IDisposable _lease;
        public int Calls;
        public EventSink(Publisher publisher) => _lease = new WeakEventSubscription<Publisher, EventSink, EventArgs>(
            publisher, this, static (source, handler) => source.Changed += handler,
            static (source, handler) => source.Changed -= handler, static (sink, _, _) => sink.Calls++);
        public void Dispose() => _lease.Dispose();
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference<Listener> AbandonBinding(Source source) => new(new Listener(source));
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference<DrawingDataGridRow> AbandonRow(DrawingDataGrid grid, Source source)
    { var row = new DrawingDataGridRow { Theme = null }; row.Bind(grid, 0, source); return new(row); }
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference<DrawingDataGrid> AbandonGrid(ObservableCollection<object> source, DrawingDataGridColumn column)
    { var grid = new DrawingDataGrid { Theme = null, ItemsSource = source }; grid.Columns.Add(column); return new(grid); }
    private static void Collect()
    { GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect(); }
    private sealed class Listener : IDisposable
    {
        private readonly IDisposable _lease;
        public int Calls;
        public Listener(Source source) => _lease = DrawingSourcePropertyObserver.Attach(source, "Value", Changed);
        private void Changed() => Calls++;
        public void Dispose() => _lease.Dispose();
    }
    private sealed class Source : INotifyPropertyChanged
    {
        private string _value = "Initial";
        public string Value { get => _value; set { _value = value; Publish("Value"); } }
        private PropertyChangedEventHandler? _changed;
        public int Subscribers;
        public event PropertyChangedEventHandler? PropertyChanged
        {
            add { Subscribers++; _changed += value; }
            remove { Subscribers--; _changed -= value; }
        }
        public void Publish(string? name) => _changed?.Invoke(this, new(name));
        public void PublishWithNullSender(string? name) => _changed?.Invoke(null, new(name));
        public void SetSilently(string value) => _value = value;
    }

    [TestCategory("Performance")]
    [TestMethod]
    public void SubscriptionChurnAllocatesLinearlyAndSharesOneSourceHandler()
    {
        var source = new Source();
        DrawingSourcePropertyObserver.Attach(source, "Value", static () => { }).Dispose();
        var leases = new IDisposable[1000];
        var bytes = GC.GetAllocatedBytesForCurrentThread();
        for (var index = 0; index < leases.Length; index++)
            leases[index] = DrawingSourcePropertyObserver.Attach(source, "Value", static () => { });
        Assert.AreEqual(1, source.Subscribers);
        for (var index = leases.Length - 1; index >= 0; index--) leases[index].Dispose();
        var allocated = GC.GetAllocatedBytesForCurrentThread() - bytes;
        Assert.AreEqual(0, source.Subscribers);
        Assert.IsTrue(allocated < 300_000, $"Subscription setup/retirement must not copy quadratic arrays: {allocated}B.");
    }

    [TestMethod]
    public void NamedAndWildcardSnapshotsPreserveOrderDuringReentrantMutation()
    {
        var source = new Source(); var calls = new List<string>();
        IDisposable? removed = null, added = null;
        using var first = DrawingSourcePropertyObserver.Attach(source, "Value", () =>
        {
            calls.Add("first");
            removed!.Dispose();
            added ??= DrawingSourcePropertyObserver.Attach(source, "Value", () => calls.Add("added"));
        });
        using var wildcard = DrawingSourcePropertyObserver.Attach(source, null, () => calls.Add("wildcard"));
        removed = DrawingSourcePropertyObserver.Attach(source, "Value", () => calls.Add("removed"));
        using var other = DrawingSourcePropertyObserver.Attach(source, "Other", () => calls.Add("other"));
        try
        {
            source.Publish("Value");
            CollectionAssert.AreEqual(new[] { "first", "wildcard" }, calls);
            calls.Clear(); source.Publish("Value");
            CollectionAssert.AreEqual(new[] { "first", "wildcard", "added" }, calls);
            calls.Clear(); source.Publish(null);
            CollectionAssert.AreEqual(new[] { "first", "wildcard", "other", "added" }, calls);
            calls.Clear(); source.Publish("Missing");
            CollectionAssert.AreEqual(new[] { "wildcard" }, calls);
        }
        finally { removed.Dispose(); added?.Dispose(); }
    }

    [TestMethod]
    public void NestedNotificationsSeeNewRegistrationsButOuterSnapshotDoesNot()
    {
        var source = new Source(); var calls = new List<string>(); var nested = false;
        IDisposable? added = null;
        using var first = DrawingSourcePropertyObserver.Attach(source, "Value", () =>
        {
            calls.Add(nested ? "inner-first" : "outer-first");
            if (nested) return;
            added = DrawingSourcePropertyObserver.Attach(source, "Value", () => calls.Add("added"));
            nested = true;
            try { source.Publish("Value"); } finally { nested = false; }
        });
        using var second = DrawingSourcePropertyObserver.Attach(source, "Value", () => calls.Add(nested ? "inner-second" : "outer-second"));
        try
        {
            source.Publish("Value");
            CollectionAssert.AreEqual(new[] { "outer-first", "inner-first", "inner-second", "added", "outer-second" }, calls);
        }
        finally { added?.Dispose(); }
    }
}
