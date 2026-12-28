using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering.Composition;
using MicroSugar.Mxui.macOS.Rendering;

// TEST ONLY: the real AppleIndependentComposition source is compiled against these
// deterministic API doubles on Windows. No framework project imports this file.
// This exercises production transactions/factory/lifetime, NOT Apple's expression,
// timing engine, ObjC registrar, CG image retention or device raster implementation.
namespace MicroSugar.Mxui.CompositionTestSupport
{
    internal static class AppleNativeDoubleRuntime
    {
        internal static double Now = 100;
        internal static int Depth, Commits, ClockReads;
        internal static readonly HashSet<Foundation.NSObject> Objects = new();
        internal static readonly Dictionary<string, Exception> Faults = new();
        internal static readonly List<string> Operations = new();
        internal static readonly List<double[]> Frames = new();
        internal static Func<double[]>? Capture;
        internal static void Step(string operation)
        {
            Operations.Add(operation);
            if (Faults.Remove(operation, out var error)) throw error;
        }
        internal static void Reset()
        {
            if (Objects.Count != 0) throw new InvalidOperationException("Test fixture leaked Apple wrapper objects.");
            Now = 100; Depth = Commits = ClockReads = 0; Faults.Clear(); Operations.Clear(); Frames.Clear(); Capture = null;
            Foundation.NSThread.IsMain = true;
        }
    }
    internal sealed class AppleCompositionFixture : IRenderSurfaceHost, IRenderSurface
    {
        internal readonly CoreAnimation.CALayer Root = new();
        internal readonly Queue<Action> Callbacks = new();
        internal readonly AppleIndependentComposition Feature;
        internal int Paints;
        internal CoreAnimation.CALayer Pixels => Root.Sublayers.Single().Sublayers.Single();
        public IRenderSurface Surface => this; public IPlatformView PlatformView => null!;
        public bool IsAvailable => IsVisible;
        public bool IsVisible { get; private set; } = true;
        public RenderSurfaceInfo Info { get; private set; }
        public event EventHandler? StateChanged; public event EventHandler? Frame { add { } remove { } }
        internal AppleCompositionFixture(double scale = 1, double scaleY = 1)
        {
            Info = new(new Size(100, 80), (int)(100 * scale), (int)(80 * scaleY), scale, scaleY, 1);
            Feature = new(this, Root, (info, publish) => new Session(publish), Callbacks.Enqueue);
            AppleNativeDoubleRuntime.Capture = () => Root.Sublayers.SelectMany(clip => clip.Sublayers)
                .SelectMany(pixels => new[] { pixels.Sample("transform.translation.x"), pixels.Sample("transform.translation.y"), pixels.Sample("opacity") }).ToArray();
        }
        internal IIndependentCompositionLayer Create()
            => Feature.CreateLayer(new Rect(2.25, 3.5, 16, 12), _ => Paints++);
        internal double[] Values() => new[] { Pixels.Sample("transform.translation.x"), Pixels.Sample("transform.translation.y"), Pixels.Sample("opacity") };
        internal void Notify(bool finished = true) { var group = Pixels.Animations["mxui.independent.group"]; group.Delegate?.AnimationStopped(group, finished); }
        internal void Drain() { while (Callbacks.TryDequeue(out var callback)) callback(); }
        internal void ChangeDpi(double scale)
        { Info = new(new Size(100, 80), (int)(100 * scale), (int)(80 * scale), scale, Info.Generation + 1); StateChanged?.Invoke(this, EventArgs.Empty); }
        internal void Hide() { IsVisible = false; StateChanged?.Invoke(this, EventArgs.Empty); }
        public T? GetFeature<T>() where T : class, IRenderSurfaceFeature => Feature as T;
        public void RequestFrame() { } public void CancelFrame() { } public void SetFrame(Rect rect) { }
        public void Dispose()
        {
            DrawingSessionCleanup.Run(Feature.Dispose, Root.Dispose, () => { IsVisible = false; StateChanged = null; AppleNativeDoubleRuntime.Capture = null; });
        }
        private sealed class Session(Action<CoreGraphics.CGImage> publish) : IDrawingSession
        {
            public IDrawingContext Context { get; } = new Context();
            public void Dispose() { using var image = new CoreGraphics.CGImage(); publish(image); }
        }
        private sealed class Context : IDrawingContext
        {
            public IDrawingState Save() => new State();
            public void ConcatTransform(DrawingTransform transform) { } public void ClipRectangle(Rect bounds) { }
            public void FillPath(IDrawingPath path, Color color, DrawingFillRule fillRule = DrawingFillRule.NonZero) { }
            public void StrokePath(IDrawingPath path, Color color, double width = 1) { }
            public void FillRectangle(Rect bounds, Color color) { } public void FillEllipse(Rect bounds, Color color) { }
            public void DrawLine(Point start, Point end, Color color, double width = 1) { }
            private sealed class State : IDrawingState { public void Dispose() { } }
        }
    }
}
namespace IOSurface
{
    internal sealed class IOSurface() : Foundation.NSObject("surface") { }
}

namespace Foundation
{
    internal class NSObject : IDisposable
    {
        private readonly string _kind;
        internal bool Disposed { get; private set; }
        protected NSObject(string kind) { _kind = kind; MicroSugar.Mxui.CompositionTestSupport.AppleNativeDoubleRuntime.Objects.Add(this); }
        public virtual void Dispose()
        {
            if (Disposed) return; Disposed = true;
            MicroSugar.Mxui.CompositionTestSupport.AppleNativeDoubleRuntime.Objects.Remove(this);
            MicroSugar.Mxui.CompositionTestSupport.AppleNativeDoubleRuntime.Step("Dispose:" + _kind);
        }
    }
    internal sealed class NSString(string value) : NSObject("string") { internal string Value => value; }
    internal sealed class NSNumber(double value) : NSObject("number")
    { internal double Value => value; internal double DoubleValue => value; internal static NSNumber FromDouble(double value) => new(value); }
    internal static class NSThread { internal static bool IsMain = true; }
}
namespace CoreGraphics
{
    internal readonly record struct CGPoint(double X, double Y);
    internal readonly record struct CGRect(double X, double Y, double Width, double Height);
    internal sealed class CGImage() : Foundation.NSObject("image") { private static long _next; internal nint Handle { get; } = (nint)System.Threading.Interlocked.Increment(ref _next); internal CGImage Clone() => new(); }
    internal sealed class CGPath(CGRect rect) : Foundation.NSObject("path")
    { internal CGRect Rect => rect; internal static CGPath FromRect(CGRect rect) => new(rect); }
}
namespace CoreAnimation
{
    using Foundation;
    using CoreGraphics;
    using Runtime = MicroSugar.Mxui.CompositionTestSupport.AppleNativeDoubleRuntime;
    internal struct CATransform3D { internal System.Runtime.InteropServices.NFloat M34; internal static CATransform3D Identity => default; }
    internal static class CATransaction
    {
        internal static bool DisableActions { get; set; }
        internal static void Begin() { Runtime.Step("Begin"); Runtime.Depth++; }
        internal static void Commit()
        {
            if (--Runtime.Depth != 0) return;
            Runtime.Step("Commit"); Runtime.Commits++;
            Runtime.Frames.Add(Runtime.Capture?.Invoke() ?? Array.Empty<double>());
        }
    }
    internal static class CAFillMode
    { internal const string Both = "both", Backwards = "backwards"; }
    internal class CAAnimation() : NSObject("animation")
    {
        internal double BeginTime, Duration, TimeOffset;
        internal float Speed = 1, RepeatCount;
        internal bool AutoReverses, RemovedOnCompletion;
        internal string FillMode = "removed";
        internal CAMediaTimingFunction? TimingFunction;
        internal CAAnimationDelegate? Delegate;
        internal static double CurrentMediaTime() { Runtime.ClockReads++; return Runtime.Now; }
        protected void CopyTiming(CAAnimation target)
        {
            target.BeginTime = BeginTime; target.Duration = Duration; target.TimeOffset = TimeOffset;
            target.Speed = Speed; target.RepeatCount = RepeatCount; target.AutoReverses = AutoReverses;
            target.RemovedOnCompletion = RemovedOnCompletion; target.FillMode = FillMode; target.TimingFunction = TimingFunction; target.Delegate = Delegate;
        }
        internal virtual CAAnimation Copy() => throw new NotSupportedException();
    }
    internal class CAAnimationDelegate() : NSObject("delegate")
    { public virtual void AnimationStopped(CAAnimation animation, bool finished) { } }
    internal sealed class CAMediaTimingFunction(float x1, float y1, float x2, float y2) : NSObject("easing")
    {
        internal static CAMediaTimingFunction FromControlPoints(float x1, float y1, float x2, float y2) => new(x1, y1, x2, y2);
        internal double Evaluate(double t)
        {
            // Deterministic cubic Bezier test sampler; not the Apple implementation.
            double Cubic(double u, double a, double b) => 3 * (1 - u) * (1 - u) * u * a + 3 * (1 - u) * u * u * b + u * u * u;
            double low = 0, high = 1;
            for (var i = 0; i < 50; i++) { var mid = (low + high) / 2; if (Cubic(mid, x1, x2) < t) low = mid; else high = mid; }
            return Cubic((low + high) / 2, y1, y2);
        }
    }
    internal abstract class CAPropertyAnimation : CAAnimation
    {
        internal string KeyPath = "";
        protected abstract double ValueAt(double t);
        internal double? Sample(double parentTime)
        {
            var from = ValueAt(0); var to = ValueAt(1);
            var active = (parentTime - BeginTime) * Speed + TimeOffset;
            if (active < 0) return FillMode is CAFillMode.Both or CAFillMode.Backwards ? from : null;
            var total = Duration * (RepeatCount == 0 ? 1 : RepeatCount) * (AutoReverses ? 2 : 1);
            if (active >= total) return FillMode == CAFillMode.Both ? AutoReverses ? from : to : null;
            var phase = active % Duration / Duration;
            if (AutoReverses && (long)(active / Duration) % 2 != 0) phase = 1 - phase;
            var eased = TimingFunction?.Evaluate(phase) ?? phase; return ValueAt(eased);
        }
    }
    internal sealed class CAKeyFrameAnimation : CAPropertyAnimation
    {
        internal static CAKeyFrameAnimation FromKeyPath(string path)
        { Runtime.Step("Prepare:" + path); return new() { KeyPath = path }; }
        private double[] _values = [], _times = [];
        internal NSNumber[] Values { set => _values = value.Select(x => x.Value).ToArray(); }
        internal NSNumber[] KeyTimes { set => _times = value.Select(x => x.Value).ToArray(); }
        internal override CAAnimation Copy()
        {
            var copy = new CAKeyFrameAnimation { KeyPath = KeyPath, _values = _values, _times = _times };
            CopyTiming(copy);
            return copy;
        }
        protected override double ValueAt(double t)
        {
            var i = 1;
            while (i < _times.Length - 1 && t > _times[i]) i++;
            var progress = (t - _times[i-1]) / (_times[i] - _times[i-1]);
            return _values[i-1] + progress * (_values[i] - _values[i-1]);
        }
    }
    internal sealed class CABasicAnimation : CAPropertyAnimation
    {
        internal NSObject? From, To;
        private bool _ownsNumbers;
        internal static CABasicAnimation FromKeyPath(string path)
        { Runtime.Step("Prepare:" + path); return new() { KeyPath = path }; }
        internal override CAAnimation Copy()
        {
            var copy = new CABasicAnimation { KeyPath = KeyPath, From = NSNumber.FromDouble(((NSNumber)From!).Value),
                To = NSNumber.FromDouble(((NSNumber)To!).Value), _ownsNumbers = true };
            CopyTiming(copy); return copy;
        }
        protected override double ValueAt(double t) =>
            ((NSNumber)From!).Value * (1 - t) + ((NSNumber)To!).Value * t;
        public override void Dispose()
        { if (Disposed) return; DrawingSessionCleanup.Run(base.Dispose, () => { if (_ownsNumbers) { From?.Dispose(); To?.Dispose(); } }); }
    }
    internal sealed class CAAnimationGroup : CAAnimation
    {
        internal CAAnimation[] Animations = Array.Empty<CAAnimation>();
        private bool _ownsChildren;
        internal override CAAnimation Copy()
        {
            var copy = new CAAnimationGroup { Animations = Animations.Select(child => child.Copy()).ToArray(), _ownsChildren = true };
            CopyTiming(copy); return copy;
        }
        internal double? Sample(string path, double parentTime)
        {
            var active = (parentTime - BeginTime) * Speed + TimeOffset;
            if (active >= Duration) active = Duration;
            return Animations.Cast<CAPropertyAnimation>().SingleOrDefault(a => a.KeyPath == path)?.Sample(active);
        }
        public override void Dispose()
        { if (Disposed) return; DrawingSessionCleanup.Run(base.Dispose, () => { if (_ownsChildren) DrawingSessionCleanup.DisposeAll(Animations); }); }
    }
    internal class CALayer() : NSObject("layer")
    {
        private CALayer? _source;
        internal CALayer? PresentedOverride = null;
        internal bool PresentationMissing = false;
        internal string? Name; internal bool Hidden; internal System.Runtime.InteropServices.NFloat ZPosition;
        private bool _ownsPresentationChildren;
        internal CALayer? PresentationLayer
        {
            get
            {
                if (PresentationMissing) return null;
                var source = PresentedOverride ?? this;
                var copy = new CALayer { _source = source._source ?? source, Contents = source.Contents, Name = source.Name, Hidden = source.Hidden, ZPosition = source.ZPosition, _ownsPresentationChildren = true };
                foreach (var child in source.Sublayers) if (child.PresentationLayer is { } shown) copy.AddSublayer(shown);
                return copy;
            }
        }
        internal CGPoint ConvertPointToLayer(CGPoint point, CALayer target)
        {
            var matrix = MicroSugar.Mxui.Rendering.DrawingTransform.Identity;
            for (var node = _source ?? this; node is not null && !ReferenceEquals(node, target._source ?? target); node = node._parent)
                matrix = MicroSugar.Mxui.Rendering.DrawingTransform.Translation(node.Position.X + node.Sample("transform.translation.x"), node.Position.Y + node.Sample("transform.translation.y"))
                    .Concat(MicroSugar.Mxui.Rendering.DrawingTransform.Rotation(node.Sample("transform.rotation.z")))
                    .Concat(MicroSugar.Mxui.Rendering.DrawingTransform.Scaling(node.Sample("transform.scale.x"), node.Sample("transform.scale.y"))).Concat(matrix);
            var result = matrix.TransformPoint(new MicroSugar.Mxui.Point(point.X, point.Y)); return new(result.X, result.Y);
        }
        internal bool MasksToBounds;
        internal bool AllowsGroupOpacity;
        internal CALayer? Mask;
        internal CGPoint AnchorPoint, Position;
        internal CGRect Frame, Bounds;
        internal CATransform3D SublayerTransform = CATransform3D.Identity;
        internal System.Runtime.InteropServices.NFloat ContentsScale;
        internal CGImage? Contents;
        internal readonly List<CALayer> Sublayers = new();
        internal readonly Dictionary<string, CAAnimation> Animations = new();
        private readonly Dictionary<string, double> _values = new();
        private CALayer? _parent;
        private double _begin, _offset;
        private float _speed = 1;
        internal double BeginTime { get => _begin; set { Runtime.Step("Timing:BeginTime"); _begin = value; } }
        internal double TimeOffset { get => _offset; set { Runtime.Step("Timing:TimeOffset"); _offset = value; } }
        internal float Speed { get => _speed; set { Runtime.Step("Timing:Speed"); _speed = value; } }
        internal double ConvertTimeFromLayer(double mediaTime, CALayer? source)
            => ((_parent?.ConvertTimeFromLayer(mediaTime, source) ?? mediaTime) - _begin) * _speed + _offset;
        internal void AddSublayer(CALayer layer) { layer._parent = this; Sublayers.Add(layer); }
        internal void RemoveFromSuperLayer() { _parent?.Sublayers.Remove(this); _parent = null; }
        private NSObject? _layerContents;
        internal void SetValueForKey(NSObject value, NSString key) => _layerContents = value;
        internal NSObject? ValueForKey(NSString key) => _layerContents;
        internal void SetValueForKeyPath(NSObject value, NSString key)
        { Runtime.Step("Model:" + key.Value); _values[key.Value] = ((NSNumber)value).Value; }
        internal void AddAnimation(CAAnimation animation, string key)
        { Runtime.Step("AddGroup"); RemoveAnimation(key); Animations.Add(key, animation.Copy()); }
        internal void RemoveAnimation(string key)
        {
            Runtime.Step("RemoveGroup");
            if (Animations.Remove(key, out var animation)) { animation.Delegate?.AnimationStopped(animation, false); animation.Dispose(); }
        }
        internal void RemoveAllAnimations() => DrawingSessionCleanup.Run(Animations.Keys.ToArray().Select<string, Action>(key => () => RemoveAnimation(key)).ToArray());
        internal NSObject ValueForKeyPath(NSString key) => NSNumber.FromDouble(Sample(key.Value));
        internal double Sample(string path)
        {
            var time = ConvertTimeFromLayer(Runtime.Now, null);
            foreach (var animation in Animations.Values)
            {
                var value = animation is CAAnimationGroup group ? group.Sample(path, time) :
                    animation is CAPropertyAnimation basic && basic.KeyPath == path ? basic.Sample(time) : null;
                if (value.HasValue) return value.Value;
            }
            return _values.TryGetValue(path, out var model) ? model : path is "opacity" or "transform.scale.x" or "transform.scale.y" ? 1 : 0;
        }
        public override void Dispose()
        { if (Disposed) return; DrawingSessionCleanup.Run(() => { if (_ownsPresentationChildren) DrawingSessionCleanup.DisposeAll(Sublayers.ToArray()); }, RemoveAllAnimations, RemoveFromSuperLayer, base.Dispose); }
    }
    internal sealed class CAShapeLayer : CALayer { internal CGPath? Path; }
}
