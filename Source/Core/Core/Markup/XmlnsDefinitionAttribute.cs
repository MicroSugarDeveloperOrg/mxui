namespace MicroSugar.Mxui.Markup;

/// <summary>Maps a XAML XML namespace to one CLR namespace in a compiled control/template library.</summary>
[AttributeUsage(AttributeTargets.Assembly, AllowMultiple = true)]
public sealed class XmlnsDefinitionAttribute : Attribute
{
    public string XmlNamespace { get; }
    public string ClrNamespace { get; }

    public XmlnsDefinitionAttribute(string xmlNamespace, string clrNamespace)
    {
        if (string.IsNullOrWhiteSpace(xmlNamespace)) throw new ArgumentException("An XML namespace is required.", nameof(xmlNamespace));
        if (string.IsNullOrWhiteSpace(clrNamespace)) throw new ArgumentException("A CLR namespace is required.", nameof(clrNamespace));
        XmlNamespace = xmlNamespace;
        ClrNamespace = clrNamespace;
    }
}
