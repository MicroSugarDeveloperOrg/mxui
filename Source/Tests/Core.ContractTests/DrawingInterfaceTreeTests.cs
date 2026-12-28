using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

public partial class DrawingSceneContractTests
{
    [TestMethod]
    public void DrawingStackArrangesInterfaceOnlyChildren()
    {
        using var stack = new DrawingStack { Orientation = Orientation.Horizontal, Spacing = 7 };
        using var first = new ForeignElement { Width = 30, Height = 20, UseExplicitMeasure = true };
        using var second = new ForeignElement { Width = 40, Height = 25, UseExplicitMeasure = true };
        stack.Children.Add(first); stack.Children.Add(second);
        stack.Measure(200, 100); stack.Arrange(new Rect(0, 0, 200, 100));
        Assert.AreEqual(0d, first.LayoutRect.X);
        Assert.AreEqual(37d, second.LayoutRect.X);
        Assert.AreSame(stack, second.VisualParent);
    }

    private sealed class ForeignRoot : ForeignContainer, IDrawingRoot { }

    [TestMethod]
    public void RootContractRejectsForeignRootsWithoutConcreteLayerChecks()
    {
        using var parent = new DrawingPanel();
        using var root = new ForeignRoot();
        Assert.ThrowsExactly<InvalidOperationException>(() => parent.Children.Add(root));
        Assert.IsNull(root.VisualParent);
        Assert.AreEqual(0, parent.Children.Count);
    }

    [TestMethod]
    public void InterfaceOnlyElementsParticipateInTheWholeDrawingPipeline()
    {
        using var scene = Scene();
        using var container = new ForeignContainer(); container.Arrange(new Rect(10, 20, 100, 100));
        using var leaf = new ForeignElement(); leaf.Arrange(new Rect(5, 5, 40, 30));
        container.Children.Add(leaf); scene.Children.Add(container);
        Assert.IsFalse(typeof(DrawingElement).IsAssignableFrom(leaf.GetType()));
        Assert.AreSame(container, leaf.VisualParent); Assert.AreSame(scene, container.VisualParent);
        Assert.AreSame(leaf, scene.HitTest(new Point(18, 28))); Assert.IsTrue(leaf.LayoutUpdates > 0);
        scene.OnGotFocus(EventArgs.Empty); Assert.AreSame(leaf, scene.FocusedElement);
        scene.OnPointerPressed(Pointer(18, 28));
        Assert.AreSame(leaf, scene.CapturedElement); Assert.AreEqual(3d, leaf.LastPointerX);
        scene.OnPointerReleased(Pointer(18, 28)); Assert.AreEqual(1, leaf.Releases);
        scene.OnKeyDown(new(Key.Space)); Assert.AreEqual(1, leaf.KeyPresses);
        var invalidations = 0; scene.Invalidated += (_, _) => invalidations++;
        leaf.InvalidateVisual(); Assert.AreEqual(1, invalidations);
        var surface = new Surface(); var renderer = scene.CreateRenderer();
        renderer.Attach(surface); renderer.Resize(surface.Info); renderer.Render(new(1, TimeSpan.Zero, TimeSpan.Zero));
        Assert.AreEqual(1, leaf.Draws); Assert.AreEqual(1, surface.Begins);
        renderer.Detach(); Assert.AreEqual(1, leaf.ResourceReleases);
        container.Children.Remove(leaf);
        Assert.IsNull(leaf.VisualParent); Assert.IsNull(scene.FocusedElement); Assert.IsFalse(leaf.IsDisposed);
    }

    [TestMethod]
    public void OptionalVisualStateWorksForInterfaceOnlyElements()
    {
        using var scene = Scene();
        using var foreign = new ForeignVisualElement();
        foreign.Arrange(new Rect(0, 0, 40, 40));
        using var ordinary = new ForeignElement();
        ordinary.Arrange(new Rect(0, 0, 40, 40));
        scene.Children.Add(foreign); scene.Children.Add(ordinary);
        foreign.ZIndex = 1;
        Assert.AreSame(foreign, scene.HitTest(new Point(10, 10)));
        foreign.RenderTransform = DrawingTransform.Translation(50, 0);
        Assert.AreSame(ordinary, scene.HitTest(new Point(10, 10)));
        Assert.AreSame(foreign, scene.HitTest(new Point(60, 10)));
        scene.OnPointerPressed(Pointer(60, 10));
        Assert.AreEqual(10d, foreign.LastPointerX);
        scene.OnPointerReleased(Pointer(60, 10));
    }

    private sealed class ForeignVisualElement : ForeignElement, IDrawingVisualState
    {
        private DrawingTransform _renderTransform = DrawingTransform.Identity;
        private int _zIndex;
        public DrawingTransform RenderTransform
        {
            get => _renderTransform;
            set { _renderTransform = value; InvalidateVisual(); }
        }
        public int ZIndex
        {
            get => _zIndex;
            set { _zIndex = value; InvalidateVisual(); }
        }
    }

    [TestMethod]
    public void InterfaceContainerAllowsBuiltInChildrenAndPreservesTreeInvariants()
    {
        using var root = new ForeignContainer(); using var nested = new ForeignContainer();
        using var button = new DrawingButton();
        root.Children.Add(nested); nested.Children.Add(button);
        Assert.AreSame(nested, button.VisualParent);
        Assert.ThrowsExactly<InvalidOperationException>(() => nested.Children.Add(root));
        Assert.ThrowsExactly<InvalidOperationException>(() => root.Children.Add(button));
        Assert.ThrowsExactly<InvalidOperationException>(() => root.Children.Add(nested));
        nested.Children.Remove(button); root.Children.Add(button); Assert.AreSame(root, button.VisualParent);
        button.Dispose(); Assert.IsFalse(root.Children.Contains(button));
        Assert.IsNull(button.VisualParent);
    }

    [TestMethod]
    public void MembershipUsesReferenceIdentityEvenWithValueEqualityOverrides()
    {
        using var root = new ForeignContainer();
        using var a = new EqualElement(); using var b = new EqualElement(); using var outsider = new EqualElement();
        root.Children.Add(a); root.Children.Add(b);
        Assert.IsFalse(root.Children.Contains(outsider));
        Assert.AreEqual(1, root.Children.IndexOf(b));
        root.Children.Remove(b); Assert.AreSame(a, root.Children.Single());
        Assert.AreSame(root, a.VisualParent); Assert.IsNull(b.VisualParent);
        root.Children[0] = b; Assert.IsNull(a.VisualParent); Assert.AreSame(root, b.VisualParent);
    }

    [TestMethod]
    public void FailedTreeNotificationsLeaveCommittedLinksConsistentAndGuardRecovers()
    {
        using var root = new ForeignContainer(); using var node = new ForeignElement { FailAncestry = true };
        Assert.ThrowsExactly<InvalidOperationException>(() => root.Children.Add(node));
        Assert.AreSame(root, node.VisualParent); Assert.AreSame(node, root.Children.Single());
        Assert.ThrowsExactly<InvalidOperationException>(() => root.Children.Remove(node));
        Assert.IsNull(node.VisualParent); Assert.AreEqual(0, root.Children.Count);
        node.FailAncestry = false; root.Children.Add(node); root.Children.Clear();
        Assert.IsNull(node.VisualParent);
    }

    [TestMethod]
    public void ForeignDisposalRemovesCaptureAndFocusAndBadParentImplementationIsRejected()
    {
        using var scene = Scene(); using var node = new ForeignElement();
        node.Arrange(new Rect(0, 0, 40, 40)); scene.Children.Add(node); scene.OnGotFocus(EventArgs.Empty);
        scene.OnPointerPressed(Pointer(10, 10)); node.Dispose();
        Assert.IsNull(node.VisualParent); Assert.IsNull(scene.CapturedElement); Assert.IsNull(scene.FocusedElement);
        using var bad = new WrongParentElement();
        Assert.ThrowsExactly<InvalidOperationException>(() => scene.Children.Add(bad));
        Assert.IsNull(DrawingTree.GetVisualParent(bad)); Assert.AreEqual(0, scene.Children.Count);
    }

    [TestMethod]
    public void ForeignSubscriptionFailure_RollsBackLinksAndReleasesMutationGuard()
    {
        using var owner = new ForeignContainer();
        using var child = new ForeignElement { FailInvalidatedSubscription = true };
        Assert.ThrowsExactly<InvalidOperationException>(() => owner.Children.Add(child));
        Assert.IsNull(DrawingTree.GetVisualParent(child));
        Assert.IsNull(DrawingTree.GetLogicalParent(child));
        Assert.AreEqual(0, owner.Children.Count);
        child.FailInvalidatedSubscription = false;
        owner.Children.Add(child);
        Assert.AreSame(owner, child.VisualParent);
    }

    [TestMethod]
    public void ForeignUnsubscriptionFailure_DoesNotLeaveCommittedParentLinks()
    {
        using var owner = new ForeignContainer();
        using var child = new ForeignElement();
        owner.Children.Add(child);
        child.FailInvalidatedUnsubscription = true;
        Assert.ThrowsExactly<InvalidOperationException>(() => owner.Children.Remove(child));
        Assert.IsNull(DrawingTree.GetVisualParent(child));
        Assert.IsNull(DrawingTree.GetLogicalParent(child));
        Assert.AreEqual(0, owner.Children.Count);
        child.FailInvalidatedUnsubscription = false;
        using var other = new ForeignElement();
        owner.Children.Add(other);
        Assert.AreSame(owner, other.VisualParent);
    }

    [TestMethod]
    public void ForeignAttachAndCleanupFailures_AreReportedTogetherWithLinksRolledBack()
    {
        using var owner = new ForeignContainer();
        using var child = new ForeignElement
        {
            FailInvalidatedSubscription = true,
            FailInvalidatedUnsubscription = true
        };
        var error = Assert.ThrowsExactly<AggregateException>(() => owner.Children.Add(child));
        Assert.AreEqual(2, error.InnerExceptions.Count);
        Assert.IsNull(DrawingTree.GetVisualParent(child));
        Assert.IsNull(DrawingTree.GetLogicalParent(child));
        Assert.AreEqual(0, owner.Children.Count);
        child.FailInvalidatedUnsubscription = false;
    }

    [TestMethod]
    public void OrdinaryChildrenMaintainVisualAndLogicalLinksAndRaiseCommittedEvents()
    {
        using var owner = new ForeignContainer(); using var child = new ForeignElement();
        var visual = new List<DrawingParentChangedEventArgs>();
        var logical = new List<DrawingParentChangedEventArgs>();
        var ancestry = 0;
        child.VisualParentChanged += (_, e) => visual.Add(e);
        child.LogicalParentChanged += (_, e) => logical.Add(e);
        child.AncestryChanged += (_, _) => ancestry++;

        owner.Children.Add(child);
        Assert.AreSame(owner, child.VisualParent);
        Assert.AreSame(owner, child.LogicalParent);
        Assert.AreSame(child, owner.LogicalChildren.Single());
        Assert.AreEqual(1, visual.Count); Assert.IsNull(visual[0].OldParent); Assert.AreSame(owner, visual[0].NewParent);
        Assert.AreEqual(1, logical.Count); Assert.IsNull(logical[0].OldParent); Assert.AreSame(owner, logical[0].NewParent);

        owner.Children.Remove(child);
        Assert.IsNull(child.VisualParent); Assert.IsNull(child.LogicalParent);
        Assert.AreEqual(2, visual.Count); Assert.AreSame(owner, visual[1].OldParent); Assert.IsNull(visual[1].NewParent);
        Assert.AreEqual(2, logical.Count); Assert.AreEqual(2, ancestry);
    }

    [TestMethod]
    public void TemplateVisualsCanRemainOutsideLogicalTreeAndTrackTemplatedParent()
    {
        using var owner = new ForeignVisualContainer(); using var child = new ForeignElement();
        var templateChanges = 0;
        child.TemplatedParentChanged += (_, e) =>
        {
            templateChanges++;
            Assert.AreSame(owner, e.NewParent);
        };

        owner.Children.Add(child);
        DrawingTree.SetTemplatedParent(child, owner);

        Assert.AreSame(owner, child.VisualParent);
        Assert.IsNull(child.LogicalParent);
        Assert.AreSame(owner, child.TemplatedParent);
        Assert.AreEqual(0, owner.LogicalChildren.Count);
        Assert.AreEqual(1, templateChanges);
    }

    [TestMethod]
    public void InheritableStyleValuesFollowLogicalParent()
    {
        using var parent = new StyledContainer(); using var child = new StyledContainer();
        parent.Children.Add(child);
        parent.SetStyleValue(StyledContainer.ToneProperty, "accent");

        Assert.AreEqual("accent", child.Tone);
        Assert.AreEqual(ValueSource.Inherited, child.GetValueSource(StyledContainer.ToneProperty));
    }

    [TestMethod]
    public void TemplateVisualsUseTemplatedParentForInheritanceAndStyleAncestry()
    {
        using var owner = new StyledVisualContainer(); using var child = new StyledContainer();
        owner.Children.Add(child);
        DrawingTree.SetTemplatedParent(child, owner);
        owner.SetStyleValue(StyledVisualContainer.TemplateToneProperty, "template-accent");

        Assert.IsNull(child.LogicalParent);
        Assert.AreSame(owner, child.TemplatedParent);
        Assert.AreSame(owner, child.StyleParent);
        Assert.AreEqual("template-accent", child.GetValue(StyledVisualContainer.TemplateToneProperty));
    }

    [TestMethod]
    public void DisposingBuiltInTemplateVisualClearsAllTreeLinks()
    {
        using var owner = new StyledVisualContainer();
        var child = new DrawingButton();
        owner.Children.Add(child);
        DrawingTree.SetTemplatedParent(child, owner);

        child.Dispose();

        Assert.IsNull(child.VisualParent);
        Assert.IsNull(child.LogicalParent);
        Assert.IsNull(child.TemplatedParent);
        Assert.AreEqual(0, owner.Children.Count);
    }

    // Independent implementation: no DrawingElement, MxObject, application or native handler.
    private class ForeignElement : IDrawingElement
    {
        public object? DataContext { get; set; }
        public DrawingResourceDictionary Resources { get; } = new();
        public bool TryFindResource(object key, out object? value)
            => DrawingTree.TryFindResource(this, key, null, out value);
        public bool TryFindResource(object key, object? theme, out object? value)
            => DrawingTree.TryFindResource(this, key, theme, out value);
        public virtual IDrawingElement? VisualParent => DrawingTree.GetVisualParent(this);
        public virtual IDrawingElement? LogicalParent => DrawingTree.GetLogicalParent(this);
        public virtual IDrawingElement? TemplatedParent => DrawingTree.GetTemplatedParent(this);
        public virtual IReadOnlyList<IDrawingElement> LogicalChildren => Array.Empty<IDrawingElement>();
        public double Width { get; set; }
        public double Height { get; set; }
        public double MinWidth { get; set; }
        public double MinHeight { get; set; }
        public double MaxWidth { get; set; }
        public double MaxHeight { get; set; }
        public HorizontalAlignment HorizontalAlignment { get; set; }
        public VerticalAlignment VerticalAlignment { get; set; }
        public Thickness Margin { get; set; }
        public Brush? Background { get; set; }
        public bool ClipToBounds { get; set; } = true;
        public CursorShape? Cursor { get; set; }
        public bool IsVisible { get; set; } = true;
        public bool IsHitTestVisible { get; set; } = true;
        public bool Focusable { get; set; } = true;
        public bool IsInputEnabled => !IsDisposed;
        public bool IsDisposed { get; private set; }
        public bool IsFocused { get; private set; }
        public Rect LayoutRect { get; private set; }
        public Size DesiredSize { get; private set; }
        public int LayoutUpdates, Draws, ResourceReleases, Releases, KeyPresses;
        public double? LastPointerX;
        public bool FailAncestry, FailInvalidatedSubscription, FailInvalidatedUnsubscription;
        private EventHandler? _invalidated;
        public event EventHandler? Invalidated
        {
            add
            {
                if (FailInvalidatedSubscription) throw new InvalidOperationException("injected subscription failure");
                _invalidated += value;
            }
            remove
            {
                if (FailInvalidatedUnsubscription) throw new InvalidOperationException("injected unsubscription failure");
                _invalidated -= value;
            }
        }
        public event EventHandler? FocusRequested, Disposed, GotFocus, LostFocus, Loaded, Unloaded, SizeChanged, AncestryChanged;
        public event EventHandler<DrawingParentChangedEventArgs>? VisualParentChanged, LogicalParentChanged, TemplatedParentChanged;
        public event EventHandler<KeyEventArgs>? KeyDown, KeyUp;
        public event EventHandler<PointerEventArgs>? PointerPressed;
        public event EventHandler<PointerEventArgs>? PointerMoved;
        public event EventHandler<PointerEventArgs>? PointerReleased;
        public event EventHandler<PointerEventArgs>? PointerEntered;
        public event EventHandler<PointerEventArgs>? PointerExited;
        public event EventHandler<PointerEventArgs>? PointerWheelChanged;
        public event EventHandler<PointerEventArgs>? PointerCancelled;
        public void InvalidateVisual() => _invalidated?.Invoke(this, EventArgs.Empty);
        public void OnFocusRequested(IDrawingElement source) => FocusRequested?.Invoke(source, EventArgs.Empty);
        public bool Focus() { if (IsDisposed || !Focusable) return false; OnFocusRequested(this); return true; }
        public void OnGotFocus(EventArgs e) { IsFocused = true; GotFocus?.Invoke(this, e); }
        public void OnLostFocus(EventArgs e) { IsFocused = false; LostFocus?.Invoke(this, e); }
        public void OnKeyDown(KeyEventArgs e) { KeyPresses++; KeyDown?.Invoke(this, e); }
        public void OnKeyUp(KeyEventArgs e) => KeyUp?.Invoke(this, e);
        public void OnLoaded() => Loaded?.Invoke(this, EventArgs.Empty);
        public void OnUnloaded() => Unloaded?.Invoke(this, EventArgs.Empty);
        public void OnSizeChanged() => SizeChanged?.Invoke(this, EventArgs.Empty);
        public void Arrange(Rect rect) { LayoutRect = rect; OnSizeChanged(); }
        public bool UseExplicitMeasure;
        public void Measure(double width, double height) => DesiredSize = UseExplicitMeasure
            ? new Size(Math.Min(width, Width), Math.Min(height, Height)) : new Size(width, height);
        public void InvalidateMeasure() { VisualParent?.InvalidateMeasure(); InvalidateVisual(); }
        public void InvalidateArrange() { VisualParent?.InvalidateArrange(); InvalidateVisual(); }
        public void InvalidateLayoutForDensityChange() { ReleaseDrawingResources(); InvalidateMeasure(); }
        public void UpdateLayout()
        { LayoutUpdates++; if (this is IDrawingContainer container) foreach (var child in container.Children) child.UpdateLayout(); }
        public void ReleaseDrawingResources()
        { ResourceReleases++; if (this is IDrawingContainer container) foreach (var child in container.Children) child.ReleaseDrawingResources(); }
        public void OnAncestryChanged()
        {
            if (FailAncestry) throw new InvalidOperationException("injected ancestry notification failure");
            AncestryChanged?.Invoke(this, EventArgs.Empty);
            if (this is IDrawingContainer container) foreach (var child in container.Children) child.OnAncestryChanged();
        }
        public void OnVisualParentChanged(DrawingParentChangedEventArgs e) => VisualParentChanged?.Invoke(this, e);
        public void OnLogicalParentChanged(DrawingParentChangedEventArgs e) => LogicalParentChanged?.Invoke(this, e);
        public void OnTemplatedParentChanged(DrawingParentChangedEventArgs e) => TemplatedParentChanged?.Invoke(this, e);
        public void Draw(IDrawingContext context) { Draws++; context.FillRectangle(new Rect(0, 0, 5, 5), Colors.Red); }
        public void OnPointerPressed(PointerEventArgs? e = null)
        { LastPointerX = e?.X; Focus(); PointerPressed?.Invoke(this, e ?? new(PointerPhase.Pressed, PointerDeviceType.Unknown)); }
        public void OnPointerMoved(PointerEventArgs? e = null)
        { PointerMoved?.Invoke(this, e ?? new(PointerPhase.Moved, PointerDeviceType.Unknown)); }
        public void OnPointerReleased(PointerEventArgs? e = null)
        { Releases++; PointerReleased?.Invoke(this, e ?? new(PointerPhase.Released, PointerDeviceType.Unknown)); }
        public void OnPointerEntered(PointerEventArgs? e = null)
        { PointerEntered?.Invoke(this, e ?? new(PointerPhase.Entered, PointerDeviceType.Unknown)); }
        public void OnPointerExited(PointerEventArgs? e = null)
        { PointerExited?.Invoke(this, e ?? new(PointerPhase.Exited, PointerDeviceType.Unknown)); }
        public void OnPointerWheelChanged(PointerEventArgs? e = null)
        { PointerWheelChanged?.Invoke(this, e ?? new(PointerPhase.WheelChanged, PointerDeviceType.Unknown)); }
        public void OnPointerCancelled(PointerEventArgs? e = null)
        { PointerCancelled?.Invoke(this, e ?? new(PointerPhase.Cancelled, PointerDeviceType.Unknown)); }
        public void Dispose()
        {
            if (IsDisposed) return; IsDisposed = true;
            if (this is IDrawingContainer container) container.Children.Clear();
            Disposed?.Invoke(this, EventArgs.Empty);
        }
    }
    private class ForeignContainer : ForeignElement, IDrawingContainer
    {
        public DrawingElementCollection Children { get; }
        public override IReadOnlyList<IDrawingElement> LogicalChildren => Children;
        IDrawingElementCollection IDrawingContainer.Children => Children;
        public ForeignContainer() { Focusable = false; Children = new DrawingElementCollection(this); }
    }
    private sealed class ForeignVisualContainer : ForeignElement, IDrawingContainer
    {
        public DrawingElementCollection Children { get; }
        IDrawingElementCollection IDrawingContainer.Children => Children;
        public ForeignVisualContainer()
        {
            Focusable = false;
            Children = new DrawingElementCollection(this, DrawingChildRelationship.Visual);
        }
    }
    private sealed class StyledContainer : DrawingPanel
    {
        public static readonly BindableProperty<StyledContainer, string> ToneProperty =
            BindableProperty<StyledContainer, string>.Create(nameof(Tone), defaultValue: "default", inherits: true);
        public string Tone { get => GetValue(ToneProperty); set => SetValue(ToneProperty, value); }
    }
    private sealed class StyledVisualContainer : DrawingControl, IDrawingContainer
    {
        static StyledVisualContainer()
        {
            TemplateToneProperty.AddOwner<StyledContainer, string>("default");
        }

        public static readonly BindableProperty<StyledVisualContainer, string> TemplateToneProperty =
            BindableProperty<StyledVisualContainer, string>.Create("TemplateTone", defaultValue: "default", inherits: true);
        public DrawingElementCollection Children { get; }
        IDrawingElementCollection IDrawingContainer.Children => Children;
        public StyledVisualContainer() => Children = new DrawingElementCollection(this, DrawingChildRelationship.Visual);
    }
    private sealed class EqualElement : ForeignElement
    {
        public override bool Equals(object? obj) => obj is EqualElement;
        public override int GetHashCode() => 0;
    }
    private sealed class WrongParentElement : ForeignElement { public override IDrawingElement? VisualParent => null; }
}
