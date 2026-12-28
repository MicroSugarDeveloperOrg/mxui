using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingRoutedEventContractTests
{
    private sealed class LeafPanel : DrawingPanel { }

    private static DrawingRoutedEvent<DrawingRoutedEventArgs> Event(DrawingRoutingStrategy strategy)
        => DrawingRoutedEvent.Register<DrawingRoutedEventArgs>(Guid.NewGuid().ToString("N"),
            typeof(IDrawingElement), strategy);

    [TestMethod]
    public void DirectTunnelAndBubbleFollowVisualTreeAndPreserveOriginalSource()
    {
        using var root = new DrawingPanel();
        using var middle = new DrawingPanel();
        using var leaf = new DrawingPanel();
        root.Children.Add(middle);
        middle.Children.Add(leaf);

        foreach (var (strategy, expected) in new[]
        {
            (DrawingRoutingStrategy.Direct, "leaf"),
            (DrawingRoutingStrategy.Tunnel, "root,middle,leaf"),
            (DrawingRoutingStrategy.Bubble, "leaf,middle,root")
        })
        {
            var routedEvent = Event(strategy);
            var calls = new List<string>();
            using var rootHandler = DrawingTree.AddHandler(root, routedEvent, (sender, args) =>
            {
                Assert.AreSame(root, sender);
                Assert.AreSame(root, args.Source);
                Assert.AreSame(leaf, args.OriginalSource);
                calls.Add("root");
            });
            using var middleHandler = DrawingTree.AddHandler(middle, routedEvent, (_, args) =>
            {
                Assert.AreSame(middle, args.Source);
                calls.Add("middle");
            });
            using var leafHandler = DrawingTree.AddHandler(leaf, routedEvent, (_, args) =>
            {
                Assert.AreSame(leaf, args.Source);
                calls.Add("leaf");
            });
            var eventArgs = new DrawingRoutedEventArgs();

            DrawingTree.RaiseEvent(leaf, routedEvent, eventArgs);

            Assert.AreEqual(expected, string.Join(",", calls));
            Assert.AreSame(routedEvent, eventArgs.RoutedEvent);
            Assert.ThrowsExactly<InvalidOperationException>(() => DrawingTree.RaiseEvent(leaf, routedEvent, eventArgs));
        }
    }

    [TestMethod]
    public void TunnelBubbleEventsTunnelThenBubbleAndHandlersChooseTheirPhases()
    {
        using var root = new DrawingPanel(); using var middle = new DrawingPanel(); using var leaf = new DrawingPanel();
        root.Children.Add(middle); middle.Children.Add(leaf);
        var routedEvent = Event(DrawingRoutingStrategy.Tunnel | DrawingRoutingStrategy.Bubble);
        var calls = new List<string>();
        using var rootTunnel = DrawingTree.AddHandler(root, routedEvent, (_, args) => calls.Add("root:" + args.Route), DrawingRoutingStrategy.Tunnel);
        using var leafTunnel = DrawingTree.AddHandler(leaf, routedEvent, (_, args) => calls.Add("leaf:" + args.Route), DrawingRoutingStrategy.Tunnel);
        using var leafBubble = DrawingTree.AddHandler(leaf, routedEvent, (_, args) => calls.Add("leaf:" + args.Route));
        using var middleBoth = DrawingTree.AddHandler(middle, routedEvent, (_, args) => calls.Add("middle:" + args.Route), DrawingRoutingStrategy.Tunnel | DrawingRoutingStrategy.Bubble);
        using var rootBubble = DrawingTree.AddHandler(root, routedEvent, (_, args) => calls.Add("root:" + args.Route));
        DrawingTree.RaiseEvent(leaf, routedEvent, new DrawingRoutedEventArgs());
        Assert.AreEqual("root:Tunnel,middle:Tunnel,leaf:Tunnel,leaf:Bubble,middle:Bubble,root:Bubble", string.Join(",", calls));

        // Handled in the tunnel phase: later handlers, including the bubble phase, only run with handledEventsToo.
        calls.Clear();
        using var stop = DrawingTree.AddHandler(middle, routedEvent, (_, args) => { if (args.Route == DrawingRoutingStrategy.Tunnel) args.Handled = true; }, DrawingRoutingStrategy.Tunnel);
        using var seen = DrawingTree.AddHandler(root, routedEvent, (_, args) => calls.Add("root-too:" + args.Route), DrawingRoutingStrategy.Bubble, handledEventsToo: true);
        DrawingTree.RaiseEvent(leaf, routedEvent, new DrawingRoutedEventArgs());
        Assert.AreEqual("root:Tunnel,middle:Tunnel,root-too:Bubble", string.Join(",", calls));

        // One phase at a time, for hosts that run defaults in between.
        calls.Clear();
        DrawingTree.RaiseEvent(leaf, routedEvent, new DrawingRoutedEventArgs(), DrawingRoutingStrategy.Bubble);
        Assert.AreEqual("leaf:Bubble,middle:Bubble,root:Bubble,root-too:Bubble", string.Join(",", calls));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => DrawingTree.RaiseEvent(leaf, Event(DrawingRoutingStrategy.Bubble), new DrawingRoutedEventArgs(), DrawingRoutingStrategy.Tunnel));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Event(DrawingRoutingStrategy.Direct | DrawingRoutingStrategy.Bubble));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => DrawingTree.AddHandler(leaf, routedEvent, (_, _) => { }, 0));
    }

    [TestMethod]
    public void ClassHandlersRunMostSpecificFirstAndHandledEventsTooStillRuns()
    {
        using var leaf = new LeafPanel();
        var routedEvent = Event(DrawingRoutingStrategy.Direct);
        var calls = new List<string>();
        using var baseClass = DrawingTree.RegisterClassHandler<DrawingElement, DrawingRoutedEventArgs>(
            routedEvent, (_, _) => calls.Add("base"));
        using var leafClass = DrawingTree.RegisterClassHandler<LeafPanel, DrawingRoutedEventArgs>(
            routedEvent, (_, args) => { calls.Add("leaf-class"); args.Handled = true; });
        using var handledClass = DrawingTree.RegisterClassHandler<DrawingElement, DrawingRoutedEventArgs>(
            routedEvent, (_, _) => calls.Add("handled-class"), handledEventsToo: true);
        using var normal = DrawingTree.AddHandler(leaf, routedEvent, (_, _) => calls.Add("normal"));
        using var handledInstance = DrawingTree.AddHandler(leaf, routedEvent,
            (_, _) => calls.Add("handled-instance"), handledEventsToo: true);

        DrawingTree.RaiseEvent(leaf, routedEvent, new DrawingRoutedEventArgs());

        CollectionAssert.AreEqual(new[] { "leaf-class", "handled-class", "handled-instance" }, calls);
        handledInstance.Dispose();
        leafClass.Dispose();
        calls.Clear();
        DrawingTree.RaiseEvent(leaf, routedEvent, new DrawingRoutedEventArgs());
        CollectionAssert.AreEqual(new[] { "base", "handled-class", "normal" }, calls);
    }

    [TestMethod]
    public void ThrowingHandlersDoNotSkipRemainingRouteAndErrorsAggregate()
    {
        using var root = new DrawingPanel();
        using var child = new DrawingPanel();
        root.Children.Add(child);
        var routedEvent = Event(DrawingRoutingStrategy.Bubble);
        var calls = new List<string>();
        using var first = DrawingTree.AddHandler(child, routedEvent, (_, _) => throw new InvalidOperationException("first"));
        using var second = DrawingTree.AddHandler(child, routedEvent, (_, _) => calls.Add("child-after-error"));
        using var third = DrawingTree.AddHandler(root, routedEvent, (_, _) => throw new ArgumentException("second"));
        using var fourth = DrawingTree.AddHandler(root, routedEvent, (_, _) => calls.Add("root-after-error"));

        var error = Assert.ThrowsExactly<AggregateException>(
            () => DrawingTree.RaiseEvent(child, routedEvent, new DrawingRoutedEventArgs()));

        CollectionAssert.AreEqual(new[] { "child-after-error", "root-after-error" }, calls);
        Assert.AreEqual(2, error.InnerExceptions.Count);
        Assert.IsInstanceOfType<InvalidOperationException>(error.InnerExceptions[0]);
        Assert.IsInstanceOfType<ArgumentException>(error.InnerExceptions[1]);
    }

    [TestMethod]
    public void ReparentDuringBubbleStopsStaleAncestors()
    {
        using var oldRoot = new DrawingPanel();
        using var oldParent = new DrawingPanel();
        using var newRoot = new DrawingPanel();
        using var leaf = new DrawingPanel();
        oldRoot.Children.Add(oldParent);
        oldParent.Children.Add(leaf);
        var routedEvent = Event(DrawingRoutingStrategy.Bubble);
        var calls = new List<string>();
        using var leafHandler = DrawingTree.AddHandler(leaf, routedEvent, (_, _) =>
        {
            calls.Add("leaf");
            DrawingTree.MoveVisual(leaf, newRoot.Children, 0);
        });
        using var oldParentHandler = DrawingTree.AddHandler(oldParent, routedEvent, (_, _) => calls.Add("old-parent"));
        using var oldRootHandler = DrawingTree.AddHandler(oldRoot, routedEvent, (_, _) => calls.Add("old-root"));
        using var newRootHandler = DrawingTree.AddHandler(newRoot, routedEvent, (_, _) => calls.Add("new-root"));

        DrawingTree.RaiseEvent(leaf, routedEvent, new DrawingRoutedEventArgs());

        CollectionAssert.AreEqual(new[] { "leaf" }, calls);
        Assert.AreSame(newRoot, leaf.VisualParent);
    }

    [TestMethod]
    public void TunnelStopsWhenAnEdgeChangesBeforeItsNextNode()
    {
        using var root = new DrawingPanel();
        using var newRoot = new DrawingPanel();
        using var middle = new DrawingPanel();
        using var leaf = new DrawingPanel();
        root.Children.Add(middle);
        middle.Children.Add(leaf);
        var routedEvent = Event(DrawingRoutingStrategy.Tunnel);
        var calls = new List<string>();
        using var rootHandler = DrawingTree.AddHandler(root, routedEvent, (_, _) =>
        {
            calls.Add("root");
            DrawingTree.MoveVisual(middle, newRoot.Children, 0);
        });
        using var middleHandler = DrawingTree.AddHandler(middle, routedEvent, (_, _) => calls.Add("middle"));
        using var leafHandler = DrawingTree.AddHandler(leaf, routedEvent, (_, _) => calls.Add("leaf"));

        DrawingTree.RaiseEvent(leaf, routedEvent, new DrawingRoutedEventArgs());

        CollectionAssert.AreEqual(new[] { "root" }, calls);
    }

    [TestMethod]
    public void RemoveAndReattachToSameParentStillInvalidatesTheOldRoute()
    {
        using var root = new DrawingPanel();
        using var child = new DrawingPanel();
        root.Children.Add(child);
        var routedEvent = Event(DrawingRoutingStrategy.Bubble);
        var calls = new List<string>();
        using var childHandler = DrawingTree.AddHandler(child, routedEvent, (_, _) =>
        {
            calls.Add("child");
            root.Children.Remove(child);
            root.Children.Add(child);
        });
        using var rootHandler = DrawingTree.AddHandler(root, routedEvent, (_, _) => calls.Add("root"));

        DrawingTree.RaiseEvent(child, routedEvent, new DrawingRoutedEventArgs());

        CollectionAssert.AreEqual(new[] { "child" }, calls);
        Assert.AreSame(root, child.VisualParent);
    }
}
