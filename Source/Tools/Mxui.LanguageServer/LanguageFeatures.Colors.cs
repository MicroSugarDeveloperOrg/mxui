using System.Globalization;
using System.Text.Json.Nodes;
using MicroSugar.Mxui.Drawing.Css.Compiler;

namespace MicroSugar.Mxui.LanguageServer;

public sealed partial class LanguageFeatures
{
    private bool IsColorProperty(string name)
    {
        if (name.Contains('.')) name = name[(name.LastIndexOf('.') + 1)..];
        return workspace.Catalog.Properties.GetValueOrDefault(name) is "Color" or "Brush";
    }

    public JsonArray DocumentColors(TextDocument document)
    {
        var analysis = workspace.Analyze(document); var text = document.Text; var colors = new JsonArray();
        void Add(int start, int end)
        {
            while (start < end && char.IsWhiteSpace(text[start])) start++;
            while (end > start && char.IsWhiteSpace(text[end - 1])) end--;
            if (colors.Count >= 2048 || end <= start || !DrawingColorLiteral.TryParse(text[start..end], document.Language != "mxui-css", out var c)) return;
            colors.Add(Json.Object("range", document.Range(start, end - start).ToJson(), "color",
                Json.Object("red", c.R / 255d, "green", c.G / 255d, "blue", c.B / 255d, "alpha", c.A / 255d)));
        }
        if (document.Language == "mxui-css")
        {
            foreach (var property in analysis.Tokens.Where(t => t.Kind == "property" || t.Kind == "variable" && t.Text.StartsWith("--", StringComparison.Ordinal)))
            {
                if (!IsColorProperty(property.Text) && !property.Text.StartsWith("--", StringComparison.Ordinal)) continue;
                var colon = property.Start + property.Length;
                while (colon < text.Length && char.IsWhiteSpace(text[colon])) colon++;
                if (colon >= text.Length || text[colon] != ':') continue;
                var end = colon + 1;
                while (end < text.Length && text[end] is not (';' or '}')) end++;
                Add(colon + 1, end);
            }
        }
        else
        {
            var elements = analysis.Elements; var index = 0; Token? attribute = null;
            foreach (var token in analysis.Tokens)
            {
                if (token.Kind is "property" or "namespace") { attribute = token; continue; }
                if (token.Kind != "string" || token.Length < 2) continue;
                if (text[token.Start + token.Length - 1] != text[token.Start]) continue;
                while (index + 1 < elements.Count && elements[index + 1].Start < token.Start) index++;
                if (index >= elements.Count || token.Start >= elements[index].End) continue;
                var element = elements[index];
                if (attribute is null) continue;
                var name = attribute.Text;
                if (name == "Value" && element.Name.Split(':').Last() == "Setter") name = element.Values.GetValueOrDefault("Property", "");
                if (name.Contains('.')) name = name[(name.LastIndexOf('.') + 1)..];
                if (IsColorProperty(name)) Add(token.Start + 1, token.Start + token.Length - 1);
            }
            foreach (var element in elements.Where(e => e.Name.Split(':').Last() == "Color"))
            {
                var end = text.IndexOf('<', element.End);
                if (end >= element.End) Add(element.End, end);
            }
        }
        return colors;
    }

    public JsonArray ColorPresentations(TextDocument document, JsonObject parameters)
    {
        var color = parameters["color"]!;
        byte Channel(string name)
        {
            var value = color[name]!.GetValue<double>();
            if (!double.IsFinite(value) || value < 0 || value > 1) throw new ArgumentException("Color channels must be finite and between 0 and 1.");
            return (byte)Math.Round(value * 255, MidpointRounding.AwayFromZero);
        }
        var a = Channel("alpha"); var r = Channel("red"); var g = Channel("green"); var b = Channel("blue");
        var rgb = string.Create(CultureInfo.InvariantCulture, $"{r:X2}{g:X2}{b:X2}");
        var label = "#" + (a == 255 ? rgb : document.Language == "mxui-css" ? rgb + a.ToString("X2") : a.ToString("X2") + rgb);
        var range = parameters["range"]!;
        var start = document.Offset(Position.Read(range["start"]!)); var end = document.Offset(Position.Read(range["end"]!));
        if (end < start) throw new ArgumentException("Invalid color range.");
        return new JsonArray(Json.Object("label", label, "textEdit", Json.Object("range", range.DeepClone(), "newText", label)));
    }
}
