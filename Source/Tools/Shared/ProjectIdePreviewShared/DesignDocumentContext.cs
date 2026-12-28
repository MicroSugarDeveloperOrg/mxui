using System.Diagnostics;
using System.Text.Json.Nodes;
using System.Xml;
using System.Xml.Linq;
namespace MicroSugar.Mxui.Tools.Preview;

// Tool-only document routing and bounded source snapshot. No application assemblies are loaded here.
internal static class DesignDocumentContext
{
    internal static XElement Xml(string source)
    { using var reader = XmlReader.Create(new StringReader(source.TrimStart('\uFEFF')), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = 1048576 }); return XDocument.Load(reader, LoadOptions.SetLineInfo).Root ?? throw new FormatException("An MXAML root is required."); }
    internal static string Kind(string file, string source)
    {
        if (file.EndsWith(".mxcss", StringComparison.OrdinalIgnoreCase)) return "theme";
        var root = Xml(source); return root.Name.LocalName is "ControlTheme" or "ControlTemplate" or "Styles" or "Style" or "ResourceDictionary" or "DataTemplate" or "ItemsPanelTemplate" ? "theme" : "layout";
    }
    internal static bool Native(string source) => Xml(source).Name.LocalName is "Window" or "UserControl";
    internal static bool Inside(string root, string file) => Path.GetRelativePath(root, file) is var relative && !Path.IsPathRooted(relative) && relative != ".." && !relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal);
    internal static void CheckPath(string root, string file)
    {
        if (!Inside(root, file)) throw new ArgumentException($"Design input {file} is outside the workspace {root}. Open a workspace folder that contains it.");
        for (var p = file; !string.IsNullOrEmpty(p) && !p.Equals(root, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal); p = Path.GetDirectoryName(p)!)
            if ((File.Exists(p) || Directory.Exists(p)) && (File.GetAttributes(p) & FileAttributes.ReparsePoint) != 0) throw new ArgumentException($"Design inputs cannot use filesystem links: {p}");
    }
    internal static string? Project(string entry, string root)
    {
        for (var folder = Path.GetDirectoryName(entry); folder is not null && (folder == root || Inside(root, folder)); folder = Path.GetDirectoryName(folder))
        {
            var projects = Directory.GetFiles(folder, "*.csproj"); if (projects.Length > 1) throw new ArgumentException("Multiple projects own this document; open it in a folder with one owning project."); if (projects.Length == 1) return projects[0];
        }
        return null;
    }
    internal static async Task<JsonObject> SnapshotAsync(string root, string entry, IReadOnlyDictionary<string, string>? buffers = null, CancellationToken token = default)
    {
        root = Path.GetFullPath(root); entry = Path.GetFullPath(entry); CheckPath(root, entry);
        var project = Project(entry, root); var metadata = new JsonObject();
        if (project is not null)
        {
            // Evaluate the existing metadata-only target. Do not build, restore or run the application.
            var start = new ProcessStartInfo("dotnet") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, WorkingDirectory = Path.GetDirectoryName(project)! };
            start.Environment["DOTNET_CLI_TELEMETRY_OPTOUT"] = "1";
            foreach (var argument in new[] { "msbuild", project, "-t:PrepareMxuiHotReload", "-getProperty:TargetPath,RootNamespace,MxuiTypeDiscoveryFile", "-getItem:_MxuiResourceIndexes,_MxuiCompilerMetadataIndexes,DrawingStyleSource", "-p:Configuration=Debug", "-p:BuildProjectReferences=false", "-p:MxuiAutoInvalidateRestoreCache=false", "-nologo", "-v:q", "-m:1", "-nr:false" }) start.ArgumentList.Add(argument);
            using var process = Process.Start(start) ?? throw new IOException("Cannot evaluate design project.");
            using var cancellation = token.Register(() => { try { if (!process.HasExited) process.Kill(true); } catch (InvalidOperationException) { } });
            var output = process.StandardOutput.ReadToEndAsync(token); var error = process.StandardError.ReadToEndAsync(token); await process.WaitForExitAsync(token);
            var text = await output; var stderr = await error; if (process.ExitCode != 0) throw new InvalidOperationException("Build the owning project once before opening layout design.\n" + text + stderr);
            metadata = JsonNode.Parse(text) as JsonObject ?? throw new FormatException("Invalid project design metadata.");
        }
        var entryItem = (metadata["Items"]?["DrawingStyleSource"] as JsonArray)?.FirstOrDefault(item => (item?["FullPath"]?.GetValue<string>() ?? item?["Identity"]?.GetValue<string>())?.Equals(entry, StringComparison.OrdinalIgnoreCase) == true);
        var pageCss = entryItem?["PageCss"]?.GetValue<string>(); if (!string.IsNullOrWhiteSpace(pageCss)) pageCss = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(project ?? entry)!, pageCss));
        var files = new JsonObject(); var pending = new Queue<string>(); pending.Enqueue(entry); if (!string.IsNullOrWhiteSpace(pageCss)) pending.Enqueue(pageCss); var characters = 0;
        string Read(string file) { CheckPath(root, file); var text = buffers is not null && buffers.TryGetValue(file, out var changed) ? changed : File.ReadAllText(file); if (text.Length > 1048576) throw new ArgumentException("Design source exceeds 1 Mi characters."); return text; }
        while (pending.TryDequeue(out var file))
        {
            var relative = Path.GetRelativePath(root, file); if (files.ContainsKey(relative)) continue; var source = Read(file); characters += source.Length;
            if (files.Count >= 128 || characters > 6 * 1048576) throw new ArgumentException("Design source graph exceeds its budget."); files[relative] = source;
            if (!file.EndsWith(".mxaml", StringComparison.OrdinalIgnoreCase)) continue;
            var css = Path.ChangeExtension(file, ".mxcss"); if (File.Exists(css) || buffers?.ContainsKey(css) == true) pending.Enqueue(css);
            foreach (var path in Xml(source).DescendantsAndSelf().Where(e => e.Name.LocalName is "ResourceInclude" or "StyleInclude" or "Include").Attributes("Source").Select(a => a.Value))
            {
                if (path.StartsWith("mxuires://", StringComparison.Ordinal)) continue;
                if (path.Contains("://", StringComparison.Ordinal)) throw new ArgumentException("Design includes cannot use network resources.");
                var next = Path.GetFullPath(Path.Combine(path.StartsWith('/') ? Path.GetDirectoryName(entry)! : Path.GetDirectoryName(file)!, path.TrimStart('/', '\\'))); pending.Enqueue(next);
            }
        }
        var context = metadata["Properties"]?["MxuiTypeDiscoveryFile"]?.GetValue<string>();
        var lines = context is { Length: > 0 } && File.Exists(context) ? File.ReadAllLines(context) : Array.Empty<string>();
        var references = new JsonArray(); var target = metadata["Properties"]?["TargetPath"]?.GetValue<string>();
        if (target is { Length: > 0 }) { if (!File.Exists(target)) throw new FileNotFoundException("Build this project once; its custom controls are needed for the real preview.", target); CheckPath(root, target); references.Add(target); }
        foreach (var file in lines.Where(s => s.StartsWith("R|", StringComparison.Ordinal)).Select(s => s[2..]).Where(File.Exists).Distinct(StringComparer.OrdinalIgnoreCase)) references.Add(file);
        var codeBehind = new JsonArray(); var sibling = Path.ChangeExtension(entry, ".cs"); if (File.Exists(sibling)) { codeBehind.Add(new JsonObject { { "path", sibling }, { "text", Read(sibling) } }); }
        // A partial may live in several files. Include only declarations of this root type, not the rest of the application.
        var className = (string?)Xml(files[Path.GetRelativePath(root, entry)]!.GetValue<string>()).Attribute(XName.Get("Class", "http://schemas.microsoft.com/winfx/2006/xaml"));
        if (className is not null) foreach (var file in lines.Where(s => s.StartsWith("S|", StringComparison.Ordinal)).Select(s => s[2..]).Where(File.Exists).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if(file.EndsWith("GlobalUsings.g.cs",StringComparison.OrdinalIgnoreCase)&&Inside(root,file)){codeBehind.Add(new JsonObject{{"path",file},{"text",Read(file)}});continue;}
            if (Path.GetFullPath(file).Equals(sibling, StringComparison.OrdinalIgnoreCase) || !Inside(root, file) || file.EndsWith(".g.cs", StringComparison.OrdinalIgnoreCase)) continue;
            var text = Read(file); var simple = className.Split('.').Last(); if (System.Text.RegularExpressions.Regex.IsMatch(text, @"\bpartial\s+class\s+" + System.Text.RegularExpressions.Regex.Escape(simple) + @"\b")) codeBehind.Add(new JsonObject { { "path", file }, { "text", text } });
        }
        if (codeBehind.Count > 16 || codeBehind.Sum(n => n!["text"]!.GetValue<string>().Length) > 2 * 1048576) throw new ArgumentException("Code-behind exceeds design budget.");
        JsonArray Indexes(string name) => new((metadata["Items"]?[name] as JsonArray ?? new()).Select(item => JsonValue.Create(item?["FullPath"]?.GetValue<string>() ?? item?["Identity"]?.GetValue<string>())).ToArray());
        return new JsonObject { { "root", root }, { "entry", Path.GetRelativePath(root, entry) }, { "files", files }, { "references", references }, { "codeBehind", codeBehind }, { "project", project }, { "resourceIndexes", Indexes("_MxuiResourceIndexes") }, { "metadataIndexes", Indexes("_MxuiCompilerMetadataIndexes") }, { "discovery", new JsonArray(lines.Where(s => s.StartsWith("D|", StringComparison.Ordinal) || s.StartsWith("F|", StringComparison.Ordinal)).Select(s => JsonValue.Create(s)).ToArray()) }, { "pageCss", string.IsNullOrWhiteSpace(pageCss) ? null : Path.GetRelativePath(root, pageCss) } };
    }
}
