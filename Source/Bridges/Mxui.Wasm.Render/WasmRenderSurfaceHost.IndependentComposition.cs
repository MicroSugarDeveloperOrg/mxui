using System.Runtime.InteropServices.JavaScript;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Composition;

namespace MicroSugar.Mxui.Wasm.Rendering;

public sealed partial class WasmRenderSurfaceHost : IRenderSurfaceIndependentCompositionFeature, IIndependentCompositionCapabilitiesProvider, IIndependentCompositionGroupCapabilitiesProvider, INativeCompositionLayerRegistryProvider, IRenderSurfaceIndependentCompositionTreeFeature, IRenderSurfaceIndependentCompositionContentFeature, IIndependentCompositionContentCapabilitiesProvider, IIndependentCompositionPresentedInputCapabilities, IIndependentCompositionPresentedProjectionCapabilities, IRenderSurfacePresentationObserverFeature, IRenderSurfaceIndependentCompositionActivationFeature
{
    IIndependentCompositionAnimation IRenderSurfaceIndependentCompositionActivationFeature.StartAnimationGroup(
        IIndependentCompositionLayer root, IndependentCompositionAnimationGroup animation,
        IReadOnlyList<IndependentCompositionInitialValue> values)
    {
        ArgumentNullException.ThrowIfNull(animation);
        var layer = ResolveActivation(root);
        var payload = layer.PrepareGroup(animation);
        return Activate(values, () => layer.StartPrepared(animation, payload));
    }

    IIndependentSpringAnimation IRenderSurfaceIndependentCompositionActivationFeature.StartSpring(
        IIndependentCompositionLayer root, IndependentSpringAnimation animation,
        IReadOnlyList<IndependentCompositionInitialValue> values)
    {
        ArgumentNullException.ThrowIfNull(animation);
        var layer = ResolveActivation(root);
        layer.ReadInitial(animation.Property);
        var scale = animation.Property == CompositionVisual.OffsetXProperty ? Info.ScaleX : Info.ScaleY;
        var track = MotionTracks.Spring(animation, scale) ?? throw new NotSupportedException("Spring exceeds the key frame budget.");
        return Activate(values, () => new ClockSpring(layer, animation, scale, track));
    }

    private IndependentLayer ResolveActivation(IIndependentCompositionLayer layer)
    {
        CheckThread();
        if (NativeLayers.Resolve(layer) is not IndependentLayer target || target.Owner != this)
            throw new ArgumentException("Foreign activation layer.", nameof(layer));
        return target;
    }

    private T Activate<T>(IReadOnlyList<IndependentCompositionInitialValue> values, Func<T> start)
    {
        ArgumentNullException.ThrowIfNull(values);
        if (values.Count > 96) throw new ArgumentException("Activation value budget exceeded.", nameof(values));
        var seen = new HashSet<(IndependentLayer, CompositionProperty<double>)>();
        var changes = values.Select(value =>
        {
            ArgumentNullException.ThrowIfNull(value);
            var layer = ResolveActivation(value.Layer);
            if (!seen.Add((layer, value.Property))) throw new ArgumentException("Duplicate activation value.", nameof(values));
            return (Layer: layer, value.Property, value.Value, Previous: layer.ReadInitial(value.Property));
        }).ToArray();

        // Synchronous imports stay in this browser task. No RAF, await or layout read
        // between writing the siblings and assigning the group's common WAAPI startTime.
        int written = 0;
        try
        {
            foreach (var change in changes)
            {
                written++;
                change.Layer.SetValue(change.Property, change.Value);
            }
            return start();
        }
        catch (Exception error)
        {
            DrawingSessionCleanup.Rollback(error, changes.Take(written).Reverse()
                .Select(c => (Action)(() => c.Layer.SetValue(c.Property, c.Previous))).ToArray());
            throw;
        }
    }

    public bool SupportsContentUpdates => true;
    public bool SupportsPresentedTransforms => true;
    public bool SupportsPresentedProjections => true;
    public IDisposable ObservePresentation(Action changed)
    {
        CheckThread();
        return new PresentationObservation(_state, changed);
    }

    private sealed class PresentationObservation : IDisposable
    {
        private Action? _changed;
        private readonly JSObject _token;

        internal PresentationObservation(JSObject state, Action changed)
        {
            _changed = changed;
            _token = IndependentInterop.ObserveIndependentPresentation(state, ViewCallbacks.Weak(changed));
        }

        public void Dispose()
        {
            if (_changed is null) return;
            _changed = null;
            try { IndependentInterop.DisposeIndependentPresentationObserver(_token); }
            finally { _token.Dispose(); }
        }
    }

    public void UpdateContents(IReadOnlyList<IndependentCompositionContentUpdate> updates)
    {
        CheckThread();
        var pending = new List<(JSObject Layer, JSObject Pixels)>();
        IndependentCompositionContentTransaction.Run(updates,
            layer => NativeLayers.Resolve(layer) is IndependentLayer owned && ReferenceEquals(owned.Owner, this) ? owned : throw new ArgumentException("Foreign content layer."),
            (layer, update) => layer.PrepareContent(update, pending), action =>
            {
                pending.Clear(); action();
                IndependentInterop.ReplaceIndependentPixelsBatch(pending.Select(item => item.Layer).ToArray(), pending.Select(item => item.Pixels).ToArray());
            }, ClearIndependentLayers);
    }
    private readonly HashSet<IndependentLayer> _independentLayers = new();
    private Dictionary<IndependentLayer, IndependentLayer?> _independentParents = new();
    private long _independentBytes;
    string IRenderSurfaceIndependentCompositionFeature.Backend => "Browser WAAPI decorative layers (promotion is browser-owned)";
    // 2D scalars plus 3D projection: CSS perspective() / rotateY() / rotateX() nodes about CenterPoint (browser-projection.test.mjs).
    private static readonly IndependentCompositionCapabilities Capabilities = new(IndependentCompositionExecution.PlatformClock,
        IndependentCompositionProperties.All | IndependentCompositionProperties.Projection,
        IndependentCompositionAnimationFeatures.All | IndependentCompositionAnimationFeatures.KeyFrames);
    public IndependentCompositionCapabilities IndependentCapabilities => Capabilities;
    public IndependentCompositionGroupGuarantees GroupGuarantees =>
        IndependentCompositionGroupGuarantees.ExactTranslation & ~IndependentCompositionGroupGuarantees.ExactTranslationPixels | IndependentCompositionGroupGuarantees.ExactProjectionPixels;
    public NativeCompositionLayerRegistry NativeLayers => NativeCompositionLayerRegistry.ForHost(this);
    public void SetTree(IndependentCompositionTree tree)
    {
        CheckThread(); if (tree is null) throw new ArgumentNullException(nameof(tree));
        if (_disposed || _disposing || !_enableDrawing || !IsAvailable || !IsVisible) throw new InvalidOperationException("A visible drawing surface is required.");
        if (tree.Nodes.Count != _independentLayers.Count) throw new ArgumentException("A tree must describe every live layer of this host.", nameof(tree));
        var layers = new JSObject[tree.Nodes.Count]; var parents = new int[layers.Length]; var clips = new double[layers.Length * 5];
        var indices = new Dictionary<IIndependentCompositionLayer, int>();
        var resolved = new IndependentLayer[layers.Length]; var ownership = new Dictionary<IndependentLayer, IndependentLayer?>();
        for (var i = 0; i < layers.Length; i++)
        {
            var node = tree.Nodes[i];
            if (NativeLayers.Resolve(node.Layer) is not IndependentLayer layer || !ReferenceEquals(layer.Owner, this)) throw new ArgumentException("Foreign native layer.", nameof(tree));
            parents[i] = node.Parent is null ? -1 : indices[node.Parent]; indices.Add(node.Layer, i);
            resolved[i] = layer; layers[i] = layer.Native; ownership.Add(layer, parents[i] < 0 ? null : resolved[parents[i]]);
            if (node.Clip is { } clip) { var offset = i * 5; clips[offset] = 1; clips[offset + 1] = clip.X; clips[offset + 2] = clip.Y; clips[offset + 3] = clip.Width; clips[offset + 4] = clip.Height; }
        }
        IndependentInterop.SetIndependentTree(_state, layers, parents, clips); _independentParents = ownership;
    }
    public IIndependentCompositionLayer CreateLayer(Rect bounds, Action<IDrawingContext> painter)
        => NativeLayers.Publish(hidden => CreateTrackedLayer(bounds, painter, hidden));
    private IIndependentCompositionLayer CreateTrackedLayer(Rect bounds, Action<IDrawingContext> painter, bool hidden)
    {
        CheckThread();
        if (_disposed || _disposing) throw new ObjectDisposedException(nameof(WasmRenderSurfaceHost));
        if (!_enableDrawing || !IsAvailable || !IsVisible || !IndependentInterop.CanAnimateLayers(_state))
            throw new NotSupportedException("Browser independent composition is unavailable.");
        if (_independentLayers.Count >= 16) throw new InvalidOperationException("Independent layer count budget exceeded.");
        var layer = new IndependentLayer(this); _independentLayers.Add(layer);
        try { if (hidden) layer.SetValue(CompositionVisual.OpacityProperty, 0); layer.Update(bounds, painter); return layer; } catch { layer.Dispose(); throw; }
    }
    private void RefreshIndependentLayers()
    {
        foreach (var layer in _independentLayers.ToArray())
            if (!IsAvailable || !IsVisible || !layer.Matches(Info)) layer.Dispose();
            else IndependentInterop.RefreshIndependentLayer(layer.Native);
    }
    private void ClearIndependentLayers() => DrawingSessionCleanup.DisposeAll(_independentLayers.ToArray());
    private sealed class IndependentLayer : IIndependentCompositionGroupLayer, IIndependentCompositionRasterizationLayer, IIndependentCompositionPresentationLayer, IIndependentCompositionContentVersionLayer, IIndependentCompositionPresentedProjectionCapabilities
    {
        public bool SupportsPresentedTransforms => true;
        public bool SupportsPresentedProjections => true;
        public long ContentVersion { get { Check(); return (long)IndependentInterop.GetIndependentContentVersion(Native); } }
        public bool TryGetPresentation(out IndependentCompositionPresentation presentation)
        {
            Check(); var values = IndependentInterop.GetIndependentPresentation(Native); presentation = default;
            if (values.Length == 0) return false;
            if (values.Length is not (9 or 14) || values[1] != Generation) throw new InvalidOperationException("Stale native browser geometry.");
            presentation = values.Length == 9
                ? new((long)values[0], Generation, new DrawingTransform(values[2], values[3], values[4], values[5], values[6], values[7]), (long)values[8], IndependentCompositionSampleSource.BrowserComputedFrame)
                // Projected: T(offset) · projection(angleX, angleY, depth, center) · rotation · scale.
                : new((long)values[0], Generation, DrawingProjectiveTransform.FromAffine(DrawingTransform.Translation(values[6], values[7]))
                    .Concat(IndependentCompositionProjection.Compute(values[9], values[10], values[11], new Point(values[12], values[13])))
                    .Concat(new DrawingTransform(values[2], values[3], values[4], values[5], 0, 0)), (long)values[8], IndependentCompositionSampleSource.BrowserComputedFrame);
            return true;
        }
        private readonly WasmRenderSurfaceHost _owner;
        internal WasmRenderSurfaceHost Owner => _owner;
        internal JSObject Native { get; }
        private readonly Dictionary<CompositionProperty<double>, double> _values = new();
        private readonly Dictionary<CompositionProperty<double>, Animation> _animations = new();
        private Group? _group;
        private readonly double _scaleX, _scaleY;
        private long _bytes; private bool _updating;
        public Point RasterScale { get; private set; } = new(1, 1);
        public void RasterizeContent(Point scale, Action<IDrawingContext> painter) => UpdateCore(Bounds,painter,true,scale);
        public bool IsDisposed { get; private set; }
        public long Generation { get; }
        public Rect Bounds { get; private set; }
        public Exception? LastCallbackError { get; private set; }
        public IndependentLayer(WasmRenderSurfaceHost owner)
        { _owner=owner; Generation=owner.Info.Generation; _scaleX=owner.Info.ScaleX; _scaleY=owner.Info.ScaleY; Native=IndependentInterop.CreateIndependentLayer(owner._state); }
        public bool Matches(RenderSurfaceInfo info) => Generation==info.Generation && _scaleX==info.ScaleX && _scaleY==info.ScaleY;
        private void Check()
        {
            _owner.CheckThread();
            if (IsDisposed) throw new ObjectDisposedException(nameof(IndependentLayer));
            if (!_owner.IsAvailable || !_owner.IsVisible || !Matches(_owner.Info)) throw new InvalidOperationException("Stale layer generation/DPI.");
        }
        private static string Name(CompositionProperty<double> property) => property.Name switch
        { "Opacity" or "OffsetX" or "OffsetY" or "ScaleX" or "ScaleY" or "RotationAngle" or "RotationAngleX" or "RotationAngleY" or
            "PerspectiveDepth" or "CenterPoint.X" or "CenterPoint.Y" => property.Name, _ => throw new NotSupportedException("Unsupported independent property.") };
        private double Baseline(CompositionProperty<double> property) => _values.TryGetValue(property,out var value)?value:
            property==CompositionVisual.OpacityProperty || property==CompositionVisual.ScaleXProperty || property==CompositionVisual.ScaleYProperty ? 1:0;
        public void Update(Rect bounds, Action<IDrawingContext> painter)
            => UpdateCore(bounds,painter,false);
        public void UpdateContent(Action<IDrawingContext> painter) => UpdateCore(Bounds,painter,true);
        internal PreparedCompositionContent PrepareContent(IndependentCompositionContentUpdate update, List<(JSObject Layer, JSObject Pixels)> pending)
        {
            Check(); if (_updating) throw new InvalidOperationException("Nested content transaction.");
            var density = update.RasterScale ?? RasterScale;
            var info = IndependentCompositionRasterization.CaptureInfo(Bounds, _owner.Info, density);
            var bytes = checked((long)info.PixelWidth * info.PixelHeight * 4);
            if (_owner._independentBytes + 2 * bytes > 64L * 1024 * 1024) throw new InvalidOperationException("Independent pixel budget exceeded.");
            var previous = IndependentInterop.GetIndependentPixels(Native); JSObject? next = null;
            _owner._independentBytes += 2 * bytes; _updating = true;
            return new(() =>
                {
                    next = IndependentInterop.CreateIndependentPixels(Native, info.PixelWidth, info.PixelHeight);
                    using var drawing = new WasmDrawingSession(next, info, _owner._layoutOwner, _owner._textLayoutCache, null, () => { });
                    update.Painter(drawing.Context); Check();
                },
                Check, () => pending.Add((Native, next!)), () => pending.Add((Native, previous)),
                () => { _owner._independentBytes += bytes - _bytes; _bytes = bytes; RasterScale = density; },
                () => DrawingSessionCleanup.Run(() => next?.Dispose(), previous.Dispose,
                    () => { _owner._independentBytes -= 2 * bytes; _updating = false; }));
        }
        private void UpdateCore(Rect bounds,Action<IDrawingContext> painter,bool contentOnly,Point? rasterScale=null)
        {
            Check(); if(painter is null) throw new ArgumentNullException(nameof(painter));
            if(_updating) throw new InvalidOperationException("Nested layer updates are not supported.");
            if(!contentOnly && _group is not null) throw new InvalidOperationException("Cancel the group before changing its bounds; use UpdateContent to preserve playback.");
            var density=rasterScale??RasterScale;
            var info=IndependentCompositionRasterization.CaptureInfo(bounds,_owner.Info,density);
            var bytes=checked((long)info.PixelWidth*info.PixelHeight*4);
            if (_owner._independentBytes+2*bytes>64L*1024*1024) throw new InvalidOperationException("Independent pixel budget exceeded.");
            _owner._independentBytes+=2*bytes; var reserved=true; _updating=true;
            try
            {
                using var pixels=IndependentInterop.CreateIndependentPixels(Native,info.PixelWidth,info.PixelHeight);
                using(var drawing=new WasmDrawingSession(pixels,info,_owner._layoutOwner,_owner._textLayoutCache,null,()=>{}))
                { painter(drawing.Context); Check(); }
                if(contentOnly) IndependentInterop.ReplaceIndependentPixels(Native,pixels,!density.Equals(RasterScale));
                else IndependentInterop.PublishIndependentPixels(Native,pixels,bounds.X,bounds.Y,bounds.Width,bounds.Height);
                _owner._independentBytes-=bytes+_bytes; reserved=false; _bytes=bytes; Bounds=bounds; RasterScale=density;
            }
            finally { if(reserved) _owner._independentBytes-=2*bytes; _updating=false; }
        }
        public void SetValue(CompositionProperty<double> property,double value)
        {
            Check(); IndependentDoubleAnimation.ValidateValue(property,value); _=Name(property);
            _group?.Cancel(true);
            if(_animations.TryGetValue(property,out var old)) old.Cancel(false);
            _values[property]=value; IndependentInterop.SetIndependentValue(Native,Name(property),value);
        }
        public IIndependentCompositionAnimation StartAnimation(IndependentDoubleAnimation request)
        {
            Check(); if(request is null) throw new ArgumentNullException(nameof(request)); _=Name(request.Property);
            if(IndependentCompositionProjection.IsProjectionProperty(request.Property) && request.Property!=CompositionVisual.RotationAngleXProperty &&
                request.Property!=CompositionVisual.RotationAngleYProperty)
                throw new NotSupportedException("Perspective depth and the projection center are fixed: set them, or pass them as constant group members.");
            _group?.Cancel(true);
            var baseline=Baseline(request.Property);
            if(_animations.TryGetValue(request.Property,out var old)) old.Cancel(true);
            var handle=new Animation(this,request,baseline); _animations.Add(request.Property,handle);
            try { handle.Start(); return handle; } catch { handle.Cancel(true); throw; }
        }
        internal double ReadInitial(CompositionProperty<double> property)
        {
            Check();
            _ = Name(property);
            if (_updating || _group is not null || _animations.Count != 0)
                throw new InvalidOperationException("Activation requires an idle layer.");
            return Baseline(property);
        }

        public IIndependentCompositionAnimation StartAnimationGroup(IndependentCompositionAnimationGroup request)
            => StartPrepared(request, PrepareGroup(request));

        internal string PrepareGroup(IndependentCompositionAnimationGroup request)
        {
            Check(); if(request is null) throw new ArgumentNullException(nameof(request));
            if(_updating || _group is not null || _animations.Count != 0)
                throw new InvalidOperationException("A group requires an idle layer; cancel existing publishers explicitly.");
            foreach (var track in request.Animations) _ = Name(track.Property);
            return WasmCompositionGroupSerializer.Serialize(request);
        }

        internal IIndependentCompositionAnimation StartPrepared(IndependentCompositionAnimationGroup request, string payload)
        {
            var group=new Group(this);
            _group=group;
            try
            {
                group.Start(payload,request.StartsPaused,request.Animations[0].InitialPosition.TotalMilliseconds);
                foreach(var value in request.Baselines) _values[value.Property]=value.Value;
                return group;
            }
            catch
            {
                _group = null;
                group.Cancel(false);
                throw;
            }
        }
        public void Dispose()
        {
            _owner.CheckThread(); if(IsDisposed) return; IsDisposed=true;
            _owner._independentLayers.Remove(this); _owner._independentBytes-=_bytes; _bytes=0;
            var children = _owner._independentParents.Where(pair => ReferenceEquals(pair.Value, this)).Select(pair => pair.Key).ToArray();
            _owner._independentParents.Remove(this);
            DrawingSessionCleanup.Run(() => DrawingSessionCleanup.DisposeAll(children), () => _group?.Cancel(false),
                () => DrawingSessionCleanup.Run(_animations.Values.ToArray().Select<Animation,Action>(a=>()=>a.Cancel(false)).ToArray()),
                () => DrawingSessionCleanup.Run(()=>IndependentInterop.DisposeIndependentLayer(Native),Native.Dispose));
        }
        private sealed class Group(IndependentLayer layer) : IIndependentCompositionAnimation
        {
            private JSObject? _native;
            public bool IsCompleted { get; private set; }
            public bool IsCanceled { get; private set; }
            public bool IsPaused { get; private set; }
            public event EventHandler? Completed;
            internal void Start(string payload,bool paused,double position)
            { _native=IndependentInterop.StartIndependentAnimationGroup(layer.Native,payload,paused,Finished,position); IsPaused=paused; }
            private void Finished()
            {
                if(IsCanceled || IsCompleted || layer.IsDisposed) return;
                IsCompleted=true;
                // WAAPI fill/backwards and underlying baselines already determine terminal pixels.
                // Retain the native group: completed/held members still belong to pause/cancel.
                try { Completed?.Invoke(this,EventArgs.Empty); }
                catch(Exception error) { layer.LastCallbackError=error; }
                finally { Completed=null; }
            }
            public void Pause()
            {
                layer.Check(); if(IsCanceled || IsPaused) return;
                try { IndependentInterop.PauseIndependentAnimationGroup(_native!); IsPaused=true; }
                catch { RetireFailedLayer(); throw; }
            }
            public void Resume()
            {
                layer.Check(); if(IsCanceled || !IsPaused) return;
                try { IndependentInterop.ResumeIndependentAnimationGroup(_native!); IsPaused=false; }
                catch { RetireFailedLayer(); throw; }
            }
            private void RetireFailedLayer() { try { layer.Dispose(); } catch { /* Preserve the original JS failure. */ } }
            internal void Cancel(bool restore)
            {
                layer._owner.CheckThread(); if(IsCanceled) return;
                IsCanceled=true; IsPaused=false; Completed=null;
                if(ReferenceEquals(layer._group,this)) layer._group=null;
                var native=_native; _native=null;
                if(native is null) return;
                try { IndependentInterop.DisposeIndependentAnimationGroup(native,restore && !layer.IsDisposed); }
                catch { RetireFailedLayer(); throw; }
                finally { native.Dispose(); }
            }
            public void Dispose()=>Cancel(true);
        }
        private sealed class Animation(IndependentLayer layer, IndependentDoubleAnimation request,double baseline) : IIndependentCompositionAnimation
        {
            private JSObject? _native;
            public bool IsCompleted { get; private set; }
            public bool IsCanceled { get; private set; }
            public bool IsPaused { get; private set; }
            public event EventHandler? Completed;
            public void Start()
            {
                var easing=WasmCompositionGroupSerializer.Easing(request.Easing);
                _native=IndependentInterop.StartIndependentAnimation(layer.Native,Name(request.Property),request.From,request.To,
                    request.Duration.TotalMilliseconds,request.Delay.TotalMilliseconds,request.IterationCount,request.AutoReverse,easing,Finished,request.InitialPosition.TotalMilliseconds,
                    WasmCompositionGroupSerializer.Frames(request));
            }
            private void Finished()
            {
                if(IsCanceled || IsCompleted || layer.IsDisposed) return;
                IsCompleted=true; IsPaused=false;
                try
                {
                    DrawingSessionCleanup.Run(Release, () => IndependentInterop.SetIndependentValue(layer.Native,Name(request.Property),
                        request.HoldFinalValue ? request.AutoReverse ? request.From : request.To : baseline));
                }
                catch(Exception error) { layer.LastCallbackError=error; try { layer.Dispose(); } catch { } return; }
                try { Completed?.Invoke(this,EventArgs.Empty); } catch(Exception error) { layer.LastCallbackError=error; } finally { Completed=null; }
            }
            public void Pause() { layer.Check(); if(IsCanceled || IsCompleted || IsPaused) return; IndependentInterop.PauseIndependentAnimation(_native!); IsPaused=true; }
            public void Resume() { layer.Check(); if(IsCanceled || IsCompleted || !IsPaused) return; IndependentInterop.ResumeIndependentAnimation(_native!); IsPaused=false; }
            public void Cancel(bool restore)
            {
                layer._owner.CheckThread(); if(IsCanceled) return; IsCanceled=true; IsPaused=false; Completed=null;
                layer._animations.Remove(request.Property); Release();
                if(restore && !layer.IsDisposed) IndependentInterop.SetIndependentValue(layer.Native,Name(request.Property),baseline);
            }
            private void Release() { var native=_native; _native=null; if(native is not null) { try { IndependentInterop.DisposeIndependentAnimation(native); } finally { native.Dispose(); } } }
            public void Dispose()=>Cancel(true);
        }
    }
}
internal static partial class IndependentInterop
{
    [JSImport("getIndependentPixels",RenderInterop.Module)] internal static partial JSObject GetIndependentPixels(JSObject layer);
    [JSImport("replaceIndependentPixelsBatch",RenderInterop.Module)] internal static partial void ReplaceIndependentPixelsBatch(
        [JSMarshalAs<JSType.Array<JSType.Object>>] JSObject[] layers, [JSMarshalAs<JSType.Array<JSType.Object>>] JSObject[] pixels);
    [JSImport("setIndependentTree",RenderInterop.Module)] internal static partial void SetIndependentTree(JSObject state,
        [JSMarshalAs<JSType.Array<JSType.Object>>] JSObject[] layers, int[] parents, double[] clips);
    [JSImport("observeIndependentPresentation",RenderInterop.Module)] internal static partial JSObject ObserveIndependentPresentation(JSObject state, [JSMarshalAs<JSType.Function>] Action changed);
    [JSImport("disposeIndependentPresentationObserver",RenderInterop.Module)] internal static partial void DisposeIndependentPresentationObserver(JSObject token);
    [JSImport("getIndependentPresentation",RenderInterop.Module)] internal static partial double[] GetIndependentPresentation(JSObject layer);
    [JSImport("getIndependentContentVersion",RenderInterop.Module)] internal static partial double GetIndependentContentVersion(JSObject layer);
    [JSImport("canAnimateLayers",RenderInterop.Module)] internal static partial bool CanAnimateLayers(JSObject state);
    [JSImport("createIndependentLayer",RenderInterop.Module)] internal static partial JSObject CreateIndependentLayer(JSObject state);
    [JSImport("createIndependentPixels",RenderInterop.Module)] internal static partial JSObject CreateIndependentPixels(JSObject layer,int width,int height);
    [JSImport("publishIndependentPixels",RenderInterop.Module)] internal static partial void PublishIndependentPixels(JSObject layer,JSObject canvas,double x,double y,double width,double height);
    [JSImport("replaceIndependentPixels",RenderInterop.Module)] internal static partial void ReplaceIndependentPixels(JSObject layer,JSObject canvas,bool densityChange=false);
    [JSImport("refreshIndependentLayer",RenderInterop.Module)] internal static partial void RefreshIndependentLayer(JSObject layer);
    [JSImport("setIndependentValue",RenderInterop.Module)] internal static partial void SetIndependentValue(JSObject layer,string name,double value);
    [JSImport("startIndependentAnimation",RenderInterop.Module)] internal static partial JSObject StartIndependentAnimation(JSObject layer,string name,double from,double to,double duration,double delay,int count,bool reverse,string easing,[JSMarshalAs<JSType.Function>] Action finished,double position,string? frames);
    [JSImport("pauseIndependentAnimation",RenderInterop.Module)] internal static partial void PauseIndependentAnimation(JSObject handle);
    [JSImport("resumeIndependentAnimation",RenderInterop.Module)] internal static partial void ResumeIndependentAnimation(JSObject handle);
    [JSImport("disposeIndependentAnimation",RenderInterop.Module)] internal static partial void DisposeIndependentAnimation(JSObject handle);
    [JSImport("startIndependentAnimationGroup",RenderInterop.Module)] internal static partial JSObject StartIndependentAnimationGroup(JSObject layer,string payload,bool paused,[JSMarshalAs<JSType.Function>] Action finished,double position);
    [JSImport("pauseIndependentAnimationGroup",RenderInterop.Module)] internal static partial void PauseIndependentAnimationGroup(JSObject group);
    [JSImport("resumeIndependentAnimationGroup",RenderInterop.Module)] internal static partial void ResumeIndependentAnimationGroup(JSObject group);
    [JSImport("disposeIndependentAnimationGroup",RenderInterop.Module)] internal static partial void DisposeIndependentAnimationGroup(JSObject group,bool restore);
    [JSImport("disposeIndependentLayer",RenderInterop.Module)] internal static partial void DisposeIndependentLayer(JSObject layer);
}
