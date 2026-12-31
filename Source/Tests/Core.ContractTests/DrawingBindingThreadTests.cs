using System.Collections.Concurrent;
using MicroSugar.Mxui.DrawControls;
using Row = MicroSugar.Mxui.ContractTests.DrawingDataGridContractTests.Row;

namespace MicroSugar.Mxui.ContractTests;

[TestClass, DoNotParallelize]
public class DrawingBindingThreadTests
{
    private sealed class QueueDispatcher : MxuiDispatcherBase
    {
        private readonly int _owner = Environment.CurrentManagedThreadId;
        private readonly ConcurrentQueue<Action> _pending = new();
        public override bool IsInvokeRequired => Environment.CurrentManagedThreadId != _owner;
        protected override void Post(Action action) => _pending.Enqueue(action);
        public void Drain()
        {
            while (_pending.TryDequeue(out var action)) action();
        }
    }

    private readonly QueueDispatcher _ui = new();
    private IMxuiApplication? _previous;

    [TestInitialize]
    public void Start()
    {
        _previous = MxuiApplication.SharedApplication;
        MxuiApplication.SharedApplication = null!;
        TestAppContext.EnsureInitialized().AttachDispatcherProvider(_ui);
    }

    [TestCleanup]
    public void Restore() => MxuiApplication.SharedApplication = _previous!;

    private static void Worker(Action change)
    {
        var task = Task.Factory.StartNew(change, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
        Assert.IsTrue(task.Wait(TimeSpan.FromSeconds(5)), "Publishing an update must not wait for the UI.");
    }

    private static DrawingBindingPathSegment Name() => new(typeof(Row), o => ((Row)o).Name, nameof(Row.Name));
    private static DrawingBindingPathSegment Child() => new(typeof(Row), o => ((Row)o).Child, nameof(Row.Child));

    [TestMethod]
    public void PendingNotificationDoesNotFollowAReplacementSubscription()
    {
        var model = new Row();
        var seen = new List<string>();
        using var removed = DrawingSourcePropertyObserver.Attach(model, nameof(Row.Name), () => seen.Add("removed"));
        using var active = DrawingSourcePropertyObserver.Attach(model, _ => seen.Add(model.Name));
        Worker(() => model.Name = "queued");
        removed.Dispose();
        using var replacement = DrawingSourcePropertyObserver.Attach(model, nameof(Row.Name), () => seen.Add("replacement"));
        Assert.AreEqual(0, seen.Count);
        _ui.Drain();
        CollectionAssert.AreEqual(new[] { "queued" }, seen);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void PathReadsLatestOnUiAndUiWritesStaySynchronous(bool multi)
    {
        var leaf = new Row { Name = "initial" };
        var parent = new Row { Name = "prefix", Child = leaf };
        using var label = new DrawingTextBlock { DataContext = parent };
        if (multi)
            label.SetBinding(DrawingTextBlock.TextProperty, new DrawingMultiBinding(null, null, "{0}/{1}", false, null, false, null,
                new DrawingMultiBindingChild(null, Name()), new DrawingMultiBindingChild(null, Child(), Name())));
        else label.SetDataContextBinding(DrawingTextBlock.TextProperty, Child(), Name());
        var prefix = multi ? "prefix/" : "";
        Worker(() => { for (var i = 1; i <= 100; i++) leaf.Name = i.ToString(); });
        Assert.AreEqual(prefix + "initial", label.Text);
        _ui.Drain();
        Assert.AreEqual(prefix + "100", label.Text);
        Worker(() => leaf.Name = "queued");
        leaf.Name = "first";
        Assert.AreEqual(prefix + "first", label.Text);
        leaf.Name = "second";
        Assert.AreEqual(prefix + "second", label.Text);
        _ui.Drain();
        Assert.AreEqual(prefix + "second", label.Text);
    }

    [TestMethod]
    public void RemovedPageDoesNotReceiveQueuedUpdates()
    {
        var model = new Row { Name = "initial" };
        using var page = new DrawingStack { DataContext = model };
        using var label = new DrawingTextBlock();
        label.SetDataContextBinding(DrawingTextBlock.TextProperty, Name());
        page.Children.Add(label);
        Assert.AreEqual("initial", label.Text);
        Worker(() => model.Name = "queued");
        Assert.AreEqual("initial", label.Text);
        page.Children.Remove(label);
        Assert.AreEqual(0, model.Subscribers);
        var detached = label.Text;
        _ui.Drain();
        Assert.AreEqual(detached, label.Text);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void RowAndNestedCellRefreshOnUi(bool nested)
    {
        var model = new Row { Name = "initial" };
        var row = nested ? new Row { Child = model } : model;
        using var mounted = new DrawingDataGridContractTests.Mounted(new[] { row }, 1);
        if (nested)
            mounted.Grid.Columns[0].Binding = new DrawingDataGridValueAccessor<Row, string?>(r => r.Child?.Name, propertyName: nameof(Row.Child),
                path: new DrawingDataGridBindingPathSegment[] { new(nameof(Row.Child), o => ((Row)o).Child), new(nameof(Row.Name), o => ((Row)o).Name) });
        var cell = mounted.Part.FindCell(0, 0)!;
        Worker(() => model.Name = "new");
        Assert.AreEqual("initial", cell.DisplayText);
        _ui.Drain();
        Assert.AreEqual("new", cell.DisplayText);
    }
}
