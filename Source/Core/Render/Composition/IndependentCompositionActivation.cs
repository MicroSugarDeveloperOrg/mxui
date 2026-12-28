namespace MicroSugar.Mxui.Rendering.Composition;

/// <summary>Complete initial values and one root clock become visible in one submission.
/// Needed for interleaved sibling roots: parent visibility alone cannot hide them together.</summary>
public interface IRenderSurfaceIndependentCompositionActivationFeature : IRenderSurfaceFeature
{
    IIndependentCompositionAnimation StartAnimationGroup(IIndependentCompositionLayer root, IndependentCompositionAnimationGroup animation,
        IReadOnlyList<IndependentCompositionInitialValue> values);
    IIndependentSpringAnimation StartSpring(IIndependentCompositionLayer root, IndependentSpringAnimation animation,
        IReadOnlyList<IndependentCompositionInitialValue> values);
}

public sealed class IndependentCompositionInitialValue
{
    public IIndependentCompositionLayer Layer { get; }
    public CompositionProperty<double> Property { get; }
    public double Value { get; }
    public IndependentCompositionInitialValue(IIndependentCompositionLayer layer, CompositionProperty<double> property, double value)
    { Layer = layer ?? throw new ArgumentNullException(nameof(layer)); Property = property ?? throw new ArgumentNullException(nameof(property)); IndependentDoubleAnimation.ValidateValue(property, value); Value = value; }
}
