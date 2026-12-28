using System;
using System.Linq;
using System.Xml.Linq;

namespace MicroSugar.Mxui.Drawing.Css.Compiler;

internal static class DrawingXamlTransformCompiler
{
    internal static bool IsTransform(XName name) => name.LocalName is "TransformGroup" or "TranslateTransform" or "ScaleTransform" or "RotateTransform" or "SkewTransform" or "MatrixTransform" or "Rotate3DTransform" &&
        (name.NamespaceName == DrawingXamlObjectCompiler.XmlNamespace || DrawingXamlGridCompiler.IsMappedNamespace(name.NamespaceName, "MicroSugar.Mxui.Rendering"));
    internal static string Compile(XElement element, bool allowKey = false, int depth = 0)
    {
        if (!IsTransform(element.Name) || depth > 64) throw new FormatException("Unknown transform object or excessive nesting.");
        DrawingXamlStyleCompiler.RequireWhitespaceOnly(element);
        var prefix = "global::MicroSugar.Mxui.Rendering.";
        var name = element.Name.LocalName;
        var allowed = name switch
        {
            "TranslateTransform" => new[] { "X", "Y" }, "ScaleTransform" => new[] { "ScaleX", "ScaleY" },
            "RotateTransform" => new[] { "Angle", "CenterX", "CenterY" }, "SkewTransform" => new[] { "AngleX", "AngleY" },
            "MatrixTransform" => new[] { "Matrix" },
            "Rotate3DTransform" => new[] { "AngleX", "AngleY", "AngleZ", "CenterX", "CenterY", "CenterZ", "Depth" }, _ => Array.Empty<string>()
        };
        var attributes = element.Attributes().Where(a => !a.IsNamespaceDeclaration && !(allowKey && a.Name == XNamespace.Get("http://schemas.microsoft.com/winfx/2006/xaml") + "Key")).ToArray();
        if (attributes.Any(a => a.Name.Namespace != XNamespace.None || !allowed.Contains(a.Name.LocalName)))
            throw new FormatException("Unsupported transform attribute.");
        if (name == "TransformGroup")
        {
            var children = element.Elements().ToArray();
            if (children.Length == 1 && children[0].Name == element.Name.Namespace + "TransformGroup.Children")
            {
                if (children[0].Attributes().Any(a => !a.IsNamespaceDeclaration)) throw new FormatException("Children accepts no attributes.");
                DrawingXamlStyleCompiler.RequireWhitespaceOnly(children[0]); children = children[0].Elements().ToArray();
            }
            if (children.Length > 256) throw new FormatException("Transform group budget exceeded.");
            return "new " + prefix + name + " { Children = { " + string.Join(", ", children.Select(c => Compile(c, depth: depth + 1))) + " } }";
        }
        if (element.HasElements) throw new FormatException("Transform leaves use scalar attributes.");
        return "new " + prefix + name + " { " + string.Join(", ", attributes.Select(a => a.Name.LocalName + " = " +
            (name == "MatrixTransform" ? DrawingCssValueCompiler.CompileTransform(a.Value) : DrawingCssValueCompiler.CompileNumber(a.Value)))) + " }";
    }
}
