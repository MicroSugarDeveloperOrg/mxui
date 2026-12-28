using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace MicroSugar.Mxui.AvaloniaInventory;

/// <summary>XAML-facing surface of one framework, as observed at tool time. All lists are sorted for stable diffs.</summary>
public sealed class InventoryDocument
{
    public string Framework { get; set; } = "";
    public string Version { get; set; } = "";
    public List<string> XmlNamespaces { get; set; } = [];
    public List<TypeEntry> Types { get; set; } = [];
    public List<EnumEntry> Enums { get; set; } = [];
    public List<string> Warnings { get; set; } = [];
}

public sealed class TypeEntry
{
    public string Name { get; set; } = "";
    public string FullName { get; set; } = "";
    public string? BaseType { get; set; }
    /// <summary>Element (property-system object), MarkupExtension, or Value (other XAML-creatable object).</summary>
    public string Kind { get; set; } = "";
    public bool IsAbstract { get; set; }
    public bool XamlVisible { get; set; }
    public string? ContentProperty { get; set; }
    /// <summary>Pseudo classes declared on this type only (without leading ':'); bases are resolved by the diff.</summary>
    public List<string> PseudoClasses { get; set; } = [];
    /// <summary>True when the declared pseudo-class list was read from code and may be incomplete.</summary>
    public bool PseudoClassesApproximate { get; set; }
    /// <summary>True when this type's state list does not include its base type's states.</summary>
    public bool PseudoClassesReplaceBase { get; set; }
    public List<TemplatePartEntry> TemplateParts { get; set; } = [];
    /// <summary>Properties that become available on this type (not on its base type).</summary>
    public List<PropertyEntry> Properties { get; set; } = [];
    /// <summary>Attached properties owned by this type.</summary>
    public List<PropertyEntry> AttachedProperties { get; set; } = [];
    /// <summary>Inherited properties whose default value is overridden for this type.</summary>
    public List<PropertyEntry> DefaultOverrides { get; set; } = [];
    public List<EventEntry> Events { get; set; } = [];
    /// <summary>Public static fields and get-only properties of value providers (Colors, Brushes...), compared by name.</summary>
    public List<string> StaticMembers { get; set; } = [];
}

public sealed class PropertyEntry
{
    public string Name { get; set; } = "";
    public string Owner { get; set; } = "";
    public string ValueType { get; set; } = "";
    /// <summary>Styled, Direct, Attached, Bindable, BindableAttached or Clr.</summary>
    public string Kind { get; set; } = "";
    public bool IsReadOnly { get; set; }
    public bool Inherits { get; set; }
    public string? DefaultBindingMode { get; set; }
    public string? DefaultValue { get; set; }
}

public sealed class TemplatePartEntry
{
    public string Name { get; set; } = "";
    public string Type { get; set; } = "";
    public bool IsRequired { get; set; }
    /// <summary>Mxui only: Avalonia name the compiler maps to this part ([DrawingTemplatePart(AvaloniaName = ...)]).</summary>
    public string? AvaloniaName { get; set; }
}

public sealed class EventEntry
{
    public string Name { get; set; } = "";
    /// <summary>Routed or Clr.</summary>
    public string Kind { get; set; } = "";
    public string? Strategy { get; set; }
    public string ArgsType { get; set; } = "";
}

public sealed class EnumEntry
{
    public string Name { get; set; } = "";
    public string FullName { get; set; } = "";
    public bool IsFlags { get; set; }
    public List<string> Members { get; set; } = [];
}

/// <summary>Hand-maintained mapping decisions that cannot be inferred from names.</summary>
public sealed class MappingSeed
{
    public string AvaloniaVersion { get; set; } = "";
    /// <summary>Avalonia simple type name â Mxui full type name (without global::).</summary>
    public Dictionary<string, string> Types { get; set; } = [];
    /// <summary>"Type.Property" or "*.Property" â Mxui property name.</summary>
    public Dictionary<string, string> Properties { get; set; } = [];
    /// <summary>Avalonia simple value-type name â Mxui simple value-type name, for type comparison only.</summary>
    public Dictionary<string, string> ValueTypes { get; set; } = [];
    /// <summary>Avalonia types decided as out of scope, with reason.</summary>
    public Dictionary<string, string> OutOfScope { get; set; } = [];
    /// <summary>Avalonia types the Mxui XAML compiler handles as syntax rather than as a runtime type, with notes.</summary>
    public Dictionary<string, string> CompilerHandled { get; set; } = [];
    /// <summary>"Type.PART_Name" â structural conversion rule for an Avalonia template part that Mxui expresses
    /// differently (e.g. two Avalonia parts merged into one Mxui presenter). Read by the gap report and the converter.</summary>
    public Dictionary<string, TemplatePartRule> TemplateParts { get; set; } = [];
    /// <summary>Avalonia type â Mxui type that carries its visual states when the mapped Mxui type is data only (e.g.
    /// TabItem â DrawingTabHeader). The gap report compares pseudo-classes against both; a library map targets the
    /// style type for themes.</summary>
    public Dictionary<string, string> StyleTypes { get; set; } = [];
    /// <summary>"AvaloniaType:pseudo" â how the converter expresses it in Mxui (an existing Mxui state, or an element rewrite).
    /// The gap report lists these as converted instead of missing.</summary>
    public Dictionary<string, string> PseudoClassRenames { get; set; } = [];
    /// <summary>Avalonia enum â (Avalonia member â Mxui member) for enums mapped through ValueTypes whose members differ in name.
    /// A renamed member counts as present; the converter rewrites attribute values of properties of the mapped type.</summary>
    public Dictionary<string, Dictionary<string, string>> EnumMembers { get; set; } = [];
    /// <summary>"Type.Member" (property, attached property or event) â how the page / theme converter expresses it although Mxui has
    /// no same-named member. The gap report lists these as converter-handled instead of missing.</summary>
    public Dictionary<string, string> ConverterHandled { get; set; } = [];
    /// <summary>"MxuiOwner.Property" → Avalonia default the page converter writes on converted elements that do not set it.</summary>
    public Dictionary<string, string> SourceDefaults { get; set; } = [];
    /// <summary>"AvaloniaType.Property" or "*.Property" → why Mxui deliberately differs (default, type or inheritance). Compatibility
    /// serves migration, not an identical design: a recorded difference is reviewed, not a gap.</summary>
    public Dictionary<string, string> DesignDifferences { get; set; } = [];
}

/// <summary>How a converter rewrites an Avalonia template part that has no 1:1 Mxui part.</summary>
public sealed class TemplatePartRule
{
    /// <summary>"merge": the Avalonia part element and the descendant part named by <see cref="Into"/> become that
    /// single Mxui part; attributes of the removed wrapper move to it when its type accepts them. "rename": the element
    /// is kept under the Mxui part name <see cref="Into"/>. "owned": the Mxui control provides it (e.g. its drop-down
    /// popup); the element is removed from the template. "drawn": the Mxui theme presenter draws it; the element is
    /// removed. "slot": the element is kept as visual content of a Mxui part slot (e.g. DrawingRangePresenter.DecreaseTrack).
    /// "replace": the element becomes an <see cref="Element"/> (an Avalonia type name) named <see cref="Into"/>, for a part Mxui requires.</summary>
    public string Kind { get; set; } = "";
    /// <summary>The Mxui part that absorbs the Avalonia part.</summary>
    public string? Into { get; set; }
    public string? Note { get; set; }
    public string? Element { get; set; }
}

[JsonSourceGenerationOptions(WriteIndented = true, PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull, ReadCommentHandling = JsonCommentHandling.Skip,
    AllowTrailingCommas = true)]
[JsonSerializable(typeof(InventoryDocument))]
[JsonSerializable(typeof(MappingSeed))]
[JsonSerializable(typeof(GapDocument))]
internal sealed partial class InventoryJson : JsonSerializerContext;

internal static class Display
{
    /// <summary>Readable C#-like type name without namespaces: Nullable&lt;bool&gt; â bool?, List`1 â List&lt;T&gt;.</summary>
    public static string TypeName(Type type)
    {
        if (Nullable.GetUnderlyingType(type) is { } underlying) return TypeName(underlying) + "?";
        if (type.IsArray) return TypeName(type.GetElementType()!) + "[]";
        var keyword = Keyword(type);
        if (keyword != null) return keyword;
        if (!type.IsGenericType) return type.Name;
        var name = type.Name;
        var tick = name.IndexOf('`');
        if (tick >= 0) name = name[..tick];
        return name + "<" + string.Join(",", type.GetGenericArguments().Select(TypeName)) + ">";
    }

    static string? Keyword(Type type) => type.FullName switch
    {
        "System.Boolean" => "bool", "System.Double" => "double", "System.Single" => "float",
        "System.Int32" => "int", "System.Int64" => "long", "System.String" => "string",
        "System.Object" => "object", "System.Byte" => "byte", "System.UInt32" => "uint",
        "System.Char" => "char", "System.Decimal" => "decimal", _ => null
    };

    public static string? Value(object? value)
    {
        if (value is null) return "null";
        try
        {
            return Escape(value switch
            {
                bool b => b ? "true" : "false",
                double d => d.ToString("R", CultureInfo.InvariantCulture),
                float f => f.ToString("R", CultureInfo.InvariantCulture),
                Enum e => e.ToString(),
                string s => "\"" + s + "\"",
                char c => "'" + c + "'",
                IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
                _ => Text(value)
            });
        }
        catch (Exception exception) { return "<" + exception.GetType().Name + ">"; }
    }

    /// <summary>Keeps reports plain text: control characters (e.g. PasswordChar '\0') become \uXXXX.</summary>
    static string Escape(string text) =>
        text.Any(char.IsControl) ? string.Concat(text.Select(c => char.IsControl(c) ? $"\\u{(int)c:X4}" : c.ToString())) : text;

    static string Text(object value)
    {
        var text = value.ToString();
        var type = value.GetType();
        if (string.IsNullOrEmpty(text) || text == type.FullName || text == type.ToString()) return "<" + TypeName(type) + ">";
        return text;
    }
}
