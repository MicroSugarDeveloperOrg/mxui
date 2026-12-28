using System.Globalization;
using System.Xml.Linq;

namespace MicroSugar.Mxui.AvaloniaConverter;

/// <summary>
/// Avalonia vector pictures (<c>DrawingImage</c> with GeometryDrawing / DrawingGroup / ImageDrawing) → existing Mxui
/// elements: the picture becomes a <c>DrawingViewbox</c> (the image's Stretch, default Uniform) over a grid of
/// <c>DrawingPathShape</c>s (GeometryDrawing: Brush → Fill, Pen → Stroke*) and image views (ImageDrawing), with
/// DrawingGroup as a nested grid (Transform about 0,0, Opacity, ClipGeometry → Clip). Pen dashes are multiples of the
/// thickness in Avalonia and pixels in Mxui, so they are scaled. GlyphRunDrawing has no counterpart and is reported.
/// </summary>
internal static class DrawingTranslator
{
    private static readonly XNamespace Avalonia = "https://github.com/avaloniaui";
    private static readonly XNamespace Mxui = "http://www.microsugar.com/mxui";
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    /// <summary>The DrawingImage inside <c>&lt;Image.Source&gt;</c>, if the image's source is a vector picture.</summary>
    public static XElement? VectorSource(XElement image) =>
        image.Element(Avalonia + "Image.Source")?.Elements().SingleOrDefault() is { Name.LocalName: "DrawingImage" } picture ? picture : null;

    /// <summary>The Mxui content for a DrawingImage (its Drawing), or null when it holds nothing convertible.</summary>
    public static XElement? Picture(XElement drawingImage, Action<XElement, string> drop)
    {
        var drawing = drawingImage.Element(Avalonia + "DrawingImage.Drawing")?.Elements().SingleOrDefault()
            ?? drawingImage.Elements().SingleOrDefault(e => !e.Name.LocalName.Contains('.'));
        return drawing is null ? null : Drawing(drawing, drop, []);
    }

    /// <param name="drawing">Drawing node to translate.</param>
    /// <param name="drop">Reports unsupported drawing content.</param>
    /// <param name="transforms">Enclosing DrawingGroup transforms, innermost first (applied in that order).</param>
    private static XElement? Drawing(XElement drawing, Action<XElement, string> drop, IReadOnlyList<XElement> transforms) => drawing.Name.LocalName switch
    {
        "GeometryDrawing" => Geometry(drawing, transforms),
        "DrawingGroup" => Group(drawing, drop, transforms),
        "ImageDrawing" => Image(drawing, transforms),
        _ => Drop(drawing, drop),
    };

    private static XElement? Drop(XElement drawing, Action<XElement, string> drop)
    { drop(drawing, $"{drawing.Name.LocalName}: no Mxui vector counterpart"); return null; }

    private static XElement Group(XElement group, Action<XElement, string> drop, IReadOnlyList<XElement> outer)
    {
        var grid = new XElement(Mxui + "DrawingGrid", new XAttribute("HorizontalAlignment", "Left"), new XAttribute("VerticalAlignment", "Top"));
        if ((string?)group.Attribute("Opacity") is { } opacity) grid.Add(new XAttribute("Opacity", opacity));
        // The group transform moves into each geometry (so measured bounds include it), not a render transform.
        var transforms = group.Element(Avalonia + "DrawingGroup.Transform")?.Elements().SingleOrDefault() is { } own ? new[] { own }.Concat(outer).ToList() : outer;
        if (group.Element(Avalonia + "DrawingGroup.ClipGeometry")?.Elements().SingleOrDefault() is { } clip)
            grid.Add(new XElement(Mxui + "DrawingGrid.Clip", Copy(clip)));
        else if ((string?)group.Attribute("ClipGeometry") is { } clipData)
            grid.Add(new XElement(Mxui + "DrawingGrid.Clip", new XElement(Mxui + "PathGeometry", new XAttribute("Figures", clipData))));
        var children = group.Element(Avalonia + "DrawingGroup.Children")?.Elements() ?? group.Elements().Where(e => !e.Name.LocalName.Contains('.'));
        foreach (var child in children) if (Drawing(child, drop, transforms) is { } converted) grid.Add(converted);
        return grid;
    }

    private static XElement Geometry(XElement drawing, IReadOnlyList<XElement> transforms)
    {
        var path = new XElement(Mxui + "DrawingPathShape", new XAttribute("HorizontalAlignment", "Left"), new XAttribute("VerticalAlignment", "Top"));
        XElement? geometry = null;
        if ((string?)drawing.Attribute("Geometry") is { } data)
        {
            if (transforms.Count == 0) path.Add(new XAttribute("Data", data));
            else geometry = new XElement(Mxui + "PathGeometry", new XAttribute("Figures", data));
        }
        else if (drawing.Element(Avalonia + "GeometryDrawing.Geometry")?.Elements().SingleOrDefault() is { } geometryObject)
            geometry = Copy(geometryObject);
        if (geometry is not null)
        {
            if (transforms.Count != 0)
            {
                // A geometry with its own Transform is grouped so the enclosing transforms apply after it.
                if (geometry.Elements().Any(e => e.Name.LocalName.EndsWith(".Transform", StringComparison.Ordinal)))
                    geometry = new XElement(Mxui + "GeometryGroup", new XAttribute("FillRule", "NonZero"), geometry);
                geometry.Add(new XElement(Mxui + (geometry.Name.LocalName + ".Transform"), Transform(transforms)));
            }
            path.Add(new XElement(Mxui + "DrawingPathShape.Data", geometry));
        }
        if ((string?)drawing.Attribute("Brush") is { } brush) path.Add(new XAttribute("Fill", brush));
        else if (drawing.Element(Avalonia + "GeometryDrawing.Brush")?.Elements().SingleOrDefault() is { } brushObject)
            path.Add(new XElement(Mxui + "DrawingPathShape.Fill", Copy(brushObject)));
        if (drawing.Element(Avalonia + "GeometryDrawing.Pen")?.Elements().SingleOrDefault() is { Name.LocalName: "Pen" } pen) Stroke(pen, path);
        return path;
    }

    private static void Stroke(XElement pen, XElement path)
    {
        if ((string?)pen.Attribute("Brush") is { } brush) path.Add(new XAttribute("Stroke", brush));
        else if (pen.Element(Avalonia + "Pen.Brush")?.Elements().SingleOrDefault() is { } brushObject)
            path.Add(new XElement(Mxui + "DrawingPathShape.Stroke", Copy(brushObject)));
        var thickness = (string?)pen.Attribute("Thickness") is { } t && double.TryParse(t, NumberStyles.Float, Invariant, out var value) ? value : 1;
        path.Add(new XAttribute("StrokeThickness", Format(thickness)));
        if ((string?)pen.Attribute("LineCap") is { } cap) path.Add(new XAttribute("StrokeLineCap", cap));
        if ((string?)pen.Attribute("LineJoin") is { } join) path.Add(new XAttribute("StrokeLineJoin", join));
        if ((string?)pen.Attribute("MiterLimit") is { } miter) path.Add(new XAttribute("StrokeMiterLimit", miter));
        if (pen.Element(Avalonia + "Pen.DashStyle")?.Elements().SingleOrDefault() is { Name.LocalName: "DashStyle" } dash)
        {
            if ((string?)dash.Attribute("Dashes") is { } dashes && ScaleDashes(dashes, thickness) is { } scaled) path.Add(new XAttribute("StrokeDashArray", scaled));
            if ((string?)dash.Attribute("Offset") is { } offset && double.TryParse(offset, NumberStyles.Float, Invariant, out var o))
                path.Add(new XAttribute("StrokeDashOffset", Format(o * thickness)));
        }
    }

    private static XElement Image(XElement drawing, IReadOnlyList<XElement> transforms)
    {
        var view = new XElement(Mxui + "DrawingImageView", new XAttribute("Stretch", "Fill"),
            new XAttribute("HorizontalAlignment", "Left"), new XAttribute("VerticalAlignment", "Top"));
        if ((string?)drawing.Attribute("ImageSource") is { } source) view.Add(new XAttribute("Source", source));
        if ((string?)drawing.Attribute("Rect") is { } rect)
        {
            var parts = rect.Split(new[] { ',', ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 4)
            {
                view.Add(new XAttribute("Margin", parts[0] + "," + parts[1] + ",0,0"));
                view.Add(new XAttribute("Width", parts[2]), new XAttribute("Height", parts[3]));
            }
        }
        // Images have no geometry to carry the transform: it applies visually (about the picture origin).
        if (transforms.Count != 0)
        {
            var origin = (string?)view.Attribute("Margin") is { } margin ? margin.Split(',') : ["0", "0"];
            view.Add(new XAttribute("RenderTransformOrigin", $"-{origin[0]},-{origin[1]}"));
            view.Add(new XElement(Mxui + "DrawingImageView.RenderTransform", Transform(transforms)));
        }
        return view;
    }

    /// <summary>One transform, or a TransformGroup applying them innermost first.</summary>
    private static XElement Transform(IReadOnlyList<XElement> transforms) => transforms.Count == 1 ? Copy(transforms[0])
        : new XElement(Mxui + "TransformGroup", transforms.Select(Copy));

    /// <summary>Avalonia dash lengths are multiples of the thickness; Mxui's are pixels.</summary>
    public static string? ScaleDashes(string dashes, double thickness)
    {
        var parts = dashes.Split(new[] { ',', ' ' }, StringSplitOptions.RemoveEmptyEntries);
        var scaled = new List<string>();
        foreach (var part in parts)
        {
            if (!double.TryParse(part, NumberStyles.Float, Invariant, out var value) || value <= 0) return null;
            scaled.Add(Format(value * thickness));
        }
        return scaled.Count == 0 ? null : string.Join(",", scaled);
    }

    private static XElement Copy(XElement source) => new(Mxui + source.Name.LocalName,
        source.Attributes().Where(a => !a.IsNamespaceDeclaration), source.Nodes().Select(n => n is XElement e ? Copy(e) : n));
    private static string Format(double value) => value.ToString("0.###", Invariant);
}
