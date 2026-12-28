namespace MicroSugar.Mxui.Markup;

/// <summary>Selects the sole public constructor or static factory used for positional
/// XAML/CSS literals on an XamlValue type. Arguments are checked at build time;
/// the selected member is invoked only by generated application code.</summary>
[AttributeUsage(AttributeTargets.Constructor | AttributeTargets.Method, Inherited = false)]
public sealed class XamlConstructorAttribute : Attribute { }
