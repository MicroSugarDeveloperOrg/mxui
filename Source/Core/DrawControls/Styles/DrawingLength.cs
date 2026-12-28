namespace MicroSugar.Mxui.DrawControls;

/// <summary>Immutable length coefficients: absolute units, a fraction of the relevant
/// reference dimension, and optional current/root font units. Shared by client and CSS declarations.</summary>
public readonly record struct DrawingLength(double Value, bool IsPercentage, double Offset)
{
    public double Em { get; init; }
    public double Rem { get; init; }
    public DrawingLengthExpression? Expression { get; init; }
    internal bool HasContext => Expression is not null || Em!=0 || Rem!=0;
    public static DrawingLength FromExpression(DrawingLengthExpression expression,bool percentage=false)=>new(percentage?1:0,percentage){Expression=expression??throw new ArgumentNullException(nameof(expression))};
    public DrawingLength(double value, bool isPercentage = false) : this(value, isPercentage, 0) { }
    public DrawingLength(double value, bool isPercentage, double offset, double em, double rem) : this(value, isPercentage, offset)
    { Em = em; Rem = rem; }
    public double Resolve(double reference) => Resolve(reference, 14, 14);
    public double Resolve(double reference, double fontSize, double rootFontSize) => Expression?.Resolve(reference,fontSize,rootFontSize)??((IsPercentage && Value != 0 ? Value * reference : Value) + Offset + Em * fontSize + Rem * rootFontSize);
    internal DrawingLength WithFonts(double fontSize, double rootFontSize) => Expression is null?new(Value, IsPercentage, Offset + Em * fontSize + Rem * rootFontSize):this;
    internal DrawingLength WithContext(DrawingElement target,bool fontProperty=false)
        =>WithContext(target,fontProperty?DrawingFontMetrics.Parent(target)?.FontSize??14:target.FontSize,DrawingFontMetrics.RootFontSize(target,fontProperty));
    internal DrawingLength WithContext(DrawingElement target,double font,double root)
    { if(Expression is null)return WithFonts(font,root);var bound=Expression.Bind(target,font,root);_ = bound.Resolve(0,font,root);return FromExpression(bound,bound.HasPercentage); }
    internal static bool IsFinite(DrawingLength length) => !double.IsNaN(length.Value) && !double.IsInfinity(length.Value) &&
        !double.IsNaN(length.Offset) && !double.IsInfinity(length.Offset) && !double.IsNaN(length.Em) && !double.IsInfinity(length.Em) && !double.IsNaN(length.Rem) && !double.IsInfinity(length.Rem);
}
