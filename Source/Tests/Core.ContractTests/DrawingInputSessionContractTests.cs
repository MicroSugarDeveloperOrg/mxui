using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

public partial class DrawingSceneContractTests
{
    private sealed class InputLeaf : DrawingElement
    { public InputLeaf() { Focusable = true; } }
    private sealed class VisualInputPanel() : DrawingPanel(DrawingChildRelationship.Visual);

    private sealed class EditMenuPanel : DrawingPanel, ITextEditMenuSource
    {
        public Point Received;
        public int Requests, Version;
        public bool Refuse;
        public bool TryGetTextEditMenu(Point point, out TextEditMenu? menu)
        {
            Received = point; Requests++;
            var version = Version;
            menu = Refuse ? null : new TextEditMenu(new[] { TextEditMenuAction.SelectAll },
                _ => Task.FromResult(!IsDisposed && VisualRoot is not null && version == Version));
            return menu is not null;
        }
    }

    private sealed class SessionPanel : DrawingPanel, IDrawingInputSessionSource
    {
        public readonly SessionProbe Session = new();
        public IDrawingInputSession InputSession => Session;
        public override void OnVisualRootChanged(DrawingRootChangedEventArgs args)
        { if (args.OldRoot is not null) Session.Cancel(); base.OnVisualRootChanged(args); }
        protected override void OnDispose() { Session.Cancel(); base.OnDispose(); }
    }
    private sealed class SessionProbe : IDrawingInputSession
    {
        public KeyGesture ActivationGesture => new(Key.F9);
        public int Entries, Activations, Cancellations;
        public Action<IDrawingElement>? Enter;
        public Func<KeyEventArgs, bool>? Activate;
        public Action? Cancelling;
        public void EnterFocus(IDrawingElement target) { Entries++; Enter?.Invoke(target); }
        public bool TryActivate(KeyEventArgs args) { Activations++; return Activate?.Invoke(args) ?? true; }
        public void Cancel() { Cancellations++; Cancelling?.Invoke(); }
    }
    private sealed class ShortcutLeaf : DrawingElement, IDrawingKeyGestureTarget
    {
        public int Calls;
        public Func<KeyEventArgs, bool>? Handle;
        public bool TryHandleKeyGesture(KeyEventArgs args)
        { if (Handle is not null) return Handle(args); if (args.Key != Key.K || args.Modifiers != ModifierKeys.Ctrl) return false; if (!args.IsRepeat) Calls++; return true; }
    }
    private static void MountInput(DrawingScene scene, DrawingElement outside)
    { outside.Arrange(new Rect(300, 0, 80, 40)); scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty); outside.Focus(); }

    [TestMethod]
    public async Task CustomEditorMenuUsesAncestorCapabilityAndTransformedLocalCoordinates()
    {
        using var scene = Scene(); using var editor = new EditMenuPanel(); using var leaf = new InputLeaf();
        scene.Children.Add(editor); editor.Children.Add(leaf); scene.OnLoaded();
        editor.Arrange(new Rect(30, 20, 100, 60)); editor.RenderTransform = DrawingTransform.Translation(7, 3);
        leaf.Arrange(new Rect(5, 4, 20, 20));
        Assert.IsTrue(scene.TryGetTextEditMenu(new Point(44, 28), out var menu));
        Assert.AreEqual(new Point(7, 5), editor.Received); Assert.AreEqual(1, editor.Requests);
        Assert.IsFalse(editor.IsFocused, "The editor, not Scene, decides whether its menu needs focus.");
        Assert.IsTrue(await menu!.ExecuteAsync(TextEditMenuAction.SelectAll));
        editor.Version++; Assert.IsFalse(await menu.ExecuteAsync(TextEditMenuAction.SelectAll));
        Assert.IsFalse(scene.TryGetTextEditMenu(new Point(250, 150), out _));
        editor.IsHitTestVisible = false; Assert.IsFalse(scene.TryGetTextEditMenu(new Point(44, 28), out _));
    }

    [TestMethod]
    public void NearestEditorRefusalDoesNotLeakRequestToAnOuterEditor()
    {
        using var scene = Scene(); using var outer = new EditMenuPanel(); using var inner = new EditMenuPanel { Refuse = true };
        using var leaf = new InputLeaf(); scene.Children.Add(outer); outer.Children.Add(inner); inner.Children.Add(leaf);
        outer.Arrange(new Rect(0, 0, 100, 80)); inner.Arrange(new Rect(0, 0, 80, 60)); leaf.Arrange(new Rect(0, 0, 20, 20));
        scene.OnLoaded(); Assert.IsFalse(scene.TryGetTextEditMenu(new Point(5, 5), out _));
        Assert.AreEqual(1, inner.Requests); Assert.AreEqual(0, outer.Requests);
    }

    [TestMethod]
    public void CustomSessionEntersBeforeFocusChangesAndHandlesOnlyItsCommandGesture()
    {
        using var scene = Scene(); using var outside = new InputLeaf(); using var owner = new SessionPanel(); using var leaf = new InputLeaf();
        scene.Children.Add(outside); scene.Children.Add(owner); owner.Children.Add(leaf); MountInput(scene, outside);
        owner.Session.Enter = target => { Assert.AreSame(leaf, target); Assert.AreSame(outside, scene.FocusedElement); };
        leaf.Focus(); Assert.AreSame(leaf, scene.FocusedElement); Assert.AreEqual(1, owner.Session.Entries);
        var key = new KeyEventArgs(Key.F9); scene.OnKeyDown(key); Assert.IsTrue(key.Handled); Assert.AreEqual(1, owner.Session.Activations);
        scene.OnKeyDown(new(Key.F8)); scene.OnKeyDown(new(Key.A)); scene.OnKeyDown(new(Key.F9) { IsComposing = true });
        Assert.AreEqual(1, owner.Session.Activations);
        owner.IsVisible = false; scene.OnKeyDown(new(Key.F9)); Assert.AreEqual(1, owner.Session.Activations);
    }

    [TestMethod]
    public void FocusEntryFindsLogicalOwnerOfSeparatelyMountedVisualContent()
    {
        using var scene = Scene(); using var outside = new InputLeaf(); using var owner = new SessionPanel();
        using var presentation = new VisualInputPanel(); using var leaf = new InputLeaf();
        scene.Children.Add(outside); scene.Children.Add(owner); scene.Children.Add(presentation);
        owner.LogicalOnlyChildren.Add(leaf); presentation.Children.Add(leaf); MountInput(scene, outside);
        leaf.Focus(); Assert.AreEqual(1, owner.Session.Entries); Assert.AreSame(leaf, scene.FocusedElement);
    }

    [TestMethod]
    public void FocusEntryFindsTemplateOwnerAndDoesNotOverwriteReentrantFocus()
    {
        using var scene = Scene(); using var outside = new InputLeaf(); using var replacement = new InputLeaf(); using var owner = new SessionPanel();
        using var presentation = new VisualInputPanel(); using var leaf = new InputLeaf();
        scene.Children.Add(outside); scene.Children.Add(replacement); scene.Children.Add(owner); scene.Children.Add(presentation);
        presentation.Children.Add(leaf); DrawingTree.SetTemplatedParent(leaf, owner); MountInput(scene, outside);
        owner.Session.Enter = _ => replacement.Focus(); leaf.Focus();
        Assert.AreEqual(1, owner.Session.Entries); Assert.AreSame(replacement, scene.FocusedElement);
        owner.Session.Enter = null; leaf.Focus(); Assert.AreSame(leaf, scene.FocusedElement);
    }

    [TestMethod]
    public void SessionFocusFailureOrRemovalLeavesPreviousFocusAndCanRecover()
    {
        using var scene = Scene(); using var outside = new InputLeaf(); using var owner = new SessionPanel(); using var leaf = new InputLeaf();
        scene.Children.Add(outside); scene.Children.Add(owner); owner.Children.Add(leaf); MountInput(scene, outside);
        owner.Session.Enter = _ => throw new InvalidOperationException("enter");
        Assert.Throws<InvalidOperationException>(() => leaf.Focus()); Assert.AreSame(outside, scene.FocusedElement);
        owner.Session.Enter = _ => owner.Children.Remove(leaf); leaf.Focus(); Assert.AreSame(outside, scene.FocusedElement);
        owner.Session.Enter = null; owner.Children.Add(leaf); leaf.Focus(); Assert.AreSame(leaf, scene.FocusedElement);
    }

    [TestMethod]
    public void LostFocusCallbackCannotOverwriteReentrantReplacementFocus()
    {
        using var scene = Scene(); using var outside = new InputLeaf(); using var target = new InputLeaf(); using var replacement = new InputLeaf();
        scene.Children.Add(outside); scene.Children.Add(target); scene.Children.Add(replacement); MountInput(scene, outside);
        outside.LostFocus += (_, _) => replacement.Focus(); target.Focus();
        Assert.AreSame(replacement, scene.FocusedElement);
    }

    [TestMethod]
    public void SessionActivationSnapshotsOwnersAndRecoversAfterCallbackFailure()
    {
        using var scene = Scene(); using var outside = new InputLeaf(); using var first = new SessionPanel(); using var second = new SessionPanel();
        scene.Children.Add(outside); scene.Children.Add(first); scene.Children.Add(second); MountInput(scene, outside);
        first.Session.Activate = _ => { scene.Children.Remove(second); return false; };
        scene.OnKeyDown(new(Key.F9)); Assert.AreEqual(1, first.Session.Activations); Assert.AreEqual(0, second.Session.Activations);
        first.Session.Activate = _ => throw new InvalidOperationException("activate");
        Assert.Throws<InvalidOperationException>(() => scene.OnKeyDown(new(Key.F9)));
        first.Session.Activate = null; var key = new KeyEventArgs(Key.F9); scene.OnKeyDown(key); Assert.IsTrue(key.Handled);
        scene.Children.Remove(first); scene.OnKeyDown(new(Key.F9)); Assert.AreEqual(3, first.Session.Activations);
    }

    [TestMethod]
    public void SessionCancellationFailureStillReleasesFocusCaptureAndPeers()
    {
        using var scene = Scene(); using var outside = new InputLeaf(); using var first = new SessionPanel(); using var second = new SessionPanel();
        scene.Children.Add(outside); scene.Children.Add(first); scene.Children.Add(second); MountInput(scene, outside);
        scene.OnPointerPressed(Pointer(310, 10, 12)); Assert.AreSame(outside, scene.GetCapturedElement(12));
        first.Session.Cancelling = () => throw new InvalidOperationException("cancel");
        Assert.Throws<InvalidOperationException>(() => scene.OnLostFocus(EventArgs.Empty));
        Assert.AreEqual(1, second.Session.Cancellations); Assert.IsNull(scene.FocusedElement); Assert.AreEqual(0, scene.CaptureCount);
        Assert.IsFalse(scene.IsFocused); first.Session.Cancelling = null;
        scene.OnGotFocus(EventArgs.Empty); scene.OnLostFocus(EventArgs.Empty); Assert.AreEqual(2, second.Session.Cancellations);
    }

    [TestMethod]
    public void SessionActivationAndCancellationReentryDoNotRecursivelyDispatch()
    {
        using var scene = Scene(); using var outside = new InputLeaf(); using var owner = new SessionPanel();
        scene.Children.Add(outside); scene.Children.Add(owner); MountInput(scene, outside);
        owner.Session.Activate = _ => { scene.OnKeyDown(new(Key.F9)); return true; };
        scene.OnKeyDown(new(Key.F9)); Assert.AreEqual(1, owner.Session.Activations);
        owner.Session.Cancelling = () => scene.OnLostFocus(EventArgs.Empty);
        scene.OnLostFocus(EventArgs.Empty); Assert.AreEqual(1, owner.Session.Cancellations);
        owner.Session.Cancelling = null;
    }

    [TestMethod]
    public void UnloadDetachAndOwnerRemovalCancelWithoutKeepingGlobalRegistrations()
    {
        using var scene = Scene(); using var outside = new InputLeaf(); using var owner = new SessionPanel();
        scene.Children.Add(outside); scene.Children.Add(owner); MountInput(scene, outside);
        scene.OnUnloaded(); Assert.IsTrue(owner.Session.Cancellations > 0);
        scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty);
        var renderer = scene.CreateRenderer(); renderer.Attach(new Surface());
        var before = owner.Session.Cancellations; renderer.Detach(); Assert.AreEqual(before + 1, owner.Session.Cancellations);
        scene.Children.Remove(owner); var calls = owner.Session.Activations;
        scene.OnKeyDown(new(Key.F9)); Assert.AreEqual(calls, owner.Session.Activations);
        scene.Children.Add(owner); scene.OnKeyDown(new(Key.F9)); Assert.AreEqual(calls + 1, owner.Session.Activations);
    }

    [TestMethod]
    public void GenericShortcutTargetsIncludeLogicalOnlyContentAndRespectRemovalAndIme()
    {
        using var scene = Scene(); using var outside = new InputLeaf(); using var owner = new DrawingPanel(); using var command = new ShortcutLeaf();
        scene.Children.Add(outside); scene.Children.Add(owner); owner.LogicalOnlyChildren.Add(command); MountInput(scene, outside);
        var key = new KeyEventArgs(Key.K, ModifierKeys.Ctrl); scene.OnKeyDown(key); Assert.IsTrue(key.Handled); Assert.AreEqual(1, command.Calls);
        scene.OnKeyDown(new(Key.K, ModifierKeys.Ctrl, true)); Assert.AreEqual(1, command.Calls);
        scene.OnKeyDown(new(Key.K, ModifierKeys.Ctrl) { IsComposing = true }); Assert.AreEqual(1, command.Calls);
        command.IsVisible = false; scene.OnKeyDown(new(Key.K, ModifierKeys.Ctrl)); Assert.AreEqual(1, command.Calls);
        command.IsVisible = true; owner.LogicalOnlyChildren.Remove(command); scene.OnKeyDown(new(Key.K, ModifierKeys.Ctrl)); Assert.AreEqual(1, command.Calls);
    }

    private sealed class DragPanel : DrawingPanel, IDrawingDragCaptureElement
    { public bool IsPointerDragging => true; }

    [TestMethod]
    public void CaptureTransferChecksExpectedPointerRootAndVisualAncestorAndRoutesRelease()
    {
        using var scene = Scene(); using var other = Scene(); using var parent = new DragPanel(); using var leaf = new InputLeaf();
        using var sibling = new InputLeaf(); using var foreign = new InputLeaf();
        scene.Children.Add(parent); parent.Children.Add(leaf); scene.Children.Add(sibling); other.Children.Add(foreign);
        parent.Arrange(new Rect(0, 0, 100, 80)); leaf.Arrange(new Rect(0, 0, 20, 20)); sibling.Arrange(new Rect(200, 0, 20, 20)); scene.OnLoaded();
        scene.OnPointerPressed(Pointer(5, 5, 41)); var host = (IDrawingPointerCapture)scene;
        Assert.IsFalse(host.TryTransferPointerCapture(42, leaf, parent));
        Assert.IsFalse(host.TryTransferPointerCapture(41, sibling, parent));
        Assert.IsFalse(host.TryTransferPointerCapture(41, leaf, sibling));
        Assert.IsFalse(host.TryTransferPointerCapture(41, leaf, foreign));
        Assert.IsTrue(host.TryTransferPointerCapture(41, leaf, parent)); Assert.AreSame(parent, scene.GetCapturedElement(41));
        Assert.IsFalse(host.TryTransferPointerCapture(41, leaf, parent));
        var releases = 0; parent.PointerReleased += (_, _) => releases++;
        scene.OnPointerReleased(Pointer(250, 150, 41)); Assert.AreEqual(1, releases); Assert.AreEqual(0, scene.CaptureCount);
    }

    [TestMethod]
    public void TransferredCaptureIsCancelledWhenItsPressCallbackFails()
    {
        using var scene = Scene(); using var parent = new DragPanel(); using var leaf = new InputLeaf();
        scene.Children.Add(parent); parent.Children.Add(leaf); parent.Arrange(new Rect(0, 0, 100, 80)); leaf.Arrange(new Rect(0, 0, 20, 20)); scene.OnLoaded();
        using var handler = DrawingTree.AddHandler(parent, DrawingInputRoutedEvents.PointerPressed, (_, args) =>
        {
            Assert.IsTrue(scene.TryTransferPointerCapture(args.Pointer.PointerId!.Value, args.OriginalSource!, parent));
            throw new InvalidOperationException("press");
        });
        var cancellations = 0; parent.PointerCancelled += (_, _) => cancellations++;
        Assert.Throws<InvalidOperationException>(() => scene.OnPointerPressed(Pointer(5, 5, 51)));
        Assert.AreEqual(1, cancellations); Assert.AreEqual(0, scene.CaptureCount);
    }

    [TestMethod]
    public void FailingPressDoesNotCancelAReentrantReplacementCapture()
    {
        using var scene = Scene(); using var first = new InputLeaf(); using var next = new InputLeaf();
        scene.Children.Add(first); scene.Children.Add(next); first.Arrange(new Rect(0, 0, 20, 20)); next.Arrange(new Rect(100, 0, 20, 20)); scene.OnLoaded();
        first.PointerPressed += (_, _) =>
        {
            scene.OnPointerCancelled(new(PointerPhase.Cancelled, PointerDeviceType.Mouse) { PointerId = 61 });
            scene.OnPointerPressed(Pointer(105, 5, 61)); throw new InvalidOperationException("old press");
        };
        Assert.Throws<InvalidOperationException>(() => scene.OnPointerPressed(Pointer(5, 5, 61)));
        Assert.AreSame(next, scene.GetCapturedElement(61)); scene.OnPointerCancelled(); Assert.AreEqual(0, scene.CaptureCount);
    }

    private sealed class InputPolicyPopup : DrawingPopup
    {
        public IDrawingElement? RelatedTarget;
        public int PointerDismissals, KeyDismissals;
        public override Point? PlacementAnchor => new Point(10, 8);
        protected override Size MeasureOverride(Size constraint) => new(60, 30);
        public override bool ContainsInputTarget(IDrawingElement? hit) => ReferenceEquals(hit, RelatedTarget) || base.ContainsInputTarget(hit);
        public override void DismissFromPointer() { PointerDismissals++; base.DismissFromPointer(); }
        public override bool DismissFromKey(KeyEventArgs args)
        { if (args.Key != Key.F8) return false; KeyDismissals++; Close(); return true; }
    }

    [TestMethod]
    public void CustomPopupOwnsItsInputDomainDismissalAndPlacementAnchor()
    {
        using var scene = Scene(); using var anchor = new InputLeaf(); using var related = new InputLeaf();
        using var popup = new InputPolicyPopup { PlacementTarget = anchor, RelatedTarget = related, MatchTargetWidth = false };
        scene.Children.Add(anchor); scene.Children.Add(related); scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty);
        anchor.Arrange(new Rect(20, 20, 40, 30)); related.Arrange(new Rect(200, 0, 40, 30));
        popup.IsOpen = true; scene.HitTest(Point.Zero); Assert.AreEqual(new Point(30, 28), new Point(popup.LayoutRect.X, popup.LayoutRect.Y));
        scene.OnPointerPressed(Pointer(210, 10)); Assert.IsTrue(popup.IsOpen); scene.OnPointerReleased(Pointer(210, 10));
        scene.OnPointerPressed(Pointer(350, 150)); Assert.IsFalse(popup.IsOpen); Assert.AreEqual(1, popup.PointerDismissals); Assert.AreEqual(0, scene.CaptureCount);
        popup.IsOpen = true; var key = new KeyEventArgs(Key.F8); scene.OnKeyDown(key);
        Assert.IsTrue(key.Handled); Assert.IsFalse(popup.IsOpen); Assert.AreEqual(1, popup.KeyDismissals);
    }

    [TestMethod]
    public void MenuSessionReleasesPriorFocusOnTemplateRemovalAndFocusLoss()
    {
        using var scene = Scene(); using var outside = new InputLeaf(); using var menu = new DrawingMenu(); using var item = new DrawingMenuItem { Header = "File" };
        menu.Items.Add(item); scene.Children.Add(outside); scene.Children.Add(menu); using var styles = AntDesignStyles.Attach(scene); MountInput(scene, outside);
        scene.OnKeyDown(new(Key.F10)); Assert.AreSame(outside, menu.PreviousFocus);
        menu.Template = null; Assert.IsNull(menu.PreviousFocus); Assert.IsFalse(item.IsSubMenuOpen);
        scene.OnLostFocus(EventArgs.Empty); Assert.IsNull(menu.PreviousFocus);
        scene.OnGotFocus(EventArgs.Empty); scene.Children.Remove(menu); Assert.IsFalse(item.IsDisposed); Assert.IsNull(menu.PreviousFocus);
    }

    private sealed class PortableInputRoot : DrawingPanel, IDrawingScene, IDrawingPointerCapture
    {
        public IDrawingElement? FocusedElement { get; private set; }
        public bool FocusVisible => true;
        public bool ShowAccessKeys => false;
        public bool ProcessAccessKey(string key) => false;
        public ITextClipboard? TextClipboard { get; set; }
        public IMxuiDispatcher? TextClipboardDispatcher { get; set; }
        public IDrawingElement? Captured;
        public int Transfers;
        public IDrawingElement? GetCapturedElement(int? id) => Captured;
        public PortableInputRoot()
        {
            FocusRequested += (sender, _) =>
            {
                if (sender is not IDrawingElement target || ReferenceEquals(target, this) || ReferenceEquals(target, FocusedElement)) return;
                FocusedElement?.OnLostFocus(EventArgs.Empty); FocusedElement = target; target.OnGotFocus(EventArgs.Empty);
            };
        }
        public bool TryTransferPointerCapture(int pointerId, IDrawingElement expected, IDrawingElement target)
        { Transfers++; if (!ReferenceEquals(expected, Captured)) return false; Captured = target; return true; }
    }

    [TestMethod]
    public async Task TextEditorBuildsAndValidatesMenuOnAnIndependentSceneInterface()
    {
        using var root = new PortableInputRoot(); using var box = new DrawingTextBox { Text = "abc" }; using var outside = new InputLeaf();
        root.Children.Add(box); root.Children.Add(outside); root.OnLoaded();
        Assert.IsTrue(((ITextEditMenuSource)box).TryGetTextEditMenu(Point.Zero, out var menu));
        Assert.AreSame(box, root.FocusedElement); Assert.IsTrue(await menu!.ExecuteAsync(TextEditMenuAction.SelectAll));
        Assert.AreEqual(3, box.Selection.Length);
        box.Selection = new(0, 0); Assert.IsTrue(box.TryGetTextEditMenu(Point.Zero, out menu));
        outside.Focus(); Assert.IsFalse(await menu!.ExecuteAsync(TextEditMenuAction.SelectAll));
        root.Children.Remove(box); Assert.IsFalse(box.TryGetTextEditMenu(Point.Zero, out _));
    }

    [TestMethod]
    public void MenuSessionRestoresFocusOnAnIndependentSceneInterface()
    {
        using var root = new PortableInputRoot(); using var outside = new InputLeaf(); using var menu = new DrawingMenu();
        using var item = new DrawingMenuItem { Header = "File" }; menu.Items.Add(item);
        root.Children.Add(outside); root.Children.Add(menu); using var styles = AntDesignStyles.Attach(root); root.OnLoaded();
        root.Focusable = true; root.OnGotFocus(EventArgs.Empty); Assert.IsTrue(root.IsFocused); outside.Focus();
        Assert.IsTrue(menu.InputSession.TryActivate(new(Key.F10))); Assert.AreSame(item, root.FocusedElement);
        Assert.AreSame(outside, menu.PreviousFocus); menu.Close(); Assert.AreSame(outside, root.FocusedElement); Assert.IsNull(menu.PreviousFocus);
        menu.InputSession.TryActivate(new(Key.F10)); menu.InputSession.Cancel(); Assert.IsNull(menu.PreviousFocus);
    }

    [TestMethod]
    public void DataGridCellDragUsesOptionalCaptureCapabilityAndGracefullyOmitsItWithoutAHost()
    {
        using var root = new PortableInputRoot(); using var grid = new DrawingDataGrid
            { Width = 200, Height = 160, SelectionUnit = DrawingDataGridSelectionUnit.Cell, ItemsSource = new[] { "a", "b" } };
        grid.Columns.Add(new DrawingDataGridTextColumn { Width = GridLength.Pixels(100) });
        root.Children.Add(grid); using var styles = AntDesignStyles.Attach(root); root.OnLoaded(); grid.Arrange(new Rect(0, 0, 200, 160));
        var cell = grid.TemplateNameScope!.Get<DrawingDataGridPresenter>("PART_DataGridPresenter").FindCell(0, 0)!;
        root.Captured = cell;
        DrawingInputRoutedEvents.RaisePointer(cell, DrawingInputRoutedEvents.PointerPressed, Pointer(5, 5, 71));
        Assert.AreEqual(1, root.Transfers); Assert.AreSame(grid, root.Captured); Assert.IsTrue(grid.IsPointerDragging);
        DrawingInputRoutedEvents.RaisePointer(grid, DrawingInputRoutedEvents.PointerCancelled,
            new(PointerPhase.Cancelled, PointerDeviceType.Mouse) { PointerId = 71 });
        Assert.IsFalse(grid.IsPointerDragging);
        root.Captured = null;
        DrawingInputRoutedEvents.RaisePointer(cell, DrawingInputRoutedEvents.PointerPressed, Pointer(5, 5, 72));
        Assert.AreEqual(2, root.Transfers); Assert.IsFalse(grid.IsPointerDragging, "Failed capture still permits click selection, not an orphan drag.");
        Assert.AreEqual(0, grid.CurrentRowIndex); Assert.AreEqual(0, grid.CurrentColumnIndex);
        root.Children.Remove(grid);
        using var plain = new PlainInputRoot(); using var plainStyles = AntDesignStyles.Attach(plain);
        plain.Children.Add(grid); plain.OnLoaded(); grid.Arrange(new Rect(0, 0, 200, 160));
        cell = grid.TemplateNameScope!.Get<DrawingDataGridPresenter>("PART_DataGridPresenter").FindCell(0, 0)!;
        DrawingInputRoutedEvents.RaisePointer(cell, DrawingInputRoutedEvents.PointerPressed, Pointer(5, 5, 73));
        Assert.IsFalse(grid.IsPointerDragging); Assert.AreEqual(0, grid.CurrentRowIndex);
    }
    private sealed class PlainInputRoot : DrawingPanel, IDrawingRoot;

    [TestMethod]
    public void PopupCloseFailureDoesNotStrandAnotherPopupDuringFocusLoss()
    {
        using var scene = Scene(); using var anchor = new InputLeaf();
        using var first = new InputPolicyPopup { PlacementTarget = anchor };
        using var second = new InputPolicyPopup { PlacementTarget = anchor };
        scene.Children.Add(anchor); scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty);
        first.IsOpen = true; second.IsOpen = true;
        first.Closed += (_, _) => throw new InvalidOperationException("closed");
        Assert.Throws<InvalidOperationException>(() => scene.OnLostFocus(EventArgs.Empty));
        Assert.IsFalse(first.IsOpen); Assert.IsFalse(second.IsOpen); Assert.IsNull(scene.FocusedElement); Assert.IsFalse(scene.IsFocused);
    }

    [TestMethod]
    public void PressAndCancellationFailuresAreBothReportedWithoutKeepingCapture()
    {
        using var scene = Scene(); using var leaf = new InputLeaf(); scene.Children.Add(leaf); scene.OnLoaded(); leaf.Arrange(new Rect(0, 0, 20, 20));
        leaf.PointerPressed += (_, _) => throw new InvalidOperationException("press");
        leaf.PointerCancelled += (_, _) => throw new ArgumentException("cancel");
        var error = Assert.Throws<AggregateException>(() => scene.OnPointerPressed(Pointer(5, 5, 81)));
        Assert.AreEqual(2, error.Flatten().InnerExceptions.Count); Assert.AreEqual(0, scene.CaptureCount);
    }

    [TestMethod]
    public void ShortcutCallbackCannotActivateAnAlreadyQueuedRemovedLogicalPeer()
    {
        using var scene = Scene(); using var outside = new InputLeaf(); using var owner = new DrawingPanel();
        using var first = new ShortcutLeaf(); using var second = new ShortcutLeaf();
        scene.Children.Add(outside); scene.Children.Add(owner); owner.LogicalOnlyChildren.Add(first); owner.LogicalOnlyChildren.Add(second);
        MountInput(scene, outside); first.Handle = _ => { owner.LogicalOnlyChildren.Remove(second); return false; };
        scene.OnKeyDown(new(Key.K, ModifierKeys.Ctrl)); Assert.AreEqual(0, second.Calls);
        first.Handle = null; scene.OnKeyDown(new(Key.K, ModifierKeys.Ctrl)); Assert.AreEqual(1, first.Calls);
        owner.LogicalOnlyChildren.Add(second); first.Handle = _ => { owner.IsVisible = false; return false; };
        scene.OnKeyDown(new(Key.K, ModifierKeys.Ctrl)); Assert.AreEqual(0, second.Calls);
    }
}
