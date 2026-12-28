namespace MicroSugar.Mxui.Rendering.Composition;

/// <summary>Immutable presentation baseline, restored when its animation ends without hold or
/// when its handle is canceled. This does not write a binding or sample native presentation.</summary>
public sealed class IndependentCompositionBaseline
{
    public CompositionProperty<double> Property { get; }
    public double Value { get; }
    public IndependentCompositionBaseline(CompositionProperty<double> property, double value)
    { IndependentDoubleAnimation.ValidateValue(property, value); Property = property; Value = value; }
}
