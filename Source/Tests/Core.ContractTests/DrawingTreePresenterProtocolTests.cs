using System.Collections;
using System.Collections.ObjectModel;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.RenderSample;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingTreePresenterProtocolTests
{
    private sealed class Probe : DrawingPanel, IDrawingTreeViewPresenter, IDrawingItemsViewport
    {
        public IDrawingTreeViewPresentationContext? Context;
        public Action? Attaching;
        public bool FailAttach, NullLease, FailRetire, StaleHit;
        public int Retirements, Synchronizations, ScrollIndex = -1;
        public long PresentationRevision { get; private set; }
        public IDrawingItemsViewport? ItemsViewport => this;
        public Probe() { Theme = null; }
        public IDisposable Attach(IDrawingTreeViewPresentationContext context)
        {
            Context = context; var lease = new Lease(this);
            try { Attaching?.Invoke(); if (FailAttach) throw new InvalidOperationException("attach"); return NullLease ? null! : lease; }
            catch { lease.Dispose(); throw; }
        }
        public void Synchronize()
        {
            Synchronizations++; PresentationRevision++;
            if (IsDisposed || Context is not { IsActive: true } context) return;
            Clear();
            foreach (var row in context.Rows)
            {
                var visual = new ForeignRow(context, row);
                context.OwnGeneratedElement(visual); Children.Add(visual);
                visual.Arrange(new(0, row.Index * 70, 200, 70));
            }
        }
        public void SynchronizeSelection() { }
        public void ScrollIntoView(int visibleIndex) => ScrollIndex = visibleIndex;
        public IDrawingSemanticSelectionItemElement? GetSemanticItem(int visibleIndex) =>
            Children.OfType<ForeignRow>().FirstOrDefault(row => row.Row.Index == visibleIndex);
        public bool TryHitItem(Point point, out DrawingItemsViewportHit hit)
        {
            var row = Children.OfType<ForeignRow>().FirstOrDefault(row => row.LayoutRect.Contains(point.X, point.Y));
            hit = row is null ? default : new(row.Row.Index, row.LayoutRect, PresentationRevision - (StaleHit ? 1 : 0));
            return row is not null;
        }
        private void Clear() { foreach (var child in Children.ToArray()) child.Dispose(); Children.Clear(); }
        private sealed class Lease(Probe owner) : IDisposable
        {
            private bool _disposed;
            public void Dispose()
            {
                if (_disposed) return; _disposed = true; owner.Retirements++; owner.Clear();
                if (owner.FailRetire) throw new InvalidOperationException("retire");
            }
        }
    }
    private sealed class ForeignRow(IDrawingTreeViewPresentationContext context, DrawingTreeRow row) :
        DrawingElement, IDrawingSemanticHierarchyElement, IDrawingSemanticExpandCollapseElement, IDrawingTreeRowElement
    {
        public DrawingTreeRow Row => row;
        public DrawingSemanticRole SemanticRole => DrawingSemanticRole.TreeItem;
        public string? SemanticName => row.Header as string;
        public bool IsSemanticEnabled => context.IsEnabled(row);
        public bool InvokeSemantic() => SelectSemantic(true);
        public IDrawingSemanticSelectionElement? SemanticSelectionOwner => context.SelectionOwner;
        public int SemanticItemIndex => context.GetSemanticIndex(row);
        public bool SemanticIsSelected => context.IsSelected(row);
        public bool SelectSemantic(bool selected, bool addToSelection = false) => context.SelectSemantic(row, selected, addToSelection);
        public DrawingSemanticHierarchyState SemanticHierarchyState => context.GetHierarchy(row);
        public DrawingSemanticExpansionState SemanticExpansionState => !row.HasChildren ? DrawingSemanticExpansionState.Leaf :
            context.IsExpanded(row) ? DrawingSemanticExpansionState.Expanded : DrawingSemanticExpansionState.Collapsed;
        public bool SetSemanticExpanded(bool expanded) => context.SetExpanded(row, expanded);
    }
    private static DrawingControlTemplate Template(IDrawingElement part) =>
        new(_ => part, context => context.RegisterName("PART_ItemsPresenter", part));
    private static DrawingTreeView Tree(Probe probe, IEnumerable? source = null) =>
        new() { Theme = null, ItemsSource = source ?? new[] { "one", "two", "three" }, Template = Template(probe) };

    [TestMethod]
    public void ForeignAndLegacyPartsAreRequiredTypedAndOrdinaryListDoesNotBecomeATree()
    {
        using var probe = new Probe(); using var tree = Tree(probe);
        Assert.IsTrue(probe.Context!.IsActive); Assert.AreEqual(3, probe.Context.Rows.Count);
        var descriptor = tree.TemplateParts.Single();
        Assert.AreEqual(typeof(IDrawingTreeViewPresenter), descriptor.Type);
        Assert.AreEqual(typeof(DrawingListBox), descriptor.CompatibleType);
        Assert.AreEqual(DrawingTemplatePartRequirement.Required, descriptor.Requirement);
        using var list = new DrawingListBox { Theme = null };
        Assert.IsFalse(list is IDrawingTreeViewPresenter);
        tree.Template = Template(list); Assert.IsFalse(probe.Context.IsActive);
        var previous = tree.TemplateRoot;
        Assert.ThrowsExactly<DrawingTemplatePartException>(() => tree.Template = Template(new DrawingPanel()));
        Assert.AreSame(previous, tree.TemplateRoot); Assert.IsFalse(previous!.IsDisposed);
        Assert.ThrowsExactly<DrawingTemplatePartException>(() => tree.Template = new DrawingControlTemplate(_ => new DrawingPanel()));
        Assert.AreSame(previous, tree.TemplateRoot);
    }

    [TestMethod]
    public void ReadOnlyRowsAreRetiredAndStaleOccurrencesCannotSelectExpandOrResolveSemantics()
    {
        var source = new ObservableCollection<object> { "one", "two" };
        using var probe = new Probe(); using var tree = Tree(probe, source);
        var context = probe.Context!; var rows = context.Rows; var old = rows[0];
        Assert.IsFalse(context.Select(old with { Item = rows[1].Item }), "Copied/forged descriptors are not owner-issued occurrences.");
        Assert.ThrowsExactly<NotSupportedException>(() => ((IList)rows).Clear());
        source.Insert(0, "new");
        Assert.IsFalse(context.IsCurrent(old)); Assert.IsFalse(context.Select(old)); Assert.IsFalse(context.SetExpanded(old, true));
        Assert.AreEqual(-1, context.GetSemanticIndex(old));
        using var next = new Probe(); tree.Template = Template(next);
        Assert.IsFalse(context.IsActive); Assert.AreEqual(0, rows.Count); Assert.IsNull(context.SelectionOwner);
        Assert.IsFalse(context.SetVisibleSelection([0], 0)); Assert.AreEqual(1, probe.Retirements);
        Assert.ThrowsExactly<ObjectDisposedException>(() => _ = context.Scope);
    }

    [TestMethod]
    [DataRow(false)] [DataRow(true)]
    public void DuplicateDataInDifferentPathsHasDistinctOccurrenceAndLogicalSemanticIdentity(bool duplicateSibling)
    {
        var leaf = new object(); var left = new object(); var right = new object();
        using var probe = new Probe(); using var tree = Tree(probe, new[] { left, right });
        tree.ChildrenSelector = item => ReferenceEquals(item, left) || ReferenceEquals(item, right)
            ? duplicateSibling ? new[] { leaf, leaf } : new[] { leaf } : null;
        tree.SetIsExpanded(left, true); tree.SetIsExpanded(right, true);
        var context = probe.Context!; var first = context.Rows[1]; var second = context.Rows[duplicateSibling ? 4 : 3];
        Assert.AreSame(first.Item, second.Item); Assert.AreNotSame(first.Identity, second.Identity);
        Assert.AreEqual(1, context.GetSemanticIndex(first)); Assert.AreEqual(duplicateSibling ? 4 : 3, context.GetSemanticIndex(second));
        Assert.AreEqual(0, context.GetHierarchy(first).ParentIndex);
        Assert.AreEqual(duplicateSibling ? 3 : 2, context.GetHierarchy(second).ParentIndex);
        Assert.AreNotSame(first.ParentIdentity, second.ParentIdentity);
        if (duplicateSibling)
        {
            Assert.AreNotSame(first.Identity, context.Rows[2].Identity);
            Assert.AreEqual(2, context.GetSemanticIndex(context.Rows[2]));
        }
    }

    [TestMethod]
    public void DisabledAndInvalidVisibleSelectionCannotChangeOwner()
    {
        using var disabled = new DrawingTreeViewItem { Header = "disabled", IsEnabled = false };
        using var probe = new Probe(); using var tree = Tree(probe, new object[] { "one", disabled });
        var context = probe.Context!;
        Assert.IsFalse(context.Select(context.Rows[1])); Assert.IsFalse(context.SetVisibleSelection([1], 1));
        Assert.IsFalse(context.SetVisibleSelection([0, 0], 0)); Assert.IsFalse(context.SetVisibleSelection([8], 8));
        Assert.IsFalse(context.SetVisibleSelection([0], 1));
        tree.IsEnabled = false;
        Assert.IsFalse(context.Select(context.Rows[0])); Assert.IsFalse(context.SetVisibleSelection([0], 0));
        Assert.IsNull(tree.SelectedItem);
    }

    [TestMethod]
    public void RetemplatePreservesCollapsedLogicalSelectionsAndBorrowedNodes()
    {
        using var branch = new DrawingTreeViewItem { Header = "branch", IsExpanded = true };
        using var leaf = new DrawingTreeViewItem { Header = "leaf" }; branch.Items.Add(leaf);
        using var probe = new Probe(); using var tree = Tree(probe, new[] { branch });
        tree.SelectionMode = SelectionMode.Multiple; tree.SelectItem(leaf); tree.SetIsExpanded(branch, false);
        var oldRows = probe.Children.ToArray();
        using var next = new Probe(); tree.Template = Template(next);
        Assert.IsTrue(oldRows.All(row => row.IsDisposed)); Assert.IsFalse(branch.IsDisposed); Assert.IsFalse(leaf.IsDisposed);
        Assert.IsTrue(tree.IsItemSelected(leaf)); Assert.AreEqual(1, next.Context!.Rows.Count);
        Assert.IsTrue(next.Context.SetVisibleSelection([0], 0)); Assert.IsTrue(tree.IsItemSelected(leaf));
    }

    [TestMethod]
    public void IndependentSemanticRowsRealizeCollapsedLogicalIndexWithoutConcreteTreeRow()
    {
        using var branch = new DrawingTreeViewItem { Header = "branch" };
        using var leaf = new DrawingTreeViewItem { Header = "leaf" }; branch.Items.Add(leaf);
        using var probe = new Probe(); using var tree = Tree(probe, new[] { branch });
        var item = tree.GetSemanticItem(1);
        Assert.IsInstanceOfType<ForeignRow>(item); Assert.AreSame(tree, item!.SemanticSelectionOwner);
        Assert.AreEqual(1, item.SemanticItemIndex); Assert.AreEqual(1, probe.ScrollIndex);
        Assert.IsTrue(branch.IsExpanded); Assert.IsTrue(item.SelectSemantic(true));
        Assert.AreSame(leaf, tree.SelectedItem);
    }

    [TestMethod]
    [DataRow(false)] [DataRow(true)]
    public void ActivationFailureRetiresContextAndGeneratedVisuals(bool nullLease)
    {
        using var probe = new Probe { FailAttach = !nullLease, NullLease = nullLease };
        using var tree = new DrawingTreeView { Theme = null, ItemsSource = new[] { "one" } };
        Assert.ThrowsExactly<InvalidOperationException>(() => tree.Template = Template(probe));
        Assert.IsFalse(probe.Context!.IsActive);
        if (!nullLease) Assert.AreEqual(1, probe.Retirements);
        Assert.AreEqual(0, probe.Children.Count);
    }

    [TestMethod]
    [DataRow(false)] [DataRow(true)]
    public void ReentrantOwnerOrPartDisposalRetiresLateReturnedLeaseExactlyOnce(bool part)
    {
        using var tree = new DrawingTreeView { Theme = null, ItemsSource = new[] { "one" } };
        using var probe = new Probe(); probe.Attaching = () => { if (part) probe.Dispose(); else tree.Dispose(); };
        tree.Template = Template(probe);
        Assert.IsFalse(probe.Context!.IsActive); Assert.AreEqual(1, probe.Retirements);
    }

    [TestMethod]
    public void ThrowingRetirementStillDeactivatesContextAndClearsRows()
    {
        using var probe = new Probe { FailRetire = true }; using var tree = Tree(probe);
        var context = probe.Context!; var rows = probe.Children.ToArray();
        Assert.Throws<Exception>(() => tree.Template = Template(new Probe()));
        Assert.IsFalse(context.IsActive); Assert.IsTrue(rows.All(row => row.IsDisposed));
        Assert.AreEqual(1, probe.Retirements);
    }

    [TestMethod]
    public async Task ValidLazyIoSurvivesTemplateReplacementAndPublishesOnlyToCurrentPresenter()
    {
        var parent = new object(); var pending = new TaskCompletionSource<IEnumerable?>();
        using var probe = new Probe(); using var tree = Tree(probe, new[] { parent });
        tree.Dispatcher = new ImmediateDispatcher(); tree.HasUnloadedChildren = item => ReferenceEquals(item, parent);
        CancellationToken token = default;
        tree.LoadChildrenAsync = (_, cancellation) => { token = cancellation; return pending.Task; };
        var operation = tree.ExpandAsync(parent); var context = probe.Context!;
        using var next = new Probe(); tree.Template = Template(next);
        var retiredUpdates = probe.Synchronizations;
        Assert.IsFalse(token.IsCancellationRequested);
        pending.SetResult(new[] { "child" }); Assert.IsTrue(await operation);
        Assert.IsFalse(context.IsActive); Assert.AreEqual(retiredUpdates, probe.Synchronizations);
        Assert.AreEqual(2, next.Context!.Rows.Count); Assert.AreEqual(2, tree.VisibleItemCount);
    }

    [TestMethod]
    [DataRow(false)] [DataRow(true)]
    public void DropUsesActualVariableHeightHitAndRejectsStaleViewport(bool stale)
    {
        var source = new ObservableCollection<object> { "one", "two", "three" };
        using var probe = new Probe { StaleHit = stale }; using var tree = Tree(probe, source);
        tree.IsReorderEnabled = true; probe.Arrange(new(0, 0, 200, 210));
        // Probe's 70-DIP rows intentionally differ from the owner's default ItemExtent=32.
        foreach (var row in probe.Children.Cast<ForeignRow>()) row.Arrange(new(0, row.Row.Index * 70, 200, 70));
        var context = probe.Context!; var sourceRow = context.Rows[0]; var dropped = false;
        using var handler = DrawingTree.AddHandler(probe, DrawingInputRoutedEvents.PointerReleased,
            (_, args) => dropped = context.Drop(sourceRow, args));
        DrawingInputRoutedEvents.RaisePointer(probe, DrawingInputRoutedEvents.PointerReleased,
            new PointerEventArgs(PointerPhase.Released, PointerDeviceType.Mouse) { X = 10, Y = 125, Button = MouseButton.Left });
        Assert.AreEqual(!stale, dropped);
        CollectionAssert.AreEqual(stale ? new object[] { "one", "two", "three" } : new object[] { "two", "one", "three" }, source.ToArray());
    }

    [TestMethod]
    public void DropMovesActualDuplicateOccurrenceFromItsOwnParent()
    {
        var left = new object(); var right = new object(); var child = new object();
        var leftChildren = new ObservableCollection<object> { child };
        var rightChildren = new ObservableCollection<object> { child };
        using var probe = new Probe(); using var tree = Tree(probe, new[] { left, right });
        tree.ChildrenSelector = item => ReferenceEquals(item, left) ? leftChildren : ReferenceEquals(item, right) ? rightChildren : null;
        tree.SetIsExpanded(left, true); tree.SetIsExpanded(right, true); tree.IsReorderEnabled = true;
        var context = probe.Context!; var occurrence = context.Rows[3]; var dropped = false;
        using var handler = DrawingTree.AddHandler(probe, DrawingInputRoutedEvents.PointerReleased,
            (_, args) => dropped = context.Drop(occurrence, args));
        DrawingInputRoutedEvents.RaisePointer(probe, DrawingInputRoutedEvents.PointerReleased,
            new PointerEventArgs(PointerPhase.Released, PointerDeviceType.Mouse) { X = 10, Y = 35, Button = MouseButton.Left });
        Assert.IsTrue(dropped); Assert.AreEqual(2, leftChildren.Count); Assert.AreEqual(0, rightChildren.Count);
        Assert.AreSame(child, leftChildren[0]); Assert.AreSame(child, leftChildren[1]);
    }

    [TestMethod]
    public void DropRejectsOccurrenceRetiredByMoveCallbackWithoutUndoingExternalSourceChange()
    {
        var source = new ObservableCollection<object> { "one", "two", "three" };
        using var probe = new Probe(); using var tree = Tree(probe, source); tree.IsReorderEnabled = true;
        var context = probe.Context!; var occurrence = context.Rows[0]; var dropped = false;
        tree.ItemMoving += (_, _) => source.Move(0, 2);
        using var handler = DrawingTree.AddHandler(probe, DrawingInputRoutedEvents.PointerReleased,
            (_, args) => dropped = context.Drop(occurrence, args));
        DrawingInputRoutedEvents.RaisePointer(probe, DrawingInputRoutedEvents.PointerReleased,
            new PointerEventArgs(PointerPhase.Released, PointerDeviceType.Mouse) { X = 10, Y = 125, Button = MouseButton.Left });
        Assert.IsFalse(dropped); CollectionAssert.AreEqual(new object[] { "two", "three", "one" }, source.ToArray());
    }

    [TestMethod]
    public void DefaultAndSharedIndependentPresentersUseGenericViewportWithoutTreeBusinessOnListBox()
    {
        using var scene = new DrawingScene(null); using var styles = AntDesignStyles.Attach(scene);
        using var tree = new DrawingTreeView { ItemsSource = Enumerable.Range(0, 10000).Select(i => "Row " + i).ToArray(), Height = 160 };
        scene.Children.Add(tree); scene.Measure(400, 200); scene.Arrange(new(0, 0, 400, 200)); scene.UpdateLayout();
        tree.Measure(400, 160); tree.Arrange(new(0, 0, 400, 160)); tree.UpdateLayout();
        Assert.IsInstanceOfType<DrawingTreeViewPresenter>(tree.TemplateRoot);
        var presenter = (IDrawingTreeViewPresenter)tree.TemplateRoot!;
        Assert.IsInstanceOfType<IDrawingItemsViewport>(presenter.ItemsViewport);
        var semantic = tree.GetSemanticItem(9999);
        var viewport = (DrawingListBoxPresenter)presenter.ItemsViewport!;
        Assert.IsNotNull(semantic, $"offset={viewport.VerticalOffset} height={viewport.ViewportHeight} extent={viewport.ScrollableExtent} rows=" +
            string.Join(",", viewport.Items!.ItemContainers.OfType<DrawingListBoxItem>().Select(row => row.ItemIndex + ":" +
                (row.Item as DrawingTreeRow)?.Index + ":" + ((row.TemplateRoot as DrawingTreeViewRow)?.SemanticItemIndex.ToString() ?? row.TemplateRoot?.GetType().Name))));
        Assert.IsNotNull(tree.GetSemanticItem(0));
        using var foreign = new RenderSampleTreePresenter();
        Assert.IsTrue(tree.TryFindResource(typeof(DrawingListBox), out var listTheme));
        foreign.Theme = (DrawingControlTheme)listTheme!; tree.Template = Template(foreign);
        tree.Measure(400, 160); tree.Arrange(new(0, 0, 400, 160)); tree.UpdateLayout();
        Assert.IsNotNull(tree.GetSemanticItem(50));
    }

    [TestMethod]
    public void OwnerHandlesIndependentRowPointerAndKeyboardWithoutNestedInputForwarding()
    {
        using var probe = new Probe(); using var tree = Tree(probe);
        DrawingInputRoutedEvents.RaisePointer(probe.Children[1], DrawingInputRoutedEvents.PointerPressed,
            new PointerEventArgs(PointerPhase.Pressed, PointerDeviceType.Mouse) { X = 10, Y = 10, Button = MouseButton.Left });
        Assert.AreEqual("two", tree.SelectedItem);
        var down = new KeyEventArgs(Key.Down); DrawingInputRoutedEvents.RaiseKeyDown(probe.Children[1], down);
        Assert.IsTrue(down.Handled); Assert.AreEqual("three", tree.SelectedItem);
        using var nested = new DrawingButton { Theme = null };
        probe.Children.Add(nested);
        DrawingInputRoutedEvents.RaisePointer(nested, DrawingInputRoutedEvents.PointerPressed,
            new PointerEventArgs(PointerPhase.Pressed, PointerDeviceType.Mouse) { X = 10, Y = 10, Button = MouseButton.Left });
        var up = new KeyEventArgs(Key.Up); DrawingInputRoutedEvents.RaiseKeyDown(nested, up);
        Assert.AreEqual("three", tree.SelectedItem); Assert.IsFalse(up.Handled);
    }

    [TestMethod]
    public void OwnerKeyboardSkipsDisabledRowsAndMovesCommandCursorWithoutChangingSelection()
    {
        using var disabled = new DrawingTreeViewItem { Header = "disabled", IsEnabled = false };
        using var probe = new Probe(); using var tree = Tree(probe, new object[] { "one", disabled, "three" });
        var context = probe.Context!; Assert.IsTrue(context.Select(context.Rows[0]));
        Assert.IsTrue(context.HandleKey(new(Key.Down, ModifierKeys.Ctrl)));
        Assert.AreEqual("one", tree.SelectedItem); Assert.AreEqual(2, tree.SemanticFocusedIndex);
        Assert.IsTrue(context.HandleKey(new(Key.Space))); Assert.AreEqual("three", tree.SelectedItem);
        Assert.IsTrue(context.HandleKey(new(Key.Home))); Assert.AreEqual("one", tree.SelectedItem);
        tree.Template = Template(new Probe()); Assert.IsFalse(context.HandleKey(new(Key.Down)));
    }

    private sealed class HitViewport : DrawingPanel, IDrawingItemsViewport
    {
        public DrawingItemsControl? Items;
        public long PresentationRevision => 17;
        public bool TryHitItem(Point point, out DrawingItemsViewportHit hit) =>
            DrawingItemsViewportHitTesting.TryHit(this, Items, point, PresentationRevision, out hit);
    }
    [TestMethod]
    public void GenericHitUsesSparseIndexesCommittedOffsetsTransformsAndViewportClip()
    {
        using var viewport = new HitViewport { Theme = null };
        using var items = new DrawingSpatialItemsControl { ItemsSource = Enumerable.Range(0, 10).ToArray(),
            ItemTemplate = new DrawingDataTemplate(_ => new DrawingPanel { Theme = null }) };
        viewport.Items = items; viewport.Children.Add(items); items.SetRealizationIndexes([3, 7]);
        viewport.Arrange(new(40, 30, 200, 160)); items.Arrange(new(10, -20, 200, 200));
        items.ItemContainers[0].Arrange(new(0, 10, 100, 30)); items.ItemContainers[1].Arrange(new(0, 80, 100, 50));
        items.ItemContainers[1].RenderTransform = DrawingTransform.Translation(5, 4);
        // A viewport's own transform belongs to its parent coordinates, not its local input.
        viewport.RenderTransform = DrawingTransform.Scaling(1.5, 1.5);
        Assert.IsTrue(viewport.TryHitItem(new(20, 70), out var hit)); Assert.AreEqual(7, hit.Index);
        Assert.AreEqual(new Rect(15, 64, 100, 50), hit.Bounds); Assert.AreEqual(17L, hit.Revision);
        Assert.IsFalse(viewport.TryHitItem(new(20, 40), out _)); // Gap, not guessed row 1.
        Assert.IsFalse(viewport.TryHitItem(new(20, -1), out _));
        Assert.IsFalse(viewport.TryHitItem(new(double.NaN, 20), out _));
        items.ItemContainers[1].IsVisible = false; Assert.IsFalse(viewport.TryHitItem(new(20, 70), out _));
    }

    private sealed class ImmediateDispatcher : IMxuiDispatcher
    {
        public bool IsInvokeRequired => false;
        public void Invoke(Action action) => action();
        public Task InvokeAsync(Action action, CancellationToken cancellationToken = default) { cancellationToken.ThrowIfCancellationRequested(); action(); return Task.CompletedTask; }
        public Task<T> InvokeAsync<T>(Func<T> action, CancellationToken cancellationToken = default) { cancellationToken.ThrowIfCancellationRequested(); return Task.FromResult(action()); }
        public Task<T> InvokeAsync<T>(Func<Task<T>> action, CancellationToken cancellationToken = default) { cancellationToken.ThrowIfCancellationRequested(); return action(); }
    }
}
