using System.Text.Json.Nodes;
using System.Xml;
using System.Xml.Linq;

namespace MicroSugar.Mxui.LanguageServer;

/// <summary>Resolves saved source paths only. Never starts workspace programs or loads user assemblies.</summary>
internal static class DesignerContext
{
    internal static JsonObject Create(LanguageWorkspace workspace, string uri)
    {
        var source = new Uri(uri); if (!source.IsFile) throw new ArgumentException("Save the design document first.");
        workspace.DiscoverRoot(uri); var entry = Path.GetFullPath(source.LocalPath);
        var root = workspace.Roots.OrderByDescending(r => r.Length).FirstOrDefault(r => Inside(r, entry)) ?? throw new ArgumentException("Design source must be inside an open workspace.");
        MicroSugar.Mxui.Tools.Preview.DesignDocumentContext.CheckPath(root,entry);
        var layoutEntry=entry.EndsWith(".mxcss",StringComparison.OrdinalIgnoreCase)&&File.Exists(Path.ChangeExtension(entry,".mxaml"))?Path.ChangeExtension(entry,".mxaml"):entry;
        if(layoutEntry.EndsWith(".mxaml",StringComparison.OrdinalIgnoreCase)&&MicroSugar.Mxui.Tools.Preview.DesignDocumentContext.Kind(layoutEntry,File.ReadAllText(layoutEntry))=="layout") {
            entry=layoutEntry;var layoutFiles=new JsonArray(entry);foreach(var extension in new[]{".mxcss",".cs"}){var file=Path.ChangeExtension(entry,extension);if(File.Exists(file))layoutFiles.Add(file);}
            foreach(var file in layoutFiles.Select(n=>n!.GetValue<string>()))if(workspace.OpenDocuments.TryGetValue(new Uri(file).AbsoluteUri,out var buffer)&&File.ReadAllText(file).TrimStart('\uFEFF')!=buffer.Text.TrimStart('\uFEFF'))throw new ArgumentException("Save layout and code-behind buffers before opening design: "+file);
            return new JsonObject{{"success",true},{"kind","layout"},{"root",root},{"arguments",new JsonArray("--document",entry,"--root",root)},{"files",layoutFiles}};
        }
        JsonObject? configured = null; var basePath = root;
        for (var directory = Path.GetDirectoryName(entry); directory is not null && (directory == root || Inside(root, directory)); directory = Path.GetDirectoryName(directory)) {
            var configPath = Path.Combine(directory, ".mxui-language.json");
            if (!File.Exists(configPath)) continue;
            if (Linked(root, configPath) || new FileInfo(configPath).Length > 65536) throw new FormatException("Language configuration exceeds budget or uses a link.");
            configured = JsonNode.Parse(File.ReadAllText(configPath))?["designer"] as JsonObject;
            if (configured is null) continue; basePath = directory; break;
        }
        string Resolve(string path, bool existing) {
            var resolved = Path.GetFullPath(Path.Combine(basePath, path)); if (!Inside(root, resolved) || Linked(root, resolved)) throw new ArgumentException("Design files must stay in their workspace without links.");
            if (existing && !File.Exists(resolved)) throw new FileNotFoundException("Design source was not found.", resolved); return resolved;
        }
        if (configured?["documents"] is JsonArray documents) {
            if (documents.Count > 64) throw new ArgumentException("Too many designer document mappings.");
            var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
            var matches = documents.OfType<JsonObject>().Where(mapping => new[] { "theme", "css", "template" }.Any(key => mapping[key]?.GetValue<string>() is { Length: > 0 } path && Resolve(path, false).Equals(entry, comparison))).ToArray();
            if (matches.Length != 1) throw new ArgumentException("Select a mapped theme/stylesheet/template; designer.documents must identify exactly one design document."); configured = matches[0];
        }
        var theme = Resolve(configured?["theme"]?.GetValue<string>() ?? (entry.EndsWith(".mxaml", StringComparison.OrdinalIgnoreCase) ? entry : Path.ChangeExtension(entry, ".mxaml")), true);
        var css = Resolve(configured?["css"]?.GetValue<string>() ?? (entry.EndsWith(".mxcss", StringComparison.OrdinalIgnoreCase) ? entry : Path.ChangeExtension(theme, ".mxcss")), false);
        if (!theme.EndsWith(".mxaml", StringComparison.OrdinalIgnoreCase) || !css.EndsWith(".mxcss", StringComparison.OrdinalIgnoreCase)) throw new ArgumentException("The designer needs a ControlTheme MXAML and companion MXCSS.");
        if (new FileInfo(theme).Length > 4194304) throw new ArgumentException("Theme source exceeds budget.");
        using var reader = XmlReader.Create(theme, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = 1048576 });
        var xml = XDocument.Load(reader).Root!; if (xml.Name.LocalName is not ("ControlTheme" or "ResourceDictionary")) throw new ArgumentException("Select a ControlTheme / theme ResourceDictionary, or configure designer.theme in .mxui-language.json.");
        var arguments = new JsonArray("--theme", theme, "--css", css); var files = new JsonArray(theme, css);
        if (configured?["template"]?.GetValue<string>() is { Length: > 0 } template) { var file = Resolve(template, true); if (!file.EndsWith(".mxaml", StringComparison.OrdinalIgnoreCase)) throw new ArgumentException("Template must use MXAML."); arguments.Add("--template"); arguments.Add(file); files.Add(file); }
        else if (xml.Name.LocalName == "ControlTheme" && xml.Attribute("TemplateFactory") is not null) throw new ArgumentException("Configure designer.template for this theme's external TemplateFactory.");
        foreach (var (key, flag) in new[] { ("selector", "--selector"), ("themeKey", "--theme-key") }) if (configured?[key]?.GetValue<string>() is { Length: > 0 } value) { if (value.Length > 4096 || value.IndexOf('\0') >= 0) throw new ArgumentException("Designer option exceeds budget."); arguments.Add(flag); arguments.Add(value); }
        // Include all referenced dictionaries in the dirty-buffer guard, including
        // inactive theme branches. This does not compile or execute source code.
        var pending = new Queue<string>(files.Select(f => f!.GetValue<string>()).Where(f => f.EndsWith(".mxaml", StringComparison.OrdinalIgnoreCase)));
        var visited = new HashSet<string>(OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
        while (pending.TryDequeue(out var file)) {
            if (!visited.Add(file)) continue; if (visited.Count > 128) throw new ArgumentException("Too many referenced design dictionaries.");
            using var includeReader = XmlReader.Create(file, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = 1048576 });
            foreach (var include in XDocument.Load(includeReader).Descendants().Where(e => e.Name.LocalName == "ResourceInclude")) {
                var path = (string?)include.Attribute("Source") ?? throw new FormatException("ResourceInclude needs Source.");
                if (Uri.TryCreate(path, UriKind.Absolute, out _)) throw new ArgumentException("Design includes must be relative files.");
                var linked = Resolve(Path.Combine(Path.GetDirectoryName(file)!, path), true); if (!linked.EndsWith(".mxaml", StringComparison.OrdinalIgnoreCase)) throw new ArgumentException("Design dictionaries use MXAML.");
                pending.Enqueue(linked); if (!files.Any(f => f!.GetValue<string>() == linked)) files.Add(linked);
            }
        }
        foreach (var file in files.Select(f => f!.GetValue<string>())) {
            if (workspace.OpenDocuments.TryGetValue(new Uri(file).AbsoluteUri, out var document) && (!File.Exists(file) || File.ReadAllText(file).TrimStart('\uFEFF') != document.Text.TrimStart('\uFEFF'))) throw new ArgumentException("Save all design source buffers before opening the visual designer: " + file);
        }
        return new JsonObject { ["success"] = true, ["kind"] = "theme", ["root"] = root, ["arguments"] = arguments, ["files"] = files };
    }
    private static bool Inside(string root, string path) => path.StartsWith(Path.TrimEndingDirectorySeparator(root) + Path.DirectorySeparatorChar, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
    private static bool Linked(string root, string path) { for (var current = path; current.Length >= root.Length; current = Path.GetDirectoryName(current)!) { if ((File.Exists(current) || Directory.Exists(current)) && (File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0) return true; if (current == root) break; } return false; }
}
