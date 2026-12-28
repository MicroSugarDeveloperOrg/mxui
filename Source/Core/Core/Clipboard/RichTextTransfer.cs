using System.Globalization;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Typography;

namespace MicroSugar.Mxui;

/// <summary>Bounded interchange of text/font/color. HTML is parsed as data, never executed;
/// clipboard markup cannot create drawing objects or load external resources.</summary>
public static class RichTextTransfer
{
    public const string Format = DataTransferFormats.RichText;
    public static IReadOnlyList<string> Formats { get; } = Array.AsReadOnly(new[] { Format, DataTransferPackage.Html, DataTransferPackage.Rtf, DataTransferPackage.Text });
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;
    private static MatchCollection Matches(string text, string pattern) => Regex.Matches(text, pattern, RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
    public static DataTransferPackage Export(RichTextDocument document)
    {
        if (document is null) throw new ArgumentNullException(nameof(document));
        var token = RetainInlineFragment(document);
        var root = new XElement("rich", new XAttribute("version", 1));
        if (token is not null) root.Add(new XAttribute("inline", token));
        foreach (var run in document.Runs)
        {
            var element = new XElement("run", new XElement("text", new XAttribute("encoding", "base64"), Convert.ToBase64String(Encoding.UTF8.GetBytes(run.Text))));
            if (run.Style.Color is { } color) element.Add(new XAttribute("color", color.ToHtml()));
            if (run.Style.HorizontalScale != 1) element.Add(new XAttribute("horizontalScale", run.Style.HorizontalScale));
            if (run.Style.Font is { } font)
            {
                var descriptor = new XElement("font", new XAttribute("application", font.Family.IsApplication), new XAttribute("size", font.FontSize), new XAttribute("weight", font.Weight.ToOpenTypeWeight()), new XAttribute("bold", font.Weight.ToOpenTypeWeight() >= 600), new XAttribute("italic", font.Style == FontStyle.Italic),
                    font.Family.Sources.Select(source => new XElement("family", new XAttribute("kind", (int)source.Kind), source.Identifier)));
                if (font.Stretch != FontStretch.Normal) descriptor.Add(new XAttribute("stretch", (int)font.Stretch));
                if (font.LetterSpacing != 0) descriptor.Add(new XAttribute("letterSpacing", font.LetterSpacing));
                foreach (var feature in font.Features)
                    descriptor.Add(new XElement("feature", new XAttribute("tag", feature.Tag), new XAttribute("value", feature.Value)));
                element.Add(descriptor);
            }
            root.Add(element);
        }
        return DataTransferPackage.Empty.WithText(document.Text).WithText(root.ToString(SaveOptions.DisableFormatting), Format)
            .WithText(ToHtml(document, token), DataTransferPackage.Html).WithText(ToRtf(document), DataTransferPackage.Rtf);
    }
    public static RichTextDocument? Import(DataTransferPackage data)
        => Import(data, includePlainText: true);
    // Editors need to distinguish formatted fragments from plain text so that
    // ordinary paste keeps their current insertion style.
    internal static RichTextDocument? Import(DataTransferPackage data, bool includePlainText)
    {
        foreach (var format in Formats)
        {
            if (!includePlainText && format == DataTransferPackage.Text) continue;
            try
            {
                var text = data.GetText(format); if (text is null) continue;
                if (text.Length > 1024 * 1024) continue;
                return format == Format ? FromXml(text) : format == DataTransferPackage.Html ? FromHtml(text) :
                    format == DataTransferPackage.Rtf ? FromRtf(text) : RichTextDocument.FromText(text);
            }
            catch (Exception error) when (error is ArgumentException or FormatException or XmlException or InvalidOperationException or OverflowException or RegexMatchTimeoutException) { }
        }
        return null;
    }
    internal static DataTransferPackage ExportClipboard(RichTextDocument document, ITextClipboard clipboard)
        => clipboard is IClipboardCapabilitiesProvider provider &&
            (provider.Capabilities & ClipboardCapabilities.WriteRichTextAsHtml) != 0
            ? DataTransferPackage.Empty.WithText(document.Text).WithText(ToClipboardHtml(document), DataTransferPackage.Html)
            : Export(document);

    private static RichTextDocument FromXml(string text)
    {
        using var reader = XmlReader.Create(new System.IO.StringReader(text), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = 1024 * 1024 });
        var root = XElement.Load(reader);
        if (root.Name != "rich" || (string?)root.Attribute("version") != "1" || root.Elements().Any(e => e.Name != "run")) throw new FormatException("Unsupported rich text.");
        var runs = new List<RichTextRun>();
        foreach (var item in root.Elements())
        {
            FontDescriptor? font = null;
            if (item.Element("font") is { } f)
            {
                var family = (bool)f.Attribute("application")! ? FontFamily.Application : FontFamily.System;
                foreach (var source in f.Elements("family")) family = family.WithFallback(new((FontFamilySourceKind)(int)source.Attribute("kind")!, source.Value));
                font = FontDescriptor.ForFamily(family, (double)f.Attribute("size")!, f.Attribute("weight") is { } weight ? FontWeightExtensions.FromOpenTypeWeight((int)weight) : (bool)f.Attribute("bold")! ? FontWeight.Bold : FontWeight.Normal, (bool)f.Attribute("italic")! ? FontStyle.Italic : FontStyle.Normal);
                var features = new FontFeatureCollection(f.Elements("feature").Select(feature =>
                    new FontFeature((string?)feature.Attribute("tag") ?? "", (int)feature.Attribute("value")!)));
                font = font.WithTypography((FontStretch)((int?)f.Attribute("stretch") ?? (int)FontStretch.Normal),
                    (double?)f.Attribute("letterSpacing") ?? 0, features);
            }
            var content = item.Element("text") ?? throw new FormatException("Missing text.");
            var value = (string?)content.Attribute("encoding") == "base64" ? new UTF8Encoding(false, true).GetString(Convert.FromBase64String(content.Value)) : content.Value;
            runs.Add(new(value, new TextRunStyle(font, item.Attribute("color") is { } c ? Color.FromHtml(c.Value) : null)
            {
                HorizontalScale = (double?)item.Attribute("horizontalScale") ?? 1
            }));
            if (runs.Count > RichTextDocument.MaximumRuns) throw new FormatException("Too many runs.");
        }
        return RestoreInlineFragment(new(runs), (string?)root.Attribute("inline"));
    }

    // Clipboard formats carry a reference to an immutable fragment in this
    // runtime. Plain text still carries the object replacement characters.
    private const int InlineClipboardCapacity = 8;
    private const string InlineClipboardPrefix = "mxui-inline-";
    private static readonly Queue<(string Token, RichTextDocument Document)> InlineClipboard = new();
    private static string? RetainInlineFragment(RichTextDocument document)
    {
        if (!document.Runs.Any(run => run.InlineObject is not null)) return null;
        var token = Guid.NewGuid().ToString("N");
        lock (InlineClipboard)
        {
            if (InlineClipboard.Count == InlineClipboardCapacity) InlineClipboard.Dequeue();
            InlineClipboard.Enqueue((token, document));
        }
        return token;
    }

    private static RichTextDocument RestoreInlineFragment(RichTextDocument document, string? token)
    {
        if (token is not { Length: 32 }) return document;
        lock (InlineClipboard)
        {
            foreach (var entry in InlineClipboard)
                if (entry.Token == token && entry.Document.Text == document.Text) return entry.Document;
        }
        return document;
    }

    internal static string ToClipboardHtml(RichTextDocument document) =>
        ToHtml(document, RetainInlineFragment(document), clipboardTypography: true);
    public static string ToHtml(RichTextDocument document) => ToHtml(document, null);
    private static readonly double[] StretchPercentages = [50, 62.5, 75, 87.5, 100, 112.5, 125, 150, 200];
    private const string ClipboardTypographyPrefix = "mxui-typography-";

    // Windows WebKit drops transforms and OpenType settings from the HTML
    // written by its native copy command. A fallback family carries the same
    // bounded CSS data without depending on the original document or process.
    private static string ToHtml(RichTextDocument document, string? token, bool clipboardTypography = false)
    {
        var html = new StringBuilder("<div style=\"white-space:pre-wrap\">");
        foreach (var run in document.Runs)
        {
            html.Append("<span style=\"");
            var typography = TypographyCss(run.Style);
            var family = run.Style.Font?.FontFamily;
            if (family is not null || clipboardTypography && typography.Length != 0)
            {
                html.Append("font-family:");
                if (family is not null)
                    html.Append('\'').Append(WebUtility.HtmlEncode(family.Replace("'", ""))).Append('\'');
                else
                    html.Append("sans-serif");
                if (clipboardTypography && typography.Length != 0)
                    html.Append(',').Append(ClipboardTypographyPrefix).Append(Convert.ToBase64String(Encoding.ASCII.GetBytes(typography))
                        .TrimEnd('=').Replace('+', '-').Replace('/', '_'));
                html.Append(';');
            }
            if (run.Style.Font is { } f)
                html.Append("font-size:").Append(f.FontSize.ToString(Invariant)).Append("px;font-weight:").Append(f.Weight.ToOpenTypeWeight().ToString(Invariant)).Append(";font-style:").Append(f.Style == FontStyle.Italic ? "italic" : "normal").Append(';');
            if (run.Style.HorizontalScale != 1) html.Append("display:inline-block;");
            html.Append(WebUtility.HtmlEncode(typography));
            if (run.Style.Color is { } c) html.Append("color:#").Append(c.R.ToString("X2")).Append(c.G.ToString("X2")).Append(c.B.ToString("X2")).Append(c.A.ToString("X2")).Append(';');
            // Native clipboard serializers preserve text styles when they discard
            // custom attributes. Only the replacement glyph uses this family.
            if (token is not null && run.InlineObject is not null)
                html.Append("font-family:").Append(InlineClipboardPrefix).Append(token).Append(';');
            html.Append("\">").Append(WebUtility.HtmlEncode(run.Text).Replace("\r\n", "\n").Replace("\n", "<br>" )).Append("</span>");
        }
        return html.Append("</div>").ToString();
    }
    private static string TypographyCss(TextRunStyle style)
    {
        if (style.Font?.HasTypography != true && style.HorizontalScale == 1) return "";
        var css = new StringBuilder();
        if (style.Font is { } font)
        {
            if (font.Stretch != FontStretch.Normal)
                css.Append("font-stretch:").Append(StretchPercentages[(int)font.Stretch - 1].ToString(Invariant)).Append("%;");
            if (font.LetterSpacing != 0)
                css.Append("letter-spacing:").Append(font.LetterSpacing.ToString("R", Invariant)).Append("px;");
            if (font.Features.Count > 0)
                css.Append("font-feature-settings:").Append(font.Features.ToCss()).Append(';');
        }
        if (style.HorizontalScale != 1)
            css.Append("transform:scaleX(").Append(style.HorizontalScale.ToString("R", Invariant)).Append(");");
        return css.ToString();
    }

    public static RichTextDocument FromHtml(string html)
    {
        if (html.Length > 1024 * 1024) throw new FormatException("HTML budget exceeded.");
        // Browser clipboard events can expose CF_HTML fragment markers without the byte-offset header.
        const string startMarker = "<!--StartFragment-->";
        const string endMarker = "<!--EndFragment-->";
        var marker = html.IndexOf(startMarker, StringComparison.OrdinalIgnoreCase);
        if (marker >= 0)
        {
            var start = marker + startMarker.Length;
            var end = html.IndexOf(endMarker, start, StringComparison.OrdinalIgnoreCase);
            if (end >= 0) html = html.Substring(start, end - start);
        }
        var runs = new List<RichTextRun>(); var stack = new Stack<(string Tag, TextRunStyle Style, bool Hidden)>();
        var style = new TextRunStyle(); var hidden = false; var count = 0;
        var trailingBlockBreak = false;
        string? inlineToken = null;
        void Add(string value, bool blockBreak = false)
        {
            if (hidden || value.Length == 0) return;
            trailingBlockBreak = blockBreak;
            if (value.Length > RichTextDocument.MaximumTextLength - count || runs.Count >= RichTextDocument.MaximumRuns) throw new FormatException("HTML text budget exceeded.");
            count += value.Length; runs.Add(new(value, style));
        }
        foreach (Match token in Matches(html, "<!--.*?-->|<[^>]*>|[^<]+"))
        {
            var value = token.Value;
            if (!value.StartsWith("<", StringComparison.Ordinal)) { Add(WebUtility.HtmlDecode(value)); continue; }
            if (value.StartsWith("<!", StringComparison.Ordinal)) continue;
            var match = Regex.Match(value, @"^<\s*(/?)\s*([\w]+)", RegexOptions.CultureInvariant);
            if (!match.Success) continue; var tag = match.Groups[2].Value.ToLowerInvariant();
            if (match.Groups[1].Value.Length > 0)
            {
                if (stack.Any(entry => entry.Tag == tag))
                    while (stack.Count > 0) { var entry = stack.Pop(); style = entry.Style; hidden = entry.Hidden; if (entry.Tag == tag) break; }
                if (tag is "p" or "div" or "li" && count > 0 && !runs[^1].Text.EndsWith("\n", StringComparison.Ordinal)) Add("\n", blockBreak: true);
                continue;
            }
            if (tag == "br") { Add("\n"); continue; }
            if (tag is "img" or "hr" or "meta" or "link" or "input") continue;
            if (stack.Count >= 64) throw new FormatException("HTML nesting budget exceeded.");
            if (tag is "p" or "div" or "li" && count > 0 && !runs[^1].Text.EndsWith("\n", StringComparison.Ordinal)) Add("\n", blockBreak: true);
            stack.Push((tag, style, hidden)); hidden |= tag is "script" or "style" or "object" or "iframe" or "head";
            var font = style.Font ?? new FontDescriptor();
            if (tag is "b" or "strong") style = style with { Font = font.WithWeight(FontWeight.Bold) };
            if (tag is "i" or "em") style = style with { Font = font.WithStyle(FontStyle.Italic) };
            string? clipboardTypography = null;
            foreach (Match attr in Matches(value, "([\\w-]+)\\s*=\\s*(?:\"([^\"]*)\"|'([^']*)'|([^\\s>]+))"))
            {
                var name = attr.Groups[1].Value.ToLowerInvariant(); var data = WebUtility.HtmlDecode(attr.Groups[2].Success ? attr.Groups[2].Value : attr.Groups[3].Success ? attr.Groups[3].Value : attr.Groups[4].Value);
                if (name == "style") foreach (var declaration in data.Split(';'))
                {
                    var split = declaration.IndexOf(':'); if (split < 0) continue;
                    var property = declaration.Substring(0, split).Trim().ToLowerInvariant();
                    var css = declaration.Substring(split + 1).Trim();
                    var family = css.Trim('\'', '"');
                    if (property == "font-family" && family.StartsWith(InlineClipboardPrefix, StringComparison.Ordinal))
                    {
                        if (!hidden) inlineToken = family.Substring(InlineClipboardPrefix.Length);
                        continue;
                    }
                    if (property == "font-family")
                        clipboardTypography = css.Split(',').Select(candidate => candidate.Trim(' ', '\'', '"'))
                            .FirstOrDefault(candidate => candidate.StartsWith(ClipboardTypographyPrefix, StringComparison.Ordinal))
                            ?? clipboardTypography;
                    try { style = ApplyCss(style, property, css); } catch (FormatException) { }
                }
                else if (name == "color") style = ApplyCss(style, "color", data);
                else if (name == "face") style = ApplyCss(style, "font-family", data);
            }
            if (clipboardTypography is not null) style = ApplyClipboardTypography(style, clipboardTypography);
            if (value.EndsWith("/>", StringComparison.Ordinal)) { var entry = stack.Pop(); style = entry.Style; hidden = entry.Hidden; }
        }
        // Block terminators are structural, not an extra trailing clipboard line.
        if (trailingBlockBreak) runs.RemoveAt(runs.Count - 1);
        return RestoreInlineFragment(new(runs), inlineToken);
    }
    private static TextRunStyle ApplyClipboardTypography(TextRunStyle style, string family)
    {
        try
        {
            var encoded = family.Substring(ClipboardTypographyPrefix.Length).Replace('-', '+').Replace('_', '/');
            var css = Encoding.ASCII.GetString(Convert.FromBase64String(encoded.PadRight((encoded.Length + 3) / 4 * 4, '=')));
            var result = style;
            foreach (var declaration in css.Split(';'))
            {
                var colon = declaration.IndexOf(':');
                if (colon <= 0) continue;
                var property = declaration.Substring(0, colon);
                if (property is "font-stretch" or "letter-spacing" or "font-feature-settings" or "transform")
                    result = ApplyCss(result, property, declaration.Substring(colon + 1));
            }
            return result;
        }
        catch (FormatException) { return style; }
    }
    private static TextRunStyle ApplyCss(TextRunStyle style, string name, string value)
    {
        var font = style.Font ?? new FontDescriptor();
        if (name == "color")
        {
            Color color;
            if (value.StartsWith("#", StringComparison.Ordinal))
            {
                var hex = value.Substring(1);
                if (hex.Length == 4) hex = string.Concat(hex.Select(c => new string(c, 2)));
                color = Color.FromHtml(hex.Length == 8 ? hex.Substring(6, 2) + hex.Substring(0, 6) : hex);
            }
            else if (value.StartsWith("rgb", StringComparison.OrdinalIgnoreCase))
            {
                var open = value.IndexOf('('); var close = value.LastIndexOf(')');
                if (open < 0 || close < open) throw new FormatException("Invalid RGB color.");
                var parts = value.Substring(open + 1, close - open - 1).Split(',');
                if (parts.Length is not (3 or 4)) throw new FormatException("Invalid RGB color.");
                byte Channel(string part, bool alpha = false)
                {
                    part = part.Trim(); var percent = part.EndsWith("%", StringComparison.Ordinal);
                    var number = double.Parse(percent ? part.Substring(0, part.Length - 1) : part, Invariant);
                    if (double.IsNaN(number) || double.IsInfinity(number)) throw new FormatException("Invalid channel.");
                    return (byte)Math.Round(Math.Max(0, Math.Min(255, number * (percent ? 2.55 : alpha ? 255 : 1))));
                }
                color = new(parts.Length == 4 ? Channel(parts[3], true) : (byte)255, Channel(parts[0]), Channel(parts[1]), Channel(parts[2]));
            }
            else color = value.ToLowerInvariant() switch { "red" => Colors.Red, "blue" => Colors.Blue, "green" => Colors.Green, "white" => Colors.White, "black" => Colors.Black, "transparent" => new Color(0, 0, 0, 0), _ => throw new FormatException("Unsupported CSS color.") };
            return style with { Color = color };
        }
        if (name == "font-family") return style with { Font = font.WithFamily(FontFamily.Installed(value.Split(',')[0].Trim(' ', '\'', '"'))) };
        if (name == "font-stretch")
        {
            var stretch = value.EndsWith("%", StringComparison.Ordinal) &&
                double.TryParse(value.Substring(0, value.Length - 1), NumberStyles.Float, Invariant, out var percent)
                ? (FontStretch)(Array.IndexOf(StretchPercentages, percent) + 1)
                : Enum.TryParse<FontStretch>(value.Replace("-", ""), true, out var width) ? width : 0;
            if (stretch is >= FontStretch.UltraCondensed and <= FontStretch.UltraExpanded)
                return style with { Font = font.WithTypography(stretch, font.LetterSpacing, font.Features) };
        }
        if (name == "letter-spacing")
        {
            if (value == "normal") return style with { Font = font.WithTypography(font.Stretch, 0, font.Features) };
            if (value.EndsWith("px", StringComparison.OrdinalIgnoreCase) &&
                double.TryParse(value.Substring(0, value.Length - 2), NumberStyles.Float, Invariant, out var spacing) &&
                !double.IsNaN(spacing) && !double.IsInfinity(spacing))
                return style with { Font = font.WithTypography(font.Stretch, spacing, font.Features) };
        }
        if (name == "font-feature-settings" && ParseCssFeatures(value) is { } features)
            return style with { Font = font.WithTypography(font.Stretch, font.LetterSpacing, features) };
        if (name == "transform" && value.StartsWith("scaleX(", StringComparison.OrdinalIgnoreCase) &&
            value.EndsWith(")", StringComparison.Ordinal) && double.TryParse(value.Substring(7, value.Length - 8),
                NumberStyles.Float, Invariant, out var horizontal) && horizontal is >= .25 and <= 4)
            return style with { HorizontalScale = horizontal };
        if (name == "font-weight") return style with { Font = font.WithWeight(value == "bold" ? FontWeight.Bold : value == "normal" ? FontWeight.Normal : int.TryParse(value, out var weight) && weight is >= 100 and <= 1000 ? FontWeightExtensions.FromOpenTypeWeight(weight) : throw new FormatException("Unsupported font weight.")) };
        if (name == "font-style") return style with { Font = font.WithStyle(value is "italic" or "oblique" ? FontStyle.Italic : FontStyle.Normal) };
        if (name == "font-size")
        {
            var pt = value.EndsWith("pt", StringComparison.OrdinalIgnoreCase); var number = value.EndsWith("px", StringComparison.OrdinalIgnoreCase) || pt ? value.Substring(0, value.Length - 2) : value;
            if (double.TryParse(number, NumberStyles.Float, Invariant, out var size) && size > 0 && size <= 4096)
                return style with { Font = font.WithFontSize(size * (pt ? 4d / 3 : 1)) };
        }
        return style;
    }
    private static FontFeatureCollection? ParseCssFeatures(string css)
    {
        if (css.Equals("normal", StringComparison.OrdinalIgnoreCase)) return FontFeatureCollection.Empty;
        var features = new List<FontFeature>();
        var offset = 0;
        foreach (Match feature in Matches(css, """\G\s*(["'])(.*?)\1(?:\s+(on|off|[0-9]+))?\s*(?:,|$)"""))
        {
            var tag = Regex.Replace(feature.Groups[2].Value, @"\\([0-9a-fA-F]{6})", match =>
            {
                var code = int.Parse(match.Groups[1].Value, NumberStyles.HexNumber, Invariant);
                return code is >= 0x20 and <= 0x7e ? ((char)code).ToString() : "";
            });
            if (tag.Length != 4 || tag.Any(character => character is < ' ' or > '~')) return null;
            var setting = feature.Groups[3].Value.ToLowerInvariant();
            var number = setting is "" or "on" ? 1 : setting == "off" ? 0 :
                int.TryParse(setting, NumberStyles.None, Invariant, out var value) ? value : -1;
            if (number < 0) return null;
            features.Add(new FontFeature(tag, number));
            offset = feature.Index + feature.Length;
        }
        return offset == css.Length && features.Count > 0 ? new FontFeatureCollection(features) : null;
    }

    public static string ToRtf(RichTextDocument document)
    {
        var fonts = document.Runs.Select(r => r.Style.Font?.FontFamily ?? "Arial").Distinct().ToArray();
        var colors = document.Runs.Where(r => r.Style.Color.HasValue).Select(r => r.Style.Color!.Value).Distinct().ToArray();
        var text = new StringBuilder(@"{\rtf1\ansi\ansicpg1252\uc1{\fonttbl");
        for (var i = 0; i < fonts.Length; i++) text.Append(@"{\f").Append(i).Append(' ').Append(EscapeRtf(fonts[i].Replace(";", ""))).Append(";}");
        text.Append(@"}{\colortbl;");
        foreach (var c in colors) text.Append(@"\red").Append(c.R).Append(@"\green").Append(c.G).Append(@"\blue").Append(c.B).Append(';');
        text.Append('}');
        foreach (var run in document.Runs)
        {
            var font = run.Style.Font ?? new FontDescriptor();
            text.Append(@"{\f").Append(Array.IndexOf(fonts, font.FontFamily ?? "Arial")).Append(@"\fs").Append((int)Math.Round(font.FontSize * 1.5))
                .Append(font.Weight == FontWeight.Bold ? @"\b" : @"\b0").Append(font.Style == FontStyle.Italic ? @"\i" : @"\i0")
                .Append(@"\cf").Append(run.Style.Color is { } c ? Array.IndexOf(colors, c) + 1 : 0).Append(' ').Append(EscapeRtf(run.Text)).Append('}');
        }
        return text.Append('}').ToString();
    }
    private static string EscapeRtf(string value)
    {
        var result = new StringBuilder();
        foreach (var c in value.Replace("\r\n", "\n"))
            if (c == '\n') result.Append(@"\line "); else if (c == '\t') result.Append(@"\tab ");
            else if (c is '\\' or '{' or '}') result.Append('\\').Append(c);
            else if (c >= 128 || c < 32) result.Append(@"\u").Append(((short)c).ToString(Invariant)).Append('?'); else result.Append(c);
        return result.ToString();
    }
    private sealed record RtfState(TextRunStyle Style, bool Skip = false, int UnicodeFallback = 1);
    public static RichTextDocument FromRtf(string rtf)
    {
        if (rtf.Length > 1024 * 1024 || !rtf.StartsWith(@"{\rtf", StringComparison.Ordinal)) throw new FormatException("Invalid RTF.");
        var fonts = new Dictionary<int, string>(); var colors = new List<Color?> { null };
        foreach (Match match in Matches(rtf, @"\{\\f(\d+)(?:\\[a-z]+-?\d*\s*)*\s+([^;{}]+);\}")) fonts[int.Parse(match.Groups[1].Value, Invariant)] = match.Groups[2].Value.Trim();
        var table = Regex.Match(rtf, @"\{\\colortbl([^{}]*)\}", RegexOptions.CultureInvariant);
        if (table.Success) foreach (var entry in table.Groups[1].Value.Split(';').Skip(1))
        {
            var parts = Matches(entry, @"\\(red|green|blue)(\d+)"); if (parts.Count == 0) continue;
            byte red = 0, green = 0, blue = 0;
            foreach (Match part in parts) { var n = byte.Parse(part.Groups[2].Value, Invariant); if (part.Groups[1].Value == "red") red = n; else if (part.Groups[1].Value == "green") green = n; else blue = n; }
            colors.Add(Color.FromRgb(red, green, blue));
        }
        var runs = new List<RichTextRun>(); var stack = new Stack<RtfState>(); var state = new RtfState(new()); var total = 0; var skip = 0;
        void Add(char c) { if (skip > 0) { skip--; return; } if (state.Skip) return; if (++total > RichTextDocument.MaximumTextLength) throw new FormatException("RTF text budget exceeded."); runs.Add(new(c.ToString(), state.Style)); }
        for (var index = 0; index < rtf.Length; index++)
        {
            var c = rtf[index];
            if (c == '{') { if (stack.Count >= 64) throw new FormatException("RTF nesting budget exceeded."); stack.Push(state); continue; }
            if (c == '}') { if (stack.Count == 0) throw new FormatException("Unbalanced RTF."); state = stack.Pop(); continue; }
            if (c != '\\') { if (c is not ('\r' or '\n')) Add(c); continue; }
            if (++index >= rtf.Length) throw new FormatException("Truncated RTF."); c = rtf[index];
            if (c is '\\' or '{' or '}') { Add(c); continue; }
            if (c == '*') { state = state with { Skip = true }; continue; }
            if (c == '\'')
            {
                if (index + 2 >= rtf.Length) throw new FormatException("Invalid RTF escape.");
                var code = byte.Parse(rtf.Substring(index + 1, 2), NumberStyles.HexNumber, Invariant); index += 2;
                const string cp1252 = "€\u0081‚ƒ„…†‡ˆ‰Š‹Œ\u008dŽ\u008f\u0090‘’“”•–—˜™š›œ\u009džŸ";
                Add(code is >= 128 and < 160 ? cp1252[code - 128] : (char)code); continue;
            }
            if (!char.IsLetter(c)) { if (c == '~') Add('\u00a0'); continue; }
            var start = index; while (index < rtf.Length && char.IsLetter(rtf[index])) index++; var word = rtf.Substring(start, index - start);
            start = index; if (index < rtf.Length && rtf[index] == '-') index++;
            while (index < rtf.Length && char.IsDigit(rtf[index])) index++;
            var value = index == start ? 1 : int.Parse(rtf.Substring(start, index - start), Invariant);
            if (index >= rtf.Length || rtf[index] != ' ') index--;
            if (word is "fonttbl" or "colortbl" or "stylesheet" or "info" or "pict" or "object" or "fldinst" or "header" or "footer") { state = state with { Skip = true }; continue; }
            if (word == "bin") { if (value < 0 || value > rtf.Length - index - 1) throw new FormatException("Invalid RTF binary size."); index += value; continue; }
            if (state.Skip) continue;
            // The Unicode escape path is portable. Do not silently decode other
            // ANSI code pages as Western text; Import can use the plain alternative.
            if (word == "ansicpg" && value != 1252) throw new FormatException("Unsupported RTF ANSI code page.");
            var font = state.Style.Font ?? new FontDescriptor();
            if (word == "uc") { if (value < 0 || value > 16) throw new FormatException("Invalid Unicode fallback."); state = state with { UnicodeFallback = value }; }
            else if (word == "u") { skip = 0; Add(unchecked((char)(short)value)); skip = state.UnicodeFallback; }
            else if (word is "line" or "par") Add('\n'); else if (word == "tab") Add('\t');
            else if (word == "plain") state = state with { Style = new() };
            else if (word == "cf") state = state with { Style = state.Style with { Color = value >= 0 && value < colors.Count ? colors[value] : null } };
            else if (word == "f" && fonts.TryGetValue(value, out var family)) state = state with { Style = state.Style with { Font = new(family, font.FontSize, font.Weight, font.Style) } };
            else if (word == "fs" && value > 0 && value <= 6144) state = state with { Style = state.Style with { Font = font.WithFontSize(value * 2d / 3) } };
            else if (word == "b") state = state with { Style = state.Style with { Font = font.WithWeight(value == 0 ? FontWeight.Normal : FontWeight.Bold) } };
            else if (word == "i") state = state with { Style = state.Style with { Font = font.WithStyle(value == 0 ? FontStyle.Normal : FontStyle.Italic) } };
        }
        if (stack.Count != 0) throw new FormatException("Unbalanced RTF.");
        // Coalesce characters before validating grapheme boundaries.
        var combined = new List<RichTextRun>(); var builder = new StringBuilder(); TextRunStyle? previous = null;
        foreach (var run in runs) { if (previous is not null && !Equals(previous, run.Style)) { combined.Add(new(builder.ToString(), previous)); builder.Clear(); } previous = run.Style; builder.Append(run.Text); }
        if (previous is not null) combined.Add(new(builder.ToString(), previous));
        return new(combined);
    }
}
