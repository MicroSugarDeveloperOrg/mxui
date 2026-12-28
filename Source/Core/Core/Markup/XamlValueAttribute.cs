namespace MicroSugar.Mxui.Markup;

/// <summary>Opts a public value type into static XAML/CSS literal construction.
/// The compiler reads metadata only; the named public static T Method(string), or the
/// sole member marked XamlConstructor, is called by generated code.
/// For enums the compiler emits named members instead of calling a factory.</summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct | AttributeTargets.Enum, Inherited = false)]
public sealed class XamlValueAttribute : Attribute
{
    public string CssFunction { get; }
    public string FactoryMethod { get; }
    public XamlValueAttribute(string cssFunction, string factoryMethod = "Parse")
    { CssFunction = cssFunction; FactoryMethod = factoryMethod; }
}
