using MicroSugar.Mxui.DrawControls;
using System.Runtime.CompilerServices;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class DrawingStyleInputObserverTests
{
    private sealed class Source : IStyleable
    {
        private EventHandler? _changed;
        internal int Added, Removed;
        public event EventHandler? StyleChanged
        { add { Added++; _changed += value; } remove { Removed++; _changed -= value; } }
        public string? StyleId { get; set; }
        public Type StyleKey => typeof(DrawingPanel);
        public ICollection<string> StyleClasses { get; } = new List<string>();
        public IReadOnlyCollection<string> StyleStates => Array.Empty<string>();
        public IStyleable? StyleParent => null;
        internal void Raise(EventArgs args) => _changed?.Invoke(this, args);
    }

    [TestMethod]
    public void SharedSourcePreservesArgumentsAndReentrantLeaseOrder()
    {
        var source = new Source(); var args = new EventArgs(); var calls = new List<string>();
        IDisposable? second = null, later = null;
        using var first = DrawingStyleInputObserver.Attach(source, (sender, actual) =>
        {
            Assert.AreSame(source, sender); Assert.AreSame(args, actual); calls.Add("first");
            second!.Dispose();
            later ??= DrawingStyleInputObserver.Attach(source, (_, _) => calls.Add("later"));
        });
        second = DrawingStyleInputObserver.Attach(source, (_, _) => calls.Add("retired"));
        try
        {
            Assert.AreEqual(1, source.Added);
            source.Raise(args); CollectionAssert.AreEqual(new[] { "first" }, calls);
            source.Raise(args); CollectionAssert.AreEqual(new[] { "first", "first", "later" }, calls);
        }
        finally { first.Dispose(); second.Dispose(); later?.Dispose(); }
        Assert.AreEqual(1, source.Removed, "The last live lease detaches the only source handler.");
    }

    [TestMethod]
    public void CallbackFailureRetainsTheSourcesEventExceptionBehavior()
    {
        var source = new Source(); var failure = new InvalidOperationException("style callback"); var later = 0;
        using var first = DrawingStyleInputObserver.Attach(source, (_, _) => throw failure);
        using var second = DrawingStyleInputObserver.Attach(source, (_, _) => later++);
        Assert.AreSame(failure, Assert.ThrowsExactly<InvalidOperationException>(() => source.Raise(EventArgs.Empty)));
        Assert.AreEqual(0, later);
        first.Dispose(); source.Raise(EventArgs.Empty); Assert.AreEqual(1, later);
    }

    [TestMethod]
    public void LiveAncestorDoesNotKeepAnAbandonedConsumerAlive()
    {
        var source = new Source(); var receiver = AbandonConsumer(source);
        GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
        Assert.IsFalse(receiver.IsAlive, "The long-lived source owns only weak leases.");
        source.Raise(EventArgs.Empty);
        Assert.AreEqual(1, source.Removed, "A notification prunes the abandoned last observer.");
        GC.KeepAlive(source);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference AbandonConsumer(Source source)
    {
        var consumer = new DrawingPanel { Theme = null };
        _ = DrawingStyleInputObserver.Attach(source, (_, _) => consumer.InvalidateVisual());
        return new WeakReference(consumer);
    }
}