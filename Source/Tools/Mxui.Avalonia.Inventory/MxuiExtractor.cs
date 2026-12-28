using System.Collections;
using System.Reflection;
using System.Runtime.CompilerServices;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.AvaloniaInventory;

/// <summary>Reads the self-drawn Mxui surface from the BindableProperty registry. Native virtual views
/// (MicroSugar.Mxui.View) are excluded: Avalonia XAML maps to self-drawn controls only. IView itself
/// cannot be the filter because IDrawingElement also implements it.</summary>
internal sealed class MxuiExtractor
{
    const string MxuiXmlns = "http://www.microsugar.com/mxui";
    readonly string _sourceRoot;
    readonly List<string> _warnings = [];

    public MxuiExtractor(string sourceRoot) => _sourceRoot = sourceRoot;

    public InventoryDocument Extract()
    {
        Assembly[] assemblies =
        [
            typeof(BindableObject).Assembly,
            typeof(DrawingButton).Assembly,
            typeof(DrawingTreeDataGrid).Assembly,
            typeof(MicroSugar.Mxui.DrawControls.DrawingTreeDataGridIndentConverter).Assembly,
            typeof(DrawingButton).Assembly.GetReferencedAssemblies()
                .Where(name => name.Name == "Mxui.Render").Select(Assembly.Load).FirstOrDefault() ?? typeof(BindableObject).Assembly,
        ];
        assemblies = assemblies.Distinct().ToArray();
        var types = assemblies.SelectMany(assembly => assembly.GetExportedTypes())
            .Where(type => !type.IsGenericTypeDefinition && !type.IsNested && !typeof(Mxui.View).IsAssignableFrom(type)).ToList();
        var xmlNamespaces = assemblies.SelectMany(assembly => assembly.GetCustomAttributesData())
            .Where(attribute => attribute.AttributeType.Name == "XmlnsDefinitionAttribute" && attribute.ConstructorArguments.Count == 2 &&
                (string?)attribute.ConstructorArguments[0].Value == MxuiXmlns)
            .Select(attribute => (string)attribute.ConstructorArguments[1].Value!)
            .Distinct(StringComparer.Ordinal).OrderBy(name => name, StringComparer.Ordinal).ToList();
        var visible = new HashSet<string>(xmlNamespaces, StringComparer.Ordinal) { "MicroSugar.Mxui.Media" };

        foreach (var type in types.Where(type => !type.IsInterface &&
                     (typeof(BindableObject).IsAssignableFrom(type) || type.GetFields(BindingFlags.Public | BindingFlags.Static).Any(IsRegistryField))))
        {
            try
            {
                // Static owners of attached properties (DrawingRenderOptions, DrawingXYFocus...) register them in their own initializer.
                if (!typeof(BindableObject).IsAssignableFrom(type)) RuntimeHelpers.RunClassConstructor(type.TypeHandle);
                for (var current = type; current != null && typeof(BindableObject).IsAssignableFrom(current); current = current.BaseType)
                    RuntimeHelpers.RunClassConstructor(current.TypeHandle);
            }
            catch (Exception exception) { _warnings.Add($"static init {type.FullName}: {(exception.InnerException ?? exception).Message}"); }
        }

        var registry = ((IDictionary)typeof(BindableProperty).GetField("Registry", BindingFlags.NonPublic | BindingFlags.Static)!.GetValue(null)!)
            .Values.Cast<BindableProperty>().Distinct().ToList();
        var effectiveMetadata = typeof(BindableProperty).GetMethod("GetEffectiveMetadata", BindingFlags.NonPublic | BindingFlags.Instance)!;
        var states = ScanStyleStates();

        var document = new InventoryDocument { Framework = "Mxui", Version = typeof(BindableObject).Assembly.GetName().Version?.ToString() ?? "", XmlNamespaces = xmlNamespaces };
        foreach (var type in types.Where(type => !type.IsInterface && !type.IsEnum))
        {
            var bindable = typeof(BindableObject).IsAssignableFrom(type);
            var attached = registry.Where(property => property.IsAttached && (property.OwnerType == type || property.DeclaringType == type)).ToList();
            var xamlVisible = type.Namespace != null && visible.Contains(type.Namespace);
            // Mxui value types (Thickness, Brush...) live in namespaces reached through using:, and abstract
            // bases are needed as mapping targets, so every public non-static type is a lookup candidate.
            // Static classes are kept when they provide public static values (Colors...): they are compared by member name.
            var staticMembers = !bindable && attached.Count == 0 ? StaticMembers(type) : [];
            if (!bindable && attached.Count == 0 && ((type.IsAbstract && type.IsSealed && staticMembers.Count == 0) || typeof(Attribute).IsAssignableFrom(type) ||
                typeof(Delegate).IsAssignableFrom(type) || typeof(Exception).IsAssignableFrom(type))) continue;
            var entry = new TypeEntry
            {
                Name = type.Name, FullName = type.FullName!, BaseType = type.BaseType?.FullName,
                Kind = bindable ? "Element" : attached.Count > 0 ? "AttachedOwner" : "Value",
                IsAbstract = type.IsAbstract, XamlVisible = xamlVisible,
            };
            foreach (var attribute in type.GetCustomAttributesData())
            {
                if (attribute.AttributeType.Name == "ContentPropertyAttribute" && attribute.ConstructorArguments.Count == 1)
                    entry.ContentProperty = attribute.ConstructorArguments[0].Value as string;
                else if (attribute.AttributeType == typeof(DrawingTemplatePartAttribute))
                    entry.TemplateParts.Add(new TemplatePartEntry
                    {
                        Name = (string)attribute.ConstructorArguments[0].Value!,
                        Type = Display.TypeName((Type)attribute.ConstructorArguments[1].Value!),
                        IsRequired = attribute.ConstructorArguments.Count > 2 &&
                            attribute.ConstructorArguments[2].Value is int requirement && (DrawingTemplatePartRequirement)requirement == DrawingTemplatePartRequirement.Required,
                        AvaloniaName = attribute.NamedArguments.FirstOrDefault(argument => argument.MemberName == "Alias").TypedValue.Value as string,
                    });
            }
            // Declared states come from [DrawingPseudoClasses] (kept in sync with GetStyleStates() by a contract test);
            // the source scan only tells whether an override drops the base states.
            if (type.GetCustomAttribute<DrawingPseudoClassesAttribute>(inherit: false) is { } pseudoClasses)
                entry.PseudoClasses = pseudoClasses.PseudoClasses.Distinct().OrderBy(state => state, StringComparer.Ordinal).ToList();
            if (states.TryGetValue(type.FullName!, out var declared))
                entry.PseudoClassesReplaceBase = !declared.CallsBase;

            if (bindable)
            {
                var own = BindableProperty.GetRegisteredFor(type).Where(property => !property.IsAttached).ToList();
                var inherited = type.BaseType != null && typeof(BindableObject).IsAssignableFrom(type.BaseType)
                    ? new HashSet<BindableProperty>(BindableProperty.GetRegisteredFor(type.BaseType), ReferenceEqualityComparer.Instance)
                    : new HashSet<BindableProperty>(ReferenceEqualityComparer.Instance);
                foreach (var property in own)
                {
                    var described = Describe(property, type, effectiveMetadata);
                    if (!inherited.Contains(property) || type.BaseType?.IsConstructedGenericType == true && property.OwnerType.IsConstructedGenericType) entry.Properties.Add(described);
                    else if (described.DefaultValue != Describe(property, type.BaseType!, effectiveMetadata).DefaultValue)
                        entry.DefaultOverrides.Add(described);
                }
            }
            foreach (var property in attached) entry.AttachedProperties.Add(Describe(property, type, effectiveMetadata));

            // Attached properties (e.g. Grid.Column) must not hide a same-named instance CLR property such as a cell's Column.
            var known = new HashSet<string>(bindable ? BindableProperty.GetRegisteredFor(type).Where(property => !property.IsAttached || property.DeclaringType is { } declaring && declaring != property.OwnerType && declaring.IsAssignableFrom(type)).Select(property => property.Name) : [], StringComparer.Ordinal);
            foreach (var clr in type.GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
            {
                if (clr.GetIndexParameters().Length > 0 || known.Contains(clr.Name)) continue;
                var settable = clr.SetMethod is { IsPublic: true };
                // Read-only CLR properties count too (the standard surface has read-only direct properties such as CanUndo);
                // they are flagged IsReadOnly so converters never write them.
                if (clr.GetMethod is not { IsPublic: true }) continue;
                entry.Properties.Add(new PropertyEntry { Name = clr.Name, Owner = type.Name, ValueType = Display.TypeName(clr.PropertyType), Kind = "Clr", IsReadOnly = !settable });
            }
            foreach (var field in type.GetFields(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly))
            {
                // Own events, plus attached events declared here for any element (e.g. ToolTip.ToolTipOpening owned by
                // DrawingElement); an alias of an event a base type already exposes is not counted again.
                if (field.GetValue(null) is not DrawingRoutedEvent routed || routed.OwnerType != type && DeclaredByBase(type.BaseType, routed)) continue;
                entry.Events.Add(new EventEntry { Name = routed.Name, Kind = "Routed", Strategy = routed.Strategy.ToString(), ArgsType = Display.TypeName(routed.ArgsType) });
            }
            foreach (var clrEvent in type.GetEvents(BindingFlags.Public | BindingFlags.Instance).Where(item => item.DeclaringType == type || item.DeclaringType?.IsConstructedGenericType == true))
            {
                if (entry.Events.Any(existing => existing.Name == clrEvent.Name)) continue;
                var args = clrEvent.EventHandlerType?.GetMethod("Invoke")?.GetParameters().LastOrDefault()?.ParameterType;
                entry.Events.Add(new EventEntry { Name = clrEvent.Name, Kind = "Clr", ArgsType = args is null ? "" : Display.TypeName(args) });
            }

            entry.TemplateParts = entry.TemplateParts.OrderBy(part => part.Name, StringComparer.Ordinal).ToList();
            entry.Properties = entry.Properties.OrderBy(property => property.Name, StringComparer.Ordinal).ToList();
            entry.AttachedProperties = entry.AttachedProperties.OrderBy(property => property.Name, StringComparer.Ordinal).ToList();
            entry.DefaultOverrides = entry.DefaultOverrides.OrderBy(property => property.Name, StringComparer.Ordinal).ToList();
            entry.Events = entry.Events.OrderBy(item => item.Name, StringComparer.Ordinal).ToList();
            entry.StaticMembers = staticMembers;
            document.Types.Add(entry);
        }
        document.Types.Sort((a, b) => string.CompareOrdinal(a.FullName, b.FullName));
        document.Enums = types.Where(type => type.IsEnum).Select(type => new EnumEntry
        {
            Name = type.Name, FullName = type.FullName!, IsFlags = type.IsDefined(typeof(FlagsAttribute), false),
            Members = type.GetFields(BindingFlags.Public | BindingFlags.Static).Select(field => field.Name).ToList(),
        }).OrderBy(entry => entry.FullName, StringComparer.Ordinal).ToList();
        document.Warnings = _warnings.Distinct().OrderBy(text => text, StringComparer.Ordinal).ToList();
        return document;
    }

    static PropertyEntry Describe(BindableProperty property, Type forType, MethodInfo effectiveMetadata)
    {
        var metadata = (PropertyMetadata)effectiveMetadata.Invoke(property, [forType])!;
        return new PropertyEntry
        {
            Name = property.Name, Owner = property.OwnerType.Name, ValueType = Display.TypeName(property.PropertyType),
            Kind = property.IsAttached ? "BindableAttached" : "Bindable", IsReadOnly = property.IsReadOnly, Inherits = property.Inherits,
            DefaultBindingMode = metadata.DefaultBindingMode.ToString(),
            DefaultValue = metadata.DefaultValue is null && metadata.DefaultValueCreator != null ? "<factory>" : Display.Value(metadata.DefaultValue),
        };
    }

    static bool DeclaredByBase(Type? type, DrawingRoutedEvent routed)
    {
        for (; type is not null; type = type.BaseType)
            if (type.GetFields(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly)
                    .Any(field => typeof(DrawingRoutedEvent).IsAssignableFrom(field.FieldType) && ReferenceEquals(field.GetValue(null), routed))) return true;
        return false;
    }

    // Value providers (Colors, Brushes...): public static fields and properties declared on the type, by name.
    static List<string> StaticMembers(Type type)
        => type.GetFields(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly).Where(field => !IsRegistryField(field)).Select(field => field.Name)
            .Concat(type.GetProperties(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly)
                .Where(property => property.GetIndexParameters().Length == 0 && property.GetMethod is { IsPublic: true }).Select(property => property.Name))
            .Distinct().OrderBy(name => name, StringComparer.Ordinal).ToList();
    static bool IsRegistryField(FieldInfo field) =>
        typeof(BindableProperty).IsAssignableFrom(field.FieldType) || typeof(BindablePropertyKey).IsAssignableFrom(field.FieldType) ||
        typeof(DrawingRoutedEvent).IsAssignableFrom(field.FieldType);

    /// <summary>Style states are produced by GetStyleStates() iterators; literal yields are collected from source.</summary>
    Dictionary<string, (List<string> States, bool CallsBase)> ScanStyleStates()
    {
        var result = new Dictionary<string, (List<string>, bool)>(StringComparer.Ordinal);
        foreach (var project in new[] { "Core", "Render", "DrawControls", "DrawControls.TreeDataGrid" })
        {
            var directory = Path.Combine(_sourceRoot, project);
            if (!Directory.Exists(directory)) { _warnings.Add($"source folder missing: {directory}"); continue; }
            foreach (var file in Directory.EnumerateFiles(directory, "*.cs", SearchOption.AllDirectories))
            {
                if (file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)) continue;
                var root = CSharpSyntaxTree.ParseText(File.ReadAllText(file)).GetRoot();
                foreach (var method in root.DescendantNodes().OfType<MethodDeclarationSyntax>().Where(method => method.Identifier.Text == "GetStyleStates"))
                {
                    if (method.Parent is not ClassDeclarationSyntax owner) continue;
                    var fullName = FullName(owner);
                    var states = method.DescendantNodes().OfType<YieldStatementSyntax>()
                        .Where(statement => statement.IsKind(SyntaxKind.YieldReturnStatement) && statement.Expression != null)
                        .SelectMany(statement => statement.Expression!.DescendantNodesAndSelf().OfType<LiteralExpressionSyntax>())
                        .Where(literal => literal.IsKind(SyntaxKind.StringLiteralExpression))
                        .Select(literal => literal.Token.ValueText);
                    var callsBase = method.DescendantNodes().OfType<MemberAccessExpressionSyntax>()
                        .Any(access => access.Expression is BaseExpressionSyntax && access.Name.Identifier.Text == "GetStyleStates");
                    var list = result.TryGetValue(fullName, out var existing) ? existing.Item1 : [];
                    list.AddRange(states);
                    result[fullName] = (list.Distinct().OrderBy(state => state, StringComparer.Ordinal).ToList(), callsBase || (existing.Item1 != null && existing.Item2));
                }
            }
        }
        return result;
    }

    static string FullName(ClassDeclarationSyntax declaration)
    {
        var names = new Stack<string>();
        names.Push(declaration.Identifier.Text);
        for (var node = declaration.Parent; node != null; node = node.Parent)
        {
            if (node is ClassDeclarationSyntax outer) names.Push(outer.Identifier.Text + "+");
            else if (node is BaseNamespaceDeclarationSyntax ns) names.Push(ns.Name.ToString() + ".");
        }
        return string.Concat(names);
    }
}
