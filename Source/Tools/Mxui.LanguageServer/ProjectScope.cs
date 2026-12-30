using System.Xml;
using System.Xml.Linq;
namespace MicroSugar.Mxui.LanguageServer;
internal sealed class ProjectScope
{
    internal readonly HashSet<string> Projects=new(StringComparer.OrdinalIgnoreCase);
    internal string? Folder;internal string? Error;
    private readonly LanguageWorkspace _workspace;
    internal ProjectScope(LanguageWorkspace workspace,string uri)
    {
        _workspace=workspace;if(!Uri.TryCreate(uri,UriKind.Absolute,out var parsed)||!parsed.IsFile){Error="Source refactoring needs a workspace file.";return;}
        var path=DocumentUris.LocalPath(parsed);var root=workspace.Roots.Where(r=>LanguageWorkspace.Inside(r,path)&&!LanguageWorkspace.HasLink(r,path)).OrderByDescending(r=>r.Length).FirstOrDefault();
        if(root is null){Error="File is outside the trusted workspace.";return;}
        Folder=root;var project=NearestProject(path);if(project is null)return;Visit(project,0);
    }
    internal ProjectScope ForRename(TextDocument document, Dictionary<string, ProjectScope> directories)
    {
        if (!Uri.TryCreate(document.Uri, UriKind.Absolute, out var uri) || !uri.IsFile)
            return _workspace.Scope(document);

        var path = DocumentUris.LocalPath(uri);
        var directory = Path.GetDirectoryName(path);
        if (directory is null) return _workspace.Scope(document);
        if (directories.TryGetValue(directory, out var cached) &&
            cached.Folder is { } root && LanguageWorkspace.Inside(root, path) &&
            !LanguageWorkspace.HasLink(root, path))
            return cached;

        var scope = _workspace.Scope(document);
        if (scope.Error is null) directories[directory] = scope;
        return scope;
    }

    // Scope objects live for a single query. Never cache the workspace trust
    // check: a linked file can have the same parent as an ordinary file.
    private readonly Dictionary<string, string[]> _projectsByDirectory = new(StringComparer.Ordinal);

    private string? NearestProject(string path)
    {
        for (var dir = Path.GetDirectoryName(path);
             dir is not null && _workspace.Roots.Any(root => LanguageWorkspace.Inside(root, dir));
             dir = Path.GetDirectoryName(dir))
        {
            if (!_projectsByDirectory.TryGetValue(dir, out var projects))
            {
                projects = Directory.EnumerateFiles(dir, "*.csproj")
                    .Concat(Directory.EnumerateFiles(dir, "*.shproj")).Take(2).ToArray();
                _projectsByDirectory.Add(dir, projects);
            }
            if (projects.Length > 1)
            {
                Error = "Several project contexts own this directory; select an unambiguous project before refactoring.";
                return null;
            }
            if (projects.Length == 1) return Path.GetFullPath(projects[0]);
        }
        return null;
    }

    private void Visit(string file,int depth)
    {
        if(Projects.Contains(file))return;if(Projects.Count>=128||depth>32){Error="Project graph exceeds its inspection budget.";return;}
        if(!_workspace.Roots.Any(root=>LanguageWorkspace.Inside(root,file)&&!LanguageWorkspace.HasLink(root,file))){Error="A project reference leaves the workspace.";return;}
        Projects.Add(file);
        try
        {
            using var reader=XmlReader.Create(file,new XmlReaderSettings{DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=TextDocument.MaximumLength});var document=XDocument.Load(reader);
            foreach(var element in document.Descendants().Where(e=>e.Name.LocalName is "ProjectReference" or "Import"))
            {
                var value=element.Attribute(element.Name.LocalName=="Import"?"Project":"Include")?.Value;if(string.IsNullOrEmpty(value))continue;
                if(value.Contains("$(",StringComparison.Ordinal)||value.IndexOfAny(['*','?'])>=0){if(element.Name.LocalName=="ProjectReference")Error="An evaluated project reference cannot be safely scoped without a build context.";continue;}
                var target=Path.GetFullPath(Path.Combine(Path.GetDirectoryName(file)!,value.Replace('\\',Path.DirectorySeparatorChar)));
                if(Path.GetExtension(target) is ".csproj" or ".shproj" or ".projitems")
                {
                    if(Path.GetExtension(target)==".projitems")target=Path.ChangeExtension(target,".shproj");
                    if(File.Exists(target))Visit(target,depth+1);else Error="A referenced project is missing; refactoring cannot prove its scope.";
                }
            }
        }
        catch(Exception error)when(error is IOException or UnauthorizedAccessException or XmlException){Error="Project scope unavailable: "+error.Message;}
    }
    internal bool ContainsPath(string path)
    {
        if(!Uri.TryCreate(path,UriKind.Absolute,out var parsed)||!parsed.IsFile)return false;var file=DocumentUris.LocalPath(parsed);
        if(!_workspace.Roots.Any(root=>LanguageWorkspace.Inside(root,file)&&!LanguageWorkspace.HasLink(root,file)))return false;
        var project=NearestProject(file);return Projects.Count==0?project is null&&Folder is not null&&LanguageWorkspace.Inside(Folder,file):project is not null&&Projects.Contains(project);
    }
}
public sealed partial class LanguageWorkspace
{
    private readonly Dictionary<string,(int Generation,CSharpModel Model)> _scopedModels=new(StringComparer.Ordinal);
    internal ProjectScope Scope(TextDocument document)=>new(this,document.Uri);
    internal CSharpModel ModelFor(TextDocument document)
    {
        var scope=Scope(document);var key=string.Join("|",scope.Projects.OrderBy(p=>p,StringComparer.Ordinal))+"/"+scope.Folder;
        if(_scopedModels.TryGetValue(key,out var entry)&&entry.Generation==ProjectModel.Generation&&entry.Model.ReferencesAreCurrent)return entry.Model;
        if(_scopedModels.Count>=16)_scopedModels.Clear();var model=scope.Error is null?ProjectModel.Filter(path=>scope.ContainsPath(new Uri(Path.GetFullPath(path)).AbsoluteUri)):new CSharpModel();
        model.ReferenceContextComplete = scope.Error is null;
        model.SetReferences(ControlReferencePaths(scope, model));
        _scopedModels[key]=(ProjectModel.Generation,model);return model;
    }
}
