using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
namespace MicroSugar.Mxui.LanguageServer;
public sealed partial class CSharpModel
{
    private readonly Dictionary<string,string> _sourceTexts=new(StringComparer.OrdinalIgnoreCase);
    internal IReadOnlyDictionary<string,string> SourceTexts=>_sourceTexts;
    private CSharpCompilation? _compilation;
    private string[] _referencePaths = [];
    internal bool ReferenceContextComplete { get; set; } = true;
    private (string Path, long Length, DateTime Stamp)[] _referenceStamps = [];
    internal bool ReferencesAreCurrent => _referenceStamps.All(value => File.Exists(value.Path) && new FileInfo(value.Path) is var info && info.Length == value.Length && info.LastWriteTimeUtc == value.Stamp);
    internal void SetReferences(IEnumerable<string> paths)
    { _referencePaths = paths.Distinct(StringComparer.OrdinalIgnoreCase).ToArray(); _referenceStamps = _referencePaths.Select(path => { var info = new FileInfo(path); return (path, info.Length, info.LastWriteTimeUtc); }).ToArray(); _compilation = null; _semanticTypes.Clear(); }
    internal IEnumerable<(string Xml, string Clr)> XmlNamespaces()
    {
        _ = SemanticType("System.Object"); if (_compilation is null) yield break;
        var assemblies = _compilation.References.Where(reference => reference.Display is null || _referencePaths.Contains(reference.Display, StringComparer.OrdinalIgnoreCase))
            .Select(reference => _compilation.GetAssemblyOrModuleSymbol(reference)).OfType<IAssemblySymbol>().Prepend(_compilation.Assembly);
        foreach (var attribute in assemblies.SelectMany(assembly => assembly.GetAttributes()))
            if (attribute.AttributeClass?.Name == "XmlnsDefinitionAttribute" && attribute.ConstructorArguments is { Length: >= 2 } values && values[0].Value is string xml && values[1].Value is string clr && xml.Length <= 4096 && clr.Length <= 1024)
                yield return (xml, clr);
    }
    internal IEnumerable<Symbol> NamespaceTypes(string ns)
    {
        _ = SemanticType("System.Object"); if (_compilation is null) yield break;
        INamespaceSymbol current = _compilation.GlobalNamespace;
        foreach (var name in ns.Split('.')) { var next = current.GetNamespaceMembers().FirstOrDefault(value => value.Name == name); if (next is null) yield break; current = next; }
        foreach (var type in current.GetTypeMembers().Where(type => type.DeclaredAccessibility == Accessibility.Public && type.Arity == 0).Take(512))
            yield return new(Identity(type), "type", null, []);
    }
    private readonly Dictionary<string,ITypeSymbol> _semanticTypes=new(StringComparer.Ordinal);
    private static readonly Lazy<MetadataReference[]> PlatformReferences=new(()=>((string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")??"").Split(Path.PathSeparator,StringSplitOptions.RemoveEmptyEntries).Distinct(StringComparer.OrdinalIgnoreCase).Select(path=>MetadataReference.CreateFromFile(path)).ToArray());
    private static string NormalizeType(string name)=>name.Replace("global::","",StringComparison.Ordinal).TrimEnd('?');
    private static string Identity(ISymbol symbol)
    {
        if(symbol is IArrayTypeSymbol array)return Identity(array.ElementType)+"["+new string(',',array.Rank-1)+"]";
        if(symbol is ITypeSymbol type)return type.ContainingType is { } parent?Identity(parent)+"."+type.Name:(type.ContainingNamespace is {IsGlobalNamespace:false} ns?ns.ToDisplayString()+".":"")+type.Name;
        return Identity(symbol.ContainingType.OriginalDefinition)+"."+(symbol is IPropertySymbol {IsIndexer:true}?"Item":symbol.Name);
    }
    private string Remember(ITypeSymbol type)
    {var name=NormalizeType(type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat));_semanticTypes[name]=type;return name;}
    private ITypeSymbol? SemanticType(string name)
    {
        name=NormalizeType(name);if(_semanticTypes.TryGetValue(name,out var remembered))return remembered;if(_sourceTexts.Count==0&&_referencePaths.Length==0)return null;
        if(_compilation is null)
        {
            var trees=_sourceTexts.Select(pair=>CSharpSyntaxTree.ParseText(pair.Value,new CSharpParseOptions(LanguageVersion.Preview),pair.Key));
            var names = _referencePaths.Select(Path.GetFileNameWithoutExtension).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var references = PlatformReferences.Value.Where(reference => reference.Display is null || !names.Contains(Path.GetFileNameWithoutExtension(reference.Display))).ToList();
            foreach (var path in _referencePaths)
                try { references.Add(MetadataReference.CreateFromImage(File.ReadAllBytes(path))); }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException or BadImageFormatException) { ReferenceContextComplete = false; }
            _compilation=CSharpCompilation.Create("MxuiEditorModel",trees,references,new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
            var ambiguous=new HashSet<string>(StringComparer.Ordinal);
            foreach(var tree in _compilation.SyntaxTrees)
            {
                var model=_compilation.GetSemanticModel(tree);
                foreach(var node in tree.GetRoot().DescendantNodes().OfType<BaseTypeDeclarationSyntax>())if(model.GetDeclaredSymbol(node) is INamedTypeSymbol declared)
                {var key=Identity(declared);if(ambiguous.Contains(key))continue;if(!_semanticTypes.TryGetValue(key,out var previous)||SymbolEqualityComparer.Default.Equals(previous,declared))_semanticTypes[key]=declared;else { _semanticTypes.Remove(key);ambiguous.Add(key); }}
            }
        }
        if(_semanticTypes.TryGetValue(name,out remembered))return remembered;
        return _compilation.GetTypeByMetadataName(name);
    }
    private IEnumerable<Symbol> SemanticMembers(ITypeSymbol type)
    {
        if(type is IArrayTypeSymbol array){yield return new(Identity(array)+".Item","property",Remember(array.ElementType),[]){IndexType="int"};yield break;}
        var queue=new Queue<ITypeSymbol>();queue.Enqueue(type);var visited=new HashSet<ITypeSymbol>(SymbolEqualityComparer.Default);var names=new HashSet<string>(StringComparer.Ordinal);
        while(queue.TryDequeue(out var current)&&visited.Count<64)
        {
            if(!visited.Add(current))continue;
            foreach(var member in current.GetMembers())
            {
                if(member.DeclaredAccessibility!=Accessibility.Public||member.IsStatic&&member is not IFieldSymbol{ContainingType.TypeKind:TypeKind.Enum})continue;
                var value=member switch{IPropertySymbol property=>property.Type,IFieldSymbol field=>field.Type,IMethodSymbol {MethodKind:MethodKind.Ordinary} method=>method.ReturnType,_=>null};
                if(value is null)continue;
                var key=member is IPropertySymbol {IsIndexer:true,Parameters.Length:1} indexer?Remember(indexer.Parameters[0].Type):null;
                if(member is IPropertySymbol {IsIndexer:true}&&key is not ("int" or "string" or "System.Int32" or "System.String"))continue;
                var slot=member.Name+"/"+key;if(!names.Add(slot))continue;
                yield return new(Identity(member),member is IFieldSymbol{ContainingType.TypeKind:TypeKind.Enum}?"enumMember":member is IMethodSymbol?"method":member is IFieldSymbol?"field":"property",value.TypeKind==TypeKind.Error?null:Remember(value),[]){IndexType=key};
            }
            if(current.BaseType is { } parent)queue.Enqueue(parent);foreach(var contract in current.Interfaces)queue.Enqueue(contract);
        }
    }
    internal static bool UsesIdentifier(string source,string name)
        =>CSharpSyntaxTree.ParseText(source).GetRoot().DescendantNodes().OfType<IdentifierNameSyntax>().Any(node=>node.Identifier.ValueText==name);
    internal Symbol? StaticMember(string owner,string name)
    {
        var type=SemanticType(owner);if(type is null)return null;
        var members=type.GetMembers(name).Where(m=>m.IsStatic&&m.DeclaredAccessibility==Accessibility.Public).ToArray();if(members.Length!=1)return null;
        var result=members[0] switch{IPropertySymbol property=>property.Type,IFieldSymbol field=>field.Type,_=>null};
        return result is null||result.TypeKind==TypeKind.Error?null:new(Identity(members[0]),"property",Remember(result),[]);
    }
    internal CSharpModel Filter(Func<string,bool> include)
    {var result=new CSharpModel();result.SetFiles(_sourceTexts.Where(pair=>include(pair.Key)));return result;}
}
