using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Composition;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Automatic native hierarchy for a bounded, observable subtree. Group effects and
/// nonrectangular parent clips remain one raster capture; they are never flattened incorrectly.
/// All layers are created hidden, attached as one complete tree, then revealed by the existing
/// shared-removal presentation handshake. No application-side layer ownership is introduced.</summary>
internal sealed class DrawingNativeSubtreePlan
{
    private sealed record Part(DrawingElement Element, int Parent, Rect Local, Rect Bounds, DrawingTransform Transform, double Opacity, Rect? Clip, bool Whole = false);
    private readonly DrawingScene _scene;
    private readonly Part[] _parts;
    private readonly IRenderSurfaceIndependentCompositionTreeFeature _consumer;
    private readonly DrawingCompositionPublication _publication;
    private DrawingNativeSubtreePlan(DrawingScene scene, Part[] parts, IRenderSurfaceIndependentCompositionTreeFeature consumer, DrawingCompositionPublication publication)
    { _scene = scene; _parts = parts; _consumer = consumer; _publication = publication; }
    internal IEnumerable<DrawingElement> ForegroundRoots => _parts.Skip(1).Where(part => part.Parent < 0).Select(part => part.Element);
    private void Paint(IDrawingContext context, Part part) => _scene.PaintSubtreeSnapshot(context, part.Element, part.Local, excludeRootTransform: true, ownContentOnly: !part.Whole);
    internal void PaintRoot(IDrawingContext context) => Paint(context, _parts[0]);
    internal bool IsCurrent()
    {
        var current = Analyze(_scene, _parts[0].Element, _publication);
        return current is not null && current._parts.SequenceEqual(_parts);
    }
    internal static DrawingNativeSubtreePlan? Analyze(DrawingScene scene, DrawingElement root, DrawingCompositionPublication publication)
    {
        if (publication.SubtreeBounds is not { } rootBounds || scene.SurfaceInfo is not { } surface ||
            scene.GetRenderFeature<IRenderSurfaceIndependentCompositionTreeFeature>() is not { } consumer) return null;
        var foreground = DrawingInterleavedSnapshotPlan.Analyze(scene, root);
        if (foreground is { Length: > 0 })
        {
            var split = new List<Part> { new(root, -1, rootBounds, publication.Bounds, DrawingTransform.Identity, 1, null, true) };
            split.AddRange(foreground.Select(slot => new Part(slot.Element, -1, slot.Local, slot.Surface, DrawingTransform.Identity, slot.Opacity, slot.Clip, true)));
            try
            {
                if (split.Sum(part => { var info = IndependentDoubleAnimation.ValidateBounds(part.Bounds, surface); return checked((long)info.PixelWidth * info.PixelHeight * 8); }) > scene.LayerBudgetBytes) return null;
                return new(scene, split.ToArray(), consumer, publication);
            }
            catch (ArgumentException) { return null; }
            catch (OverflowException) { return null; }
        }
        // A projected layer is one flat snapshot; native layer trees compose affine children only.
        if (publication.LiveOpacity || publication.LiveTransform || publication.TransformPlan is { IsProjection: true }) return null;
        if (publication.TransformPlan is { IncludesScale: true } && consumer is not IRenderSurfaceIndependentCompositionContentFeature) return null;
        var parts = new List<Part>(); var seen = new HashSet<DrawingElement>(); long bytes = 0;
        bool Visit(DrawingElement node, int parent)
        {
            if (!node.IsVisible) return true;
            if (parts.Count == 16 || !seen.Add(node) || node.IsDisposed) return false;
            var children = node is IDrawingContainer container ? DrawingElementCollection.SnapshotOf(container.Children)
                .Where(child => ReferenceEquals(child.VisualParent, node) && child.IsVisible).OrderBy(child => child is IDrawingVisualState visual ? visual.ZIndex : 0).ToArray() : Array.Empty<IDrawingElement>();
            if (children.Length > 0 && (node.Effects.Count != 0 || node.Clip is not null || node.ClipToBounds && !node.CornerRadius.IsZero)) return false;
            if (!DrawingEffectBounds.TryCalculate(node, scene.EffectHandlers, out var local) || local.IsEmpty) return false;
            local = parent < 0 ? rootBounds : DrawingSubtreeSnapshot.AlignPixels(local, surface);
            var transform = parent < 0 ? DrawingTransform.Identity : DrawingPresentation.GetTransform(node);
            if (transform.M12 != 0 || transform.M21 != 0 || transform.M11 <= 0 || transform.M22 <= 0) return false;
            var bounds = parent < 0 ? publication.Bounds : new Rect(node.LayoutRect.X + local.X - parts[parent].Local.X,
                node.LayoutRect.Y + local.Y - parts[parent].Local.Y, local.Width, local.Height);
            var info = IndependentDoubleAnimation.ValidateBounds(bounds, surface);
            bytes = checked(bytes + (long)info.PixelWidth * info.PixelHeight * 8);
            if (bytes > scene.LayerBudgetBytes) return false;
            var index = parts.Count;
            parts.Add(new(node, parent, local, bounds, transform, parent < 0 ? 1 : DrawingPresentation.GetOpacity(node),
                node.ClipToBounds && children.Length > 0 ? new Rect(-local.X, -local.Y, node.LayoutRect.Width, node.LayoutRect.Height) : null));
            foreach (var child in children) if (child is not DrawingElement element || !Visit(element, index)) return false;
            return true;
        }
        try { return Visit(root, -1) && parts.Count > 1 ? new(scene, parts.ToArray(), consumer, publication) : null; }
        catch (ArgumentException) { return null; }
        catch (OverflowException) { return null; }
    }
    internal IIndependentCompositionLayer Publish(IRenderSurfaceIndependentCompositionFeature feature, NativeCompositionLayerReservation reservation)
    {
        var layers = new List<IIndependentCompositionLayer>();
        try
        {
            foreach (var part in _parts)
            {
                var layer = reservation.PublishHidden(() => feature.CreateLayer(part.Bounds,
                    context => Paint(context, part)));
                layers.Add(layer);
            }
            _consumer.SetTree(new IndependentCompositionTree(_parts.Select((part, index) => new IndependentCompositionTreeNode(layers[index],
                part.Parent < 0 ? null : layers[part.Parent], part.Clip)).ToArray()));
            // Root remains hidden until the original scene's removal frame presents.
            for (var i = 1; i < layers.Count; i++)
            {
                var part = _parts[i]; var layer = layers[i]; var transform = part.Transform;
                layer.SetValue(CompositionVisual.OffsetXProperty, transform.OffsetX + (transform.M11 - 1) * part.Local.X);
                layer.SetValue(CompositionVisual.OffsetYProperty, transform.OffsetY + (transform.M22 - 1) * part.Local.Y);
                layer.SetValue(CompositionVisual.ScaleXProperty, transform.M11); layer.SetValue(CompositionVisual.ScaleYProperty, transform.M22);
                if (part.Parent >= 0) layer.SetValue(CompositionVisual.OpacityProperty, part.Opacity);
            }
            void ActivateForeground()
            { for (var i = 1; i < layers.Count; i++) if (_parts[i].Parent < 0) layers[i].SetValue(CompositionVisual.OpacityProperty, _parts[i].Opacity); }
            var activation = _parts.Skip(1).Any(part => part.Parent < 0) ? _scene.GetRenderFeature<IRenderSurfaceIndependentCompositionActivationFeature>() : null;
            var initial = _parts.Select((part, index) => (part, index)).Where(item => item.index > 0 && item.part.Parent < 0)
                .Select(item => new IndependentCompositionInitialValue(layers[item.index], CompositionVisual.OpacityProperty, item.part.Opacity)).ToArray();
            return _consumer is IRenderSurfaceIndependentCompositionContentFeature ? new TreeLayer(this, layers.ToArray(), ActivateForeground, activation, initial) : new FixedTreeLayer(layers.ToArray(), ActivateForeground, null, []);
        }
        catch (Exception error)
        {
            var cleanup = new DrawingNotificationBatch(); cleanup.Run(() => System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(error).Throw());
            foreach (var layer in layers.AsEnumerable().Reverse()) cleanup.Run(layer.Dispose);
            cleanup.ThrowIfAny(); throw;
        }
    }
    private sealed class TreeLayer(DrawingNativeSubtreePlan plan, IIndependentCompositionLayer[] layers, Action activate,
        IRenderSurfaceIndependentCompositionActivationFeature? activation, IndependentCompositionInitialValue[] initial) : FixedTreeLayer(layers, activate, activation, initial), IIndependentCompositionRasterizationLayer
    {
        public Point RasterScale { get; private set; } = new(1, 1);
        public void UpdateContent(Action<IDrawingContext> painter) => RasterizeContent(RasterScale, painter);
        public void RasterizeContent(Point scale, Action<IDrawingContext> painter)
        {
            if (IsDisposed) throw new ObjectDisposedException(nameof(TreeLayer));
            if (painter is null) throw new ArgumentNullException(nameof(painter));
            void Validate()
            {
                if (!plan.IsCurrent()) throw new InvalidOperationException("Native subtree geometry or membership changed.");
            }
            Validate();
            var updates = new List<IndependentCompositionContentUpdate>(); var densities = new Point[Layers.Length]; densities[0] = scale;
            var surface = plan._scene.SurfaceInfo!; long candidateBytes = 0;
            void Add(int index, Action<IDrawingContext> capture, Point density)
            {
                var update = new IndependentCompositionContentUpdate(Layers[index], capture, density);
                var bounds = plan._parts[index].Bounds;
                var width = checked((int)Math.Ceiling(bounds.Width * surface.ScaleX * density.X));
                var height = checked((int)Math.Ceiling(bounds.Height * surface.ScaleY * density.Y));
                candidateBytes = checked(candidateBytes + (long)width * height * 8);
                if (candidateBytes > plan._scene.LayerBudgetBytes) throw new InvalidOperationException("Native subtree density exceeds the scene layer budget.");
                updates.Add(update);
            }
            for (var i = 1; i < Layers.Length; i++)
            {
                var part = plan._parts[i]; var parent = part.Parent < 0 ? new Point(1, 1) : densities[part.Parent];
                densities[i] = new(parent.X * part.Transform.M11, parent.Y * part.Transform.M22);
                Add(i, context => plan.Paint(context, part), densities[i]);
            }
            // Capture the root last: the lease's supplied painter verifies its observed content
            // version after every descendant has painted, before any native reference changes.
            Add(0, context => { painter(context); Validate(); }, scale);
            ((IRenderSurfaceIndependentCompositionContentFeature)plan._consumer).UpdateContents(updates);
            RasterScale = scale;
        }
    }
    private class FixedTreeLayer(IIndependentCompositionLayer[] layers, Action activate, IRenderSurfaceIndependentCompositionActivationFeature? activation,
        IndependentCompositionInitialValue[] initial) : IIndependentCompositionGroupLayer, IIndependentCompositionPresentationLayer, IIndependentCompositionSpringLayer, IIndependentCompositionContentVersionLayer
    {
        protected IIndependentCompositionLayer[] Layers { get; } = layers;
        protected IIndependentCompositionLayer Root => Layers[0];
        public bool IsDisposed => Root.IsDisposed;
        public long Generation => Root.Generation;
        public Rect Bounds => Root.Bounds;
        public long ContentVersion => (Root as IIndependentCompositionContentVersionLayer)?.ContentVersion ?? 0;
        public bool SupportsPresentedTransforms => Root is IIndependentCompositionPresentedInputCapabilities { SupportsPresentedTransforms: true };
        public bool TryGetPresentation(out IndependentCompositionPresentation presentation)
        { if (Root is IIndependentCompositionPresentationLayer source) return source.TryGetPresentation(out presentation); presentation = default; return false; }
        public Exception? LastCallbackError => Layers.Select(layer => layer.LastCallbackError).FirstOrDefault(error => error is not null);
        public void Update(Rect bounds, Action<IDrawingContext> painter) => throw new NotSupportedException("Withdraw a native tree before changing its layout/content.");
        private readonly Dictionary<CompositionProperty<double>, double> _pendingValues = new();
        public void SetValue(CompositionProperty<double> property, double value)
        { if (activation is null) Root.SetValue(property, value); else { IndependentDoubleAnimation.ValidateValue(property, value); _pendingValues[property] = value; } }
        public IIndependentCompositionAnimation StartAnimation(IndependentDoubleAnimation animation)
        { if (activation is not null) return StartAnimationGroup(new(new[] { animation }, new[] { new IndependentCompositionBaseline(animation.Property, _pendingValues.TryGetValue(animation.Property, out var baseline) ? baseline : animation.From) })); activate(); return Root.StartAnimation(animation); }
        public IIndependentSpringAnimation StartSpring(IndependentSpringAnimation request)
        {
            if (activation is not null)
            {
                var animation = activation.StartSpring(Root, request, initial.Concat(_pendingValues.Select(value => new IndependentCompositionInitialValue(Root, value.Key, value.Value))).ToArray());
                _pendingValues.Clear(); return animation;
            }
            activate(); return (Root as IIndependentCompositionSpringLayer ?? throw new NotSupportedException("The tree root has no exact spring consumer.")).StartSpring(request);
        }
        public IIndependentCompositionAnimation StartAnimationGroup(IndependentCompositionAnimationGroup group)
        {
            if (activation is not null)
            {
                var values = initial.Concat(_pendingValues.Select(value => new IndependentCompositionInitialValue(Root, value.Key, value.Value))).ToArray();
                var animation = activation.StartAnimationGroup(Root, group, values); _pendingValues.Clear(); return animation;
            }
            activate(); return (Root as IIndependentCompositionGroupLayer ?? throw new NotSupportedException("The root has no atomic animation groups.")).StartAnimationGroup(group);
        }
        public void Dispose()
        {
            var cleanup = new DrawingNotificationBatch();
            foreach (var layer in Layers.AsEnumerable().Reverse()) cleanup.Run(layer.Dispose);
            cleanup.ThrowIfAny();
        }
    }
}
