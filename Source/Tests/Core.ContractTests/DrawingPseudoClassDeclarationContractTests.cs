using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>[DrawingPseudoClasses] must list exactly the literal states each type's GetStyleStates() yields.</summary>
[TestClass]
public class DrawingPseudoClassDeclarationContractTests
{
    private static string SourceRoot([System.Runtime.CompilerServices.CallerFilePath] string source = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(source)!, "..", "..", "Core"));

    [TestMethod]
    public void DeclaredPseudoClassesMatchPublishedStyleStates()
    {
        var yielded = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        foreach (var project in new[] { "Core", "Render", "DrawControls" })
            foreach (var file in Directory.EnumerateFiles(Path.Combine(SourceRoot(), project), "*.cs", SearchOption.AllDirectories))
            {
                if (file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)) continue;
                var root = CSharpSyntaxTree.ParseText(File.ReadAllText(file)).GetRoot();
                foreach (var method in root.DescendantNodes().OfType<MethodDeclarationSyntax>().Where(m => m.Identifier.Text == "GetStyleStates"))
                {
                    if (method.Parent is not ClassDeclarationSyntax owner || owner.Parent is ClassDeclarationSyntax) continue;
                    var ns = owner.Ancestors().OfType<BaseNamespaceDeclarationSyntax>().FirstOrDefault()?.Name.ToString();
                    var name = ns is null ? owner.Identifier.Text : ns + "." + owner.Identifier.Text;
                    if (!yielded.TryGetValue(name, out var states)) yielded[name] = states = new(StringComparer.Ordinal);
                    foreach (var statement in method.DescendantNodes().OfType<YieldStatementSyntax>().Where(s => s.IsKind(SyntaxKind.YieldReturnStatement)))
                        foreach (var literal in statement.Expression!.DescendantNodesAndSelf().OfType<LiteralExpressionSyntax>().Where(l => l.IsKind(SyntaxKind.StringLiteralExpression)))
                            states.Add(literal.Token.ValueText);
                }
            }
        Assert.IsTrue(yielded.Count > 30, "The scan must find the drawing controls.");

        Assembly[] assemblies = [typeof(BindableObject).Assembly, typeof(DrawingButton).Assembly];
        var types = assemblies.SelectMany(assembly => assembly.GetTypes()).Where(type => type.FullName is not null && !type.FullName.Contains('<'))
            .GroupBy(type => type.FullName!, StringComparer.Ordinal).ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);
        var problems = new List<string>();
        foreach (var (name, states) in yielded.OrderBy(pair => pair.Key, StringComparer.Ordinal))
        {
            if (!types.TryGetValue(name, out var type)) { problems.Add($"{name}: type not found"); continue; }
            var declared = type.GetCustomAttribute<DrawingPseudoClassesAttribute>(inherit: false)?.PseudoClasses.ToHashSet(StringComparer.Ordinal)
                ?? new HashSet<string>(StringComparer.Ordinal);
            foreach (var missing in states.Except(declared).OrderBy(s => s, StringComparer.Ordinal))
                problems.Add($"{type.Name}: publishes \"{missing}\" but does not declare it");
            foreach (var stale in declared.Except(states).OrderBy(s => s, StringComparer.Ordinal))
                problems.Add($"{type.Name}: declares \"{stale}\" but never publishes it");
        }
        foreach (var type in types.Values.Where(type => type.GetCustomAttribute<DrawingPseudoClassesAttribute>(false) is not null))
            if (!yielded.ContainsKey(type.FullName!)) problems.Add($"{type.Name}: declares pseudo-classes without a GetStyleStates override");
        Assert.AreEqual(0, problems.Count, string.Join(Environment.NewLine, problems));
    }
}
