using System.Text.Json.Nodes;

namespace MicroSugar.Mxui.LanguageServer;

public readonly record struct Position(int Line, int Character)
{
    public JsonObject ToJson() => Json.Object("line", Line, "character", Character);
    public static Position Read(JsonNode node) => new(node["line"]!.GetValue<int>(), node["character"]!.GetValue<int>());
}
public readonly record struct TextRange(Position Start, Position End)
{
    public JsonObject ToJson() => Json.Object("start", Start.ToJson(), "end", End.ToJson());
}
public sealed class TextDocument
{
    public const int MaximumLength = 1024 * 1024;
    private int[] _lines = [0];
    public string Uri { get; }
    public string Language { get; }
    internal bool IsShader => Language == "mxui-shader";
    internal JsonArray? ShaderDiagnostics { get; set; }
    public int Version { get; private set; }
    public string Text { get; private set; }
    public Analysis? Analysis { get; set; }
    public TextDocument(string uri, string language, string text, int version = 0)
    { Uri = uri; Language = language; Text = ""; Replace(text, version); }
    private void Replace(string text, int version)
    {
        if (text.Length > MaximumLength) throw new ArgumentException("Document exceeds 1 Mi UTF-16 characters.");
        Text = text; Version = version;
        var lines = new List<int> { 0 };
        for (var i=0;i<text.Length;i++) if (text[i]=='\r') { if (i+1<text.Length&&text[i+1]=='\n') i++; lines.Add(i+1); } else if(text[i]=='\n') lines.Add(i+1);
        _lines = lines.ToArray();
        Analysis = null;
        ShaderDiagnostics = null;
    }
    public int Offset(Position p)
    {
        if (p.Line < 0 || p.Line >= _lines.Length || p.Character < 0) throw new ArgumentException("Position outside document.");
        var start = _lines[p.Line];
        var end = p.Line + 1 < _lines.Length ? _lines[p.Line + 1] - 1 : Text.Length;
        if (end > start && Text[end - 1] == '\r') end--;
        if (p.Character > end - start) throw new ArgumentException("Position outside line.");
        return start + p.Character; // LSP UTF-16 code units, including surrogate pairs.
    }
    public Position At(int offset)
    {
        offset = Math.Clamp(offset, 0, Text.Length);
        var line = Array.BinarySearch(_lines, offset); if (line < 0) line = ~line - 1;
        return new(line, offset - _lines[line]);
    }
    public TextRange Range(int start, int length) => new(At(start), At(start + length));
    public void Change(int version, JsonArray changes)
    {
        if (version <= Version) return;
        // Apply the whole notification atomically, including sequential incremental ranges.
        var copy = new TextDocument(Uri, Language, Text, Version);
        foreach (var change in changes)
        {
            var text = change!["text"]!.GetValue<string>();
            if (change["range"] is { } range)
            {
                var start = copy.Offset(Position.Read(range["start"]!)); var end = copy.Offset(Position.Read(range["end"]!));
                if (end < start || copy.Text.Length - (end - start) + text.Length > MaximumLength) throw new ArgumentException("Invalid edit range or size.");
                copy.Replace(copy.Text[..start] + text + copy.Text[end..], version);
            }
            else copy.Replace(text, version);
        }
        Replace(copy.Text, version);
    }
}
