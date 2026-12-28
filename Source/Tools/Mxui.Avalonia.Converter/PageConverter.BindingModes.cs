using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace MicroSugar.Mxui.AvaloniaConverter;

/// <summary>Mxui keeps its own design (defaults, binding modes, value conventions); a converted page keeps the behaviour it had
/// in Avalonia. Only differences that change behaviour or layout are bridged here; appearance follows the Mxui theme.</summary>
internal sealed partial class PageConverter
{
    private void PreserveSourceSemantics(string file, XElement root)
    {
        foreach (var element in root.DescendantsAndSelf().Where(element => element.Name.Namespace == Mxui).ToList())
        {
            PreserveBindingModes(element);
            // Seed sourceDefaults: Avalonia's default written where the page does not set the property.
            foreach (var (key, value) in seed.SourceDefaults)
            {
                var dot = key.IndexOf('.');
                if (key[..dot] != element.Name.LocalName) continue;
                var property = key[(dot + 1)..];
                if (element.Attribute(property) is not null || element.Element(Mxui + (element.Name.LocalName + "." + property)) is not null) continue;
                element.SetAttributeValue(property, value);
                report.Adjusted(file, element.Name.LocalName, $"{property}=\"{value}\" (Avalonia default; Mxui differs)");
            }
            AdjustValues(file, element);
        }
    }

    // Values whose meaning differs (page elements and style setters alike).
    private void AdjustValues(string file, XElement element)
    {
        // Avalonia masks whenever PasswordChar is set; Mxui masks when IsPassword is true.
        if (element.Name.LocalName == "DrawingTextBox" && element.Attribute("PasswordChar") is { } passwordChar &&
            passwordChar.Value is not ("" or "\0" or "&#0;") && element.Attribute("IsPassword") is null)
        {
            element.SetAttributeValue("IsPassword", "True");
            report.Adjusted(file, element.Name.LocalName, "IsPassword=\"True\" (PasswordChar set)");
        }
        // ProgressTextFormat arguments: Avalonia {0} value, {1} percent, {2} minimum, {3} maximum;
        // Mxui {0} percent, {1} value, {2} maximum, {3} minimum.
        if (element.Name.LocalName == "DrawingProgressBar" && element.Attribute("ProgressTextFormat") is { } format &&
            !MarkupExtension().IsMatch(format.Value))
        {
            var swapped = ProgressArgument().Replace(format.Value, match => "{" + match.Groups[1].Value switch { "0" => "1", "1" => "0", "2" => "3", _ => "2" });
            if (swapped != format.Value) { format.Value = swapped; report.Adjusted(file, element.Name.LocalName, "ProgressTextFormat arguments renumbered"); }
        }
    }

    // Mxui keeps its own default binding modes (interactive state such as IsOpen / IsDropDownOpen is TwoWay). A binding without
    // Mode gets Avalonia's default written out where the two differ, so the page keeps its data flow.
    private void PreserveBindingModes(XElement element)
    {
        foreach (var attribute in element.Attributes().Where(attribute => !attribute.IsNamespaceDeclaration && attribute.Name.Namespace == XNamespace.None))
        {
            var value = attribute.Value.Trim();
            if (!value.StartsWith("{Binding", StringComparison.Ordinal) || !value.EndsWith('}') ||
                value.Length > 8 && value[8] is not (' ' or '}') || value.Contains("Mode=", StringComparison.Ordinal)) continue;
            if (inventory.SourceBindingMode(element.Name.LocalName, attribute.Name.LocalName) is not { } mode) continue;
            attribute.Value = value == "{Binding}" ? "{Binding Mode=" + mode + "}" : value[..^1].TrimEnd() + ", Mode=" + mode + "}";
            report.Converted();
        }
    }

    // A format argument "{n" (not an escaped "{{"), n = 0..3.
    [GeneratedRegex(@"(?<!\{)\{([0-3])(?=[}:,])")]
    private static partial Regex ProgressArgument();
    // {ResolveByName name}
    [GeneratedRegex(@"^\s*\{\s*ResolveByName\s+([A-Za-z_]\w*)\s*\}\s*$")]
    private static partial Regex ResolveByName();
    // A bound or resource value, not a literal format ("{}{1:0}%" and "{1:0}%" are literals).
    [GeneratedRegex(@"^\s*\{\s*[A-Za-z]")]
    private static partial Regex MarkupExtension();
}
