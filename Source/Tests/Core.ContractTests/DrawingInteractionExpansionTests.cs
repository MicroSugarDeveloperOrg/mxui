using System.Collections.ObjectModel;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingInteractionExpansionTests
{
    [TestMethod]
    public async Task PasswordNeverExportsPlainTextAndDoesNotRetainUndoSecrets()
    {
        using var scene = new DrawingScene(); using var box = new DrawingTextBox { Text = "A😀B", IsPassword = true };
        scene.Children.Add(box); scene.OnGotFocus(EventArgs.Empty); box.Focus();
        Assert.AreEqual("••••", box.SemanticTextState.Text); Assert.IsTrue(box.SemanticTextState.IsPassword);
        Assert.AreEqual("A😀B", box.EditingState!.Text); Assert.IsTrue(box.EditingState.IsPassword);
        box.Selection = new TextSelection(0, 4);
        Assert.IsFalse(await box.CopyAsync()); Assert.IsFalse(await box.CutAsync());
        box.IsPasswordRevealed = true; Assert.AreEqual("••••", box.SemanticTextState.Text);
        box.OnTextInput(new TextInputEventArgs("secret")); Assert.IsFalse(box.CanUndo);
        box.OnLostFocus(EventArgs.Empty); Assert.IsFalse(box.IsPasswordRevealed);
    }
    [TestMethod]
    public void MaskedProxyDeletionUsesReportedCaretAndRejectsAmbiguousDeletion()
    {
        using var box = new DrawingTextBox { Text = "abcd", IsPassword = true };
        Assert.IsFalse(box.SetMaskedSemanticText("•••")); Assert.AreEqual("abcd", box.Text);
        Assert.IsTrue(box.SetMaskedSemanticText("•••", 1)); Assert.AreEqual("acd", box.Text);
        Assert.IsTrue(box.SetMaskedSemanticText("•X••", 2)); Assert.AreEqual("aXcd", box.Text);
    }
    [TestMethod]
    public void MaskedBackendLayoutsDoNotContainTheDocument()
    {
        using var box = new DrawingTextBox { Text = "hunter2", IsPassword = true };
        box.Arrange(new(0, 0, 200, 40)); var context = new TextContext(); box.DrawTemplateContent(context);
        Assert.IsFalse(context.Requests.Any(request => request.Text.Contains("hunter")));
        Assert.IsTrue(context.Requests.Any(request => request.Text == "•••••••"));
        Assert.IsFalse(box.TryGetSemanticTextGeometry(out _));
    }
    [TestMethod]
    public void ConsecutiveInputCanBeUndoneTogetherButSelectionBreaksTheGroup()
    {
        using var box = new DrawingTextBox { UndoGroupingEnabled = true };
        box.OnGotFocus(EventArgs.Empty);
        box.OnTextInput(new("A")); box.OnTextInput(new("😀")); box.OnTextInput(new("B"));
        Assert.IsTrue(box.Undo()); Assert.AreEqual("", box.Text); Assert.IsTrue(box.Redo()); Assert.AreEqual("A😀B", box.Text);
        box.Selection = new(0, 0); box.OnTextInput(new("X")); box.OnTextInput(new("Y"));
        Assert.IsTrue(box.Undo()); Assert.AreEqual("A😀B", box.Text);
    }
    [TestMethod]
    public void UndoGroupingIsOptInAndTimeZeroDoesNotMerge()
    {
        using var box = new DrawingTextBox(); box.OnGotFocus(EventArgs.Empty); box.OnTextInput(new("a")); box.OnTextInput(new("b")); box.Undo(); Assert.AreEqual("a", box.Text);
        box.Text = ""; box.UndoGroupingEnabled = true; box.UndoGroupingInterval = 0;
        box.OnTextInput(new("a")); box.OnTextInput(new("b")); box.Undo(); Assert.AreEqual("a", box.Text);
    }
    [TestMethod]
    public void SparseRealizationReusesOverlappingIndexesAndCanReturnToContiguousWindows()
    {
        using var items = new DrawingItemsControl { ItemsSource = Enumerable.Range(0, 100).ToArray(), ItemTemplate = Rows() };
        items.SetRealizationIndexes(new[] { 2, 40, 90 }); var retained = items.ItemContainers[1];
        items.SetRealizationIndexes(new[] { 3, 40, 91 }); Assert.AreSame(retained, items.ItemContainers[1]);
        Assert.ThrowsExactly<ArgumentException>(() => items.SetRealizationIndexes(new[] { 1, 1 }));
        CollectionAssert.AreEqual(new[] { 3, 40, 91 }, items.RealizationIndexes.ToArray());
        items.SetRealizationWindow(10, 3); CollectionAssert.AreEqual(new[] { 10, 11, 12 }, items.RealizationIndexes.ToArray());
        CollectionAssert.AreEqual(new object?[] { 10, 11, 12 }, items.ItemContainers.Select(c => c.Item).ToArray());
    }
    [TestMethod]
    public void SparsePreparationFailureKeepsExistingVisuals()
    {
        using var items = new DrawingItemsControl(); items.SetRealizationWindow(0, 0);
        items.ItemTemplate = new DrawingDataTemplate(item => (int)item! == 8 ? throw new InvalidOperationException() : new DrawingPanel()); items.ItemsSource = Enumerable.Range(0, 10).ToArray();
        items.SetRealizationIndexes(new[] { 1, 2 }); var old = items.ItemContainers[0];
        Assert.ThrowsExactly<InvalidOperationException>(() => items.SetRealizationIndexes(new[] { 1, 8 }));
        Assert.AreSame(old, items.ItemContainers[0]); Assert.IsFalse(old.IsDisposed);
    }
    [TestMethod]
    public void TwoAxisGridRealizesOnlyVisibleCellsAndUsesSpatialNeighbors()
    {
        using var items = new DrawingSpatialItemsControl { ItemsSource = Enumerable.Range(0, 100000).ToArray(), ItemTemplate = Rows(), Layout = DrawingSpatialLayout.UniformGrid, Columns = 1000, ItemWidth = 20, ItemHeight = 20, Overscan = 0 };
        items.SetViewport(new Rect(10000, 1000, 40, 40)); Assert.AreEqual(4, items.ItemContainers.Count);
        CollectionAssert.AreEqual(new[] { 50500, 50501, 51500, 51501 }, items.RealizationIndexes.ToArray());
        Assert.AreEqual(51500, items.GetNeighbor(50500, Key.Down)); Assert.AreEqual(-1, items.GetNeighbor(50000, Key.Left));
        Assert.AreEqual(new Size(20000, 2000), items.Extent);
        var publications = 0; items.Invalidated += (_, _) => publications++; items.SetViewport(items.Viewport); Assert.AreEqual(0, publications);
    }
    // A window sizing to its content measures unbounded: the viewer keeps its arranged viewport (or realizes nothing yet)
    // instead of throwing or realizing the whole extent.
    [TestMethod]
    public void UnboundedMeasureKeepsTheArrangedSpatialViewport()
    {
        using var items = new DrawingSpatialItemsControl { ItemsSource = Enumerable.Range(0, 100000).ToArray(), ItemTemplate = Rows(), Layout = DrawingSpatialLayout.UniformGrid, Columns = 1000, ItemWidth = 20, ItemHeight = 20 };
        using var viewer = new DrawingScrollViewer { Content = items };
        viewer.Measure(double.PositiveInfinity, double.PositiveInfinity);
        Assert.AreEqual(0, items.ItemContainers.Count, "Nothing is realized before the first arrange.");
        viewer.Measure(200, 100); viewer.Arrange(new Rect(0, 0, 200, 100));
        var arranged = items.ItemContainers.Count;
        Assert.IsTrue(arranged is > 0 and < 200, arranged.ToString());
        viewer.Measure(double.PositiveInfinity, double.PositiveInfinity);
        Assert.AreEqual(arranged, items.ItemContainers.Count, "The arranged viewport is kept.");
    }

    [TestMethod]
    public void HorizontalSpatialViewportAndWrapExtentAreFinite()
    {
        using var items = new DrawingSpatialItemsControl { ItemsSource = Enumerable.Range(0, 100).ToArray(), ItemTemplate = Rows(), Layout = DrawingSpatialLayout.Horizontal, ItemWidth = 10, Overscan = 0 };
        items.SetViewport(new(500, 0, 30, 32)); CollectionAssert.AreEqual(new[] { 50, 51, 52 }, items.RealizationIndexes.ToArray());
        items.Layout = DrawingSpatialLayout.Wrap; items.SetViewport(new(0, 0, 40, 32)); Assert.AreEqual(new Size(40, 800), items.Extent);
        Assert.AreEqual(4, items.GetNeighbor(0, Key.Down));
    }
    [TestMethod]
    public void VirtualWrapPanelSuppliesCellBoundsInsteadOfVerticalStackBounds()
    {
        using var items = new DrawingVirtualizingItemsControl { ItemsSource = Enumerable.Range(0, 100).ToArray(), ItemTemplate = Rows(), ItemsPanel = new DrawingItemsPanelTemplate(() => new DrawingVirtualizingWrapPanel { ItemWidth = 50, ItemHeight = 20 }) };
        items.SetViewport(0, 40, 20, 0); items.Measure(100, 40); items.Arrange(new(0, 0, 100, 40));
        Assert.AreEqual(new Rect(50, 0, 50, 20), items.GetItemBounds(1)); Assert.AreEqual(1000d, items.TotalExtent);
        Assert.IsTrue(items.ItemContainers.Count <= 6);
    }
    [TestMethod]
    public void AutomaticMeasurementsCorrectOnlyRealizedRowEstimates()
    {
        using var items = new DrawingVirtualizingItemsControl { AutoEstimateItemExtent = true, ItemsSource = Enumerable.Range(0, 1000).ToArray(), ItemTemplate = new DrawingDataTemplate(_ => new DrawingPanel { Height = 40 }) };
        items.SetViewport(0, 40, 20, 0); items.Measure(100, 40);
        Assert.IsTrue(items.GetItemBounds(0).Height == 40); Assert.IsTrue(items.TotalExtent > 20000);
        Assert.IsTrue(items.ItemContainers.Count <= 3);
    }
    [TestMethod]
    public void TreeMultiSelectionSurvivesCollapseAndCrossParentMoveWithoutDisposingNodes()
    {
        using var root = new DrawingTreeViewItem { Header = "root", IsExpanded = true };
        using var target = new DrawingTreeViewItem { Header = "target" }; using var a = new DrawingTreeViewItem { Header = "a" }; using var b = new DrawingTreeViewItem { Header = "b" };
        root.Items.Add(a); root.Items.Add(b);
        using var tree = new DrawingTreeView { SelectionMode = SelectionMode.Multiple }; tree.Items.Add(root); tree.Items.Add(target);
        tree.SelectItem(a); tree.SelectItem(b, toggle: true); Assert.AreEqual(2, tree.SelectedItems.Count);
        root.IsExpanded = false; Assert.AreEqual(2, tree.SelectedItems.Count); root.IsExpanded = true;
        Assert.IsFalse(tree.TryMoveItem(root, a, 0)); Assert.IsTrue(tree.TryMoveItem(a, target, 0));
        Assert.IsFalse(a.IsDisposed); Assert.AreSame(target, a.LogicalParent); Assert.IsTrue(tree.IsItemSelected(a));
    }
    [TestMethod]
    public void TreeMoveCanBeVetoedAndRejectsReadOnlySources()
    {
        var a = new object(); var b = new object(); var source = new ObservableCollection<object> { a, b };
        using var tree = new DrawingTreeView { ItemsSource = source };
        tree.ItemMoving += (_, e) => e.Cancel = true;
        Assert.IsFalse(tree.TryMoveItem(a, null, 2)); Assert.AreSame(a, source[0]);
        using var immutable = new DrawingTreeView { ItemsSource = new[] { a, b } }; Assert.IsFalse(immutable.TryMoveItem(a, null, 2));
    }
    [TestMethod]
    public void TabMovePreservesSelectionAndCloseDoesNotDisposeBorrowedTab()
    {
        using var a = new DrawingTabItem { Header = "a" }; using var b = new DrawingTabItem { Header = "b" }; using var c = new DrawingTabItem { Header = "c" };
        var source = new ObservableCollection<DrawingTabItem> { a, b, c };
        using var tabs = new DrawingTabControl { ItemsSource = source, IsTabCloseEnabled = true, IsTabReorderEnabled = true };
        tabs.Select(1); Assert.IsTrue(tabs.MoveTab(1, 0)); Assert.AreSame(b, tabs.SelectedItem); Assert.AreSame(b, source[0]);
        Assert.IsTrue(tabs.CloseTab(0)); Assert.IsFalse(b.IsDisposed); Assert.IsNull(b.LogicalParent); Assert.AreEqual(2, source.Count);
    }
    [TestMethod]
    public void TabClosingCanBeVetoedAndHeaderClosePartIsOptionalAndTyped()
    {
        using var tabs = new DrawingTabControl { ItemsSource = new ObservableCollection<string> { "one", "two" }, IsTabCloseEnabled = true };
        tabs.TabClosing += (_, e) => e.Cancel = true; Assert.IsFalse(tabs.CloseTab(0));
        using var header = new DrawingTabHeader(); var part = header.TemplateParts.Single(p => p.Name == "PART_CloseButton");
        Assert.AreEqual(DrawingTemplatePartRequirement.Optional, part.Requirement);
    }
    [TestMethod]
    public void NavigationRetainedPagesReuseIdentityAndNonCachedPagesAreDisposed()
    {
        using var navigation = new DrawingNavigationView(); var pages = new List<DrawingPanel>();
        navigation.Register("cached", _ => { var page = new DrawingPanel(); pages.Add(page); return page; }, DrawingPageCacheMode.Retain);
        navigation.Register("transient", _ => { var page = new DrawingPanel(); pages.Add(page); return page; });
        Assert.IsTrue(navigation.Navigate("cached")); var cached = navigation.Content;
        Assert.IsTrue(navigation.Navigate("transient")); var transient = (DrawingPanel)navigation.Content!;
        Assert.IsTrue(navigation.GoBack()); Assert.AreSame(cached, navigation.Content); Assert.IsTrue(transient.IsDisposed);
        Assert.IsTrue(navigation.GoForward()); Assert.AreNotSame(transient, navigation.Content);
        navigation.ClearHistory(); Assert.IsFalse(navigation.CanGoBack); Assert.IsFalse(navigation.CanGoForward);
    }
    [TestMethod]
    public void NavigationFactoryFailureVetoAndReentryDoNotReplaceCurrentPage()
    {
        using var navigation = new DrawingNavigationView(); navigation.Register("one", _ => new DrawingPanel()); navigation.Register("bad", _ => throw new InvalidOperationException());
        navigation.Navigate("one"); var old = navigation.Content;
        Assert.ThrowsExactly<InvalidOperationException>(() => navigation.Navigate("bad")); Assert.AreSame(old, navigation.Content); Assert.AreEqual("one", navigation.CurrentRoute);
        navigation.Navigating += (_, e) => { Assert.ThrowsExactly<InvalidOperationException>(() => navigation.GoBack()); e.Cancel = true; };
        Assert.IsFalse(navigation.Navigate("one")); Assert.AreSame(old, navigation.Content);
    }
    [TestMethod]
    public void NavigationCacheEvictsOldestInactivePageAndDisposeReleasesAllOwnedPages()
    {
        var navigation = new DrawingNavigationView { CacheLimit = 2 }; var pages = new List<DrawingPanel>();
        navigation.Register("page", _ => { var page = new DrawingPanel(); pages.Add(page); return page; }, DrawingPageCacheMode.Retain);
        navigation.Navigate("page", 1); navigation.Navigate("page", 2); navigation.Navigate("page", 3);
        Assert.IsTrue(pages[0].IsDisposed); Assert.IsFalse(pages[1].IsDisposed); Assert.AreEqual(2, navigation.CachedPageCount);
        navigation.Dispose(); Assert.IsTrue(pages.All(page => page.IsDisposed));
    }
    [TestMethod]
    public void GestureRecognizerReportsScaleAndCancelsAllContactsOnDetach()
    {
        using var scene = new DrawingScene(); using var target = new DrawingPanel(); scene.Children.Add(target);
        target.Arrange(new(0, 0, 200, 100)); scene.OnLoaded(); using var gestures = new DrawingGestureRecognizer(target); var events = new List<DrawingGestureEventArgs>();
        gestures.Gesture += (_, e) => events.Add(e);
        DrawingInputRoutedEvents.RaisePointer(target, DrawingInputRoutedEvents.PointerPressed, Touch(PointerPhase.Pressed, 1, 10, 10));
        DrawingInputRoutedEvents.RaisePointer(target, DrawingInputRoutedEvents.PointerPressed, Touch(PointerPhase.Pressed, 2, 30, 10));
        DrawingInputRoutedEvents.RaisePointer(target, DrawingInputRoutedEvents.PointerMoved, Touch(PointerPhase.Moved, 2, 50, 10));
        Assert.AreEqual(2d, events.Last().Scale); Assert.AreEqual(2, events.Last().Contacts);
        scene.Children.Remove(target); Assert.AreEqual(DrawingGesturePhase.Cancelled, events.Last().Phase);
    }
    [TestMethod]
    public void TouchPanStartsInertiaAndExplicitScrollOrSceneFocusLossStopsIt()
    {
        using var scene = new DrawingScene(); using var content = new DrawingPanel { Height = 1000 };
        using var viewer = new DrawingScrollViewer { Content = content }; scene.Children.Add(viewer); scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty);
        viewer.Measure(200, 100); viewer.Arrange(new(0, 0, 200, 100));
        DrawingInputRoutedEvents.RaisePointer(content, DrawingInputRoutedEvents.PointerPressed, Touch(PointerPhase.Pressed, 1, 50, 80, 100));
        DrawingInputRoutedEvents.RaisePointer(content, DrawingInputRoutedEvents.PointerMoved, Touch(PointerPhase.Moved, 1, 50, 20, 120));
        DrawingInputRoutedEvents.RaisePointer(content, DrawingInputRoutedEvents.PointerReleased, Touch(PointerPhase.Released, 1, 50, 20, 125));
        Assert.IsTrue(viewer.IsInertiaActive); var offset = viewer.VerticalOffset;
        viewer.AdvanceInertia(TimeSpan.FromMilliseconds(16)); Assert.IsTrue(viewer.VerticalOffset > offset);
        viewer.ScrollTo(5); Assert.IsFalse(viewer.IsInertiaActive); scene.OnLostFocus(EventArgs.Empty); Assert.IsFalse(viewer.IsInertiaActive);
    }
    [TestMethod]
    public void SpatialRefreshAfterPlainListMutationUpdatesExtentAndRealization()
    {
        var source = new List<int> { 1, 2, 3, 4 };
        using var items = new DrawingSpatialItemsControl { ItemsSource = source, Layout = DrawingSpatialLayout.Horizontal, ItemWidth = 20, Overscan = 0, ItemTemplate = Rows() };
        items.SetViewport(new(0, 0, 100, 32)); source.RemoveRange(1, 3); items.RefreshItems();
        Assert.AreEqual(20d, items.Extent.Width); Assert.AreEqual(1, items.ItemContainers.Count);
    }
    [TestMethod]
    public void AutomaticEstimationDoesNotOverrideFixedWrapCells()
    {
        using var items = new DrawingVirtualizingItemsControl { AutoEstimateItemExtent = true, ItemsSource = Enumerable.Range(0, 100).ToArray(), ItemTemplate = new DrawingDataTemplate(_ => new DrawingPanel { Height = 40 }), ItemsPanel = new DrawingItemsPanelTemplate(() => new DrawingVirtualizingWrapPanel { ItemWidth = 50, ItemHeight = 20 }) };
        items.SetViewport(0, 40, 20, 0); items.Measure(100, 40); items.Arrange(new(0, 0, 100, 40));
        Assert.AreEqual(20d, items.GetItemBounds(0).Height); Assert.AreEqual(1000d, items.TotalExtent);
    }
    [TestMethod]
    public void TreeMoveRechecksIndexesAfterMovingCallbackChangesSource()
    {
        var a = new object(); var b = new object(); var c = new object();
        var source = new ObservableCollection<object> { a, b, c };
        using var tree = new DrawingTreeView { ItemsSource = source };
        tree.ItemMoving += (_, _) => source.Move(0, 1);
        Assert.IsTrue(tree.TryMoveItem(a, null, 3));
        CollectionAssert.AreEqual(new[] { b, c, a }, source.ToArray());
    }
    [TestMethod]
    public async Task TreeLazyLoaderDeduplicatesAndIgnoresCancelledLateResults()
    {
        var parent = new object(); var child = new object(); var source = new ObservableCollection<object> { parent };
        var pending = new TaskCompletionSource<System.Collections.IEnumerable?>(); var calls = 0; CancellationToken token = default;
        using var tree = new DrawingTreeView { ItemsSource = source, HasUnloadedChildren = _ => true, Dispatcher = new ImmediateDispatcher(), LoadChildrenAsync = (_, cancellation) => { calls++; token = cancellation; return pending.Task; } };
        var first = tree.ExpandAsync(parent); Assert.AreSame(first, tree.ExpandAsync(parent)); Assert.AreEqual(1, calls);
        tree.SetIsExpanded(parent, false); Assert.IsTrue(token.IsCancellationRequested);
        pending.SetResult(new[] { child }); Assert.IsFalse(await first); Assert.IsFalse(tree.GetIsExpanded(parent));
        tree.LoadChildrenAsync = (_, _) => Task.FromResult<System.Collections.IEnumerable?>(new[] { child });
        Assert.IsTrue(await tree.ExpandAsync(parent)); Assert.IsTrue(tree.GetIsExpanded(parent));
        tree.SelectItem(child); Assert.AreSame(child, tree.SelectedItem);
    }
    [TestMethod]
    public async Task RemovedLazyNodeCannotPublishResultsAndLoaderErrorsAreExposed()
    {
        var item = new object(); var source = new ObservableCollection<object> { item };
        var pending = new TaskCompletionSource<System.Collections.IEnumerable?>();
        using var tree = new DrawingTreeView { ItemsSource = source, Dispatcher = new ImmediateDispatcher(), LoadChildrenAsync = (_, _) => pending.Task };
        var operation = tree.ExpandAsync(item); source.Clear(); pending.SetResult(new[] { new object() });
        Assert.IsFalse(await operation);
        tree.ItemsSource = new[] { item }; tree.LoadChildrenAsync = (_, _) => throw new InvalidOperationException("loader");
        Assert.IsFalse(await tree.ExpandAsync(item)); Assert.IsInstanceOfType<InvalidOperationException>(tree.LoadError);
    }
    [TestMethod]
    public void NavigationDirectContentStartsBorrowedSessionAndReleasesJournalPages()
    {
        var navigation = new DrawingNavigationView(); var pages = new List<DrawingPanel>();
        navigation.Register("page", _ => { var page = new DrawingPanel(); pages.Add(page); return page; }, DrawingPageCacheMode.Retain);
        navigation.Navigate("page"); navigation.Navigate("page"); using var borrowed = new DrawingPanel(); navigation.Content = borrowed;
        Assert.IsNull(navigation.CurrentRoute); Assert.IsFalse(navigation.CanGoBack); Assert.IsTrue(pages.All(p => p.IsDisposed));
        navigation.Dispose(); Assert.IsFalse(borrowed.IsDisposed); Assert.IsNull(borrowed.LogicalParent);
    }
    [TestMethod]
    public void NavigationDisposalFailuresDoNotLeaveJournalPointingAtOldContent()
    {
        using var navigation = new DrawingNavigationView();
        var outgoing = new ThrowingPage(); navigation.Register("bad-cleanup", _ => outgoing); navigation.Register("new", _ => new DrawingPanel());
        navigation.Navigate("bad-cleanup"); Assert.Throws<Exception>(() => navigation.Navigate("new"));
        Assert.AreEqual("new", navigation.CurrentRoute); Assert.AreNotSame(outgoing, navigation.Content); Assert.IsTrue(navigation.CanGoBack);
    }
    [TestMethod]
    public void NavigationCommittedLifecycleFailureKeepsMatchingHistory()
    {
        using var navigation = new ThrowingNavigation(); navigation.Register("old", _ => new DrawingPanel()); navigation.Register("new", _ => new DrawingPanel());
        navigation.Navigate("old"); navigation.ThrowAfterCommit = true;
        Assert.Throws<Exception>(() => navigation.Navigate("new")); Assert.AreEqual("new", navigation.CurrentRoute);
        Assert.AreSame(navigation, ((IDrawingElement)navigation.Content!).LogicalParent);
        navigation.ThrowAfterCommit = false;
    }
    [TestMethod]
    public void TabOverflowWheelCanScrollWithoutForcingSelectionReveal()
    {
        using var tabs = new DrawingTabControl { ItemsSource = new ObservableCollection<string> { "one", "two", "three", "four", "five" }, IsTabCloseEnabled = true };
        tabs.Resources.MergedDictionaries.Add(AntDesignStyles.CreateResources()); tabs.ApplyTemplate();
        tabs.Measure(120, 100); tabs.Arrange(new(0, 0, 120, 100));
        var strip = tabs.TemplateNameScope!.Find<DrawingTabStripPresenter>("PART_TabStrip")!;
        foreach (var header in strip.Children.OfType<DrawingTabHeader>())
        { header.ApplyTemplate(); Assert.IsNotNull(header.TemplateNameScope!.Find<DrawingButton>("PART_CloseButton")); }
        var wheel = new PointerEventArgs(PointerPhase.WheelChanged, PointerDeviceType.Mouse) { DeltaX = 0, DeltaY = -60 };
        DrawingInputRoutedEvents.RaisePointer(strip, DrawingInputRoutedEvents.PointerWheelChanged, wheel);
        Assert.IsTrue(strip.ScrollOffset > 0); tabs.Arrange(new(0, 0, 120, 100)); Assert.IsTrue(strip.ScrollOffset > 0);
    }
    [TestMethod]
    public void TouchSelectionHandlesDragRangeAndAreSuppressedForPasswordsOrDisabledInput()
    {
        using var box = new DrawingTextBox { Text = "abcdef", Padding = Thickness.Zero, SelectionHandleBrush = Brushes.Blue }; box.Arrange(new(0, 0, 200, 40));
        var context = new TextContext(); box.OnGotFocus(EventArgs.Empty);
        box.OnPointerPressed(Touch(PointerPhase.Pressed, 1, 16, 8)); box.DrawTemplateContent(context);
        box.OnPointerReleased(Touch(PointerPhase.Released, 1, 16, 8)); box.DrawTemplateContent(context);
        box.Selection = new(2, 2); context.Ellipses.Clear(); box.DrawTemplateContent(context);
        Assert.IsTrue(box.AreSelectionHandlesVisible); Assert.AreEqual(2, context.Ellipses.Count);
        var handle = context.Ellipses[0]; box.OnPointerPressed(Touch(PointerPhase.Pressed, 2, handle.X + 5, handle.Y + 5));
        box.OnPointerMoved(Touch(PointerPhase.Moved, 2, 24, 8)); box.DrawTemplateContent(context);
        Assert.AreEqual(4, box.Selection.End); Assert.AreEqual(3, box.Selection.Start);
        box.IsEnabled = false; Assert.IsFalse(box.AreSelectionHandlesVisible); box.IsEnabled = true; box.IsPassword = true; Assert.IsFalse(box.AreSelectionHandlesVisible);
    }
    [TestMethod]
    public void NestedPanTransfersAtChildBoundaryWithoutAccumulatingConsumedMotion()
    {
        using var scene = new DrawingScene(); using var leaf = new DrawingPanel { Height = 200 };
        using var inner = new DrawingScrollViewer { Content = leaf, Height = 100, IsInertiaEnabled = false };
        using var stack = new DrawingStack(); stack.Children.Add(inner); using var tail = new DrawingPanel { Height = 500 }; stack.Children.Add(tail);
        using var outer = new DrawingScrollViewer { Content = stack, IsInertiaEnabled = false }; scene.Children.Add(outer); scene.OnLoaded();
        outer.Measure(200, 200); outer.Arrange(new(0, 0, 200, 200));
        DrawingInputRoutedEvents.RaisePointer(leaf, DrawingInputRoutedEvents.PointerPressed, Touch(PointerPhase.Pressed, 1, 50, 80, 100));
        DrawingInputRoutedEvents.RaisePointer(leaf, DrawingInputRoutedEvents.PointerMoved, Touch(PointerPhase.Moved, 1, 50, 30, 120));
        Assert.AreEqual(50d, inner.VerticalOffset); Assert.AreEqual(0d, outer.VerticalOffset);
        inner.ScrollTo(100);
        // Coordinates are local to the original leaf, now displaced upward by the child offset.
        DrawingInputRoutedEvents.RaisePointer(leaf, DrawingInputRoutedEvents.PointerMoved, Touch(PointerPhase.Moved, 1, 50, 120, 140));
        Assert.AreEqual(10d, outer.VerticalOffset);
    }
    private sealed class ImmediateDispatcher : IMxuiDispatcher
    {
        public bool IsInvokeRequired => false;
        public void Invoke(Action action) => action();
        public Task InvokeAsync(Action action, CancellationToken cancellationToken = default) { cancellationToken.ThrowIfCancellationRequested(); action(); return Task.CompletedTask; }
        public Task<T> InvokeAsync<T>(Func<T> action, CancellationToken cancellationToken = default) { cancellationToken.ThrowIfCancellationRequested(); return Task.FromResult(action()); }
        public Task<T> InvokeAsync<T>(Func<Task<T>> action, CancellationToken cancellationToken = default) { cancellationToken.ThrowIfCancellationRequested(); return action(); }
    }
    [TestMethod]
    public void RemovingOneSelectedTreeRowPreservesOthersAndPublishesSelectionChange()
    {
        var a = new object(); var b = new object(); var c = new object(); var source = new ObservableCollection<object> { a, b, c };
        using var tree = new DrawingTreeView { ItemsSource = source, SelectionMode = SelectionMode.Multiple };
        tree.SelectItem(a); tree.SelectItem(b, toggle: true); var notifications = 0; tree.SelectionChanged += (_, _) => notifications++;
        source.Remove(a); Assert.AreEqual(1, tree.SelectedItems.Count); Assert.AreSame(b, tree.SelectedItem); Assert.IsTrue(notifications > 0);
        tree.SelectItem(c, toggle: true); source.Remove(c); Assert.AreEqual(1, tree.SelectedItems.Count); Assert.AreSame(b, tree.SelectedItem);
        using var root = new DrawingTreeViewItem { IsExpanded = true }; using var child = new DrawingTreeViewItem(); using var sibling = new DrawingTreeViewItem();
        root.Items.Add(child); using var collapsed = new DrawingTreeView { SelectionMode = SelectionMode.Multiple }; collapsed.Items.Add(root); collapsed.Items.Add(sibling);
        collapsed.SelectItem(child); collapsed.SelectItem(sibling, toggle: true); root.IsExpanded = false; root.Items.Remove(child);
        Assert.AreEqual(1, collapsed.SelectedItems.Count); Assert.IsFalse(collapsed.IsItemSelected(child)); Assert.AreSame(sibling, collapsed.SelectedItem);
    }
    [TestMethod]
    public void TabCloseShortcutBubblesFromCloseButtonToOwningControl()
    {
        var source = new ObservableCollection<string> { "one", "two" };
        using var tabs = new DrawingTabControl { ItemsSource = source, IsTabCloseEnabled = true };
        tabs.Resources.MergedDictionaries.Add(AntDesignStyles.CreateResources()); tabs.ApplyTemplate();
        var strip = tabs.TemplateNameScope!.Find<DrawingTabStripPresenter>("PART_TabStrip")!;
        var header = strip.Children.OfType<DrawingTabHeader>().First(); header.ApplyTemplate();
        var close = header.TemplateNameScope!.Find<DrawingButton>("PART_CloseButton")!;
        var key = new KeyEventArgs(Key.W, ModifierKeys.Ctrl);
        DrawingInputRoutedEvents.RaiseKeyDown(close, key);
        Assert.IsTrue(key.Handled); Assert.AreEqual(1, source.Count); Assert.AreEqual("two", tabs.SelectedItem);
    }
    [TestMethod]
    public async Task RemovingLazyNodeCancelsItsPendingLoadImmediately()
    {
        var item = new object(); var source = new ObservableCollection<object> { item }; CancellationToken token = default;
        var pending = new TaskCompletionSource<System.Collections.IEnumerable?>();
        using var tree = new DrawingTreeView { ItemsSource = source, Dispatcher = new ImmediateDispatcher(), LoadChildrenAsync = (_, cancellation) => { token = cancellation; return pending.Task; } };
        var operation = tree.ExpandAsync(item); source.Clear(); Assert.IsTrue(token.IsCancellationRequested);
        pending.SetResult(new object[0]); Assert.IsFalse(await operation);
    }
    [TestMethod]
    public void RuntimeEstimationAndOverscanPoliciesRefreshExistingViewport()
    {
        using var items = new DrawingVirtualizingItemsControl { ItemsSource = Enumerable.Range(0, 100).ToArray(), ItemTemplate = new DrawingDataTemplate(_ => new DrawingPanel { Height = 40 }) };
        items.SetViewport(0, 40, 20, 0); items.AutoEstimateItemExtent = true; items.Measure(100, 40);
        Assert.AreEqual(40d, items.GetItemBounds(0).Height); items.AutoEstimateItemExtent = false; Assert.AreEqual(20d, items.GetItemBounds(0).Height);
        using var spatial = new DrawingSpatialItemsControl { ItemsSource = Enumerable.Range(0, 100).ToArray(), ItemTemplate = Rows(), ItemWidth = 20, ItemHeight = 20, Columns = 10, Layout = DrawingSpatialLayout.UniformGrid, Overscan = 0 };
        spatial.SetViewport(new(20, 20, 20, 20)); Assert.AreEqual(1, spatial.ItemContainers.Count); spatial.Overscan = 1; Assert.AreEqual(9, spatial.ItemContainers.Count);
    }
    [TestMethod]
    public void TreeMoveCallbacksCannotReenterAnotherMove()
    {
        var a = new object(); var b = new object(); var source = new ObservableCollection<object> { a, b };
        using var tree = new DrawingTreeView { ItemsSource = source };
        tree.ItemMoving += (_, _) => Assert.IsFalse(tree.TryMoveItem(b, null, 0));
        Assert.IsTrue(tree.TryMoveItem(a, null, 2)); CollectionAssert.AreEqual(new[] { b, a }, source.ToArray());
    }
    [TestMethod]
    public void SharedInteractionPageUnloadsBorrowedContentAndCanRemountIt()
    {
        using var scene = new DrawingScene(); scene.Resources.MergedDictionaries.Add(AntDesignStyles.CreateResources());
        var page = new MicroSugar.Mxui.RenderSample.RenderSampleInteractions(); scene.Children.Add(page);
        scene.OnLoaded(); page.Measure(700, 3600); page.Arrange(new(0, 0, 700, 3600));
        var scrolls = Walk(page).OfType<DrawingScrollViewer>().ToArray(); Assert.IsTrue(scrolls.Length >= 4);
        Assert.IsTrue(Walk(page).OfType<DrawingTextBox>().Any(box => box.IsPassword));
        var navigation = Walk(page).OfType<DrawingNavigationView>().Single(); var initial = (IDrawingElement)navigation.Content!;
        var root = ((IDrawingContainer)page).Children.Single();
        var unloaded = new HashSet<IDrawingElement>();
        foreach (var scroll in scrolls) scroll.Unloaded += (_, _) => unloaded.Add(scroll);
        page.Dispose();
        Assert.AreEqual(scrolls.Length, unloaded.Count);
        Assert.IsTrue(scrolls.All(scroll => !scroll.IsDisposed && scroll.VisualRoot is null));
        Assert.IsFalse(initial.IsDisposed, "Borrowed descendants are reusable; unloading must not destroy them.");
        scene.Children.Add(root); root.Measure(700, 3600); root.Arrange(new(0, 0, 700, 3600));
        Assert.IsTrue(scrolls.All(scroll => ReferenceEquals(scroll.VisualRoot, scene)));
        Assert.AreSame(initial, navigation.Content);
        navigation.Dispose();
        Assert.IsTrue(initial.IsDisposed, "Navigation still owns and releases its factory-created pages.");
        static IEnumerable<IDrawingElement> Walk(IDrawingElement root)
        { yield return root; if (root is IDrawingContainer container) foreach (var child in container.Children) foreach (var descendant in Walk(child)) yield return descendant; }
    }
    private sealed class ThrowingPage : DrawingPanel { protected override void OnDispose() { base.OnDispose(); throw new InvalidOperationException("cleanup"); } }
    private sealed class ThrowingNavigation : DrawingNavigationView
    {
        public bool ThrowAfterCommit;
        protected override void OnContentChanged(object? oldContent, object? newContent) { base.OnContentChanged(oldContent, newContent); if (ThrowAfterCommit) throw new InvalidOperationException("observer"); }
    }
    private static DrawingDataTemplate Rows() => new(_ => new DrawingPanel { Height = 20 });
    private static PointerEventArgs Touch(PointerPhase phase, int id, double x, double y, long time = 0) => new(phase, PointerDeviceType.Touch) { X = x, Y = y, PointerId = id, Button = MouseButton.Left, Timestamp = time };
    private sealed class TextContext : IDrawingContext, ITextRangeGeometryContext
    {
        public readonly List<TextLayoutRequest> Requests = new();
        public readonly List<Rect> Ellipses = new();
        public TextLayout CreateTextLayout(TextLayoutRequest request) { Requests.Add(request); return new Layout(request); }
        public void DrawTextLayout(TextLayout layout, Point point, Color color) { }
        public Rect GetCaretBounds(TextLayout layout, int position) => new(position * 8, 0, 1, 16);
        public int HitTestTextPosition(TextLayout layout, Point point) => Math.Clamp((int)(point.X / 8), 0, layout.Request.Text.Length);
        public IReadOnlyList<Rect> GetTextRangeBounds(TextLayout layout, int start, int length) => new[] { new Rect(start * 8, 0, length * 8, 16) };
        public IDrawingState Save() => new State(); public void ConcatTransform(DrawingTransform transform) { } public void ClipRectangle(Rect rect) { }
        public void FillPath(IDrawingPath path, Color color, DrawingFillRule rule = DrawingFillRule.NonZero) { } public void StrokePath(IDrawingPath path, Color color, double width = 1) { }
        public void FillRectangle(Rect rect, Color color) { } public void FillEllipse(Rect rect, Color color) { Ellipses.Add(rect); } public void DrawLine(Point start, Point end, Color color, double width = 1) { }
        private sealed class State : IDrawingState { public void Dispose() { } }
        private sealed class Layout(TextLayoutRequest request) : TextLayout(request, new TextLayoutMetrics(new Size(request.Text.Length * 8, 16), Array.Empty<TextLineMetrics>())) { protected override void DisposeCore() { } }
    }
}
