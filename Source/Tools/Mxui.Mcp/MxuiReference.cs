using System.ComponentModel;
using System.Reflection;
using ModelContextProtocol.Server;

namespace MicroSugar.Mxui.Mcp;

[McpServerToolType, McpServerResourceType]
internal sealed class MxuiReference
{
    private const string ResourcePrefix = "Mxui.Reference.";
    private static readonly Assembly Source = typeof(MxuiReference).Assembly;

    private static readonly Document[] Documents =
    [
        Load("overview", "README.md", "README.md", "start getting started architecture controls platform overview 入门 概览"),
        Load("framework-guide", "framework-guide.md", "docs/framework-guide.md",
            "brush gradient image window backdrop safe area render surface webview system theme dark light pointer monitor hit test 画刷 渐变 窗口 安全区 网页 系统主题 深色 全局指针 命中测试"),
        Load("single-project", "single-project-template.md", "Source/Tools/Mxui.Templates/content/singleproject/README.md",
            "template setup scaffold sdk markup mvvm singleproject new 单工程 模板 新建"),
        Load("build", "single-project-build-commands.md", "docs/single-project-build-commands.md",
            "build platform workload runtime sdk net10 net11 android 安卓 ios 苹果 macos gtk3 gtk4 winforms winui wasm aot publish 编译 构建 发布"),
        Load("mxaml", "drawing-xaml-type-discovery.md", "docs/drawing-xaml-type-discovery.md",
            "mxaml xaml third-party custom type property xmlns namespace package discovery 第三方 属性 命名空间"),
        Load("themes", "drawing-default-styles-and-mixed-xaml.md", "docs/drawing-default-styles-and-mixed-xaml.md",
            "theme styles defaults native drawing mix popup 主题 样式 混合 原生"),
        Load("csharp-markup", "csharp-markup.md", "docs/csharp-markup.md",
            "csharp c# markup fluent ui binding layout factory csharpmarkup 绑定 工厂"),
        Load("mxcss", "drawing-css-design.md", "docs/drawing-css-design.md",
            "css mxcss stylesheet selector resource themes CSS 选择器 资源"),
        Load("user-controls", "drawing-user-control-layout.md", "docs/drawing-user-control-layout.md",
            "usercontrol layout content scene drawing custom controls 布局 自定义 控件"),
        Load("popup", "popup-capability-matrix.md", "docs/popup-capability-matrix.md",
            "popup menu flyout dropdown combobox autocomplete native scene 下拉 菜单 弹出层 弹层"),
        Load("tree-data-grid", "treedatagrid.md", "docs/treedatagrid.md",
            "treedatagrid datagrid tree grid binding hierarchy virtualization 表格 树形 虚拟化")
    ];

    private static readonly string Revision = Source.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion;

    [McpServerResource(UriTemplate = "mxui://docs/index", Name = "Mxui reference document index", MimeType = "text/markdown")]
    public static string Index() => Find();

    [McpServerTool(Name = "find_mxui_docs", ReadOnly = true, OpenWorld = false)]
    [Description("Find packaged Mxui reference documents. Omit the query to list all document IDs. Use read_mxui_doc to retrieve an excerpt.")]
    public static string Find([Description("Keywords or a short question in English or Chinese.")] string query = "")
    {
        if (query.Length > 200)
            throw new ArgumentException("Use a query of 200 characters or fewer.", nameof(query));

        if (string.IsNullOrWhiteSpace(query))
            return Header() + string.Join("\n", Documents.Select(document => Describe(document)));

        var terms = query.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        var matches = Documents.Select(document => Match(document, query, terms))
            .Where(match => match.Score > 0)
            .OrderByDescending(match => match.Score)
            .Take(5).ToArray();
        if (matches.Length == 0)
            return Header() + "No matching document. Call find_mxui_docs without a query to browse the index.";

        return Header() + string.Join("\n", matches.Select(match => Describe(match.Document) + $" (suggested startLine {match.StartLine})"));
    }

    [McpServerTool(Name = "read_mxui_doc", ReadOnly = true, OpenWorld = false)]
    [Description("Read a line range from a packaged Mxui reference document and return the version and source path.")]
    public static string Read(
        [Description("Document ID returned by find_mxui_docs, such as build or popup.")] string id,
        [Description("First line, counted from 1.")] int startLine = 1,
        [Description("Number of lines, from 1 through 100.")] int lineCount = 60)
    {
        var document = Documents.FirstOrDefault(item => item.Id.Equals(id, StringComparison.OrdinalIgnoreCase));
        if (document is null)
            throw new ArgumentException("Unknown document ID. Call find_mxui_docs to list available IDs.", nameof(id));
        if (startLine < 1 || startLine > document.Lines.Length)
            throw new ArgumentOutOfRangeException(nameof(startLine), $"Expected a line between 1 and {document.Lines.Length}.");
        if (lineCount is < 1 or > 100)
            throw new ArgumentOutOfRangeException(nameof(lineCount), "Expected a line count between 1 and 100.");

        var count = Math.Min(lineCount, document.Lines.Length - startLine + 1);
        var endLine = startLine + count - 1;
        return Header() + $"Source: {document.Path}, lines {startLine}–{endLine} of {document.Lines.Length}\n\n"
            + string.Join("\n", document.Lines, startLine - 1, count);
    }

    private static string Header() => $"Mxui reference snapshot {Revision}\n\n";

    private static string Describe(Document document) => $"- `{document.Id}` — {document.Title} (`{document.Path}`)";

    private static MatchResult Match(Document document, string query, string[] terms)
    {
        static int CountMatches(string text, string[] terms) => terms.Count(term => text.Contains(term, StringComparison.OrdinalIgnoreCase));

        var bestLine = 0;
        var bestHits = 0;
        for (var index = 0; index < document.Lines.Length; index++)
        {
            var hits = CountMatches(document.Lines[index], terms);
            if (hits <= bestHits)
                continue;

            bestHits = hits;
            bestLine = index;
        }

        var metadata = $"{document.Id} {document.Title} {document.Keywords}";
        var matchedKeywords = document.Keywords.Split(' ').Count(keyword => query.Contains(keyword, StringComparison.OrdinalIgnoreCase));
        var score = Math.Max(CountMatches(metadata, terms), matchedKeywords) * 3 + bestHits;
        return new(document, score, Math.Max(1, bestLine - 3));
    }

    private static Document Load(string id, string resource, string path, string keywords)
    {
        using var stream = Source.GetManifestResourceStream(ResourcePrefix + resource)
            ?? throw new InvalidOperationException($"Missing Mxui reference document {resource}.");
        using var reader = new StreamReader(stream);
        var lines = reader.ReadToEnd().ReplaceLineEndings("\n").TrimEnd('\n').Split('\n');
        var title = lines.FirstOrDefault(line => line.StartsWith("# ", StringComparison.Ordinal))?[2..] ?? id;
        return new(id, title, path, keywords, lines);
    }

    private sealed record Document(string Id, string Title, string Path, string Keywords, string[] Lines);
    private sealed record MatchResult(Document Document, int Score, int StartLine);
}
