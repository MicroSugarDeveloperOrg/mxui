using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Xml.Linq;

namespace MicroSugar.Mxui.Drawing.Css.Compiler;

// Immutable cache settings are constructed statically; only the containing CacheMode property can be bound.
internal static class DrawingXamlCacheModeCompiler
{
    internal static bool IsBitmapCache(XName name) => name.LocalName == "BitmapCache" &&
        (name.NamespaceName == DrawingXamlObjectCompiler.XmlNamespace ||
         DrawingXamlGridCompiler.IsMappedNamespace(name.NamespaceName, "MicroSugar.Mxui.DrawControls"));

    internal static string Literal(string text) => text.Trim().ToLowerInvariant() switch
    {
        "bitmapcache" => "new global::MicroSugar.Mxui.DrawControls.BitmapCache()",
        "none" => "null",
        _ => throw new FormatException("CacheMode requires BitmapCache, None, a resource/binding, or a BitmapCache object.")
    };

    internal static string Compile(XElement value, bool allowKey)
    {
        DrawingXamlStyleCompiler.RequireWhitespaceOnly(value);
        var members = new Dictionary<string, string>(StringComparer.Ordinal);
        void Add(string name, string raw)
        {
            string expression;
            if (name == "RenderAtScale")
            {
                if (!double.TryParse(raw.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var scale) ||
                    !double.IsFinite(scale) || scale <= 0 || scale > 16)
                    throw new FormatException("BitmapCache.RenderAtScale must be finite and greater than 0 and at most 16.");
                expression = scale.ToString("R", CultureInfo.InvariantCulture) + "d";
            }
            else if (name is "EnableClearType" or "SnapsToDevicePixels")
            {
                if (!bool.TryParse(raw.Trim(), out var flag)) throw new FormatException("BitmapCache." + name + " requires a Boolean literal.");
                expression = flag ? "true" : "false";
            }
            else throw new FormatException("Unknown BitmapCache member: '" + name + "'.");
            if (!members.TryAdd(name, expression)) throw new FormatException("Duplicate BitmapCache member: '" + name + "'.");
        }
        foreach (var attribute in value.Attributes().Where(a => !a.IsNamespaceDeclaration))
        {
            if (allowKey && attribute.Name == XNamespace.Get("http://schemas.microsoft.com/winfx/2006/xaml") + "Key") continue;
            if (attribute.Name.Namespace != XNamespace.None) throw new FormatException("BitmapCache attributes must be unqualified.");
            Add(attribute.Name.LocalName, attribute.Value);
        }
        foreach (var section in value.Elements())
        {
            if (section.Name.Namespace != value.Name.Namespace || !section.Name.LocalName.StartsWith("BitmapCache.", StringComparison.Ordinal) ||
                section.Attributes().Any(a => !a.IsNamespaceDeclaration))
                throw new FormatException("BitmapCache children must be matching member containers without attributes.");
            var member = section.Name.LocalName["BitmapCache.".Length..];
            var raw = section.Value;
            if (section.HasElements)
            {
                DrawingXamlStyleCompiler.RequireWhitespaceOnly(section);
                var children = section.Elements().Take(2).ToArray();
                if (children.Length != 1 || children[0].HasElements || children[0].Attributes().Any(a => !a.IsNamespaceDeclaration) ||
                    !DrawingXamlObjectCompiler.TryResourceKind(children[0].Name, out var kind) ||
                    kind != (member == "RenderAtScale" ? DrawingCssValueKind.Double : DrawingCssValueKind.Boolean))
                    throw new FormatException("BitmapCache members require one matching Double or Boolean value.");
                raw = children[0].Value;
            }
            Add(member, raw);
        }
        return "new global::MicroSugar.Mxui.DrawControls.BitmapCache" +
            (members.Count == 0 ? "()" : " { " + string.Join(", ", members.Select(p => p.Key + " = " + p.Value)) + " }");
    }
}
