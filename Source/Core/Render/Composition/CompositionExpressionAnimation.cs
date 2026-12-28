using MicroSugar.Mxui.Animations;

namespace MicroSugar.Mxui.Rendering.Composition;

/// <summary>Explicit typed input; no runtime property names or expression-language parser.</summary>
public readonly struct CompositionScalarReference
{
    public CompositionVisual Visual { get; }
    public CompositionProperty<double> Property { get; }
    public CompositionScalarReference(CompositionVisual visual, CompositionProperty<double> property)
    { Visual = visual ?? throw new ArgumentNullException(nameof(visual)); Property = property ?? throw new ArgumentNullException(nameof(property)); }
}

public readonly struct CompositionExpressionContext
{
    private readonly double[] _values;
    public TimeSpan Elapsed { get; }
    public double this[int index] => _values[index];
    internal CompositionExpressionContext(double[] values, TimeSpan elapsed) { _values = values; Elapsed = elapsed; }
}

/// <summary>Immutable AOT-safe shared-2D expression. Input snapshots are sampled before all expression writes.</summary>
public sealed class CompositionExpressionAnimation
{
    internal Func<CompositionExpressionContext, double> Evaluate { get; }
    internal CompositionScalarReference[] References { get; }
    public CompositionExpressionAnimation(Func<CompositionExpressionContext, double> evaluate, params CompositionScalarReference[] references)
    {
        Evaluate = evaluate ?? throw new ArgumentNullException(nameof(evaluate));
        if (references is null || references.Length > 256) throw new ArgumentException("Expression input budget exceeded.", nameof(references));
        References = (CompositionScalarReference[])references.Clone();
        if (References.Any(r => r.Visual is null || r.Property is null)) throw new ArgumentException("Expression references must be initialized.", nameof(references));
    }
}

public sealed class CompositionExpressionHandle : AnimationPlayback
{
    internal CompositionVisual Visual { get; }
    internal CompositionProperty<double> Property { get; }
    internal double BaseValue { get; }
    private CompositionExpressionAnimation? _animation;
    private readonly double[] _inputs;
    private bool _captured;
    internal bool ReferencesVisual(CompositionVisual visual) => _animation?.References.Any(r => ReferenceEquals(r.Visual, visual)) == true;
    internal CompositionExpressionHandle(CompositionVisual visual, CompositionProperty<double> property, CompositionExpressionAnimation animation, double baseValue)
        : base(TimeSpan.MaxValue, true, static action => action())
    { Visual = visual; Property = property; BaseValue = baseValue; _animation = animation; _inputs = new double[animation.References.Length]; }
    internal bool Capture()
    {
        if (_animation is null) return false;
        for (var i = 0; i < _inputs.Length; i++)
        {
            var input = _animation.References[i];
            if (input.Visual.IsDisposed) { Dispose(); return false; }
            _inputs[i] = input.Property.Read(input.Visual);
        }
        _captured = true; return true;
    }
    protected override void CheckPlaybackAccess()
    { Visual.CheckPublicAccess(); if (IsCanceled) throw new ObjectDisposedException(nameof(CompositionExpressionHandle)); }
    protected override void RequestFrame() => Visual.Compositor.Invalidate();
    protected override void Sample(TimeSpan position)
    {
        if (_animation is null) return;
        if (!_captured && !Capture()) return;
        _captured = false;
        var value = _animation.Evaluate(new(_inputs, position));
        if (IsCanceled || Visual.IsDisposed) return; // A user expression can cancel itself.
        CompositionVisual.Validate(Property, value);
        Property.Write(Visual, value);
    }
    internal void Advance(TimeSpan delta) => AdvancePlayback(delta);
    public override void Dispose()
    {
        if (IsCanceled) return;
        Visual.Compositor.CheckAccess(); CancelPlayback(); _animation = null;
        Visual.Compositor.CancelExpression(this, restore: true);
    }
    internal void CancelWithoutRestore()
    { if (IsCanceled) return; CancelPlayback(); _animation = null; }
}
