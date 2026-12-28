namespace MicroSugar.Mxui.DrawControls;

/// <summary>
/// Declares the style states (pseudo-classes, without ':') a drawing control publishes from
/// <c>GetStyleStates()</c> (the standard <c>[PseudoClasses]</c> declaration). Declarations are per type; the
/// effective set of a control is the union along its base types. Used for documentation, IDE completion,
/// the compatibility gap tool and build-time selector checks (undeclared pseudo-classes produce a warning).
/// A contract test keeps declarations and <c>GetStyleStates()</c> literals in sync.
/// </summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false, AllowMultiple = false)]
public sealed class DrawingPseudoClassesAttribute(params string[] pseudoClasses) : Attribute
{
    public IReadOnlyList<string> PseudoClasses { get; } = pseudoClasses ?? Array.Empty<string>();
}
