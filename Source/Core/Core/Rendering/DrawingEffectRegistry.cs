namespace MicroSugar.Mxui.Rendering;

/// <summary>Execution and conservative bounds contract for one effect type.</summary>
public abstract class DrawingEffectHandler
{
    public abstract Type EffectType { get; }
    /// <summary>Number of simultaneously active offscreen layers added by this effect.</summary>
    public abstract int LayerCount { get; }
    /// <summary>Whether the effect needs the subtree's source bounds for bounded raster capture.</summary>
    public abstract bool IsRaster { get; }
    /// <summary>Whether a descendant change must damage the entire effect subtree.</summary>
    public virtual bool AffectsDescendantDamage => true;
    /// <summary>Whether damage tracking must recompute subtree ink bounds after this effect.</summary>
    public virtual bool NeedsExpandedDamageBounds => true;
    public virtual bool SuppressesDrawing(IDrawingEffect effect) => false;
    public virtual bool ContainsPoint(IDrawingEffect effect, Point point) => true;
    /// <summary>Return false when bounds cannot be proven; the scene then uses a full repaint.</summary>
    public abstract bool TryExpandBounds(IDrawingEffect effect, Rect sourceBounds, out Rect bounds);
    /// <summary>Push one effect scope. Implementations must restore state if setup throws.</summary>
    public abstract IDrawingState Push(IDrawingEffect effect, IDrawingContext context,
        long budgetBytes, Rect? sourceBounds);

    /// <summary>
    /// Epoch-keyed variant. The scene always calls this overload; the default forwards to the
    /// unkeyed push, so handlers without keyed support are unaffected. Raster handlers override
    /// it and forward the key when the context implements
    /// <see cref="IElementKeyedRasterEffectLayerDrawingContext"/>.
    /// </summary>
    public virtual IDrawingState Push(IDrawingEffect effect, IDrawingContext context,
        long budgetBytes, Rect? sourceBounds, EffectLayerKey key)
        => Push(effect, context, budgetBytes, sourceBounds);
}

/// <summary>Typed handler base. No runtime discovery or dynamic construction is required.</summary>
public abstract class DrawingEffectHandler<TEffect> : DrawingEffectHandler where TEffect : IDrawingEffect
{
    public sealed override Type EffectType => typeof(TEffect);
    public sealed override bool SuppressesDrawing(IDrawingEffect effect) => SuppressesDrawing((TEffect)effect);
    public sealed override bool ContainsPoint(IDrawingEffect effect, Point point) => ContainsPoint((TEffect)effect, point);
    public sealed override bool TryExpandBounds(IDrawingEffect effect, Rect sourceBounds, out Rect bounds)
        => TryExpandBounds((TEffect)effect, sourceBounds, out bounds);
    public sealed override IDrawingState Push(IDrawingEffect effect, IDrawingContext context,
        long budgetBytes, Rect? sourceBounds)
        => Push((TEffect)effect, context, budgetBytes, sourceBounds);
    public sealed override IDrawingState Push(IDrawingEffect effect, IDrawingContext context,
        long budgetBytes, Rect? sourceBounds, EffectLayerKey key)
        => Push((TEffect)effect, context, budgetBytes, sourceBounds, key);

    protected virtual bool SuppressesDrawing(TEffect effect) => false;
    protected virtual bool ContainsPoint(TEffect effect, Point point) => true;
    protected abstract bool TryExpandBounds(TEffect effect, Rect sourceBounds, out Rect bounds);
    protected abstract IDrawingState Push(TEffect effect, IDrawingContext context,
        long budgetBytes, Rect? sourceBounds);
    /// <summary>Epoch-keyed push. The default ignores the key and forwards to the unkeyed push;
    /// raster handlers override it to reach keyed backends (see EffectLayerKey).</summary>
    protected virtual IDrawingState Push(TEffect effect, IDrawingContext context,
        long budgetBytes, Rect? sourceBounds, EffectLayerKey key)
        => Push(effect, context, budgetBytes, sourceBounds);
}

/// <summary>Scene-owned, UI-thread registry. Register handlers explicitly before using their effects.</summary>
public sealed class DrawingEffectRegistry
{
    private readonly Dictionary<Type, DrawingEffectHandler> _handlers = new();
    public event EventHandler? Changed;

    public void Register<TEffect>(DrawingEffectHandler<TEffect> handler) where TEffect : IDrawingEffect
    {
        if (handler is null) throw new ArgumentNullException(nameof(handler));
        if (handler.LayerCount < 0) throw new ArgumentOutOfRangeException(nameof(handler), "Layer count cannot be negative.");
        if (_handlers.ContainsKey(typeof(TEffect)))
            throw new InvalidOperationException($"An effect handler for '{typeof(TEffect).Name}' is already registered.");
        _handlers.Add(typeof(TEffect), handler);
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public bool TryGet(IDrawingEffect effect, out DrawingEffectHandler handler)
    {
        if (effect is null) throw new ArgumentNullException(nameof(effect));
        // Applications derive their own pixel effects; all of them run through the same handler.
        return _handlers.TryGetValue(effect.GetType(), out handler!) ||
            effect is DrawingPixelEffect && _handlers.TryGetValue(typeof(DrawingPixelEffect), out handler!) ||
            effect is DrawingEffect { HandlerFamily: { } family } && _handlers.TryGetValue(family, out handler!);
    }

    public DrawingEffectHandler Resolve(IDrawingEffect effect)
        => TryGet(effect, out var handler) ? handler
            : throw new NotSupportedException($"Drawing effect '{effect.GetType().Name}' has no registered handler.");
}
