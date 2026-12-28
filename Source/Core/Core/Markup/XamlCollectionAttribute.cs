namespace MicroSugar.Mxui.Markup;

/// <summary>Opts a public non-generic IList&lt;T&gt; implementation into static collection declarations.
/// Requires a public parameterless constructor and public void Add(T); elements use supported value contracts.</summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class XamlCollectionAttribute : Attribute
{
    public string CssFunction { get; }
    public XamlCollectionAttribute(string cssFunction) => CssFunction = cssFunction;
}
