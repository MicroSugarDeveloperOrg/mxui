using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace MicroSugar.Mxui.Drawing.Css.Compiler;

/// <summary>Instrument generated operations without moving statements, introducing inner scopes,
/// or changing declaration lifetimes. Entire probes compile out of ordinary applications.</summary>
internal static class DrawingFactoryPhaseEmitter
{
    internal static void Begin(StringBuilder source, string indent, string subject)
        => source.Append("#if MXUI_FACTORY_DIAGNOSTICS\n").Append(indent)
            .Append("using var generatedFactoryPhases = new global::MicroSugar.Mxui.Rendering.RenderPerformanceDiagnostics.FactoryPhases(")
            .Append(DrawingCssCompiler.Quote(subject)).Append(");\n#endif\n");

    internal static void Append(StringBuilder source, IEnumerable<string> statements, string indent)
    {
        string? previous = null;
        foreach (var line in statements)
        {
            var phase = Classify(line);
            if (phase != previous)
            {
                source.Append("#if MXUI_FACTORY_DIAGNOSTICS\n").Append(indent)
                    .Append("generatedFactoryPhases.Switch(").Append(DrawingCssCompiler.Quote(phase)).Append(");\n#endif\n");
                previous = phase;
            }
            source.Append(indent).Append(line).Append('\n');
        }
    }

    // Classification is build-time C# syntax only. Unknown operations remain visible as
    // Bookkeeping, never silently charged to property assignment or resource lookup.
    internal static string Classify(string text)
    {
        if (text == "// Style settlement") return "Factory.StyleSettlement";
        var statement = SyntaxFactory.ParseStatement(text);
        if (statement is LocalDeclarationStatementSyntax local && local.Declaration.Variables.Any(variable =>
            variable.Initializer?.Value is ObjectCreationExpressionSyntax or ImplicitObjectCreationExpressionSyntax))
            return "Factory.Construct";
        if (statement is ExpressionStatementSyntax { Expression: InvocationExpressionSyntax call } &&
            call.Expression is MemberAccessExpressionSyntax member)
        {
            var name = member.Name.Identifier.ValueText;
            if (name == "Dispose" && member.Expression is IdentifierNameSyntax { Identifier.ValueText: "generatedStyles" })
                return "Factory.StyleSettlement";
            if (name is "Bind" or "BindResource" or "BindSource" or "BindDataContext" or "BindResourceSource" or
                "SetSourceBinding" or "SetDataContextBinding" or "SetResourceSourceBinding" or "SetBinding" or
                "SetStaticResource" or "SetDynamicResource" or "SetResource" or "SetFactory" or "ApplyLocal")
                return "Factory.Bind";
            if (member.Expression is IdentifierNameSyntax { Identifier.ValueText: "created" })
                return "Factory.Construct";
            if (name is "Add" or "Insert" or "PresentContent") return "Factory.Attach";
            if (name is "Set" or "SetValue")
            {
                var last = call.ArgumentList.Arguments.LastOrDefault()?.Expression;
                return last is IdentifierNameSyntax identifier && identifier.Identifier.ValueText.StartsWith("node", StringComparison.Ordinal)
                    ? "Factory.Attach" : "Factory.Properties";
            }
        }
        if (statement is ExpressionStatementSyntax { Expression: AssignmentExpressionSyntax assignment })
            return assignment.Right is IdentifierNameSyntax identifier &&
                (identifier.Identifier.ValueText.StartsWith("node", StringComparison.Ordinal) ||
                 identifier.Identifier.ValueText.StartsWith("owned", StringComparison.Ordinal) ||
                 identifier.Identifier.ValueText.StartsWith("borrowed_", StringComparison.Ordinal))
                ? "Factory.Attach" : "Factory.Properties";
        return "Factory.Bookkeeping";
    }
}
