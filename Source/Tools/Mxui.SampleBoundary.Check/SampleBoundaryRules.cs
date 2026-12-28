using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace MicroSugar.Mxui.SampleBoundary;

/// <summary>Build-host semantic checks; never referenced by application/runtime assemblies.</summary>
public static class SampleBoundaryRules
{
    public sealed record Finding(string Id, string Message, Location Location);
    private static readonly HashSet<string> Maintenance = new(StringComparer.Ordinal)
    { "BeginInit", "EndInit", "ApplyTemplate", "UpdateLayout", "InvalidateMeasure", "InvalidateArrange", "InvalidateVisual", "Measure", "Arrange" };
    public static IEnumerable<Finding> Analyze(CSharpCompilation compilation, SyntaxTree tree)
    {
        var model = compilation.GetSemanticModel(tree); var root = tree.GetRoot();
        foreach (var invocation in root.DescendantNodes().OfType<InvocationExpressionSyntax>())
        {
            var method = model.GetSymbolInfo(invocation).Symbol as IMethodSymbol;
            if (method is null) continue;
            var name = method.Name; var owner = method.ContainingType.ToDisplayString();
            var hard = owner == "MicroSugar.Mxui.DrawControls.DrawingUpdates" && name == "Begin" ||
                owner == "MicroSugar.Mxui.DrawControls.DrawingStyles" && name == "BeginUpdate" ||
                owner == "MicroSugar.Mxui.DrawControls.DrawingTree" && name is "AttachGeneratedElementOwnership" or "DisposeTree";
            if (hard)
            { yield return new("MXUISAMPLE001", "Samples must not manage framework initialization, batching or generated ownership: " + owner + "." + name, invocation.GetLocation()); continue; }
            var receiver = invocation.Expression is MemberAccessExpressionSyntax access ? access.Expression : invocation.Expression is MemberBindingExpressionSyntax
                ? invocation.Ancestors().OfType<ConditionalAccessExpressionSyntax>().FirstOrDefault()?.Expression : null;
            var ui = receiver is not null ? IsUiExpression(receiver, model, new HashSet<ISymbol>(SymbolEqualityComparer.Default), 0) : IsUi(method.ContainingType);
            if (name == "Dispose" && ui)
                yield return new("MXUISAMPLE002", "Samples must let the framework retire pages, controls, scenes and windows; explicit UI Dispose is not an application usage requirement.", invocation.GetLocation());
            else if (Maintenance.Contains(name) && method.DeclaringSyntaxReferences.Length == 0 && ui &&
                !(name == "InvalidateVisual" && IsRenderSurface(receiver is null ? null : model.GetTypeInfo(receiver).Type)) && !OwnControlImplementation(invocation, receiver, model, name))
                yield return new("MXUISAMPLE003", "Samples must not force framework initialization/layout/render refresh: " + name, invocation.GetLocation());
        }
        foreach (var statement in root.DescendantNodes().OfType<UsingStatementSyntax>())
        {
            if (statement.Expression is { } expression && IsUiExpression(expression, model, new(SymbolEqualityComparer.Default), 0) ||
                statement.Declaration?.Variables.Any(variable => variable.Initializer is { } initializer && IsUiExpression(initializer.Value, model, new(SymbolEqualityComparer.Default), 0)) == true)
                yield return new("MXUISAMPLE002", "using/await using must not dispose a framework UI object in a sample.", statement.GetLocation());
        }
        foreach (var declaration in root.DescendantNodes().OfType<LocalDeclarationStatementSyntax>().Where(node => node.UsingKeyword != default))
            if (declaration.Declaration.Variables.Any(variable => variable.Initializer is { } initializer && IsUiExpression(initializer.Value, model, new(SymbolEqualityComparer.Default), 0)))
                yield return new("MXUISAMPLE002", "using/await using must not dispose a framework UI object in a sample.", declaration.GetLocation());
        foreach (var access in root.DescendantNodes().OfType<MemberAccessExpressionSyntax>().Where(access => access.Name.Identifier.ValueText == "Dispose" && access.Parent is not InvocationExpressionSyntax))
            if (model.GetSymbolInfo(access).Symbol is IMethodSymbol && IsUiExpression(access.Expression, model, new(SymbolEqualityComparer.Default), 0))
                yield return new("MXUISAMPLE002", "Capturing a UI Dispose method in a delegate still manually manages framework lifetime.", access.GetLocation());
    }
    private static bool IsUi(ITypeSymbol? type)
    {
        for (var current = type; current is not null; current = current.BaseType)
            if (current.ToDisplayString() is "MicroSugar.Mxui.DrawControls.DrawingScene" or "MicroSugar.Mxui.Rendering.Hosting.DrawingScene" or "MicroSugar.Mxui.Window") return true;
        return type?.AllInterfaces.Prepend(type).Any(item => item.ToDisplayString() is "MicroSugar.Mxui.IDrawingElement" or "MicroSugar.Mxui.DrawControls.IDrawingElement" or
            "MicroSugar.Mxui.IView" or "MicroSugar.Mxui.IWindow" or "MicroSugar.Mxui.Rendering.IDrawingSceneRenderer") == true;
    }
    private static bool IsUiExpression(ExpressionSyntax expression, SemanticModel model, HashSet<ISymbol> visited, int depth)
    {
        if (depth > 8) return false;
        var operation = model.GetOperation(expression);
        while (operation is IConversionOperation conversion) operation = conversion.Operand;
        if (IsUi(operation?.Type ?? model.GetTypeInfo(expression).Type)) return true;
        var symbol = operation switch { ILocalReferenceOperation local => (ISymbol)local.Local, IFieldReferenceOperation field => field.Field, _ => model.GetSymbolInfo(expression).Symbol };
        if (symbol is null || !visited.Add(symbol)) return false;
        foreach (var syntax in symbol.DeclaringSyntaxReferences.Select(reference => reference.GetSyntax()))
            if (syntax is VariableDeclaratorSyntax { Initializer: { } initializer } && initializer.SyntaxTree == model.SyntaxTree && IsUiExpression(initializer.Value, model, visited, depth + 1)) return true;
        return false;
    }
    private static bool OwnControlImplementation(InvocationExpressionSyntax invocation, ExpressionSyntax? receiver, SemanticModel model, string name)
    {
        var method = invocation.Ancestors().OfType<MethodDeclarationSyntax>().FirstOrDefault();
        var symbol = method is null ? null : model.GetDeclaredSymbol(method);
        if (name is "Measure" or "Arrange" && symbol is not null && IsPresenterContractMethod(symbol)) return true;
        if (name == "UpdateLayout" && receiver is null && symbol?.Name == "GetSemanticItem" && symbol.ContainingType.AllInterfaces
            .Where(type => type.ToDisplayString() == "MicroSugar.Mxui.DrawControls.IDrawingListBoxPresenter")
            .SelectMany(type => type.GetMembers("GetSemanticItem")).Any(member => SymbolEqualityComparer.Default.Equals(symbol.ContainingType.FindImplementationForInterfaceMember(member), symbol))) return true;
        if (name is "BeginInit" or "EndInit" or "ApplyTemplate" or "UpdateLayout") return false;
        if (name is "Measure" or "Arrange" && symbol is not null && IsLayoutHelper(symbol, model, new(SymbolEqualityComparer.Default), 0)) return true;
        if (symbol?.IsOverride == true && IsUi(symbol.ContainingType))
        {
            if (name is "Measure" or "Arrange") return symbol.Name is "MeasureOverride" or "ArrangeOverride";
            if (receiver is null or ThisExpressionSyntax or BaseExpressionSyntax) return true;
        }
        // A custom control's property invalidation belongs to its own implementation.
        // Arbitrary helper methods named Refresh/Optimize are deliberately not exemptions.
        var containingType = invocation.Ancestors().OfType<TypeDeclarationSyntax>().FirstOrDefault();
        var type = containingType is null ? null : model.GetDeclaredSymbol(containingType);
        if (type is null || receiver is not null && receiver is not (ThisExpressionSyntax or BaseExpressionSyntax)) return false;
        var implementation = type.GetMembers("OnDraw").OfType<IMethodSymbol>().Any(member => member.IsOverride) ||
            type.AllInterfaces.Any(item => item.Name.StartsWith("IDrawing", StringComparison.Ordinal) &&
                (item.Name.EndsWith("Presenter", StringComparison.Ordinal) || item.Name is "IDrawingDataGridCellEditHost" or "IDrawingTextEditorPart"));
        return IsUi(type) && name is "InvalidateMeasure" or "InvalidateArrange" or "InvalidateVisual" &&
            (implementation || invocation.Ancestors().OfType<AccessorDeclarationSyntax>().Any(accessor => accessor.IsKind(SyntaxKind.SetAccessorDeclaration)));
    }
    private static bool IsRenderSurface(ITypeSymbol? type)
    {
        for (var current = type; current is not null; current = current.BaseType)
            if (current.ToDisplayString() == "MicroSugar.Mxui.Rendering.RenderSurfaceView") return true;
        return false;
    }
    private static bool IsLayoutHelper(IMethodSymbol method, SemanticModel model, HashSet<ISymbol> active, int depth)
    {
        if (method.IsOverride && method.Name is "MeasureOverride" or "ArrangeOverride" && IsUi(method.ContainingType)) return true;
        if (depth > 12 || method.DeclaredAccessibility != Accessibility.Private || !active.Add(method)) return false;
        try
        {
            var callers = model.SyntaxTree.GetRoot().DescendantNodes().OfType<InvocationExpressionSyntax>()
                .Where(call => SymbolEqualityComparer.Default.Equals(model.GetSymbolInfo(call).Symbol, method))
                .Select(call => call.Ancestors().OfType<MethodDeclarationSyntax>().FirstOrDefault())
                .Select(node => node is null ? null : model.GetDeclaredSymbol(node)).ToArray();
            return callers.Length > 0 && callers.All(caller => caller is not null && IsLayoutHelper(caller, model, active, depth + 1));
        }
        finally { active.Remove(method); }
    }
    private static bool IsPresenterContractMethod(IMethodSymbol method)
        => method.ContainingType.AllInterfaces.Where(type => type.Name.StartsWith("IDrawing", StringComparison.Ordinal) && type.Name.EndsWith("Presenter", StringComparison.Ordinal) &&
            type.ContainingNamespace.ToDisplayString() is "MicroSugar.Mxui" or "MicroSugar.Mxui.DrawControls")
            .SelectMany(type => type.GetMembers(method.Name)).Any(member => SymbolEqualityComparer.Default.Equals(method.ContainingType.FindImplementationForInterfaceMember(member), method));
}
