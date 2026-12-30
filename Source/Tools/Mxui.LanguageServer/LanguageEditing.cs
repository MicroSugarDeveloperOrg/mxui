using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
namespace MicroSugar.Mxui.LanguageServer;

/// <summary>Source-only refactoring. Returns editor transactions; never writes source files.</summary>
internal sealed class LanguageEditing(LanguageWorkspace workspace)
{
    private sealed record Occurrence(TextDocument Document,string Kind,string Name,int Start,int Length,bool Declaration);
    private static bool Identifier(string value)=>Regex.IsMatch(value,@"^[A-Za-z_][A-Za-z0-9_.-]*$",RegexOptions.CultureInvariant,TimeSpan.FromMilliseconds(50));
    private Occurrence[] Occurrences(IEnumerable<TextDocument> documents)=>documents.SelectMany(doc=>workspace.Analyze(doc).Declarations.Select(d=>new Occurrence(doc,d.Kind,d.Name,d.Start,d.Length,true)).Concat(workspace.Analyze(doc).References.Select(d=>new Occurrence(doc,d.Kind,d.Name,d.Start,d.Length,false)))).DistinctBy(o=>(o.Document.Uri,o.Kind,o.Start,o.Length)).ToArray();
    private Occurrence Target(TextDocument doc,Position position)
    {
        var at=doc.Offset(position);return Occurrences([doc]).Where(o=>o.Start<=at&&at<o.Start+o.Length).OrderBy(o=>o.Length).FirstOrDefault()??throw new ArgumentException("Rename supports resource keys, element names, style classes and CSS variables. C# symbols belong to the C# language service.");
    }
    internal JsonObject Prepare(TextDocument doc,Position position)
    {var target=Target(doc,position);return Json.Object("range",doc.Range(target.Start,target.Length).ToJson(),"placeholder",target.Name);}
    internal JsonObject Rename(TextDocument doc,Position position,string name)
    {
        var target=Target(doc,position);if(target.Kind=="variable"? !name.StartsWith("--",StringComparison.Ordinal)||!Identifier(name[2..]):!Identifier(name))throw new ArgumentException("The new name is not a supported source identifier.");
        if(target.Kind=="element"&&(name.Contains('.')||name.Contains('-')))throw new ArgumentException("Element names must be identifiers.");
        var documents=FreshDocuments(doc);var scope=workspace.Scope(doc);if(scope.Projects.Count>0&&workspace.ModelIndexIncomplete)throw new ArgumentException("The C# source index is incomplete. Narrow the workspace before a safe cross-file rename.");if(scope.Error is not null)throw new ArgumentException(scope.Error);
        var projects=new HashSet<string>(scope.Projects,StringComparer.OrdinalIgnoreCase);
        // Include consumers of a shared project as well as its dependencies.
        if(projects.Count>0)
        {
            // Reuse the graph only for this request. Project files may change between edits.
            var directories = new Dictionary<string, ProjectScope>(StringComparer.Ordinal);
            var indexed = documents.Select(d => (Document: d, Scope: scope.ForRename(d, directories))).ToArray();
            bool changed;
            do
            {
                changed = false;
                foreach (var (_, next) in indexed)
                {
                    if (!next.Projects.Overlaps(projects)) continue;
                    if (next.Error is not null) throw new ArgumentException(next.Error);
                    foreach (var project in next.Projects) changed |= projects.Add(project);
                }
            } while (changed);
            documents = indexed.Where(item => item.Scope.Projects.Overlaps(projects))
                .Select(item => item.Document).ToArray();
        }
        else documents=documents.Where(d=>scope.ContainsPath(d.Uri)).ToArray();
        var all=Occurrences(documents);var candidates=all.Where(o=>o.Kind==target.Kind&&o.Name==target.Name).ToArray();
        if(target.Kind=="element")
        {
            var analysis=workspace.Analyze(doc);var namescope=Scope(analysis,target.Start);
            candidates=candidates.Where(o=>DocumentUris.Instance.Equals(o.Document.Uri, doc.Uri)&&Scope(analysis,o.Start)==namescope).ToArray();
        }
        var definitions=candidates.Count(o=>o.Declaration);
        if(definitions==0||target.Kind!="style-class"&&definitions!=1)throw new ArgumentException("The symbol is unresolved or has shadowed / ambiguous definitions. Rename was not applied.");
        if(name==target.Name)return Plan([]);
        if(all.Any(o=>o.Declaration&&o.Kind==target.Kind&&o.Name==name&&(target.Kind!="element"||DocumentUris.Instance.Equals(o.Document.Uri, doc.Uri)&&Scope(workspace.Analyze(doc),o.Start)==Scope(workspace.Analyze(doc),target.Start))))throw new ArgumentException("The destination name already exists.");
        if(target.Kind is "element" or "resource" or "style-class")
            foreach(var source in workspace.ProjectModel.SourceTexts.Where(p=>projects.Count==0||projects.Any(project=>LanguageWorkspace.Inside(Path.GetDirectoryName(project)!,p.Key))))
            {
                if(!File.Exists(source.Key)||new FileInfo(source.Key).Length>TextDocument.MaximumLength||File.ReadAllText(source.Key)!=source.Value)throw new ArgumentException("C# source changed before refactoring. Wait for the project index to refresh and retry.");
                if(target.Kind=="element"&&CSharpModel.UsesIdentifier(source.Value,target.Name)||Regex.IsMatch(source.Value,"[\"']"+Regex.Escape(target.Name)+"[\"']",RegexOptions.CultureInvariant,TimeSpan.FromMilliseconds(100)))throw new ArgumentException("C# source references this name. Use a reviewed cross-language refactor; markup rename cannot safely rewrite it.");
            }
        return Plan(candidates.Select(o=>(o.Document,o.Start,o.Length,name)));
    }
    private static int Scope(Analysis analysis,int at)=>analysis.Elements.Where(e=>e.Start<=at&&at<e.ScopeEnd&&e.Name.Split(':').Last() is "ControlTemplate" or "DataTemplate" or "TreeDataTemplate" or "ItemsPanelTemplate").Select(e=>e.Start).DefaultIfEmpty(-1).Max();
    private TextDocument[] FreshDocuments(TextDocument current)
    {
        var indexed=new List<TextDocument>();var count=0;long size=0;var visited=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(var root in workspace.Roots)
        {
            var pending=new Stack<string>();pending.Push(root);
            while(pending.TryPop(out var directory))
            {
                if(!visited.Add(directory))continue;if(visited.Count>8192)throw new ArgumentException("Workspace inspection budget exceeded; no edits were produced.");
                foreach(var path in Directory.EnumerateFiles(directory).Where(p=>Path.GetExtension(p).ToLowerInvariant() is ".mxaml" or ".mxcss"))
                {
                    if(LanguageWorkspace.HasLink(root,path))throw new ArgumentException("Linked sources cannot be safely renamed.");
                    if(++count>LanguageWorkspace.MaximumWorkspaceFiles||new FileInfo(path).Length>TextDocument.MaximumLength)throw new ArgumentException("Workspace inspection budget exceeded; no edits were produced.");
                    var uri=new Uri(Path.GetFullPath(path)).AbsoluteUri;var document=workspace.OpenDocuments.GetValueOrDefault(uri)??new(uri,path.EndsWith(".mxcss",StringComparison.OrdinalIgnoreCase)?"mxui-css":"mxui-xaml",File.ReadAllText(path));
                    size+=document.Text.Length;if(size>32L*TextDocument.MaximumLength)throw new ArgumentException("Workspace inspection budget exceeded; no edits were produced.");indexed.Add(document);
                }
                foreach(var child in Directory.EnumerateDirectories(directory))if(Path.GetFileName(child) is not (".git" or ".vs" or "Binary" or "bin" or "obj" or "node_modules" or ".idea")&&!LanguageWorkspace.HasLink(root,child))pending.Push(child);
            }
        }
        indexed.RemoveAll(d=>DocumentUris.Instance.Equals(d.Uri, current.Uri));indexed.Add(current);
        foreach(var doc in workspace.OpenMarkupDocuments)if(indexed.All(d=>!DocumentUris.Instance.Equals(d.Uri, doc.Uri)))indexed.Add(doc);
        if(indexed.Any(d=>workspace.Analyze(d).Tokens.Count>=100000||workspace.Analyze(d).Issues.Any(i=>i.Code=="MXUIL1001")))throw new ArgumentException("Fix markup syntax errors before workspace rename.");
        return indexed.ToArray();
    }
    internal JsonArray Actions(TextDocument doc,TextRange range)
    {
        var result=new JsonArray();var analysis=workspace.Analyze(doc);var start=doc.Offset(range.Start);var end=doc.Offset(range.End);
        var checks=new LanguageFeatures(workspace).BindingChecks(doc);
        foreach(var issue in analysis.Issues.Concat(checks.Select(c=>c.Issue)).Where(i=>i.Code is "MXUIL1003" or "MXUIL1011"&&i.Start<=end&&i.Start+i.Length>=start))
        {
            var word=doc.Text.Substring(issue.Start,issue.Length);IEnumerable<string> names;
            if(issue.Code=="MXUIL1011")names=checks.First(c=>c.Issue==issue).Candidates;
            else if(doc.Language=="mxui-css")names=workspace.Catalog.Properties.Keys;
            else{var owner=analysis.Elements.LastOrDefault(e=>e.Start<=issue.Start&&issue.Start<e.End);names=owner is null?[]:workspace.Catalog.Resolve(owner.Name,owner.Prefixes)?.Properties.AsEnumerable()??[];}
            var best=names.Distinct().Select(n=>(Name:n,Cost:Distance(word,n))).Where(n=>n.Cost<=2).OrderBy(n=>n.Cost).ThenBy(n=>n.Name,StringComparer.Ordinal).Take(2).ToArray();
            if(best.Length==0||best.Length==2&&best[0].Cost==best[1].Cost)continue;
            var plan=Plan([(doc,issue.Start,issue.Length,best[0].Name)]);
            result.Add(Json.Object("title","Change to '"+best[0].Name+"'","kind","quickfix","isPreferred",true,"edit",plan["edit"]!.DeepClone(),"data",Json.Object("mxuiSnapshots",plan["snapshots"]!.DeepClone())));
        }
        return result;
    }
    private static int Distance(string a,string b)
    {if(Math.Abs(a.Length-b.Length)>2)return 3;var prev=Enumerable.Range(0,b.Length+1).ToArray();for(int i=0;i<a.Length;i++){var row=new int[b.Length+1];row[0]=i+1;for(int j=0;j<b.Length;j++)row[j+1]=Math.Min(Math.Min(row[j]+1,prev[j+1]+1),prev[j]+(a[i]==b[j]?0:1));prev=row;}return prev[b.Length];}
    internal JsonObject Plan(IEnumerable<(TextDocument Document,int Start,int Length,string Text)> changes)
    {
        var edits=new JsonArray();var snapshots=new JsonArray();var groups=changes.GroupBy(c=>c.Document.Uri, DocumentUris.Instance).ToArray();if(groups.Length>64)throw new ArgumentException("Refactoring exceeds 64 source files; narrow the workspace.");
        foreach(var group in groups)
        {
            var doc=group.First().Document;var ordered=group.OrderBy(c=>c.Start).DistinctBy(c=>(c.Start,c.Length,c.Text)).ToArray();int end=-1;
            foreach(var c in ordered){if(c.Start<end)throw new ArgumentException("Refactoring produced overlapping changes.");end=c.Start+c.Length;}
            var uri=new Uri(doc.Uri);if(!uri.IsFile||!workspace.Roots.Any(root=>LanguageWorkspace.Inside(root,DocumentUris.LocalPath(uri))&&!LanguageWorkspace.HasLink(root,DocumentUris.LocalPath(uri))))throw new ArgumentException("Refactoring needs a trusted workspace file.");
            if(File.Exists(DocumentUris.LocalPath(uri))&&(File.GetAttributes(DocumentUris.LocalPath(uri))&FileAttributes.ReadOnly)!=0)throw new ArgumentException("A target source file is read-only.");
            var open=workspace.OpenDocuments.ContainsKey(doc.Uri);
            if(!open&&(!File.Exists(DocumentUris.LocalPath(uri))||File.ReadAllText(DocumentUris.LocalPath(uri))!=doc.Text))throw new ArgumentException("A source file changed during refactoring. Try again.");
            edits.Add(Json.Object("textDocument",Json.Object("uri",doc.Uri,"version",open?Json.Node(doc.Version):null),"edits",Json.Array(ordered.Select(c=>(JsonNode)Json.Object("range",doc.Range(c.Start,c.Length).ToJson(),"newText",c.Text)))));
            snapshots.Add(Json.Object("uri",doc.Uri,"text",doc.Text));
        }
        return Json.Object("edit",Json.Object("documentChanges",edits),"snapshots",snapshots);
    }
}
