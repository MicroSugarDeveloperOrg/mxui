using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using MicroSugar.Mxui.Drawing.Css.Compiler;
namespace MicroSugar.Mxui.LanguageServer;

public sealed partial class LanguageFeatures
{
    private static DrawingXamlBindingExpression? ParseBinding(string value)
    { try { return DrawingXamlObjectCompiler.ParseBindingExpression(value); } catch(Exception error) when(error is FormatException or ArgumentException) { return null; } }
    private static int NameScope(Analysis analysis,int offset) => analysis.Elements.Where(e=>e.Start<=offset&&offset<e.ScopeEnd&&e.Name.Split(':').Last() is "ControlTemplate" or "DataTemplate" or "TreeDataTemplate" or "ItemsPanelTemplate").Select(e=>e.Start).DefaultIfEmpty(-1).Max();
    private string? BindingSourceOwner(Analysis analysis, int offset, string value, ElementContext element)
    {
        var binding=ParseBinding(System.Net.WebUtility.HtmlDecode(value));if(binding is null)return null;
        if(binding.ElementName is { } name)
        {
            var sources=analysis.Declarations.Where(d=>d.Kind=="element"&&d.Name==name&&NameScope(analysis,d.Start)==NameScope(analysis,offset)).Select(d=>analysis.Elements.Last(e=>e.Start<=d.Start&&d.Start<e.End)).Take(2).ToArray();
            return sources.Length==1?ResolveModel(sources[0].Name,sources[0]):null;
        }
        if(binding.ResourceSourceKey is { } key)
        {
            var declarations=(_activeDocument is null?workspace.Documents():ScopedDocuments(_activeDocument)).SelectMany(doc=>workspace.Analyze(doc).Declarations.Where(d=>d.Kind=="resource"&&d.Name==key).Select(d=>(Analysis:workspace.Analyze(doc),Declaration:d))).Take(2).ToArray();
            if(declarations.Length!=1)return null;var source=declarations[0];var resource=source.Analysis.Elements.LastOrDefault(e=>e.Start<=source.Declaration.Start&&source.Declaration.Start<e.End);
            return resource is null?null:ResolveModel(resource.Name,resource);
        }
        if(binding.StaticSourceMember is { } staticSource)
        {
            var dot=staticSource.LastIndexOf('.');if(dot<1)return null;var owner=ResolveModel(staticSource[..dot],element);
            return owner is not null&&Model.StaticMember(owner,staticSource[(dot+1)..])?.Type is { } result?ResolveModel(result,null):null;
        } // inspect declared types only; never invoke a getter or factory
        if(binding.RelativeSource=="TemplatedParent")return TemplateOwner(analysis,offset);
        if(binding.AncestorType is { } ancestor)return ResolveModel(ancestor,element);
        if(binding.RelativeSource=="Self")return ResolveModel(element.Name,element);
        foreach(var scope in Scopes(analysis,offset))
        {
            var type=scope.Values.FirstOrDefault(v=>v.Key.EndsWith(":DataType",StringComparison.Ordinal)&&scope.Prefixes.GetValueOrDefault(v.Key.Split(':')[0])=="http://schemas.microsoft.com/winfx/2006/xaml").Value;
            if(type is null&&scope.Name.EndsWith("DataTemplate",StringComparison.Ordinal))scope.Values.TryGetValue("DataType",out type);
            if(type is not null)return ResolveModel(type,scope);
        }
        return null;
    }
    private sealed record BindingSpan(string Value,int Start,int Length,int[]? Map,string Path,int PathStart)
    { internal int Source(int index)=>Start+(Map?[index]??index); }
    private static BindingSpan? BindingAt(TextDocument document,Analysis analysis,int offset)
    {
        var token=analysis.Tokens.FirstOrDefault(t=>t.Kind=="string"&&t.Start<offset&&offset<=t.Start+t.Length);
        if(token is null)return null;var quoted=token.Length>1&&document.Text[token.Start+token.Length-1]==document.Text[token.Start];var raw=document.Text.Substring(token.Start+1,Math.Max(0,token.Length-(quoted?2:1)));var (value,map)=StyleClassNavigation.Decode(raw);
        if(!value.StartsWith("{Binding",StringComparison.Ordinal))return null;
        // Locate the path clause without matching nested StringFormat/Converter values.
        var start=8;while(start<value.Length&&(char.IsWhiteSpace(value[start])||value[start]==','))start++;
        var clauses=new List<(int Start,int End)>();int clause=start,depth=0;char quote='\0';
        for(int i=start;i<value.Length;i++)
        {var c=value[i];if(quote!='\0'){if(c=='\\')i++;else if(c==quote)quote='\0';continue;}if(c is '\'' or '"'){quote=c;continue;}if(c is '{' or '[')depth++;else if(c is '}' or ']'){if(depth==0){clauses.Add((clause,i));break;}depth--;}else if(c==','&&depth==0){clauses.Add((clause,i));clause=i+1;}}
        if(clauses.Count==0)clauses.Add((start,value.Length));
        foreach(var (a,b) in clauses)
        {
            var part=value[a..b];var named=Regex.Match(part,@"^\s*Path\s*=\s*",RegexOptions.CultureInvariant,TimeSpan.FromMilliseconds(50));
            if(!named.Success&&(a!=start||Regex.IsMatch(part,@"^\s*\w+\s*=",RegexOptions.CultureInvariant,TimeSpan.FromMilliseconds(50))))continue;
            var ps=a+(named.Success?named.Length:part.Length-part.TrimStart().Length);var end=b;while(end>ps&&char.IsWhiteSpace(value[end-1]))end--;
            if(ps<end&&value[ps] is '\'' or '"'){ps++;end--;}
            if(ps<end&&value[ps]=='!')ps++;
            if(ps<end&&(value[ps]=='#'||value[ps]=='$'))
            {var dot=value.IndexOf('.',ps,end-ps);if(dot<0)return null;ps=dot+1;}
            return new(value,token.Start+1,raw.Length,map,value[ps..end],ps);
        }
        return null;
    }
    private CSharpModel.Symbol? StepMember(string? owner,DrawingBindingPathSyntax.Step step)
    {
        if(!step.IsIndexer)return Members(owner).FirstOrDefault(m=>m.Kind is "property" or "field"&&m.Id.Split('.').Last()==step.Name);
        var key=step.Index!.Trim();var number=key.Length>0&&char.IsDigit(key[0]);
        return Members(owner).FirstOrDefault(m=>m.IndexType is { } type&&(number?type is "int" or "System.Int32":type is "string" or "System.String"));
    }
    private CSharpModel.Symbol? BindingMember(TextDocument document,int offset)
    {
        if(document.Language=="mxui-css")return null;var analysis=workspace.Analyze(document);var span=BindingAt(document,analysis,offset);
        var element=analysis.Elements.LastOrDefault(e=>e.Start<=offset&&offset<=e.End);if(span is null||element is null)return null;
        if(offset<span.Source(span.PathStart)||offset>span.Source(span.PathStart+span.Path.Length))return null;
        var owner=BindingSourceOwner(analysis,offset,span.Value,element);int cursor=0;
        try
        {
            foreach(var step in DrawingBindingPathSyntax.Parse(span.Path))
            {
                while(cursor<span.Path.Length&&(span.Path[cursor]=='.'||char.IsWhiteSpace(span.Path[cursor])))cursor++;
                var end=StepEnd(span.Path,cursor,step);
                var member=StepMember(owner,step);if(offset<=span.Source(span.PathStart+end))return member;
                owner=member?.Type is { } next?ResolveModel(next,null,member.Id[..member.Id.LastIndexOf('.')]):null;cursor=end;
            }
        }catch(FormatException) { }
        return null;
    }
    private IEnumerable<Suggestion>? BindingCandidates(TextDocument document,Analysis analysis,int offset,out int start)
    {
        start=offset;var span=BindingAt(document,analysis,offset);var element=analysis.Elements.LastOrDefault(e=>e.Start<=offset&&offset<=e.End);
        if(span is null||element is null)return null;
        var cursor=0;while(cursor<span.Path.Length&&span.Source(span.PathStart+cursor)<offset)cursor++;
        if(offset<span.Source(span.PathStart)||offset>span.Source(span.PathStart+span.Path.Length))return null;
        int word=cursor;while(word>0&&(char.IsLetterOrDigit(span.Path[word-1])||span.Path[word-1]=='_'))word--;
        var prefix=span.Path[..word].TrimEnd('.');var patched=span.Value[..(span.PathStart+word)]+"MxuiMember"+span.Value[(span.PathStart+cursor)..];if(!patched.EndsWith('}'))patched+="}";
        var owner=BindingSourceOwner(analysis,offset,patched,element);
        try{foreach(var step in prefix.Length==0?[]:DrawingBindingPathSyntax.Parse(prefix)){var member=StepMember(owner,step);owner=member?.Type is { } next?ResolveModel(next,null,member.Id[..member.Id.LastIndexOf('.')]):null;}}catch(FormatException){return null;}
        if(!span.Path.Contains('[')&&span.Map is null){start=span.Source(span.PathStart);var lead=span.Path[..word];return owner is null?null:Properties(owner).Select(p=>p with{Label=lead+p.Label});}
        start=span.Source(span.PathStart+word);return owner is null?null:Properties(owner);
    }
    private static int StepEnd(string path,int start,DrawingBindingPathSyntax.Step step)
    {
        if(!step.IsIndexer)return start+step.Name.Length;char quote='\0';
        for(int i=start+1;i<path.Length;i++){var c=path[i];if(quote!='\0'){if(c=='\\')i++;else if(c==quote)quote='\0';}else if(c is '\'' or '"')quote=c;else if(c==']')return i+1;}
        return path.Length;
    }
    internal (Issue Issue,string[] Candidates)[] BindingChecks(TextDocument document)
    {
        Context(document);if(document.Language=="mxui-css")return [];var result=new List<(Issue,string[])>();var analysis=workspace.Analyze(document);
        foreach(var token in analysis.Tokens.Where(t=>t.Kind=="string"&&t.Length>10).Take(10000))
        {
            var raw=document.Text.Substring(token.Start+1,token.Length-2);var value=System.Net.WebUtility.HtmlDecode(raw);
            if(!value.StartsWith("{Binding",StringComparison.Ordinal)||!value.EndsWith('}'))continue;
            DrawingXamlBindingExpression binding;bool attached;
            // The compiler reads (owner:Type.Property) on Self and Ancestor as one attached property and reports a wrong one.
            try{binding=DrawingXamlObjectCompiler.ParseBindingExpression(value);attached=binding.RelativeSource is "Self" or "Ancestor"&&Regex.IsMatch(binding.Path,@"^\((?:[\w.-]+:)?\w+\.\w+\)$",RegexOptions.CultureInvariant,TimeSpan.FromMilliseconds(50));if(binding.Path!="."&&!attached)DrawingBindingPathSyntax.Parse(binding.Path);}
            catch(FormatException error){result.Add((new(token.Start+1,token.Length-2,"MXUIL1010",error.Message.Length>500?error.Message[..500]:error.Message,2),[]));continue;}
            if(attached)continue;
            var span=BindingAt(document,analysis,token.Start+2);var element=analysis.Elements.LastOrDefault(e=>e.Start<=token.Start&&token.Start<e.End);if(span is null||element is null||binding.Path==".")continue;
            var owner=BindingSourceOwner(analysis,token.Start,span.Value,element);if(owner is null)continue;int cursor=0;
            foreach(var step in DrawingBindingPathSyntax.Parse(binding.Path))
            {
                while(cursor<span.Path.Length&&(span.Path[cursor]=='.'||char.IsWhiteSpace(span.Path[cursor])))cursor++;var end=StepEnd(span.Path,cursor,step);
                var member=StepMember(owner,step);
                if(member is null)
                {
                    if(!step.IsIndexer&&Members(owner).Any())result.Add((new(span.Source(span.PathStart+cursor),span.Source(span.PathStart+end)-span.Source(span.PathStart+cursor),"MXUIL1011","No public binding member '"+step.Name+"' on '"+owner+"'.",2),Properties(owner).Select(p=>p.Label).ToArray()));
                    break;
                }
                owner=member.Type is { } next?ResolveModel(next,null,member.Id[..member.Id.LastIndexOf('.')]):null;if(owner is null)break;cursor=end;
            }
            if(result.Count>=100)break;
        }
        return result.ToArray();
    }
    private JsonArray BindingLocations(CSharpModel.Symbol member)
    {var result=Model.Find(member.Id);return result.Count==0?workspace.Sources.Find(member.Id,workspace.Roots):result;}
}
