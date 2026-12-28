using System.Collections;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingItemsControlContractTests
{
    private sealed class IndexedOnlyList : IList
    {
        private readonly int _count;
        public IndexedOnlyList(int count = 1_000_000) => _count = count;
        public int Count => _count;
        public object? this[int index]
        {
            get => index >= 0 && index < Count ? index : throw new ArgumentOutOfRangeException(nameof(index));
            set => throw new NotSupportedException();
        }
        public bool IsReadOnly => true;
        public bool IsFixedSize => true;
        public bool IsSynchronized => false;
        public object SyncRoot => this;
        public IEnumerator GetEnumerator() => throw new InvalidOperationException("The source must not be enumerated.");
        public void CopyTo(Array array, int index) => throw new NotSupportedException();
        public int Add(object? value) => throw new NotSupportedException();
        public void Clear() => throw new NotSupportedException();
        public bool Contains(object? value) => throw new NotSupportedException();
        public int IndexOf(object? value) => throw new NotSupportedException();
        public void Insert(int index, object? value) => throw new NotSupportedException();
        public void Remove(object? value) => throw new NotSupportedException();
        public void RemoveAt(int index) => throw new NotSupportedException();
    }

    private sealed class RangeCollection<T> : ObservableCollection<T>
    {
        public RangeCollection(IEnumerable<T> items) : base(items) { }

        public void MoveRange(int oldIndex, int newIndex, int count)
        {
            CheckReentrancy();
            var moved = Items.Skip(oldIndex).Take(count).ToArray();
            for (var index = 0; index < count; index++) Items.RemoveAt(oldIndex);
            for (var index = 0; index < count; index++) Items.Insert(newIndex + index, moved[index]);
            OnCollectionChanged(new NotifyCollectionChangedEventArgs(
                NotifyCollectionChangedAction.Move, moved, newIndex, oldIndex));
        }
    }

    [TestMethod]
    public void ObservableSourcePreservesUnaffectedContainersAndNeverOwnsDataItems()
    {
        using var borrowed = new DrawingButton();
        var items = new ObservableCollection<object> { borrowed, "second" };
        var generated = new List<DrawingButton>();
        using var control = new DrawingItemsControl
        {
            ItemTemplate = new DrawingDataTemplate(item =>
            {
                var view = new DrawingButton { Content = item?.ToString() };
                generated.Add(view);
                return view;
            }),
            ItemsSource = items
        };
        Assert.AreEqual(2, control.ItemContainers.Count);
        Assert.AreEqual(2, control.Children.Count);
        Assert.AreSame(borrowed, control.ItemContainers[0].Item);
        Assert.AreSame(borrowed, control.ItemContainers[0].DataContext);
        Assert.AreSame(control.ItemContainers[0], generated[0].TemplatedParent);
        Assert.AreSame(borrowed, generated[0].DataContext);
        var oldContainer = control.ItemContainers[0];

        items.Add("third");
        Assert.AreEqual(3, control.ItemContainers.Count);
        Assert.AreSame(oldContainer, control.ItemContainers[0]);
        Assert.IsFalse(generated[0].IsDisposed);
        Assert.IsFalse(borrowed.IsDisposed);
        Assert.IsNull(borrowed.VisualParent);
        Assert.IsNull(borrowed.LogicalParent);

        items.RemoveAt(0);
        Assert.AreEqual(2, control.ItemContainers.Count);
        Assert.IsTrue(oldContainer.IsDisposed);
        Assert.IsTrue(generated[0].IsDisposed);
        Assert.AreEqual("second", control.ItemContainers[0].Item);
        Assert.IsFalse(borrowed.IsDisposed);
    }

    [TestMethod]
    public void FactoryFailureLeavesOldContainersUntilSuccessfulRefresh()
    {
        var items = new ObservableCollection<int> { 1, 2 };
        var fail = false;
        using var control = new DrawingItemsControl
        {
            ItemTemplate = new DrawingDataTemplate(item =>
            {
                if (fail && (int)item! == 3) throw new InvalidOperationException("factory failure");
                return new DrawingButton();
            }),
            ItemsSource = items
        };
        var original = control.ItemContainers.ToArray();
        fail = true;
        Assert.ThrowsExactly<InvalidOperationException>(() => items.Add(3));
        CollectionAssert.AreEqual(original, control.ItemContainers.ToArray());
        Assert.IsFalse(original[0].IsDisposed);
        fail = false;
        control.RefreshItems();
        Assert.AreEqual(3, control.ItemContainers.Count);
        Assert.IsTrue(original[0].IsDisposed);
    }

    [TestMethod]
    public void SwappingSourceAndDisposingControlReleaseGeneratedViewsOnly()
    {
        var oldItems = new ObservableCollection<string> { "old" };
        var newItems = new ObservableCollection<string> { "new" };
        var generated = new List<DrawingButton>();
        var control = new DrawingItemsControl
        {
            ItemTemplate = new DrawingDataTemplate(_ =>
            {
                var view = new DrawingButton();
                generated.Add(view);
                return view;
            }),
            ItemsSource = oldItems
        };
        control.ItemsSource = newItems;
        var count = generated.Count;
        oldItems.Add("ignored");
        Assert.AreEqual(count, generated.Count);
        Assert.AreEqual(1, control.ItemContainers.Count);
        control.Dispose();
        Assert.IsTrue(generated.All(view => view.IsDisposed));
    }

    [TestMethod]
    public void TemplateCannotClaimBorrowedDrawingItemAsOwnedVisual()
    {
        using var item = new DrawingButton();
        using var control = new DrawingItemsControl
        {
            ItemTemplate = new DrawingDataTemplate(data => (IDrawingElement)data!)
        };
        Assert.ThrowsExactly<InvalidOperationException>(() => control.ItemsSource = new[] { item });
        Assert.IsFalse(item.IsDisposed);
        Assert.IsNull(item.VisualParent);
        Assert.AreEqual(0, control.ItemContainers.Count);
    }

    [TestMethod]
    public void MoveAndReplaceKeepUnrelatedContainerIdentity()
    {
        var items = new ObservableCollection<string> { "a", "b", "c" };
        using var control = new DrawingItemsControl
        {
            ItemTemplate = new DrawingDataTemplate(item => new DrawingButton { Content = item?.ToString() }),
            ItemsSource = items
        };
        var a = control.ItemContainers[0];
        var b = control.ItemContainers[1];
        var c = control.ItemContainers[2];
        EventHandler consistent = (_, _) => CollectionAssert.AreEqual(
            control.ItemContainers.Cast<IDrawingElement>().ToArray(), control.Children.ToArray());
        control.Children.ContentsChanged += consistent;
        items.Move(0, 2);
        CollectionAssert.AreEqual(new[] { b, c, a }, control.ItemContainers.ToArray());
        CollectionAssert.AreEqual(new IDrawingElement[] { b, c, a }, control.Children.ToArray());
        Assert.IsFalse(a.IsDisposed);
        items[1] = "replacement";
        Assert.AreSame(b, control.ItemContainers[0]);
        Assert.AreSame(a, control.ItemContainers[2]);
        Assert.IsTrue(c.IsDisposed);
        Assert.AreEqual("replacement", control.ItemContainers[1].Item);
        control.Children.ContentsChanged -= consistent;
        items.Clear();
        Assert.AreEqual(0, control.ItemContainers.Count);
        Assert.IsTrue(a.IsDisposed);
        Assert.IsTrue(b.IsDisposed);
    }

    [TestMethod]
    public void RangeMovesKeepEveryContainerAndVisualOrder()
    {
        var items = new RangeCollection<string>(new[] { "a", "b", "c", "d", "e", "f" });
        using var control = new DrawingItemsControl
        {
            ItemTemplate = new DrawingDataTemplate(item => new DrawingButton { Content = item?.ToString() }),
            ItemsSource = items
        };
        var original = control.ItemContainers.ToArray();
        var notifications = 0;
        EventHandler consistent = (_, _) =>
        {
            notifications++;
            CollectionAssert.AreEqual(control.ItemContainers.Cast<IDrawingElement>().ToArray(), control.Children.ToArray());
        };
        control.Children.ContentsChanged += consistent;
        items.MoveRange(1, 4, 2);
        CollectionAssert.AreEqual(new[] { original[0], original[3], original[4], original[5], original[1], original[2] },
            control.ItemContainers.ToArray());
        items.MoveRange(4, 1, 2);
        CollectionAssert.AreEqual(original, control.ItemContainers.ToArray());
        items.MoveRange(1, 2, 3);
        CollectionAssert.AreEqual(new[] { original[0], original[4], original[1], original[2], original[3], original[5] },
            control.ItemContainers.ToArray());
        Assert.IsTrue(notifications > 0);
        Assert.IsTrue(original.All(container => !container.IsDisposed));
        control.Children.ContentsChanged -= consistent;
    }

    [TestMethod]
    public void RangeMoveCompletesAfterCommittedNotificationFailures()
    {
        var items = new RangeCollection<string>(new[] { "a", "b", "c", "d" });
        using var control = new DrawingItemsControl
        {
            ItemTemplate = new DrawingDataTemplate(_ => new DrawingButton()),
            ItemsSource = items
        };
        var original = control.ItemContainers.ToArray();
        EventHandler throwing = (_, _) => throw new InvalidOperationException("notification failed");
        control.Children.ContentsChanged += throwing;
        Assert.ThrowsExactly<AggregateException>(() => items.MoveRange(1, 2, 2));
        control.Children.ContentsChanged -= throwing;
        CollectionAssert.AreEqual(new[] { original[0], original[3], original[1], original[2] },
            control.ItemContainers.ToArray());
        CollectionAssert.AreEqual(control.ItemContainers.Cast<IDrawingElement>().ToArray(), control.Children.ToArray());
        Assert.IsTrue(original.All(container => !container.IsDisposed));
    }

    [TestMethod]
    public void RealizationWindowBuildsOnlyRequestedItemsAndRetainsOverlap()
    {
        var builds = 0;
        using var control = new DrawingItemsControl();
        control.SetRealizationWindow(2, 3);
        control.ItemTemplate = new DrawingDataTemplate(_ =>
        { builds++; return new DrawingButton(); });
        control.ItemsSource = Enumerable.Range(0, int.MaxValue);
        Assert.AreEqual(3, builds);
        CollectionAssert.AreEqual(new object?[] { 2, 3, 4 },
            control.ItemContainers.Select(container => container.Item).ToArray());
        var original = control.ItemContainers.ToArray();

        control.SetRealizationWindow(3, 3);
        Assert.AreEqual(4, builds);
        Assert.IsTrue(original[0].IsDisposed);
        Assert.AreSame(original[1], control.ItemContainers[0]);
        Assert.AreSame(original[2], control.ItemContainers[1]);
        CollectionAssert.AreEqual(new object?[] { 3, 4, 5 },
            control.ItemContainers.Select(container => container.Item).ToArray());
        Assert.AreEqual(3, control.Children.Count);

        control.SetRealizationWindow(3, 0);
        Assert.AreEqual(0, control.ItemContainers.Count);
        Assert.IsTrue(original[1].IsDisposed);
        Assert.IsTrue(original[2].IsDisposed);
    }

    [TestMethod]
    public void WindowFactoryFailureLeavesPreviousWindowAndSourceChangeRefreshesOnlyWindow()
    {
        var items = new ObservableCollection<int>(Enumerable.Range(0, 8));
        var fail = false;
        using var control = new DrawingItemsControl();
        control.SetRealizationWindow(1, 2);
        control.ItemTemplate = new DrawingDataTemplate(item =>
        {
            if (fail && (int)item! == 4) throw new InvalidOperationException("window factory failure");
            return new DrawingButton();
        });
        control.ItemsSource = items;
        var old = control.ItemContainers.ToArray();
        fail = true;
        Assert.ThrowsExactly<InvalidOperationException>(() => control.SetRealizationWindow(3, 2));
        Assert.AreEqual(1, control.RealizationStart);
        CollectionAssert.AreEqual(old, control.ItemContainers.ToArray());
        Assert.IsFalse(old[0].IsDisposed);
        fail = false;
        items.Insert(0, -1);
        Assert.AreEqual(2, control.ItemContainers.Count);
        CollectionAssert.AreEqual(new object?[] { 0, 1 },
            control.ItemContainers.Select(container => container.Item).ToArray());
        Assert.IsTrue(old[0].IsDisposed);
    }

    [TestMethod]
    public void FixedExtentViewportMapsOffsetToContainersAndPreservesOverlap()
    {
        var items = new ObservableCollection<int>(Enumerable.Range(0, 100));
        var builds = 0;
        using var control = new DrawingVirtualizingItemsControl
        {
            ItemTemplate = new DrawingDataTemplate(item =>
            {
                builds++;
                return new DrawingButton { Content = item?.ToString() };
            }),
            ItemsSource = items
        };
        Assert.AreEqual(0, builds);
        control.SetViewport(50, 25, 10);
        Assert.AreEqual(4, control.RealizationStart);
        Assert.AreEqual(5, control.ItemContainers.Count);
        Assert.AreEqual(1000, control.TotalExtent);
        Assert.AreEqual(50, control.VerticalOffset);
        control.Arrange(new Rect(0, 0, 100, 25));
        Assert.AreEqual(-10, control.ItemContainers[0].LayoutRect.Y);
        Assert.AreEqual(0, control.ItemContainers[1].LayoutRect.Y);
        var retained = control.ItemContainers[1];

        control.SetViewport(60, 25, 10);
        Assert.AreSame(retained, control.ItemContainers[0]);
        Assert.AreEqual(6, builds);
        control.UpdateLayout();
        Assert.AreEqual(-10, control.ItemContainers[0].LayoutRect.Y);

        control.SetViewport(9999, 25, 10, 0);
        Assert.AreEqual(975, control.VerticalOffset);
        Assert.AreEqual(97, control.RealizationStart);
        Assert.AreEqual(3, control.ItemContainers.Count);
        items.RemoveAt(99);
        Assert.AreEqual(990, control.TotalExtent);
        Assert.AreEqual(965, control.VerticalOffset);
        Assert.AreEqual(96, control.RealizationStart);
        CollectionAssert.AreEqual(new object?[] { 96, 97, 98 },
            control.ItemContainers.Select(container => container.Item).ToArray());

        control.ItemsSource = new ObservableCollection<int>(Enumerable.Range(0, 5));
        Assert.AreEqual(50, control.TotalExtent);
        Assert.AreEqual(25, control.VerticalOffset);
        Assert.AreEqual(2, control.RealizationStart);
        CollectionAssert.AreEqual(new object?[] { 2, 3, 4 },
            control.ItemContainers.Select(container => container.Item).ToArray());
    }

    [TestMethod]
    public void FixedExtentViewportRejectsInvalidOrUncountableSources()
    {
        using var control = new DrawingVirtualizingItemsControl();
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => control.SetViewport(0, 10, 0));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => control.SetViewport(double.NaN, 10, 10));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => control.SetViewport(0, 10, 10, -1));
        control.ItemsSource = Enumerable.Range(0, 100);
        Assert.ThrowsExactly<InvalidOperationException>(() => control.SetViewport(0, 10, 10));
        Assert.AreEqual(0, control.ItemContainers.Count);
    }

    [TestMethod]
    public void IndexedSourceReadsDeepWindowWithoutEnumeratingPrefix()
    {
        using var control = new DrawingVirtualizingItemsControl
        {
            ItemTemplate = new DrawingDataTemplate(_ => new DrawingButton()),
            ItemsSource = new IndexedOnlyList()
        };
        control.SetViewport(9_999_970, 20, 10, 0);
        CollectionAssert.AreEqual(new object?[] { 999_997, 999_998 },
            control.ItemContainers.Select(x => x.Item).ToArray());
    }

    [TestMethod]
    public void SparseExtentIndexHandlesMillionItemsAndMeasuredExceptions()
    {
        var overrides = new Dictionary<int, double> { [1] = 20, [999_998] = 30 };
        using var control = new DrawingVirtualizingItemsControl
        {
            ItemTemplate = new DrawingDataTemplate(_ => new DrawingButton()),
            ItemsSource = new IndexedOnlyList()
        };
        control.SetSparseViewport(9_999_990, 20, 10, overrides, 0);
        Assert.AreEqual(10_000_030, control.TotalExtent);
        Assert.AreEqual(9_999_990, control.GetItemOffset(999_998));
        Assert.AreEqual(999_998, control.RealizationStart);
        CollectionAssert.AreEqual(new object?[] { 999_998 },
            control.ItemContainers.Select(x => x.Item).ToArray());
        control.Arrange(new Rect(0, 0, 100, 20));
        Assert.AreEqual(0, control.ItemContainers[0].LayoutRect.Y);

        overrides[999_998] = 40;
        control.RefreshViewport();
        Assert.AreEqual(10_000_040, control.TotalExtent);
        Assert.AreEqual(9_999_990, control.VerticalOffset);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
            control.SetSparseViewport(0, 20, 10, new Dictionary<int, double> { [1_000_000] = 15 }));
        Assert.AreEqual(9_999_990, control.VerticalOffset);
    }

    [TestMethod]
    public void SparseExtentIndexSupportsMaximumCountWithoutAllocatingPerItemState()
    {
        using var control = new DrawingVirtualizingItemsControl
        {
            ItemTemplate = new DrawingDataTemplate(_ => new DrawingButton()),
            ItemsSource = new IndexedOnlyList(int.MaxValue)
        };
        control.SetSparseViewport(((double)int.MaxValue - 2) * 2, 2, 2,
            new Dictionary<int, double>(), 0);
        Assert.AreEqual((double)int.MaxValue * 2, control.TotalExtent);
        Assert.AreEqual(int.MaxValue - 2, control.RealizationStart);
        Assert.AreEqual(1, control.ItemContainers.Count);
    }

    [TestMethod]
    public void ScrollViewerSwitchesBetweenSparseAndFixedExtentModes()
    {
        using var items = new DrawingVirtualizingItemsControl
        {
            ItemTemplate = new DrawingDataTemplate(_ => new DrawingButton()),
            ItemsSource = new IndexedOnlyList(4)
        };
        using var viewer = new DrawingScrollViewer
        {
            ItemExtent = 10,
            Overscan = 0,
            SparseItemExtents = new Dictionary<int, double> { [1] = 30 },
            Items = items
        };
        viewer.Arrange(new Rect(0, 0, 100, 20));
        Assert.AreEqual(60, viewer.ExtentHeight);
        viewer.ScrollTo(20);
        Assert.AreEqual(1, items.RealizationStart);
        viewer.SparseItemExtents = null;
        Assert.AreEqual(40, viewer.ExtentHeight);
        Assert.AreEqual(20, viewer.VerticalOffset);
    }

    [TestMethod]
    public void FailedViewportMoveKeepsPreviousOffsetAndWindow()
    {
        var fail = false;
        using var control = new DrawingVirtualizingItemsControl
        {
            ItemTemplate = new DrawingDataTemplate(item =>
            {
                if (fail && (int)item! == 5) throw new InvalidOperationException("factory failure");
                return new DrawingButton();
            }),
            ItemsSource = new ObservableCollection<int>(Enumerable.Range(0, 20))
        };
        control.SetViewport(0, 20, 10, 0);
        var old = control.ItemContainers.ToArray();
        fail = true;
        Assert.ThrowsExactly<InvalidOperationException>(() => control.SetViewport(40, 20, 10, 0));
        Assert.AreEqual(0, control.VerticalOffset);
        Assert.AreEqual(0, control.RealizationStart);
        CollectionAssert.AreEqual(old, control.ItemContainers.ToArray());
    }

    [TestMethod]
    public void VariableExtentViewportMapsRangeAndRefreshesAfterSourceChange()
    {
        var items = new ObservableCollection<int> { 0, 1, 2, 3 };
        var heights = new List<double> { 10, 20, 30, 40 };
        var extentReads = 0;
        Func<int, double> extent = index => { extentReads++; return heights[index]; };
        using var control = new DrawingVirtualizingItemsControl
        {
            ItemTemplate = new DrawingDataTemplate(_ => new DrawingButton()),
            ItemsSource = items
        };
        control.SetVariableViewport(15, 25, extent, 0);
        Assert.AreEqual(4, extentReads);
        control.SetVariableViewport(16, 25, extent, 0);
        Assert.AreEqual(4, extentReads);
        control.SetVariableViewport(15, 25, extent, 0);
        Assert.AreEqual(100, control.TotalExtent);
        Assert.AreEqual(1, control.RealizationStart);
        CollectionAssert.AreEqual(new object?[] { 1, 2 }, control.ItemContainers.Select(x => x.Item).ToArray());
        control.Arrange(new Rect(0, 0, 100, 25));
        Assert.AreEqual(-5, control.ItemContainers[0].LayoutRect.Y);
        Assert.AreEqual(15, control.ItemContainers[1].LayoutRect.Y);
        Assert.AreEqual(60, control.GetItemOffset(3));

        heights.RemoveAt(3);
        items.RemoveAt(3);
        Assert.AreEqual(60, control.TotalExtent);
        Assert.AreEqual(15, control.VerticalOffset);
        Assert.ThrowsExactly<InvalidOperationException>(() => control.SetVariableViewport(0, 25, _ => 0));
        Assert.AreEqual(15, control.VerticalOffset);
        Assert.AreEqual(1, control.RealizationStart);
    }

    [TestMethod]
    public void ScrollViewerClipsAndConsumesWheelOnlyWhenOffsetChanges()
    {
        using var scene = new DrawingScene();
        using var items = new DrawingVirtualizingItemsControl
        {
            ItemTemplate = new DrawingDataTemplate(_ => new DrawingButton()),
            ItemsSource = new ObservableCollection<int>(Enumerable.Range(0, 10))
        };
        using var scroll = new DrawingScrollViewer { Items = items, ItemExtent = 10, Overscan = 0 };
        scene.Children.Add(scroll);
        scene.Arrange(new Rect(0, 0, 100, 20));
        scroll.Arrange(new Rect(0, 0, 100, 20));
        Assert.IsTrue(scroll.ClipToBounds);
        Assert.AreEqual(100, scroll.ExtentHeight);
        Assert.AreEqual(80, scroll.ScrollableExtent);
        var handled = false;
        using var observer = DrawingTree.AddHandler(scene, DrawingInputRoutedEvents.PointerWheelChanged,
            (_, args) => handled = args.Handled, handledEventsToo: true);
        scene.OnPointerWheelChanged(new(PointerPhase.WheelChanged, PointerDeviceType.Mouse)
            { X = 10, Y = 10, DeltaY = -10 });
        Assert.AreEqual(10, scroll.VerticalOffset);
        Assert.IsTrue(handled);
        Assert.AreEqual(1, items.RealizationStart);
        scroll.ScrollTo(1000);
        Assert.AreEqual(80, scroll.VerticalOffset);
        handled = true;
        scene.OnPointerWheelChanged(new(PointerPhase.WheelChanged, PointerDeviceType.Mouse)
            { X = 10, Y = 10, DeltaY = -10 });
        Assert.IsFalse(handled);
        scroll.Items = null;
        Assert.IsFalse(items.IsDisposed);
        Assert.IsNull(items.VisualParent);
        scroll.Items = items;
        items.Dispose();
        Assert.IsNull(scroll.Items);
        Assert.AreEqual(0, scroll.ExtentHeight);
    }

    [TestMethod]
    public void ImmediateRetirementDoesNotDetachLiveContainersOrDisposeBorrowedData()
    {
        using var borrowed = new DrawingButton();
        using var control = new DrawingItemsControl
        {
            ItemTemplate = new DrawingDataTemplate(_ => new DrawingButton()),
            ItemsSource = new object[] { borrowed, "second", "third" }
        };
        control.SetRealizationWindow(0, 1);
        var retired = control.ItemContainers[0];
        var detachedWhileAlive = 0;
        retired.AncestryChanged += (_, _) =>
        {
            if (!retired.IsDisposed && retired.VisualParent is null) detachedWhileAlive++;
        };
        control.SetRealizationWindow(1, 1);
        Assert.IsTrue(retired.IsDisposed);
        Assert.AreEqual(0, detachedWhileAlive);
        Assert.IsFalse(borrowed.IsDisposed);
        Assert.AreEqual(0, control.RecycledContainerCount);

        retired = control.ItemContainers[0];
        retired.AncestryChanged += (_, _) =>
        {
            if (!retired.IsDisposed && retired.VisualParent is null) detachedWhileAlive++;
        };
        control.RefreshItems();
        Assert.IsTrue(retired.IsDisposed);
        Assert.AreEqual(0, detachedWhileAlive);
        Assert.IsFalse(borrowed.IsDisposed);
    }

    [TestMethod]
    public void OptInRecyclingReusesCleanShellButDisposesGeneratedViewsAndBorrowedItemsStayAlive()
    {
        using var borrowed = new DrawingButton();
        var generated = new List<DrawingButton>();
        using var control = new DrawingItemsControl { ContainerRecycleLimit = 1 };
        control.SetRealizationWindow(0, 1);
        control.ItemTemplate = new DrawingDataTemplate(_ =>
        { var view = new DrawingButton(); generated.Add(view); return view; });
        control.ItemsSource = new object[] { borrowed, "second", "third", "fourth" };
        var first = control.ItemContainers[0];
        control.SetRealizationWindow(1, 1);
        Assert.AreEqual(1, control.RecycledContainerCount);
        Assert.IsTrue(generated[0].IsDisposed);
        Assert.IsFalse(borrowed.IsDisposed);
        control.SetRealizationWindow(2, 1);
        Assert.AreSame(first, control.ItemContainers[0]);
        Assert.AreEqual("third", first.DataContext);
        Assert.IsFalse(generated[2].IsDisposed);

        first.Width = 50; // Externally customized shells must not leak state into another item.
        control.SetRealizationWindow(3, 1);
        Assert.IsTrue(first.IsDisposed);
        Assert.IsFalse(borrowed.IsDisposed);
    }
}
