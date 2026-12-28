using System.Collections.Specialized;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Hosting;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>One ordinary, styled item proves a passive template for its own ItemsControl
/// scope. Other renderers and unprovable styles always execute the original factory.</summary>
internal static class DrawingDataTemplateLayoutRuntime
{
    private static readonly ConditionalWeakTable<IDrawingElement, ConditionalWeakTable<DrawingDataTemplate, Prototype>> Scopes = new();

    internal static bool IsDeferred(IDrawingElement? element) => element is DeferredItem;
    private static IDrawingDataTemplateLayoutFeature? Feature(DrawingScene scene, DrawingDataTemplate template)
        => template.ControlTemplate is null ? scene.DataTemplateLayoutFeature : scene.ControlTemplateLayoutFeature;
    private static bool Supported(RenderApplication application, DrawingDataTemplate template)
        => template.ControlTemplate is null ? application.SupportsDataTemplateLayout : application.SupportsControlTemplateLayout;

    internal static IDrawingElement Create(DrawingDataTemplate template, object? item, IDrawingElement scope)
    {
        if (template.LayoutPlan is not { } plan) return template.Create(item, scope);
        if (DrawingTree.GetVisualTreeRoot(scope) is DrawingScene scene)
        {
            if (Feature(scene, template) is null && (scene.HasLayoutSurface ||
                scene.Application is { } owner && RenderApplication.TryFor(owner, out var active) && !Supported(active!, template)))
                return template.Create(item, scope);
        }
        else if (MxuiApplication.IsInitialized && RenderApplication.TryFor(MxuiApplication.SharedApplication, out var application) &&
            !Supported(application!, template)) return template.Create(item, scope);
        var prototypes = Scopes.GetValue(scope, _ => new());
        var prototype = prototypes.GetValue(template, _ => new(plan, scope, template.ControlTemplate is not null));
        if (!ReferenceEquals(prototype.Plan, plan)) return template.Create(item, scope);
        if (prototype.IsRetired) return template.Create(item, scope);
        if (!prototype.HasPrototype)
        {
            using var timing = RenderPerformanceDiagnostics.Begin("Template.Layout.Prototype", template.DataType?.Name ?? "");
            var root = template.Create(item, scope);
            prototype.SetRoot(root);
            return root;
        }
        using (RenderPerformanceDiagnostics.Begin("Template.Layout.Deferred", template.DataType?.Name ?? ""))
            return new DeferredItem(prototype, template, item, scope);
    }

    private sealed class Prototype
    {
        internal readonly DrawingDataTemplateLayoutPlan Plan;
        private WeakReference<IDrawingElement>? _root;
        private readonly List<WeakReference<DeferredItem>> _items = new();
        private readonly List<Action> _unhook = new();
        private readonly Dictionary<DrawingStyleCollection, (bool Shared, IDisposable Lease)> _styles = new();
        private readonly WeakReference<IDrawingElement> _scope;
        private WeakReference<DrawingScene>? _scene;
        private readonly bool _controlTemplate;
        private bool _observing, _blocked;
        private bool _pending, _publishing, _pendingMeasure;
        private Action? _publish;
        private string _blockedReason = "membership";
        private long _qualifiedVersion = -1;
        internal bool HasPrototype => _root is not null;
        internal bool IsRetired => _blocked;
        internal long Version { get; private set; }
        internal Prototype(DrawingDataTemplateLayoutPlan plan, IDrawingElement scope, bool controlTemplate)
        {
            Plan = plan; _scope = new(scope); _controlTemplate = controlTemplate;
            EventHandler unloaded = (_, _) => Block("scope-unloaded", notify: false);
            scope.Unloaded += unloaded;
            _unhook.Add(() => { if (_scope.TryGetTarget(out var target)) target.Unloaded -= unloaded; });
        }
        internal void SetRoot(IDrawingElement root) => _root = new(root);
        internal IDrawingElement? Root => _root is not null && _root.TryGetTarget(out var root) ? root : null;
        internal void Add(DeferredItem item) => _items.Add(new(item));
        /// <summary>Live deferred items of this prototype that have not realized yet.</summary>
        internal IEnumerable<DeferredItem> Pending()
        {
            foreach (var reference in _items.ToArray())
                if (reference.TryGetTarget(out var item) && item.IsPending) yield return item;
        }

        internal bool TryGetNodes(DrawingScene scene, out IDrawingElement[] nodes)
        {
            nodes = Array.Empty<IDrawingElement>();
            if (_blocked) return Reject(_blockedReason);
            if (_root is null || !_root.TryGetTarget(out var root) || root.IsDisposed) return Reject("prototype-retired");
            if (!ReferenceEquals(DrawingTree.GetVisualTreeRoot(root), scene)) return Reject("prototype-surface");
            _scene ??= new(scene);
            if (_qualifiedVersion != Version)
            {
                if (!DrawingTemplateLayoutStyles.CanShare(root, Plan.Nodes.Select(node => node.ElementType).ToArray(),
                    Plan.Bindings.Select(binding => binding.Property).ToArray())) { Block(); return false; }
                _qualifiedVersion = Version;
                RewireStyles(root);
            }
            if (!_observing)
            {
                nodes = DrawingTemplateLayoutStyles.Collect(root);
                _observing = true;
                if (_controlTemplate && root.TemplatedParent is DrawingTemplatedControl owner)
                {
                    EventHandler resources = (_, _) => Changed();
                    owner.ResourcesChanged += resources;
                    var weakOwner = new WeakReference<DrawingTemplatedControl>(owner);
                    _unhook.Add(() => { if (weakOwner.TryGetTarget(out var value)) value.ResourcesChanged -= resources; });
                }
                for (var i = 0; i < nodes.Length; i++) Observe((DrawingElement)nodes[i], i);
                var seen = new HashSet<IDrawingElement>(DrawingElementIdentityComparer.Instance);
                for (IDrawingElement? ancestor = root.LogicalParent ?? root.TemplatedParent ?? root.VisualParent;
                     ancestor is not null && seen.Add(ancestor);
                     ancestor = ancestor.LogicalParent ?? ancestor.TemplatedParent ?? ancestor.VisualParent)
                    if (ancestor is DrawingElement element) ObserveStyleCreation(element, shared: true);
            }
            else nodes = DrawingTemplateLayoutStyles.Collect(root);
            // A metadata update can leave the same node count/types while
            // moving a text leaf between equal-looking containers. Never feed
            // the old parent indices a differently arranged real prototype.
            for (var i = 1; i < nodes.Length; i++)
                if (!ReferenceEquals(nodes[i].VisualParent, nodes[Plan.Nodes[i].Parent]))
                { Block("plan-topology"); return false; }
            return !_blocked;
        }

        private void Observe(DrawingElement node, int index)
        {
            ObserveStyleCreation(node);
            var weak = new WeakReference<DrawingElement>(node);
            var ancestry = Path(node);
            var locals = DrawingTemplateLayoutStyles.LocalValues(node);
            // A control's text leaves already read their own owner's font-size slot.
            // Inherited font-size notifications on passive carrier boxes add no CSS value.
            var boundFontCarrier = _controlTemplate && node is not DrawingTextBlock &&
                Plan.Nodes.Select((spec, position) => (spec, position)).Where(pair => pair.spec.ElementType == typeof(DrawingTextBlock))
                    .All(pair => Plan.Bindings.Any(binding => binding.Node == pair.position &&
                        binding.Property == DrawingElement.FontSizeProperty && binding.SourceProperty == DrawingElement.FontSizeProperty));
            PropertyChangedEventHandler changed = (_, args) =>
            {
                // Allocation and theme are selection inputs, not CSS values
                // in this snapshot. Observe the resulting setters and
                // cascade eligibility below; invalidating here fans one inherited
                // width notification out to every deferred sibling per node.
                if (args.PropertyName == Adaptive.ViewportWidthProperty.Name ||
                    args.PropertyName is nameof(DrawingElement.ThemeVariant) or nameof(DrawingElement.ActualThemeVariant)) return;
                if (boundFontCarrier && args.PropertyName == nameof(DrawingElement.FontSize)) return;
                // The first item's bound value belongs to that item, not its siblings.
                if (Plan.Bindings.Any(binding => binding.Node == index && binding.Property.Name == args.PropertyName)) return;
                var affectsMeasure = true;
                if (weak.TryGetTarget(out var target) && DrawingTemplateLayoutStyles.PropertyFor(target, args.PropertyName) is { } property)
                {
                    affectsMeasure = !PaintOnly(property);
                    var source = target.GetValueSource(property);
                    if (locals.TryGetValue(property, out var initial))
                    {
                        if (source != ValueSource.Local || !DrawingStyleSnapshot.SameValue(initial, target.GetValue(property))) { Block("local:" + property.Name); return; }
                    }
                    else if (source is ValueSource.Local or ValueSource.Binding) { Block("local:" + property.Name); return; }
                }
                Changed(affectsMeasure);
            };
            node.PropertyChanged += changed;
            EventHandler retired = (_, _) => Block("prototype-retired");
            EventHandler ancestryChanged = (_, _) =>
            {
                if (weak.TryGetTarget(out var current) && SamePath(current, ancestry)) Changed(); else Block("ancestry-chain");
            };
            node.Disposed += retired; node.AncestryChanged += ancestryChanged;
            Action<BindableProperty> contributors = property =>
            {
                if (ReferenceEquals(property, Adaptive.ViewportWidthProperty) || ReferenceEquals(property, DrawingElement.ThemeVariantProperty)) return;
                if (boundFontCarrier && property == DrawingElement.FontSizeProperty) return;
                if (Plan.Bindings.Any(binding => binding.Node == index && ReferenceEquals(binding.Property, property))) return;
                if (!weak.TryGetTarget(out var target)) return;
                var source = target.GetValueSource(property);
                if (locals.TryGetValue(property, out var original))
                {
                    if (source != ValueSource.Local || !DrawingStyleSnapshot.SameValue(original, target.GetValue(property))) Block("local:" + property.Name);
                    return;
                }
                if (source is ValueSource.Local or ValueSource.Binding) Block("local:" + property.Name); else Changed(!PaintOnly(property));
            };
            node.BindableContributorsChanged += contributors;
            _unhook.Add(() =>
            {
                if (!weak.TryGetTarget(out var target)) return;
                target.PropertyChanged -= changed; target.Disposed -= retired; target.AncestryChanged -= ancestryChanged;
                target.BindableContributorsChanged -= contributors;
            });
            if (node is DrawingControl control)
            {
                EventHandler metadata = (sender, args) =>
                {
                    if (args is DrawingStyleStateChange) return;
                    if (ReferenceEquals(args, DrawingControl.StyleAncestryNotification)) ancestryChanged(sender, args);
                    else Block("class-id");
                };
                control.StyleMetadataChanged += metadata;
                _unhook.Add(() => { if (weak.TryGetTarget(out var target) && target is DrawingControl value) value.StyleMetadataChanged -= metadata; });
                var cascade = DrawingStyleCascade.For(control);
                EventHandler membership = (_, _) => Changed();
                cascade.LayoutEligibilityChanged += membership;
                var weakCascade = new WeakReference<DrawingStyleCascade>(cascade);
                _unhook.Add(() => { if (weakCascade.TryGetTarget(out var value)) value.LayoutEligibilityChanged -= membership; });
            }
            if (node is IDrawingContainer container && container.Children is DrawingElementCollection children)
            {
                EventHandler structure = (_, _) => Block("node-structure");
                children.ContentsChanged += structure;
                var weakChildren = new WeakReference<DrawingElementCollection>(children);
                _unhook.Add(() => { if (weakChildren.TryGetTarget(out var value)) value.ContentsChanged -= structure; });
            }
            if (node is DrawingGrid grid)
            {
                ObserveDefinitions(grid.RowDefinitions); ObserveDefinitions(grid.ColumnDefinitions);
            }
        }

        private static WeakReference<IDrawingElement>[] Path(IDrawingElement element)
        {
            var path = new List<WeakReference<IDrawingElement>>();
            var seen = new HashSet<IDrawingElement>(DrawingElementIdentityComparer.Instance);
            for (IDrawingElement? node = element; node is not null && seen.Add(node);
                 node = node.LogicalParent ?? node.TemplatedParent ?? node.VisualParent) path.Add(new(node));
            return path.ToArray();
        }
        private static bool SamePath(IDrawingElement element, WeakReference<IDrawingElement>[] path)
        {
            IDrawingElement? node = element;
            foreach (var reference in path)
            {
                if (node is null || !reference.TryGetTarget(out var original) || !ReferenceEquals(original, node)) return false;
                node = node.LogicalParent ?? node.TemplatedParent ?? node.VisualParent;
            }
            return node is null;
        }

        private void ObserveStyleCreation(DrawingElement element, bool shared = false)
        {
            EventHandler created = (_, _) => { if (shared) Changed(); else Block("new-node-styles"); };
            element.StyleCollectionCreated += created;
            var weak = new WeakReference<DrawingElement>(element);
            _unhook.Add(() => { if (weak.TryGetTarget(out var value)) value.StyleCollectionCreated -= created; });
        }

        private void ObserveDefinitions<T>(IList<T> definitions) where T : BindableObject
        {
            if (definitions is INotifyCollectionChanged collection)
            {
                NotifyCollectionChangedEventHandler changed = (_, _) => Block("definitions-collection");
                collection.CollectionChanged += changed;
                var weak = new WeakReference<INotifyCollectionChanged>(collection);
                _unhook.Add(() => { if (weak.TryGetTarget(out var value)) value.CollectionChanged -= changed; });
            }
            foreach (var definition in definitions)
            {
                PropertyChangedEventHandler changed = (_, _) => Block("definition-property");
                definition.PropertyChanged += changed;
                var weak = new WeakReference<BindableObject>(definition);
                _unhook.Add(() => { if (weak.TryGetTarget(out var value)) value.PropertyChanged -= changed; });
            }
        }

        private void RewireStyles(IDrawingElement root)
        {
            var desired = new Dictionary<DrawingStyleCollection, bool>();
            void Add(DrawingStyleCollection collection, bool shared)
            {
                if (desired.TryGetValue(collection, out var previous))
                { if (!previous || shared) return; }
                desired[collection] = shared;
                foreach (var nested in collection.OfType<DrawingStyles>()) Add(nested, shared);
            }
            foreach (var collection in DrawingTemplateLayoutStyles.Collections(root)) Add(collection, shared: true);
            foreach (var element in DrawingTemplateLayoutStyles.Collect(root).OfType<DrawingElement>())
                if (element.ExistingStyles is { } local) Add(local, shared: false);
            foreach (var entry in _styles.ToArray())
                if (!desired.TryGetValue(entry.Key, out var shared) || entry.Value.Shared != shared)
                { entry.Value.Lease.Dispose(); _styles.Remove(entry.Key); }
            foreach (var entry in desired)
                if (!_styles.ContainsKey(entry.Key))
                {
                    // Shared application/page publishers retain only a weak
                    // cache target. Removed scopes release their lease now.
                    var lease = new DrawingWeakCollectionSubscription<Prototype>(entry.Key, this,
                        entry.Value ? static (owner, _, _) => owner.Changed() : static (owner, _, _) => owner.Block("node-styles-collection"));
                    _styles.Add(entry.Key, (entry.Value, lease));
                }
        }

        private static bool PaintOnly(BindableProperty property) => property == DrawingElement.BackgroundProperty ||
            property == DrawingElement.BorderBrushProperty || property == DrawingElement.CornerRadiusProperty ||
            property == DrawingElement.OpacityProperty || property == DrawingTextBlock.ForegroundProperty;

        private void Changed() => Changed(affectsMeasure: true);
        private void Changed(bool affectsMeasure)
        {
            if (_blocked) return;
            if (!IsScopeActive()) { Block("scope-detached", notify: false); return; }
            _pendingMeasure |= affectsMeasure;
            if (_pending) return;
            _pending = true;
            Version++;
            if (_publishing || DrawingStyleUpdateBatch.Defer(this, _publish ??= PublishChanges)) return;
            PublishChanges();
        }
        private bool IsScopeActive() => _scope.TryGetTarget(out var scope) && !scope.IsDisposed &&
            (_scene is null || _scene.TryGetTarget(out var scene) && ReferenceEquals(DrawingTree.GetVisualTreeRoot(scope), scene));
        private void PublishChanges()
        {
            if (_blocked || !_pending || _publishing) return;
            if (!IsScopeActive()) { Block("scope-detached", notify: false); return; }
            _publishing = true;
            try
            {
                var passes = 0;
                do
                {
                    if (++passes > 32) throw new InvalidOperationException("Passive template layout updates did not settle after 32 passes.");
                    _pending = false;
                    var affectsMeasure = _pendingMeasure; _pendingMeasure = false;
                    using var timing = RenderPerformanceDiagnostics.Begin("Template.Layout.Invalidate", Plan.Nodes[0].ElementType.Name);
                    NotifyItems(affectsMeasure);
                } while (_pending && !_blocked && IsScopeActive());
            }
            finally { _publishing = false; }
        }
        private void NotifyItems() => NotifyItems(affectsMeasure: true);
        private void NotifyItems(bool affectsMeasure)
        {
            var batch = new DrawingNotificationBatch();
            for (var i = _items.Count - 1; i >= 0; i--)
                if (_items[i].TryGetTarget(out var item) && !item.IsDisposed)
                {
                    if (_scene is null || _scene.TryGetTarget(out var scene) && ReferenceEquals(DrawingTree.GetVisualTreeRoot(item), scene))
                        batch.Run((Item: item, Measure: affectsMeasure), static state => state.Item.PrototypeChanged(state.Measure));
                }
                else _items.RemoveAt(i);
            batch.ThrowIfAny();
        }
        private bool Reject(string reason)
        { using (RenderPerformanceDiagnostics.Begin("Template.Layout.Rejected", reason)) { } return false; }
        private void Block(string reason = "membership", bool notify = true)
        {
            if (_blocked) return;
            _blockedReason = reason;
            _blocked = true; Version++; _pending = false; DrawingStyleUpdateBatch.Forget(this);
            using var timing = RenderPerformanceDiagnostics.Begin("Template.Layout.Retire", reason);
            var cleanup = new DrawingNotificationBatch();
            if (notify && IsScopeActive()) cleanup.Run(NotifyItems);
            foreach (var entry in _styles.Values) cleanup.Run(entry.Lease.Dispose);
            _styles.Clear();
            foreach (var action in _unhook) cleanup.Run(action);
            _unhook.Clear(); cleanup.ThrowIfAny();
        }
    }

    // No IStyleable wrapper: the original root retains the same nearest style
    // parent in ordinary fallback and in the one genuinely mounted prototype.
    private sealed class DeferredItem : DrawingElement, IDrawingContainer, IDrawingRenderPreparation
    {
        private readonly Prototype _prototype;
        private readonly DrawingDataTemplate _template;
        private readonly object? _item;
        private readonly IDrawingElement _scope;
        private IDrawingDataTemplateLayoutPresentation? _presentation;
        private IDrawingDataTemplateLayoutFeature? _feature;
        private IDisposable? _itemSubscription;
        private Action? _stopControl, _stopSurface;
        private IDrawingElement? _child;
        private long _version = -1;
        internal DrawingElementCollection Children { get; }
        IDrawingElementCollection IDrawingContainer.Children => Children;
        protected override bool DrawOwnBackground => false;

        internal DeferredItem(Prototype prototype, DrawingDataTemplate template, object? item, IDrawingElement scope)
        {
            _prototype = prototype; _template = template; _item = item; _scope = scope;
            Children = new(this, DrawingChildRelationship.Visual); ClipToBounds = false; prototype.Add(this);
            Loaded += (_, _) => ObserveItem();
            Unloaded += (_, _) => { StopItem(); ReleasePresentation(); };
        }
        private void ObserveItem()
        {
            if (!IsDisposed && _child is null && _itemSubscription is null && _item is INotifyPropertyChanged source)
                _itemSubscription = DrawingSourcePropertyObserver.Attach(source, args =>
                {
                    if (IsDisposed || _child is not null) return;
                    if (_template.ControlTemplate is not null && _item is DrawingTemplatedControl control)
                    {
                        if (!DrawingControlTemplateLayoutRuntime.Observes(_prototype.Plan, args.PropertyName)) return;
                        if (_presentation is not null && !DrawingControlTemplateLayoutRuntime.Matches(_prototype.Plan, _prototype.Root, control, _scope))
                        { Realize("control-inheritance"); return; }
                    }
                    if (_presentation is IDrawingDataTemplateLayoutValueUpdates negotiated)
                    { if (!negotiated.TryUpdate(_item)) { Realize("binding-value-declined"); return; } }
                    else _presentation?.Update(_item);
                    InvalidateMeasure();
                });
        }
        private void StopItem()
        {
            _itemSubscription?.Dispose(); _itemSubscription = null;
            var control = _stopControl; _stopControl = null; control?.Invoke();
            var surface = _stopSurface; _stopSurface = null; surface?.Invoke();
        }
        private void ObserveSurface(DrawingScene scene)
        {
            if (_stopSurface is not null) return;
            var weak = new WeakReference<DeferredItem>(this);
            EventHandler changed = (_, _) =>
            {
                if (!weak.TryGetTarget(out var target) || target.IsDisposed) return;
                target.ReleasePresentation(); target.InvalidateMeasure();
            };
            scene.TemplateLayoutSurfaceChanged += changed;
            _stopSurface = () => scene.TemplateLayoutSurfaceChanged -= changed;
        }
        private void ObserveControl()
        {
            if (_stopControl is not null || _template.ControlTemplate is null || _item is not DrawingTemplatedControl control) return;
            var weak = new WeakReference<DeferredItem>(this);
            EventHandler restore = (_, _) => { if (weak.TryGetTarget(out var target) && !target.IsDisposed) target.Realize("control-scope"); };
            control.StyleCollectionCreated += restore; control.ResourcesChanged += restore;
            _stopControl = () => { control.StyleCollectionCreated -= restore; control.ResourcesChanged -= restore; };
        }
        internal void PrototypeChanged(bool affectsMeasure)
        {
            if (IsDisposed || _child is not null) return;
            if (!_prototype.IsRetired && _presentation is not null && _feature is IDrawingDataTemplateLayoutPrototypeUpdateFeature)
            {
                // Requalification and backend geometry validation decide whether
                // this lease can stay. Unknown/resource changes still remeasure;
                // known paint changes only need preparation and publication.
                if (affectsMeasure) InvalidateMeasure(); else InvalidateVisual();
            }
            else { ReleasePresentation(); InvalidateMeasure(); }
        }
        private void ReleasePresentation()
        { var old = _presentation; _presentation = null; _feature = null; old?.Dispose(); }

        internal bool IsPending => _child is null && !IsDisposed;
        // A surface without template layouts realizes every item. Realize the pending siblings in the same panel together
        // inside one style batch, so a page of items applies its templates in one style flush instead of one per item.
        private void RealizeSurfaceGroup()
        {
            var panel = VisualParent?.VisualParent;
            if (panel is null) { Realize("surface"); return; }
            using var styles = DrawingStyles.BeginUpdate();
            foreach (var sibling in _prototype.Pending())
                if (!ReferenceEquals(sibling, this) && ReferenceEquals(sibling.VisualParent?.VisualParent, panel)) sibling.Realize("surface");
            Realize("surface");
        }
        private void Realize(string reason = "offscreen")
        {
            if (_child is not null || IsDisposed) return;
            ReleasePresentation(); StopItem();
            using var timing = RenderPerformanceDiagnostics.Begin("Template.Layout.Fallback", reason);
            if (_template.ControlTemplate is not null && _item is DrawingTemplatedControl control)
            {
                if (control.RestoreControlTemplateLayout(this, _template)) return;
                throw new InvalidOperationException("A passive control template lost its owning template transaction.");
            }
            if (VisualParent is DrawingItemContainer owner && owner.RestoreDataTemplateFactory(this, _template, _item, _scope)) return;
            var child = _template.Create(_item, _scope);
            try { Children.Add(child); _child = child; }
            catch { DrawingTemplatedControl.DisposeGeneratedContent(child); throw; }
            InvalidateMeasure();
        }
        private void Ensure(bool measuring = false)
        {
            if (_child is not null || IsDisposed) return;
            if (!ReferenceEquals(_template.LayoutPlan, _prototype.Plan)) { Realize("plan-changed"); return; }
            var scene = DrawingTree.GetVisualTreeRoot(this) as DrawingScene;
            var feature = scene is null ? null : Feature(scene, _template);
            // During measure the panel measures every sibling in this pass anyway: realize them together (one style flush).
            if (feature is null || scene is null) { if (measuring) RealizeSurfaceGroup(); else Realize("surface"); return; }
            if (_presentation is not null && ReferenceEquals(_feature, feature) && _version == _prototype.Version) return;
            if (!_prototype.TryGetNodes(scene, out var nodes)) { Realize("style-or-lifetime"); return; }
            if (_template.ControlTemplate is not null && _item is DrawingTemplatedControl control &&
                !DrawingControlTemplateLayoutRuntime.Matches(_prototype.Plan, _prototype.Root, control, _scope))
            { Realize("control-inheritance"); return; }
            using var timing = RenderPerformanceDiagnostics.Begin("Template.Layout.Create", _template.DataType?.Name ?? "");
            var version = _prototype.Version;
            var previous = _presentation;
            IDrawingDataTemplateLayoutPresentation? candidate;
            if (previous is not null && ReferenceEquals(_feature, feature) && feature is IDrawingDataTemplateLayoutPrototypeUpdateFeature updates &&
                updates.TryUpdate(previous, _prototype.Plan, nodes, _item, _prototype, version)) candidate = previous;
            else
            {
                ReleasePresentation();
                if (IsDisposed || _child is not null) return;
                candidate = feature is IDrawingDataTemplateLayoutPrototypeFeature shared
                    ? shared.TryCreate(_prototype.Plan, nodes, _item, _prototype, version)
                    : feature.TryCreate(_prototype.Plan, nodes, _item);
            }
            // A feature or typed getter can synchronously replace/unmount this
            // item. It must not publish a new lease after disposal already ran.
            if (IsDisposed || _child is not null) { candidate?.Dispose(); return; }
            if (!ReferenceEquals(DrawingTree.GetVisualTreeRoot(this), scene) || !ReferenceEquals(Feature(scene, _template), feature))
            { candidate?.Dispose(); Realize("surface-changed"); return; }
            if (candidate is null) { Realize("feature-declined"); return; }
            _presentation = candidate;
            if (previous is not null && !ReferenceEquals(previous, candidate)) InvalidateMeasure();
            using (RenderPerformanceDiagnostics.Begin("Template.Layout.Accepted", _template.DataType?.Name ?? "")) { }
            _feature = feature; _version = version; ObserveItem(); ObserveControl(); ObserveSurface(scene);
        }
        protected override Size MeasureOverride(Size constraint)
        {
            Ensure(measuring: true);
            if (IsDisposed) return Size.Zero;
            if (_child is null) return _presentation!.Measure(constraint);
            _child.Measure(constraint.Width, constraint.Height);
            return _child.DesiredSize;
        }
        protected override void ArrangeOverride(Size size) => _child?.Arrange(new Rect(0, 0, size.Width, size.Height));
        protected override void OnDraw(IDrawingContext context)
        {
            if (_child is null && context is IDrawingDataTemplateLayoutDrawingContext) _presentation?.Draw(context, new(LayoutRect.Width, LayoutRect.Height));
        }
        public bool PrepareRender(IDrawingContext context)
        {
            if (_child is not null || IsDisposed) return false;
            if (context is IDrawingDataTemplateLayoutDrawingContext)
            {
                var previous = _presentation;
                Ensure();
                return IsDisposed || !ReferenceEquals(previous, _presentation) || _child is not null;
            }
            Realize(); return true;
        }
        protected override void OnReleaseDrawingResources()
        {
            if (!DrawingResourceReleaseScope.DensityOnly ||
                _presentation is not IDrawingDataTemplateLayoutDensityBehavior { RetainOnDensityChange: true }) ReleasePresentation();
            InvalidateMeasure(); base.OnReleaseDrawingResources();
        }
        public override void OnVisualRootChanged(DrawingRootChangedEventArgs e)
        { ReleasePresentation(); StopItem(); base.OnVisualRootChanged(e); InvalidateMeasure(); }
        protected override void OnDispose()
        {
            var cleanup = new DrawingNotificationBatch();
            cleanup.Run(StopItem); cleanup.Run(ReleasePresentation);
            if (_child is { } child) cleanup.Run(() => DrawingTemplatedControl.DisposeGeneratedContent(child));
            cleanup.Run(base.OnDispose); cleanup.ThrowIfAny();
        }
    }
}
