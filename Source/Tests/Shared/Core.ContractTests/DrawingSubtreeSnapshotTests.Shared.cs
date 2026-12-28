using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Composition;

namespace MicroSugar.Mxui.ContractTests;


public sealed partial class DrawingSubtreeSnapshotTests
{
    private static DrawingStyleAnimation[] Declarations() => new[] { DrawingStyleAnimation.ForDouble(DrawingElement.OpacityProperty,
        new(new[] { new DrawingKeyframe<double>(0, 1), new DrawingKeyframe<double>(1, .2) }, TimeSpan.FromSeconds(1))) };
    internal sealed class PaintBorder : DrawingBorder
    {
        internal Action? OnPaint = default;
        protected override void OnDraw(IDrawingContext context) { base.OnDraw(context); OnPaint?.Invoke(); }
    }
    internal sealed class Fixture : IDisposable
    {
        internal readonly DrawingScene Scene = new(null);
        internal readonly DrawingPanel Target = new() { IsHitTestVisible = false, ClipToBounds = false, LocalInkBounds = new Rect(0, 0, 70, 50) };
        internal readonly PaintBorder Child = new() { Background = Brushes.Red, Opacity = .5, RenderTransform = DrawingTransform.Translation(3, 2) };
        internal readonly Surface Surface; internal readonly Feature Feature; internal readonly Host Host; internal readonly IRenderSurfaceRenderer Renderer;
        internal TimeSpan Now = default;
        internal Fixture(double scale = 1, bool effects = false, bool skia = false, double? scaleY = null, bool batch = false)
        {
            Surface = new(scale, scaleY ?? scale) { Snapshots = skia ? TestSnapshots.Create() : null }; Host = new(Surface); Feature = batch ? new BatchFeature(Host) : new Feature(Host); Surface.Feature = Feature;
            Scene.Children.Add(Target); Target.Children.Add(Child); Renderer = Scene.CreateRenderer(); Renderer.Attach(Surface); Renderer.Resize(Surface.Info);
            Target.Arrange(new Rect(30, 30, 70, 50)); Child.Arrange(new Rect(8, 6, 28, 18));
            if (effects) Target.Effects = new DrawingEffectChain(new DrawingDropShadowEffect(2, 2, 2, Color.FromArgb(128, 0, 0, 0)));
            Scene.Decorations.Now = () => Now;
        }
        internal void Render() => Surface.Render(Renderer, new(1, Now, TimeSpan.Zero));
        /// <summary>A withdrawn layer keeps covering the scene until the shared frame shows the subtree again.</summary>
        internal void AssertHandsOver()
        {
            Assert.AreEqual(1, Feature.NativeLayers.ActiveLayerCount, "The withdrawn pixels must stay until the shared frame replaces them.");
            Render(); Render(); Assert.AreEqual(0, Feature.NativeLayers.ActiveLayerCount);
        }
        public void Dispose() { Renderer.Detach(); Scene.Dispose(); Target.Dispose(); Child.Dispose(); Host.Dispose(); }
    }
    internal sealed partial class Surface(double scale, double scaleY) : IRenderSurface, IDrawingSurfaceFeature
    {
        internal IDrawingSnapshotFeature? Snapshots;
        internal Feature? Feature; internal DrawingImage? Image; internal bool FailSubmit = default;
        public bool IsAvailable => true;
        public RenderSurfaceInfo Info { get; } = new(new Size(160, 120), (int)(160 * scale), (int)(120 * scaleY), scale, scaleY, 1);
        internal IRenderSurfaceFeature? AdditionalFeature = null;
        public T? GetFeature<T>() where T : class, IRenderSurfaceFeature => AdditionalFeature as T ?? (typeof(T) == typeof(IRenderSurfaceIndependentCompositionTreeFeature) && Feature?.TreeEnabled != true ? null : Snapshots as T ?? Feature as T ?? this as T);
        private IDrawingContext? _drawing;
        internal void WithLiveContext(Action action)
        {
            TestSnapshots.Create().Capture(Info, context =>
            {
                Live = context;
                try { action(); }
                finally { Live = null; }
            });
        }
        private IDrawingContext? Live;
        internal IDrawingContext? Recorder = null;
        public void Render(IRenderSurfaceRenderer renderer, RenderFrame frame)
        {
            if (Recorder != null) { _drawing = Recorder; try { renderer.Render(frame); } finally { _drawing = null; } return; }
            if (Live is not null || _drawing != null) { renderer.Render(frame); return; }
            var submitted = false;
            var image = (Snapshots ?? TestSnapshots.Create()).Capture(Info, drawing =>
            {
                _drawing = drawing;
                try { renderer.Render(frame); submitted = _drawing is null; }
                finally { _drawing = null; }
            });
            if (submitted) Image = image;
        }
        public IDrawingSession BeginDraw() => new SnapshotSession(Live ?? _drawing!, () =>
        {
            _drawing = null;
            if (FailSubmit) throw new InvalidOperationException("submit");
        });
    }
    internal sealed class Host(Surface surface) : IRenderSurfaceHost
    {
        public IRenderSurface Surface => surface; public IPlatformView PlatformView => null!; public bool IsVisible => true;
        public event EventHandler? StateChanged; public event EventHandler? Frame { add { } remove { } }
        public void RequestFrame() { } public void CancelFrame() { } public void SetFrame(Rect rect) => StateChanged?.Invoke(this, EventArgs.Empty);
        public void Dispose() => StateChanged?.Invoke(this, EventArgs.Empty);
    }
    internal class Feature(Host host) : IRenderSurfaceIndependentCompositionFeature, IIndependentCompositionCapabilitiesProvider, INativeCompositionLayerRegistryProvider, IIndependentCompositionGroupCapabilitiesProvider, IIndependentCompositionContentCapabilitiesProvider, IRenderSurfaceIndependentCompositionTreeFeature, IIndependentCompositionPresentedInputCapabilities, IIndependentCompositionPresentedProjectionCapabilities
    {
        public bool SupportsPresentedProjections => PresentedProjection;
        internal bool PresentedProjection = default;
        public bool SupportsContentUpdates => MutableContent;
        protected RenderSurfaceInfo HostInfo => host.Surface.Info;
        public bool SupportsPresentedTransforms => PresentedInput;
        internal bool PresentedInput = default, PublicationReady = true, ConfirmsVisibility = default, Shown = true;
        internal bool TreeEnabled = default;
        internal bool FailTree = default;
        internal (Layer Layer, Layer? Parent, Rect? Clip)[] TreeParts = [];
        public void SetTree(IndependentCompositionTree tree)
        {
            Assert.IsTrue(Layers.All(layer => layer.Opacity == 0), "Every initial tree layer must remain hidden until attachment.");
            if (FailTree) throw new InvalidOperationException("native tree commit");
            TreeParts = tree.Nodes.Select(node => ((Layer)NativeLayers.Resolve(node.Layer), node.Parent is null ? null : (Layer)NativeLayers.Resolve(node.Parent), node.Clip)).ToArray();
        }
        public string Backend => "snapshot raster fixture"; public IndependentCompositionCapabilities IndependentCapabilities => Capabilities ?? IndependentCompositionCapabilities.PlatformClock;
        internal IndependentCompositionCapabilities? Capabilities = default;
        internal IndependentCompositionGroupGuarantees Groups = default;
        public IndependentCompositionGroupGuarantees GroupGuarantees => Groups;
        public NativeCompositionLayerRegistry NativeLayers => NativeCompositionLayerRegistry.ForHost(host);
        internal readonly List<Layer> Layers = new(); internal Action<Layer>? Created; internal bool Legacy = default, MutableContent = default; internal int Creates;
        public IIndependentCompositionLayer CreateLayer(Rect bounds, Action<IDrawingContext> painter) => Legacy ? NativeLayers.Publish(() => Create(false, bounds, painter)) : NativeLayers.Publish(hidden => Create(hidden, bounds, painter));
        private IIndependentCompositionLayer Create(bool hidden, Rect bounds, Action<IDrawingContext> painter)
        {
            Creates++; Layer layer = MutableContent ? new MutableLayer(bounds, host.Surface.Info, PresentedInput) { Ready = () => PublicationReady, ConfirmsVisibility = ConfirmsVisibility, OnScreen = () => Shown } : new Layer(bounds); Layers.Add(layer); Created?.Invoke(layer);
            try
            {
                if (hidden) layer.SetValue(CompositionVisual.OpacityProperty, 0);
                var info = host.Surface.Info;
                var size = new RenderSurfaceInfo(new Size(bounds.Width, bounds.Height),
                    (int)Math.Ceiling(bounds.Width * info.ScaleX), (int)Math.Ceiling(bounds.Height * info.ScaleY), info.ScaleX, info.ScaleY, info.Generation);
                if (host.Surface is Surface { Recorder: { } recorder }) painter(recorder);
                else layer.Image = TestSnapshots.Create().Capture(size, painter);
                return layer;
            }
            catch { layer.Dispose(); throw; }
        }
    }
    internal class Layer(Rect bounds) : IIndependentCompositionGroupLayer
    {
        internal DrawingImage? Image; internal double Opacity = 1; internal IndependentDoubleAnimation? LastRequest; internal int Starts; internal bool FailStart = default; internal Action? OnStart = default;
        internal int GroupStarts; internal IndependentCompositionAnimationGroup? Group; internal Handle? GroupHandle;
        public Rect Bounds => bounds; public long Generation => 1; public bool IsDisposed { get; private set; } public Exception? LastCallbackError => null;
        public void Update(Rect bounds, Action<IDrawingContext> painter) => throw new NotSupportedException();
        internal double X, Y; internal Action<CompositionProperty<double>>? OnValue;
        public void SetValue(CompositionProperty<double> property, double value)
        { if (property == CompositionVisual.OpacityProperty) Opacity = value; else if (property == CompositionVisual.OffsetXProperty) X = value; else if (property == CompositionVisual.OffsetYProperty) Y = value; OnValue?.Invoke(property); }
        public IIndependentCompositionAnimation StartAnimation(IndependentDoubleAnimation animation)
        { LastRequest = animation; Starts++; if (FailStart) throw new InvalidOperationException("start"); OnStart?.Invoke(); return new Handle(); }
        public IIndependentCompositionAnimation StartAnimationGroup(IndependentCompositionAnimationGroup group)
        {
            GroupStarts++; if (FailStart) throw new InvalidOperationException("group start"); Group = group;
            OnStart?.Invoke(); GroupHandle = new(); if (group.StartsPaused) GroupHandle.Pause(); return GroupHandle;
        }
        public void Dispose() => IsDisposed = true;
    }
    internal sealed class MutableLayer(Rect bounds, RenderSurfaceInfo info, bool presentedInput = false) : Layer(bounds), IIndependentCompositionTransactionLayer, IIndependentCompositionVisibilityLayer, IIndependentCompositionRasterizationLayer, IIndependentCompositionPresentationLayer, IIndependentCompositionPresentedProjectionCapabilities
    {
        public bool SupportsPresentedProjections => presentedInput;
        public bool SupportsPresentedTransforms => presentedInput;
        internal IndependentCompositionPresentation Presentation = new(1, info.Generation, DrawingTransform.Translation(bounds.X, bounds.Y));
        internal int PresentationReads; internal Func<bool>? Ready, OnScreen;
        public bool ConfirmsVisibility { get; init; }
        public bool IsShown => OnScreen?.Invoke() != false;
        internal Action<Action>? Transaction;
        public void InOneCommit(Action action) { if (Transaction is { } run) run(action); else action(); }
        public void MarkSharedFrame() { }
        public long LastWrite => 0;
        public bool IsOnScreen(long write) => IsShown;
        internal bool FailPresentationRead = default;
        public bool TryGetPresentation(out IndependentCompositionPresentation presentation)
        { PresentationReads++; if (FailPresentationRead) throw new InvalidOperationException("presented geometry"); presentation = Presentation; return !IsDisposed && SupportsPresentedTransforms && Ready?.Invoke() != false; }
        internal int Updates;
        public Point RasterScale { get; private set; } = new(1, 1);
        public void UpdateContent(Action<IDrawingContext> painter) => RasterizeContent(RasterScale, painter);
        public void RasterizeContent(Point scale, Action<IDrawingContext> painter)
        {
            var capture = IndependentCompositionRasterization.CaptureInfo(Bounds, info, scale);
            Image = TestSnapshots.Create().Capture(capture, painter); RasterScale = scale; Updates++;
        }
    }
    internal sealed class Handle : IIndependentCompositionAnimation
    {
        public bool IsCompleted { get; private set; } public bool IsCanceled { get; private set; } public bool IsPaused { get; private set; }
        public event EventHandler? Completed;
        internal void Complete() { IsCompleted = true; Completed?.Invoke(this, EventArgs.Empty); }
        public void Pause() => IsPaused = true; public void Resume() => IsPaused = false; public void Dispose() => IsCanceled = true;
    }
}
