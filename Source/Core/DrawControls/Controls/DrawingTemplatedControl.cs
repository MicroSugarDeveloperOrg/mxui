using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>A styleable control whose generated visual tree is separate from its logical content.</summary>
public partial class DrawingTemplatedControl : DrawingControl, IDrawingTemplatedControl
{
    public static readonly BindableProperty<DrawingTemplatedControl, HorizontalAlignment> HorizontalContentAlignmentProperty =
        BindableProperty<DrawingTemplatedControl, HorizontalAlignment>.Create(nameof(HorizontalContentAlignment), HorizontalAlignment.Stretch,
            validateValue: static (_, value) => value is HorizontalAlignment.Left or HorizontalAlignment.Center or HorizontalAlignment.Right or HorizontalAlignment.Stretch,
            options: BindablePropertyOptions.AffectsArrange);
    public static readonly BindableProperty<DrawingTemplatedControl, VerticalAlignment> VerticalContentAlignmentProperty =
        BindableProperty<DrawingTemplatedControl, VerticalAlignment>.Create(nameof(VerticalContentAlignment), VerticalAlignment.Stretch,
            validateValue: static (_, value) => value is VerticalAlignment.Top or VerticalAlignment.Center or VerticalAlignment.Bottom or VerticalAlignment.Stretch,
            options: BindablePropertyOptions.AffectsArrange);
    public HorizontalAlignment HorizontalContentAlignment { get => GetValue(HorizontalContentAlignmentProperty); set => SetValue(HorizontalContentAlignmentProperty, value); }
    public VerticalAlignment VerticalContentAlignment { get => GetValue(VerticalContentAlignmentProperty); set => SetValue(VerticalContentAlignmentProperty, value); }
    // Standard TemplatedControl appearance members: every templated control exposes them so a template (including a
    // converted one) can TemplateBind them; controls with a different default override the metadata.
    public static readonly BindableProperty<DrawingTemplatedControl, Thickness> PaddingProperty =
        BindableProperty<DrawingTemplatedControl, Thickness>.Create(nameof(Padding), Thickness.Zero,
            validateValue: static (_, value) => ValidPadding(value),
            options: BindablePropertyOptions.AffectsMeasure);
    private static readonly object ForegroundMirror = new();
    public static readonly BindableProperty<DrawingTemplatedControl, MicroSugar.Mxui.Media.Brush?> ForegroundProperty =
        BindableProperty<DrawingTemplatedControl, MicroSugar.Mxui.Media.Brush?>.Create(nameof(Foreground), null,
            // Template text inherits the control's Foreground through DrawingTextElement.Foreground.
            // The mirror is a template contribution: an application's own local text foreground on
            // the control still wins, and the same-named change is reported once.
            propertyChanged: static (control, _, value) =>
            {
                if (value is not null)
                    control.SetMirroredValueFromProvider(DrawingTextElement.ForegroundProperty, value, BindableValuePriority.Template, ForegroundMirror);
                else control.ClearMirroredValueFromProvider(DrawingTextElement.ForegroundProperty, ForegroundMirror);
            },
            options: BindablePropertyOptions.AffectsRender);
    /// <summary>Inner spacing between the control's border and its content (used by the template).</summary>
    public Thickness Padding { get => UsedBox(PaddingProperty); set => SetValue(PaddingProperty, value); }
    /// <summary>Content foreground brush (used by the template).</summary>
    public MicroSugar.Mxui.Media.Brush? Foreground { get => GetValue(ForegroundProperty); set => SetValue(ForegroundProperty, value); }
    private protected static bool ValidPadding(Thickness value)
        => ValidInsetValue(value.Left) && ValidInsetValue(value.Top) && ValidInsetValue(value.Right) && ValidInsetValue(value.Bottom);
    private static bool ValidInsetValue(double value) => value >= 0 && !double.IsNaN(value) && !double.IsInfinity(value);
    public static readonly BindableProperty<DrawingTemplatedControl, IDrawingTemplate?> TemplateProperty =
        BindableProperty<DrawingTemplatedControl, IDrawingTemplate?>.Create(
            nameof(Template), defaultValue: null,
            propertyChanged: (control, _, _) => control.TemplateChanged(),
            options: BindablePropertyOptions.AffectsMeasure);

    private IDrawingTemplate? _appliedTemplate;
    private IDrawingElement? _templateRoot;
    private DrawingTemplateContext? _templateContext;
    private bool _applying;
    private IDrawingTemplate? _rejectedTemplate;
    private Action? _applyPendingTemplate;
    private bool _resolvingStyleTemplate, _styleTemplateChanged;

    /// <summary>Specialized logical-only controls may wait until they are presented or measured.
    /// Explicit ApplyTemplate always remains available; existing instances are replaced immediately.</summary>
    protected virtual bool DeferTemplateApplication => false;
    internal void BeginStyleTemplateResolution() => _resolvingStyleTemplate = true;
    internal void EndStyleTemplateResolution(bool resolved)
    {
        _resolvingStyleTemplate = false;
        if (!_styleTemplateChanged) return;
        _styleTemplateChanged = false;
        if (resolved) TemplateChanged();
    }

    private void TemplateChanged()
    {
        // Releasing a nonmatching style can temporarily expose the default
        // before the new rule contributes its template. Keep the current
        // parts alive until this cascade has chosen the next template.
        if (_resolvingStyleTemplate && GetValueSource(TemplateProperty) is
            ValueSource.Default or ValueSource.Style or ValueSource.StyleTrigger or ValueSource.Theme or ValueSource.ThemeTrigger)
        {
            _styleTemplateChanged = true;
            return;
        }
        _rejectedTemplate = null;
        if (_templateRoot is null && Template is DrawingControlTemplate { LayoutPlan: not null } &&
            TemplateApplied is null && DrawingControlTemplateLayoutRuntime.CanUse(this)) return;
        if (DeferTemplateApplication && _templateRoot is null && Template is not null) return;
        // Cold style/theme activation may assign Template before the remaining
        // setters in its cascade. Build once with the settled owner values, not
        // defaults followed by a notification for every setter. Local assignments,
        // explicit ApplyTemplate, removal and live replacement stay synchronous.
        if (_templateRoot is null && Template is not null && DrawingStyleUpdateBatch.IsActive &&
            (Template is DrawingControlTemplate { DeferUntilVisible: true } ||
             GetValueSource(TemplateProperty) is ValueSource.Style or ValueSource.Theme or ValueSource.StyleTrigger or ValueSource.ThemeTrigger))
        {
            var apply = _applyPendingTemplate ??= ApplyPendingTemplate;
            // Do not share the control's key with its deferred pseudo-state work.
            if (DrawingStyleUpdateBatch.Defer(apply, apply)) return;
        }
        ApplyPendingTemplate();
    }

    private bool IsInitialTemplateHidden => _templateRoot is null && !IsVisible &&
        Template is DrawingControlTemplate { DeferUntilVisible: true };
    private void ApplyPendingTemplate()
    { if (!IsInitialTemplateHidden) ApplyTemplateCore(force: false, allowLayout: true); }

    // A visible, visibility-deferred owner may receive programmatic/keyboard
    // focus before its first layout. Prepare its parts before entering an input
    // session, without changing other controls' initial application policies.
    internal bool PrepareInitialTemplateForInput()
    {
        if (_templateRoot is not null || Template is not DrawingControlTemplate { DeferUntilVisible: true }) return true;
        if (_applying || IsDisposed || !IsVisible) return false;
        ApplyTemplate();
        return _templateRoot is { IsDisposed: false } && _templateContext is { IsActivated: true };
    }

    public IDrawingTemplate? Template { get => GetValue(TemplateProperty); set => SetValue(TemplateProperty, value); }
    public IDrawingElement? TemplateRoot => _templateRoot;
    public DrawingNameScope? TemplateNameScope => _templateContext?.NameScope;
    public virtual IReadOnlyList<DrawingTemplatePart> TemplateParts => DrawingTemplateParts.For(this);

    /// <summary>Validate the current template before changing a Boolean mode; absent templates defer validation.</summary>
    protected void ValidateTemplateMode(string mode, bool value)
    {
        if (_templateContext is { } context) ValidateTemplateParts(context, mode, value);
    }
    private void ValidateTemplateParts(DrawingTemplateContext context, string? mode = null, bool value = false)
    {
        foreach (var part in TemplateParts)
        {
            part.Validate(this, context.NameScope, mode, value);
            if (context.NameScope.Find(part.Name) is { } element && !ReferenceEquals(DrawingTree.GetTemplateOwner(element), this))
                throw new DrawingTemplatePartException(part.Name, part.Type, part.RequiredWhen, "belongs to a different template");
        }
        ValidateTemplateCapabilities(context.NameScope, mode, value);
    }
    /// <summary>Read-only dynamic capability validation before candidate commit or mode change.</summary>
    protected virtual void ValidateTemplateCapabilities(DrawingNameScope scope, string? mode, bool value) { }
    public DrawingElementCollection Children { get; }
    IDrawingElementCollection IDrawingContainer.Children => Children;
    public event EventHandler? TemplateApplied;

    /// <summary>Called after activation. Resolve parts from this instance's NameScope, not the page scope.</summary>
    protected virtual void OnApplyTemplate(DrawingTemplateAppliedEventArgs e) { }

    /// <summary>Detach part events before the old instance is disposed. Also called when this control is disposed.</summary>
    protected virtual void OnTemplateRemoving(DrawingTemplateAppliedEventArgs e) { }

    /// <summary>Dispose a part subscription or other lease when this template instance is removed.</summary>
    public void RegisterTemplateCleanup(IDisposable cleanup)
    {
        if (IsDisposed) throw new ObjectDisposedException(nameof(DrawingTemplatedControl));
        if (_templateContext is not { IsActivated: true } context)
            throw new InvalidOperationException("A template must be activated before registering cleanup.");
        context.RegisterCleanup(cleanup);
    }

    public DrawingTemplatedControl()
        => Children = new DrawingElementCollection(this, DrawingChildRelationship.Visual);

    /// <summary>
    /// Transfer a fresh, detached element to the current template instance. Register it before adding it to
    /// a collection; unregistered elements added after application remain borrowed. Register descendants
    /// separately before attaching them if the template must own their lifetimes as well.
    /// </summary>
    public void OwnTemplateElement(IDrawingElement element)
    {
        if (IsDisposed) throw new ObjectDisposedException(nameof(DrawingTemplatedControl));
        if (_templateContext is not { IsActivated: true } context)
            throw new InvalidOperationException("A template must be applied before it can own a new element.");
        context.OwnGeneratedElement(element);
    }

    /// <summary>Build a replacement before removing the previous template. Returns false when already current.</summary>
    public bool ApplyTemplate() => ApplyTemplateCore(force: DrawingDataTemplateLayoutRuntime.IsDeferred(_templateRoot));

    internal bool RestoreControlTemplateLayout(IDrawingElement proxy, DrawingDataTemplate adapter)
    {
        if (IsDisposed || !ReferenceEquals(_templateRoot, proxy) || !ReferenceEquals(Template, adapter.ControlTemplate)) return false;
        return ApplyTemplateCore(force: true);
    }

    /// <summary>Rebuild an unchanged factory using the usual validation and cleanup lifecycle.</summary>
    public bool ReapplyTemplate() => ApplyTemplateCore(force: true);

    private bool ApplyTemplateCore(bool force, bool allowLayout = false)
    {
        if (IsDisposed) return false;
        if (_applying) throw new InvalidOperationException("A control template cannot re-enter ApplyTemplate.");
        var template = Template;
        if (!force && ReferenceEquals(template, _appliedTemplate) && (_templateContext is null || _templateContext.IsActivated) &&
            (template is null || _templateRoot is { IsDisposed: false } root && ReferenceEquals(root.VisualParent, this)))
            return false;

        using var update = DrawingUpdates.Begin(this);
        using var styles = DrawingStyles.BeginUpdate();
        using var timing = MicroSugar.Mxui.Rendering.RenderPerformanceDiagnostics.Begin("Template.Apply", GetType().Name);
        var focusScene = DrawingTree.GetVisualRoot(this) as DrawingScene;
        var focused = focusScene?.FocusedElement;
        var focusVersion = focusScene?.TemplateFocusVersion;
        string? focusName = null;
        var containedFocus = false;
        for (var part = focused; part is not null && !ReferenceEquals(part, this); part = part.VisualParent)
        {
            focusName ??= _templateContext?.NameScope.FindName(part);
            if (ReferenceEquals(part, _templateRoot)) { containedFocus = true; break; }
        }
        _applying = true;
        try
        {
            IDrawingElement? next = null;
            DrawingTemplateContext? nextContext = null;
            if (template is not null)
            {
                using (MicroSugar.Mxui.Rendering.RenderPerformanceDiagnostics.Begin("Template.Create", GetType().Name))
                    next = allowLayout && TemplateApplied is null && template is DrawingControlTemplate { LayoutPlan: not null } layout
                        ? DrawingControlTemplateLayoutRuntime.Create(layout, this) : template.Create(this);
                if (next.IsDisposed || next is IDrawingRoot || next.VisualParent is not null ||
                    next.LogicalParent is not null || next.TemplatedParent is not null ||
                    ReferenceEquals(next, this))
                    throw new InvalidOperationException("A control template must return a fresh, detached non-root element.");
                // A third-party factory may dispose this owner (or its page).
                // Its fresh result is still ours to release, but must never be
                // attached to the now-disposed owner or left without cleanup.
                if (IsDisposed) { DisposeGeneratedTree(next); return false; }
                try
                {
                    using (MicroSugar.Mxui.Rendering.RenderPerformanceDiagnostics.Begin("Template.Initialize", GetType().Name))
                    {
                        nextContext = new DrawingTemplateContext(this, next);
                        DrawingTree.SetTemplatedParent(next, this);
                        if (!IsDisposed && !DrawingDataTemplateLayoutRuntime.IsDeferred(next) && template is DrawingControlTemplate concrete)
                        {
                            concrete.Initialize(nextContext);
#if DEBUG
                            if (!IsDisposed) TraceUnregisteredNames(nextContext);
#endif
                        }
                    }
                    if (IsDisposed)
                    {
                        var retirement = new DrawingNotificationBatch();
                        retirement.Run(nextContext.Dispose);
                        retirement.Run(() => ReleaseRoot(next, hasGeneratedTreeSnapshot: true));
                        retirement.ThrowIfAny();
                        return false;
                    }
                    // Publish a fully initialized tree, not intermediate template parts.
                    // Keep the template root at visual index 0 so any overlay visual children
                    // added by subclasses remain above the template even across template swaps.
                    ValidateTemplateParts(nextContext);
                    Children.Insert(0, next);
                }
                catch (Exception buildError)
                {
                    if (buildError is DrawingTemplatePartException) _rejectedTemplate = template;
                    var cleanup = new DrawingNotificationBatch();
                    if (nextContext is not null) cleanup.Run(nextContext.Dispose);
                    cleanup.Run(() => ReleaseRoot(next, nextContext is not null));
                    try { cleanup.ThrowIfAny(); }
                    catch (Exception cleanupError) { throw new AggregateException(buildError, cleanupError); }
                    throw;
                }
            }

            var previous = _templateRoot;
            var previousContext = _templateContext;
            _templateRoot = next;
            _templateContext = nextContext;
            _appliedTemplate = template;
            _rejectedTemplate = null;
            var teardown = new DrawingNotificationBatch();
            if (previous is not null && previousContext is not null)
                teardown.Run(() => OnTemplateRemoving(new(previous, previousContext.NameScope)));
            if (previousContext is not null) teardown.Run(previousContext.Dispose);
            if (previous is not null) teardown.Run(() => ReleaseRoot(previous, previousContext is not null));
            // A teardown callback failure must not leave a committed replacement unactivated.
            teardown.Run(() =>
            {
                nextContext?.Activate();
                if (next is not null && nextContext is not null)
                    OnApplyTemplate(new(next, nextContext.NameScope));
                TemplateApplied?.Invoke(this, next is not null && nextContext is not null
                    ? new DrawingTemplateAppliedEventArgs(next, nextContext.NameScope) : EventArgs.Empty);
            });
            // Restore only focus withdrawn by this replacement. A factory, teardown
            // or activation callback that requested another focus always wins.
            teardown.Run(() =>
            {
                if (!containedFocus || IsDisposed || focusScene is not { IsFocused: true } ||
                    focusScene.TemplateFocusVersion != focusVersion ||
                    focusScene.FocusedElement is { } current && !ReferenceEquals(current, focused) ||
                    !ReferenceEquals(DrawingTree.GetVisualRoot(this), focusScene)) return;
                if (focused is { IsDisposed: false } && ReferenceEquals(DrawingTree.GetVisualRoot(focused), focusScene) &&
                    focusScene.RequestFocusWithoutReveal(focused)) return;
                if (focusName is not null && nextContext?.NameScope.Find(focusName) is { Focusable: true } replacement &&
                    focusScene.RequestFocusWithoutReveal(replacement)) return;
                if (Focusable) focusScene.RequestFocusWithoutReveal(this);
            });
            teardown.Run(InvalidateMeasure);
            teardown.ThrowIfAny();
            return true;
        }
        finally { _applying = false; }
    }

    private void ReleaseRoot(IDrawingElement root, bool hasGeneratedTreeSnapshot = false)
    {
        var cleanup = new DrawingNotificationBatch();
        // During owner disposal the root is owned too. Retire it while attached,
        // before withdrawing its live visual/template ancestry would refresh
        // inheritance and resource observers for a tree that cannot be reused.
        // Live-owner replacement keeps the existing detach/withdrawal ordering.
        if (IsDisposed && hasGeneratedTreeSnapshot && !root.IsDisposed)
            cleanup.Run(root.Dispose);
        if (Children.Contains(root)) cleanup.Run(() => Children.Remove(root));
        if (ReferenceEquals(root.TemplatedParent, this))
            cleanup.Run(() => DrawingTree.SetTemplatedParent(root, null));
        cleanup.Run(() =>
        {
            if (hasGeneratedTreeSnapshot)
            {
                if (!root.IsDisposed) root.Dispose();
            }
            else DisposeGeneratedTree(root);
        });
        cleanup.ThrowIfAny();
    }

    private static void DisposeGeneratedTree(IDrawingElement element)
    {
        var cleanup = new DrawingNotificationBatch();
        var children = new List<IDrawingElement>();
        if (element is IDrawingContainer container)
            foreach (var child in container.Children.ToArray())
                if (!IsBorrowedGeneratedChild(element, child))
                    children.Add(child);
        foreach (var child in element.LogicalChildren.ToArray())
            if (!IsBorrowedGeneratedChild(element, child) &&
                !children.Any(existing => ReferenceEquals(existing, child))) children.Add(child);
        foreach (var child in children) cleanup.Run(() => DisposeGeneratedTree(child));
        if (!element.IsDisposed) cleanup.Run(element.Dispose);
        cleanup.ThrowIfAny();
    }

#if DEBUG
    private static void TraceUnregisteredNames(DrawingTemplateContext context)
    {
        foreach (var element in EnumerateGeneratedTree(context.Root, stopAtTemplates: true))
        {
            if (element is DrawingElement { Name: { Length: > 0 } name } &&
                !ReferenceEquals(context.NameScope.FindObject(name), element))
                System.Diagnostics.Trace.WriteLine(
                    $"{context.Owner.GetType().Name} template: '{name}' is not registered for this element. " +
                    "Call DrawingTemplateContext.RegisterName in the template initializer.");
        }
    }
#endif

    internal static IEnumerable<IDrawingElement> EnumerateGeneratedTree(IDrawingElement root)
        => EnumerateGeneratedTree(root, stopAtTemplates: false);

    private static IEnumerable<IDrawingElement> EnumerateGeneratedTree(IDrawingElement root, bool stopAtTemplates)
    {
        var seen = new HashSet<IDrawingElement>(DrawingElementIdentityComparer.Instance);
        var pending = new Stack<IDrawingElement>();
        pending.Push(root);
        while (pending.Count != 0)
        {
            var element = pending.Pop();
            if (!seen.Add(element)) continue;
            yield return element;
            if (stopAtTemplates && element is IDrawingTemplatedControl) continue;
            // Push the stable snapshots in reverse without allocating an extra
            // child list per leaf/presenter. Keep visual-before-logical traversal;
            // shared edges and custom cycles are still deduplicated by seen.
            var visual = element is IDrawingContainer container
                ? DrawingElementCollection.SnapshotOf(container.Children) : Array.Empty<IDrawingElement>();
            var logical = element.LogicalChildren;
            for (var index = logical.Count - 1; index >= 0; index--)
                if (!IsBorrowedGeneratedChild(element, logical[index])) pending.Push(logical[index]);
            for (var index = visual.Length - 1; index >= 0; index--)
                if (!IsBorrowedGeneratedChild(element, visual[index])) pending.Push(visual[index]);
        }
    }

    /// <summary>Retire a factory-owned content tree without dismantling nested control templates.
    /// Capture content first; containers borrow children, while templated owners retire their own parts.</summary>
    internal static void DisposeGeneratedContent(IDrawingElement root)
    {
        var seen = new HashSet<IDrawingElement>(DrawingElementIdentityComparer.Instance);
        var nodes = new List<IDrawingElement>();
        var pending = new Stack<(IDrawingElement Element, bool Exit)>();
        pending.Push((root, false));
        while (pending.Count != 0)
        {
            var (element, exit) = pending.Pop();
            if (exit) { nodes.Add(element); continue; }
            if (!seen.Add(element)) continue;
            pending.Push((element, true));
            var templateRoot = (element as DrawingTemplatedControl)?.TemplateRoot;
            var visual = element is IDrawingContainer container
                ? DrawingElementCollection.SnapshotOf(container.Children) : Array.Empty<IDrawingElement>();
            var logical = element.LogicalChildren;
            for (var index = logical.Count - 1; index >= 0; index--)
                if (!ReferenceEquals(logical[index], templateRoot) && !IsBorrowedGeneratedChild(element, logical[index]))
                    pending.Push((logical[index], false));
            for (var index = visual.Length - 1; index >= 0; index--)
                if (!ReferenceEquals(visual[index], templateRoot) && !IsBorrowedGeneratedChild(element, visual[index]))
                    pending.Push((visual[index], false));
        }
        using var styles = DrawingStyles.BeginUpdate();
        var cleanup = new DrawingNotificationBatch();
        // Mark the root retired first, then clean descendants in postorder while
        // its ancestry is still intact. Disposing containers first would clear
        // their children before nested template-removal callbacks read resources.
        // Nested controls retain responsibility for their own template parts.
        void RetireDescendants(object? sender, EventArgs args)
        {
            var descendants = new DrawingNotificationBatch();
            foreach (var node in nodes)
                if (!ReferenceEquals(node, root) && !node.IsDisposed) descendants.Dispose(node);
            descendants.ThrowIfAny();
        }
        if (root is DrawingElement owner && !owner.IsDisposed)
        {
            owner.GeneratedElementsDisposing += RetireDescendants;
            try { cleanup.Dispose(owner); }
            finally { owner.GeneratedElementsDisposing -= RetireDescendants; }
        }
        // Foreign roots have no pre-teardown hook. The snapshot also guarantees
        // remaining cleanup after a callback failure or reentrant disposal.
        foreach (var node in nodes)
            if (!node.IsDisposed) cleanup.Dispose(node);
        cleanup.ThrowIfAny();
    }

    private static bool IsBorrowedGeneratedChild(IDrawingElement owner, IDrawingElement child)
        => owner is DrawingContentPresenter presenter && presenter.IsBorrowed(child) ||
           owner is IDrawingBorrowedChildSource borrowed && borrowed.IsBorrowedChild(child) ||
           owner is DrawingToolBar toolBar && toolBar.Items.SourceManaged && toolBar.Items.Contains(child) ||
           DrawingMenuNavigation.ItemsOf(owner) is { SourceManaged: true } items && items.Contains(child);

    internal override void InvalidateMeasureForProperty(BindableProperty property, object? oldValue, object? newValue)
    {
        if ((property.Options & BindablePropertyOptions.MeasureInTemplate) != 0 &&
            oldValue is string { Length: > 0 } && newValue is string { Length: > 0 } &&
            VisualRoot is DrawingScene scene &&
            _templateRoot is { IsDisposed: false } root &&
            ReferenceEquals(_appliedTemplate, Template) &&
            !DrawingDataTemplateLayoutRuntime.IsDeferred(root) &&
            _templateContext is { IsActivated: true } context)
        {
            if (context.MeasuresProjectedText(property))
            {
                // The attached projection invalidates layout if its measured geometry changes.
                // The semantic name may also change when the template omits the label.
                scene.InvalidateSemanticSnapshot();
            }
            else
            {
                // An opaque template can read the owner during MeasureOverride. It needs
                // a fresh measure even when the constraint passed down by the owner is unchanged.
                root.InvalidateMeasure();
            }
            return;
        }

        base.InvalidateMeasureForProperty(property, oldValue, newValue);
    }

    protected override Size MeasureOverride(Size constraint)
    {
        if (IsInitialTemplateHidden) return base.MeasureOverride(constraint);
        // Keep layout of the previous instance usable after rejecting a candidate.
        // Explicit ApplyTemplate retries; a new assignment clears the rejection.
        if (!_applying && (_rejectedTemplate is null || !ReferenceEquals(Template, _rejectedTemplate))) ApplyTemplateCore(force: false, allowLayout: true);
        var root = _templateRoot;
        if (root is null) return base.MeasureOverride(constraint);
        var wasPassive = DrawingDataTemplateLayoutRuntime.IsDeferred(root);
        root.Measure(constraint.Width, constraint.Height);
        // A declined native lease replaces its proxy through the normal template transaction.
        if (wasPassive && !IsDisposed && !ReferenceEquals(root, _templateRoot) &&
            _templateRoot is { } restored && !DrawingDataTemplateLayoutRuntime.IsDeferred(restored))
        { root = restored; root.Measure(constraint.Width, constraint.Height); }
        // User layout/property callbacks may dispose the owner or replace its template.
        return IsDisposed || root.IsDisposed || !ReferenceEquals(root, _templateRoot) ? Size.Zero : root.DesiredSize;
    }

    protected override void ArrangeOverride(Size size)
        => _templateRoot?.Arrange(new Rect(0, 0, size.Width, size.Height));

    protected override void OnDispose()
    {
        if (_applyPendingTemplate is not null) DrawingStyleUpdateBatch.Forget(_applyPendingTemplate);
        var root = _templateRoot;
        var context = _templateContext;
        _templateRoot = null;
        _templateContext = null;
        try
        {
            var teardown = new DrawingNotificationBatch();
            if (root is not null && context is not null)
                teardown.Run(() => OnTemplateRemoving(new(root, context.NameScope)));
            if (context is not null) teardown.Run(context.Dispose);
            if (root is not null) teardown.Run(() => ReleaseRoot(root, context is not null));
            teardown.ThrowIfAny();
        }
        finally { base.OnDispose(); }
    }
}
