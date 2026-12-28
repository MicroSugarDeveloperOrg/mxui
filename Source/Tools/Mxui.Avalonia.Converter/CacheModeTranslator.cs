using System.Xml.Linq;

namespace MicroSugar.Mxui.AvaloniaConverter;

// Keep immutable cache settings, including typed property-element values, for the XAML compiler to validate.
internal static class CacheModeTranslator
{
    internal static XElement Copy(XElement element) => new(
        element.Name.NamespaceName == "https://github.com/avaloniaui"
            ? XNamespace.Get("http://www.microsugar.com/mxui") + element.Name.LocalName : element.Name,
        element.Attributes().Where(a => !a.IsNamespaceDeclaration).Select(a => new XAttribute(a)),
        element.Nodes().Select(node => node is XElement child ? (object)Copy(child) : node is XText text ? new XText(text.Value) : null));
}
