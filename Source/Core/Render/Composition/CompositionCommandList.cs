using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Typography;

namespace MicroSugar.Mxui.Rendering.Composition;

/// <summary>Immutable UI-thread replay commands. Never captures a live drawing context or control.
/// Images/paths/brushes are immutable; text layouts are borrowed, backend-generation-bound resources.</summary>
public sealed class CompositionCommandList
{
    private readonly Action<Playback>[] _commands;
    private readonly TextLayout[] _layouts;
    public int CommandCount => _commands.Length;
    public long EstimatedBytes => CommandCount * 192L;
    public bool IsValid => _layouts.All(layout => !layout.IsDisposed);
    private CompositionCommandList(Action<Playback>[] commands, TextLayout[] layouts)
    { _commands = commands; _layouts = layouts; }
    /// <summary>Recording wraps only the common full-featured drawing protocol. A smaller backend
    /// should execute the original painter directly, so capability checks retain their semantics.</summary>
    public static bool CanRecord(IDrawingContext context)
        => context is IBrushDrawingContext && context is IImageSamplingDrawingContext &&
           context is IImageBrushDrawingContext && context is IStyledStrokeDrawingContext &&
           context is IPathClipDrawingContext && context is ITextDrawingContext &&
           context is ITextLayoutContext && context is ITextStrokeDrawingContext &&
           context is IOpacityLayerDrawingContext && context is IRasterEffectLayerDrawingContext &&
           (context is not ITextHitTestContext || context is ITextRangeGeometryContext) &&
           (context is not IElementKeyedRasterEffectLayerDrawingContext || context is IBoundedRasterEffectLayerDrawingContext) &&
           (context is not ITextMaskDrawingContext || context is IMultilineTextGeometryContext) &&
           (context is not IGpuSurfaceDrawingContext || context is ITextRangeGeometryContext && context is not IBoundedRasterEffectLayerDrawingContext && context is not IMultilineTextGeometryContext && context is not ITextMaskDrawingContext);
    /// <summary>Draws once while recording; future Replay calls skip the original painter.
    /// Over-budget content still draws normally but is not retained.</summary>
    public static CompositionCommandList? Record(IDrawingContext context, Action<IDrawingContext> painter, int maximumCommands = 4096)
    {
        if (context is null) throw new ArgumentNullException(nameof(context));
        if (painter is null) throw new ArgumentNullException(nameof(painter));
        if (maximumCommands < 1) throw new ArgumentOutOfRangeException(nameof(maximumCommands));
        if (!CanRecord(context)) { painter(context); return null; }
        bool color = context is IColorFilterLayerDrawingContext;
        bool mask = context is ITextMaskDrawingContext;
        Recorder recorder = context is IMultilineTextGeometryContext
            ? CreateMultilineRecorder(context, maximumCommands, color, mask)
            : context is ITextRangeGeometryContext
            ? context is IGpuSurfaceDrawingContext ? (color ? new ColorGpuRecorder(context, maximumCommands) : new GpuRecorder(context, maximumCommands)) :
              context is IUnboundedElementKeyedRasterEffectLayerDrawingContext ? (color ? new ColorUnboundedKeyedGeometryRecorder(context, maximumCommands) : new UnboundedKeyedGeometryRecorder(context, maximumCommands)) :
              context is IElementKeyedRasterEffectLayerDrawingContext ? (color ? new ColorKeyedGeometryRecorder(context, maximumCommands) : new KeyedGeometryRecorder(context, maximumCommands)) :
              context is IBoundedRasterEffectLayerDrawingContext ? (color ? new ColorBoundedGeometryRecorder(context, maximumCommands) : new BoundedGeometryRecorder(context, maximumCommands)) : (color ? new ColorGeometryRecorder(context, maximumCommands) : new GeometryRecorder(context, maximumCommands))
            : context is IUnboundedElementKeyedRasterEffectLayerDrawingContext ? (color ? new ColorUnboundedKeyedRecorder(context, maximumCommands) : new UnboundedKeyedRecorder(context, maximumCommands)) :
              context is IElementKeyedRasterEffectLayerDrawingContext ? (color ? new ColorKeyedRecorder(context, maximumCommands) : new KeyedRecorder(context, maximumCommands)) :
              context is IBoundedRasterEffectLayerDrawingContext ? (color ? new ColorBoundedRecorder(context, maximumCommands) : new BoundedRecorder(context, maximumCommands)) : (color ? new ColorRecorder(context, maximumCommands) : new Recorder(context, maximumCommands));
        try { painter(recorder); return recorder.Freeze(); }
        finally { recorder.Close(); }
    }

    private static Recorder CreateMultilineRecorder(IDrawingContext context, int maximum, bool color, bool mask)
    {
        if (context is IUnboundedElementKeyedRasterEffectLayerDrawingContext)
            return mask
                ? (color ? new ColorMaskUnboundedKeyedMultilineRecorder(context, maximum) : new MaskUnboundedKeyedMultilineRecorder(context, maximum))
                : (color ? new ColorUnboundedKeyedMultilineRecorder(context, maximum) : new UnboundedKeyedMultilineRecorder(context, maximum));
        if (context is IElementKeyedRasterEffectLayerDrawingContext)
            return mask
                ? (color ? new ColorMaskKeyedMultilineRecorder(context, maximum) : new MaskKeyedMultilineRecorder(context, maximum))
                : (color ? new ColorKeyedMultilineRecorder(context, maximum) : new KeyedMultilineRecorder(context, maximum));
        if (context is IBoundedRasterEffectLayerDrawingContext)
            return mask
                ? (color ? new ColorMaskBoundedMultilineRecorder(context, maximum) : new MaskBoundedMultilineRecorder(context, maximum))
                : (color ? new ColorBoundedMultilineRecorder(context, maximum) : new BoundedMultilineRecorder(context, maximum));
        return mask
            ? (color ? new ColorMaskMultilineRecorder(context, maximum) : new MaskMultilineRecorder(context, maximum))
            : (color ? new ColorMultilineRecorder(context, maximum) : new MultilineRecorder(context, maximum));
    }

    public void Replay(IDrawingContext context) => ReplayWithPendingShaders(context);

    internal bool ReplayWithPendingShaders(IDrawingContext context)
    {
        if (context is null) throw new ArgumentNullException(nameof(context));
        if (!IsValid) throw new ObjectDisposedException(nameof(TextLayout), "A retained text resource has been released.");
        var replay = new Playback(context);
        try { foreach (var command in _commands) command(replay); }
        catch (Exception drawingError)
        {
            try { replay.Dispose(); }
            catch (Exception restoreError) { throw new AggregateException("Composition replay and restore both failed.", drawingError, restoreError); }
            throw;
        }
        replay.Dispose();
        return replay.HasPendingShaders;
    }
    private sealed class Playback(IDrawingContext context) : IDisposable
    {
        private readonly Stack<IDrawingContext> _contexts = new();
        public IDrawingContext Context { get; private set; } = context;
        public Stack<IDrawingState> States { get; } = new();
        public bool HasPendingShaders { get; private set; }
        public void PushShader(IDrawingState state)
        {
            States.Push(state);
            HasPendingShaders |= state is PendingShaderState;
        }
        public void PushMask(DrawingPaintMask mask)
        {
            States.Push(mask);
            _contexts.Push(Context);
            Context = mask.Context;
        }
        public void PopMask()
        {
            Context = _contexts.Pop();
            States.Pop().Dispose();
        }
        public void Dispose()
        {
            List<Exception>? errors = null;
            while (States.Count != 0)
            {
                if (_contexts.Count != 0 && States.Peek() is DrawingPaintMask) Context = _contexts.Pop();
                try { States.Pop().Dispose(); } catch (Exception error) { (errors ??= new()).Add(error); }
            }
            if (errors is not null) throw new AggregateException("Failed to restore composition drawing states.", errors);
        }
    }
    private class Recorder : IShaderEffectLayerDrawingContext, IBrushDrawingContext, IImageSamplingDrawingContext, IEdgeModeDrawingContext, ITextOptionsDrawingContext,
        IImageBrushDrawingContext, IStyledStrokeDrawingContext, IPathClipDrawingContext,
        ITextDrawingContext, ITextLayoutContext, ITextStrokeDrawingContext, IBoundedOpacityLayerDrawingContext, IRasterEffectLayerDrawingContext,
        IRoundedRectangleDrawingContext, IRoundedRectangleClipDrawingContext, IDrawingRasterScaleContext
    {
        private IDrawingContext? _context;
        private readonly Stack<IDrawingContext> _liveStack = new();
        private readonly int _maximum;
        private readonly List<Action<Playback>> _commands = new();
        private readonly HashSet<TextLayout> _layouts = new();
        private readonly Stack<Scope> _states = new();
        private bool _overBudget;
        protected void DisableRetention() { _overBudget = true; _commands.Clear(); _layouts.Clear(); }
        public Recorder(IDrawingContext context, int maximum) { _context = context; _maximum = maximum; }
        protected IDrawingContext Live => _context ?? throw new ObjectDisposedException(nameof(Recorder));
        private void Add(Action<Playback> command)
        {
            _ = Live;
            if (_overBudget) return;
            if (_commands.Count >= _maximum) { _overBudget = true; _commands.Clear(); _layouts.Clear(); return; }
            _commands.Add(command);
        }
        protected IDrawingState ScopeFor(IDrawingState state, Action<Playback> start)
        {
            Add(start);
            var scope = new Scope(this, state, null);
            _states.Push(scope);
            return state is PendingShaderState ? new PendingShaderState(scope) : scope;
        }
        protected DrawingPaintMask PushTextMaskCore(TextLayout layout, Point origin, Rect bounds)
        {
            var outer = Live;
            var mask = ((ITextMaskDrawingContext)outer).PushTextMask(layout, origin, bounds);
            if (!_overBudget) _layouts.Add(layout);
            Add(r => r.PushMask(((ITextMaskDrawingContext)r.Context).PushTextMask(layout, origin, bounds)));
            _liveStack.Push(outer);
            _context = mask.Context;
            var scope = new Scope(this, mask, r => r.PopMask(), restoresLiveContext: true);
            _states.Push(scope);
            return new DrawingPaintMask(this, scope);
        }
        private sealed class Scope(Recorder owner, IDrawingState state, Action<Playback>? replayClose, bool restoresLiveContext = false) : IDrawingState
        {
            private bool _closed;
            public void Dispose()
            {
                if (_closed) return;
                _ = owner.Live;
                if (owner._states.Count == 0 || !ReferenceEquals(owner._states.Peek(), this)) throw new InvalidOperationException("Drawing states must close in LIFO order.");
                _closed = true; owner._states.Pop();
                if (restoresLiveContext) owner._context = owner._liveStack.Pop();
                try { state.Dispose(); } finally { owner.Add(replayClose ?? (static r => r.States.Pop().Dispose())); }
            }
        }
        public CompositionCommandList? Freeze()
        {
            if (_states.Count != 0) throw new InvalidOperationException("Close recording drawing states before publishing content.");
            return _overBudget ? null : new(_commands.ToArray(), _layouts.ToArray());
        }
        public void Close()
        { try { while (_states.Count != 0) _states.Peek().Dispose(); } finally { _liveStack.Clear(); _context = null; } }
        public Point RasterScale => Live is IDrawingRasterScaleContext scale ? scale.RasterScale : new Point(1, 1);
        public IDrawingState Save() => ScopeFor(Live.Save(), r => r.States.Push(r.Context.Save()));
        public IDrawingState PushOpacity(double opacity) => ScopeFor(((IOpacityLayerDrawingContext)Live).PushOpacity(opacity),
            r => r.States.Push(((IOpacityLayerDrawingContext)r.Context).PushOpacity(opacity)));
        public IDrawingState PushOpacity(double opacity, Rect sourceBounds)
            => Live is IBoundedOpacityLayerDrawingContext bounded
                ? ScopeFor(bounded.PushOpacity(opacity, sourceBounds),
                    r => r.States.Push(r.Context is IBoundedOpacityLayerDrawingContext replayBounded
                        ? replayBounded.PushOpacity(opacity, sourceBounds)
                        : ((IOpacityLayerDrawingContext)r.Context).PushOpacity(opacity)))
                : PushOpacity(opacity);
        public IDrawingState PushColorMatrix(DrawingColorMatrix matrix, DrawingColorInterpolation space, Rect? bounds, long budget)
            => ScopeFor(((IColorFilterLayerDrawingContext)Live).PushColorMatrix(matrix, space, bounds, budget),
                r => r.States.Push(((IColorFilterLayerDrawingContext)r.Context).PushColorMatrix(matrix, space, bounds, budget)));
        public IDrawingState PushComponentTransfer(DrawingComponentTransfer transfer, DrawingColorInterpolation space, Rect? bounds, long budget)
            => ScopeFor(((IColorFilterLayerDrawingContext)Live).PushComponentTransfer(transfer, space, bounds, budget),
                r => r.States.Push(((IColorFilterLayerDrawingContext)r.Context).PushComponentTransfer(transfer, space, bounds, budget)));
        public bool SupportsShaderEffects => Live is IShaderEffectLayerDrawingContext { SupportsShaderEffects: true };
        public IDrawingState PushShaderEffect(DrawingShaderEffect effect, Rect element, Rect? bounds, long budget)
            => ScopeFor(((IShaderEffectLayerDrawingContext)Live).PushShaderEffect(effect, element, bounds, budget),
                r => r.PushShader(r.Context is IShaderEffectLayerDrawingContext { SupportsShaderEffects: true } layer
                    ? layer.PushShaderEffect(effect, element, bounds, budget) : r.Context.Save()));
        public IDrawingState PushPixelEffect(DrawingPixelEffect effect, Rect? bounds, long budget)
            => ScopeFor(Pixels(Live).PushPixelEffect(effect, bounds, budget),
                r => r.States.Push(Pixels(r.Context).PushPixelEffect(effect, bounds, budget)));
        private static IPixelEffectLayerDrawingContext Pixels(IDrawingContext context) => context as IPixelEffectLayerDrawingContext
            ?? throw new NotSupportedException("This drawing backend does not support pixel effects.");
        public IDrawingState PushBlur(double sigma, long budget) => ScopeFor(((IRasterEffectLayerDrawingContext)Live).PushBlur(sigma, budget),
            r => r.States.Push(((IRasterEffectLayerDrawingContext)r.Context).PushBlur(sigma, budget)));
        public IDrawingState PushDropShadow(double sigma, double x, double y, Color color, long budget) =>
            ScopeFor(((IRasterEffectLayerDrawingContext)Live).PushDropShadow(sigma, x, y, color, budget),
                r => r.States.Push(((IRasterEffectLayerDrawingContext)r.Context).PushDropShadow(sigma, x, y, color, budget)));
        public void ConcatTransform(DrawingTransform transform) { Live.ConcatTransform(transform); Add(r => r.Context.ConcatTransform(transform)); }
        public void ClipRectangle(Rect bounds) { Live.ClipRectangle(bounds); Add(r => r.Context.ClipRectangle(bounds)); }
        public void SetEdgeMode(EdgeMode mode)
        { if (Live is IEdgeModeDrawingContext edges) { edges.SetEdgeMode(mode); Add(r => ((IEdgeModeDrawingContext)r.Context).SetEdgeMode(mode)); } }
        public void SetTextOptions(DrawingTextOptions options)
        { if (Live is ITextOptionsDrawingContext texts) { texts.SetTextOptions(options); Add(r => ((ITextOptionsDrawingContext)r.Context).SetTextOptions(options)); } }
        public void FillPath(IDrawingPath path, Color color, DrawingFillRule rule = DrawingFillRule.NonZero)
        { var frozen = DrawingPath.FromPath(path); Live.FillPath(frozen, color, rule); Add(r => r.Context.FillPath(frozen, color, rule)); }
        public void StrokePath(IDrawingPath path, Color color, double width = 1)
        { var frozen = DrawingPath.FromPath(path); Live.StrokePath(frozen, color, width); Add(r => r.Context.StrokePath(frozen, color, width)); }
        public void FillRectangle(Rect bounds, Color color) { Live.FillRectangle(bounds, color); Add(r => r.Context.FillRectangle(bounds, color)); }
        public void FillEllipse(Rect bounds, Color color) { Live.FillEllipse(bounds, color); Add(r => r.Context.FillEllipse(bounds, color)); }
        public void DrawLine(Point start, Point end, Color color, double width = 1)
        { Live.DrawLine(start, end, color, width); Add(r => r.Context.DrawLine(start, end, color, width)); }
        public void FillRectangle(Rect bounds, Brush brush)
        { ((IBrushDrawingContext)Live).FillRectangle(bounds, brush); Add(r => ((IBrushDrawingContext)r.Context).FillRectangle(bounds, brush)); }
        public void FillPath(DrawingPath path, Rect bounds, Brush brush, DrawingFillRule rule = DrawingFillRule.NonZero)
        { ((IBrushDrawingContext)Live).FillPath(path, bounds, brush, rule); Add(r => ((IBrushDrawingContext)r.Context).FillPath(path, bounds, brush, rule)); }
        public void FillRectangle(Rect bounds, DrawingImageBrush brush)
        { ((IImageBrushDrawingContext)Live).FillRectangle(bounds, brush); Add(r => ((IImageBrushDrawingContext)r.Context).FillRectangle(bounds, brush)); }
        public void FillPath(DrawingPath path, Rect bounds, DrawingImageBrush brush, DrawingFillRule rule = DrawingFillRule.NonZero)
        { ((IImageBrushDrawingContext)Live).FillPath(path, bounds, brush, rule); Add(r => ((IImageBrushDrawingContext)r.Context).FillPath(path, bounds, brush, rule)); }
        public bool TryFillRoundedRectangle(Rect bounds, CornerRadius corners, Brush brush)
        {
            if (Live is not IRoundedRectangleDrawingContext native || !native.TryFillRoundedRectangle(bounds, corners, brush)) return false;
            Add(r =>
            {
                if (r.Context is IRoundedRectangleDrawingContext replayNative && replayNative.TryFillRoundedRectangle(bounds, corners, brush)) return;
                ((IBrushDrawingContext)r.Context).FillPath(DrawingRoundedRectangle.GetPath(bounds, corners), bounds, brush);
            });
            return true;
        }
        public bool TryStrokeRoundedRectangle(Rect bounds, CornerRadius corners, Color color, double width)
        {
            if (Live is not IRoundedRectangleDrawingContext native || !native.TryStrokeRoundedRectangle(bounds, corners, color, width)) return false;
            Add(r =>
            {
                if (r.Context is IRoundedRectangleDrawingContext replayNative && replayNative.TryStrokeRoundedRectangle(bounds, corners, color, width)) return;
                r.Context.StrokePath(DrawingRoundedRectangle.GetPath(bounds, corners), color, width);
            });
            return true;
        }
        public bool TryClipRoundedRectangle(Rect bounds, CornerRadius corners)
        {
            if (Live is not IRoundedRectangleClipDrawingContext native || !native.TryClipRoundedRectangle(bounds, corners)) return false;
            Add(r => DrawingRoundedRectangle.ClipOrPath(r.Context, bounds, corners));
            return true;
        }
        public void DrawImage(DrawingImage image, Rect source, Rect destination)
        { ((IImageDrawingContext)Live).DrawImage(image, source, destination); Add(r => ((IImageDrawingContext)r.Context).DrawImage(image, source, destination)); }
        public void DrawImage(DrawingImage image, Rect source, Rect destination, ImageSampling sampling)
        { ((IImageSamplingDrawingContext)Live).DrawImage(image, source, destination, sampling); Add(r => ((IImageSamplingDrawingContext)r.Context).DrawImage(image, source, destination, sampling)); }
        public void StrokePath(DrawingPath path, Color color, DrawingStrokeStyle style)
        { ((IStyledStrokeDrawingContext)Live).StrokePath(path, color, style); Add(r => ((IStyledStrokeDrawingContext)r.Context).StrokePath(path, color, style)); }
        public void ClipPath(DrawingPath path, DrawingFillRule rule = DrawingFillRule.NonZero)
        { ((IPathClipDrawingContext)Live).ClipPath(path, rule); Add(r => ((IPathClipDrawingContext)r.Context).ClipPath(path, rule)); }
        public void DrawText(string text, Point origin, Color color, FontDescriptor? style = null)
        { ((ITextDrawingContext)Live).DrawText(text, origin, color, style); Add(r => ((ITextDrawingContext)r.Context).DrawText(text, origin, color, style)); }
        public TextLayout CreateTextLayout(TextLayoutRequest request) => ((ITextLayoutContext)Live).CreateTextLayout(request);
        public void DrawTextLayout(TextLayout layout, Point origin, Color color)
        { ((ITextLayoutContext)Live).DrawTextLayout(layout, origin, color); if (!_overBudget) _layouts.Add(layout); Add(r => ((ITextLayoutContext)r.Context).DrawTextLayout(layout, origin, color)); }
        public void StrokeTextLayout(TextLayout layout, Point origin, Color color, DrawingStrokeStyle style)
        { if (Live is not ITextStrokeDrawingContext text) throw new NotSupportedException("The composition backend has no text-stroke support."); text.StrokeTextLayout(layout, origin, color, style); if (!_overBudget) _layouts.Add(layout); Add(r => ((ITextStrokeDrawingContext)r.Context).StrokeTextLayout(layout, origin, color, style)); }
    }

    // —— Range geometry (non-multiline) ——
    private class GeometryRecorder(IDrawingContext context, int maximum) : Recorder(context, maximum), ITextRangeGeometryContext
    {
        public Rect GetCaretBounds(TextLayout layout, int position) => ((ITextHitTestContext)Live).GetCaretBounds(layout, position);
        public int HitTestTextPosition(TextLayout layout, Point point) => ((ITextHitTestContext)Live).HitTestTextPosition(layout, point);
        public IReadOnlyList<Rect> GetTextRangeBounds(TextLayout layout, int start, int length) => ((ITextRangeGeometryContext)Live).GetTextRangeBounds(layout, start, length);
    }

    // —— Multiline geometry ——
    private class MultilineRecorder(IDrawingContext context, int maximum) : GeometryRecorder(context, maximum), IMultilineTextGeometryContext
    {
        public Rect GetCaretBounds(TextLayout layout, TextCaretPosition position) => ((IMultilineTextGeometryContext)Live).GetCaretBounds(layout, position);
        public TextHitTestResult HitTestText(TextLayout layout, Point point) => ((IMultilineTextGeometryContext)Live).HitTestText(layout, point);
    }

    // —— Raster effect tiers (no text geometry) ——
    private class BoundedRecorder(IDrawingContext context, int maximum) : Recorder(context, maximum), IBoundedRasterEffectLayerDrawingContext
    {
        public IDrawingState PushBlur(double sigma, long budget, Rect bounds) => ScopeFor(((IBoundedRasterEffectLayerDrawingContext)Live).PushBlur(sigma, budget, bounds),
            r => r.States.Push(((IBoundedRasterEffectLayerDrawingContext)r.Context).PushBlur(sigma, budget, bounds)));
        public IDrawingState PushDropShadow(double sigma, double x, double y, Color color, long budget, Rect bounds) =>
            ScopeFor(((IBoundedRasterEffectLayerDrawingContext)Live).PushDropShadow(sigma, x, y, color, budget, bounds),
                r => r.States.Push(((IBoundedRasterEffectLayerDrawingContext)r.Context).PushDropShadow(sigma, x, y, color, budget, bounds)));
    }
    private class KeyedRecorder(IDrawingContext context, int maximum) : BoundedRecorder(context, maximum), IElementKeyedRasterEffectLayerDrawingContext
    {
        public IDrawingState PushBlur(double sigma, long budget, Rect bounds, EffectLayerKey key) => ScopeFor(((IElementKeyedRasterEffectLayerDrawingContext)Live).PushBlur(sigma, budget, bounds, key),
            r => r.States.Push(((IElementKeyedRasterEffectLayerDrawingContext)r.Context).PushBlur(sigma, budget, bounds, key)));
        public IDrawingState PushDropShadow(double sigma, double x, double y, Color color, long budget, Rect bounds, EffectLayerKey key) =>
            ScopeFor(((IElementKeyedRasterEffectLayerDrawingContext)Live).PushDropShadow(sigma, x, y, color, budget, bounds, key),
                r => r.States.Push(((IElementKeyedRasterEffectLayerDrawingContext)r.Context).PushDropShadow(sigma, x, y, color, budget, bounds, key)));
    }
    private class UnboundedKeyedRecorder(IDrawingContext context, int maximum) : KeyedRecorder(context, maximum), IUnboundedElementKeyedRasterEffectLayerDrawingContext
    {
        public IDrawingState PushBlur(double sigma, long budget, EffectLayerKey key) => ScopeFor(((IUnboundedElementKeyedRasterEffectLayerDrawingContext)Live).PushBlur(sigma, budget, key),
            r => r.States.Push(((IUnboundedElementKeyedRasterEffectLayerDrawingContext)r.Context).PushBlur(sigma, budget, key)));
        public IDrawingState PushDropShadow(double sigma, double x, double y, Color color, long budget, EffectLayerKey key) =>
            ScopeFor(((IUnboundedElementKeyedRasterEffectLayerDrawingContext)Live).PushDropShadow(sigma, x, y, color, budget, key),
                r => r.States.Push(((IUnboundedElementKeyedRasterEffectLayerDrawingContext)r.Context).PushDropShadow(sigma, x, y, color, budget, key)));
    }

    // —— Raster effect tiers + range geometry ——
    private class BoundedGeometryRecorder(IDrawingContext context, int maximum) : BoundedRecorder(context, maximum), ITextRangeGeometryContext
    {
        public Rect GetCaretBounds(TextLayout layout, int position) => ((ITextHitTestContext)Live).GetCaretBounds(layout, position);
        public int HitTestTextPosition(TextLayout layout, Point point) => ((ITextHitTestContext)Live).HitTestTextPosition(layout, point);
        public IReadOnlyList<Rect> GetTextRangeBounds(TextLayout layout, int start, int length) => ((ITextRangeGeometryContext)Live).GetTextRangeBounds(layout, start, length);
    }
    private class KeyedGeometryRecorder(IDrawingContext context, int maximum) : KeyedRecorder(context, maximum), ITextRangeGeometryContext
    {
        public Rect GetCaretBounds(TextLayout layout, int position) => ((ITextHitTestContext)Live).GetCaretBounds(layout, position);
        public int HitTestTextPosition(TextLayout layout, Point point) => ((ITextHitTestContext)Live).HitTestTextPosition(layout, point);
        public IReadOnlyList<Rect> GetTextRangeBounds(TextLayout layout, int start, int length) => ((ITextRangeGeometryContext)Live).GetTextRangeBounds(layout, start, length);
    }
    private class UnboundedKeyedGeometryRecorder(IDrawingContext context, int maximum) : UnboundedKeyedRecorder(context, maximum), ITextRangeGeometryContext
    {
        public Rect GetCaretBounds(TextLayout layout, int position) => ((ITextHitTestContext)Live).GetCaretBounds(layout, position);
        public int HitTestTextPosition(TextLayout layout, Point point) => ((ITextHitTestContext)Live).HitTestTextPosition(layout, point);
        public IReadOnlyList<Rect> GetTextRangeBounds(TextLayout layout, int start, int length) => ((ITextRangeGeometryContext)Live).GetTextRangeBounds(layout, start, length);
    }

    // —— Raster effect tiers + multiline geometry ——
    private class BoundedMultilineRecorder(IDrawingContext context, int maximum) : BoundedGeometryRecorder(context, maximum), IMultilineTextGeometryContext
    {
        public Rect GetCaretBounds(TextLayout layout, TextCaretPosition position) => ((IMultilineTextGeometryContext)Live).GetCaretBounds(layout, position);
        public TextHitTestResult HitTestText(TextLayout layout, Point point) => ((IMultilineTextGeometryContext)Live).HitTestText(layout, point);
    }
    private class KeyedMultilineRecorder(IDrawingContext context, int maximum) : KeyedGeometryRecorder(context, maximum), IMultilineTextGeometryContext
    {
        public Rect GetCaretBounds(TextLayout layout, TextCaretPosition position) => ((IMultilineTextGeometryContext)Live).GetCaretBounds(layout, position);
        public TextHitTestResult HitTestText(TextLayout layout, Point point) => ((IMultilineTextGeometryContext)Live).HitTestText(layout, point);
    }
    private class UnboundedKeyedMultilineRecorder(IDrawingContext context, int maximum) : UnboundedKeyedGeometryRecorder(context, maximum), IMultilineTextGeometryContext
    {
        public Rect GetCaretBounds(TextLayout layout, TextCaretPosition position) => ((IMultilineTextGeometryContext)Live).GetCaretBounds(layout, position);
        public TextHitTestResult HitTestText(TextLayout layout, Point point) => ((IMultilineTextGeometryContext)Live).HitTestText(layout, point);
    }

    // —— Text mask variants (multiline) ——
    private class MaskMultilineRecorder(IDrawingContext context, int maximum) : MultilineRecorder(context, maximum), ITextMaskDrawingContext
    { public DrawingPaintMask PushTextMask(TextLayout layout, Point origin, Rect bounds) => PushTextMaskCore(layout, origin, bounds); }
    private class MaskBoundedMultilineRecorder(IDrawingContext context, int maximum) : BoundedMultilineRecorder(context, maximum), ITextMaskDrawingContext
    { public DrawingPaintMask PushTextMask(TextLayout layout, Point origin, Rect bounds) => PushTextMaskCore(layout, origin, bounds); }
    private class MaskKeyedMultilineRecorder(IDrawingContext context, int maximum) : KeyedMultilineRecorder(context, maximum), ITextMaskDrawingContext
    { public DrawingPaintMask PushTextMask(TextLayout layout, Point origin, Rect bounds) => PushTextMaskCore(layout, origin, bounds); }
    private class MaskUnboundedKeyedMultilineRecorder(IDrawingContext context, int maximum) : UnboundedKeyedMultilineRecorder(context, maximum), ITextMaskDrawingContext
    { public DrawingPaintMask PushTextMask(TextLayout layout, Point origin, Rect bounds) => PushTextMaskCore(layout, origin, bounds); }

    private class GpuRecorder(IDrawingContext context, int maximum) : GeometryRecorder(context, maximum), IGpuSurfaceDrawingContext
    {
        // GPU producers are versioned independently from control content. They are drawn live;
        // don't publish a cache that would omit a subsequent producer frame.
        public bool DrawGpuSurface(IGpuSurfaceLease surface, Rect destination)
        { DisableRetention(); return ((IGpuSurfaceDrawingContext)Live).DrawGpuSurface(surface, destination); }
    }

    // Preserve capability checks on hosts without color filtering.
    private sealed class ColorGpuRecorder(IDrawingContext context, int maximum)
        : GpuRecorder(context, maximum), IColorFilterLayerDrawingContext, IPixelEffectLayerDrawingContext { }
    private sealed class ColorUnboundedKeyedGeometryRecorder(IDrawingContext context, int maximum)
        : UnboundedKeyedGeometryRecorder(context, maximum), IColorFilterLayerDrawingContext, IPixelEffectLayerDrawingContext { }
    private sealed class ColorKeyedGeometryRecorder(IDrawingContext context, int maximum)
        : KeyedGeometryRecorder(context, maximum), IColorFilterLayerDrawingContext, IPixelEffectLayerDrawingContext { }
    private sealed class ColorBoundedGeometryRecorder(IDrawingContext context, int maximum)
        : BoundedGeometryRecorder(context, maximum), IColorFilterLayerDrawingContext, IPixelEffectLayerDrawingContext { }
    private sealed class ColorGeometryRecorder(IDrawingContext context, int maximum)
        : GeometryRecorder(context, maximum), IColorFilterLayerDrawingContext, IPixelEffectLayerDrawingContext { }
    private sealed class ColorUnboundedKeyedRecorder(IDrawingContext context, int maximum)
        : UnboundedKeyedRecorder(context, maximum), IColorFilterLayerDrawingContext, IPixelEffectLayerDrawingContext { }
    private sealed class ColorKeyedRecorder(IDrawingContext context, int maximum)
        : KeyedRecorder(context, maximum), IColorFilterLayerDrawingContext, IPixelEffectLayerDrawingContext { }
    private sealed class ColorBoundedRecorder(IDrawingContext context, int maximum)
        : BoundedRecorder(context, maximum), IColorFilterLayerDrawingContext, IPixelEffectLayerDrawingContext { }
    private sealed class ColorRecorder(IDrawingContext context, int maximum)
        : Recorder(context, maximum), IColorFilterLayerDrawingContext, IPixelEffectLayerDrawingContext { }
    private sealed class ColorMultilineRecorder(IDrawingContext context, int maximum)
        : MultilineRecorder(context, maximum), IColorFilterLayerDrawingContext, IPixelEffectLayerDrawingContext { }
    private sealed class ColorBoundedMultilineRecorder(IDrawingContext context, int maximum)
        : BoundedMultilineRecorder(context, maximum), IColorFilterLayerDrawingContext, IPixelEffectLayerDrawingContext { }
    private sealed class ColorKeyedMultilineRecorder(IDrawingContext context, int maximum)
        : KeyedMultilineRecorder(context, maximum), IColorFilterLayerDrawingContext, IPixelEffectLayerDrawingContext { }
    private sealed class ColorUnboundedKeyedMultilineRecorder(IDrawingContext context, int maximum)
        : UnboundedKeyedMultilineRecorder(context, maximum), IColorFilterLayerDrawingContext, IPixelEffectLayerDrawingContext { }
    private sealed class ColorMaskMultilineRecorder(IDrawingContext context, int maximum)
        : MaskMultilineRecorder(context, maximum), IColorFilterLayerDrawingContext, IPixelEffectLayerDrawingContext { }
    private sealed class ColorMaskBoundedMultilineRecorder(IDrawingContext context, int maximum)
        : MaskBoundedMultilineRecorder(context, maximum), IColorFilterLayerDrawingContext, IPixelEffectLayerDrawingContext { }
    private sealed class ColorMaskKeyedMultilineRecorder(IDrawingContext context, int maximum)
        : MaskKeyedMultilineRecorder(context, maximum), IColorFilterLayerDrawingContext, IPixelEffectLayerDrawingContext { }
    private sealed class ColorMaskUnboundedKeyedMultilineRecorder(IDrawingContext context, int maximum)
        : MaskUnboundedKeyedMultilineRecorder(context, maximum), IColorFilterLayerDrawingContext, IPixelEffectLayerDrawingContext { }
}
