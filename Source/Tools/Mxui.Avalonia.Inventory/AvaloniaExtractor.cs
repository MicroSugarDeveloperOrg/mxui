using System.Collections;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;

namespace MicroSugar.Mxui.AvaloniaInventory;

/// <summary>Reads the Avalonia XAML surface from its live property/event registries.
/// Avalonia is loaded into an isolated context and accessed only through reflection by name,
/// so the tool has no compile-time dependency on any Avalonia version.</summary>
internal sealed class AvaloniaExtractor
{
    const string AvaloniaXmlns = "https://github.com/avaloniaui";
    readonly string _libDirectory;
    readonly List<string> _warnings = [];
    readonly AssemblyLoadContext _context;
    Type _avaloniaObject = null!, _markupExtension = null!, _registryType = null!, _routedRegistryType = null!;
    object _registry = null!, _routedRegistry = null!;

    public AvaloniaExtractor(string libDirectory)
    {
        _libDirectory = libDirectory;
        _context = new AssemblyLoadContext("avalonia-inventory", isCollectible: false);
        _context.Resolving += (context, name) =>
        {
            var path = Path.Combine(_libDirectory, name.Name + ".dll");
            return File.Exists(path) ? context.LoadFromAssemblyPath(path) : null;
        };
    }

    public InventoryDocument Extract(string version)
    {
        var assemblies = Directory.GetFiles(_libDirectory, "*.dll").OrderBy(path => path, StringComparer.Ordinal)
            .Select(path => _context.LoadFromAssemblyPath(Path.GetFullPath(path))).ToList();
        var types = assemblies.SelectMany(LoadableTypes).Where(type => type.IsPublic || type.IsNestedPublic).ToList();
        _avaloniaObject = Find(types, "Avalonia.AvaloniaObject");
        _hostTypes = types.Where(type => !type.IsGenericTypeDefinition && _avaloniaObject.IsAssignableFrom(type)).ToList();
        _markupExtension = Find(types, "Avalonia.Markup.Xaml.MarkupExtension");
        _registryType = Find(types, "Avalonia.AvaloniaPropertyRegistry");
        _routedRegistryType = Find(types, "Avalonia.Interactivity.RoutedEventRegistry");
        _registry = _registryType.GetProperty("Instance")!.GetValue(null)!;
        _routedRegistry = _routedRegistryType.GetProperty("Instance")!.GetValue(null)!;

        var xmlNamespaces = assemblies.SelectMany(assembly => assembly.GetCustomAttributesData())
            .Where(attribute => attribute.AttributeType.FullName == "Avalonia.Metadata.XmlnsDefinitionAttribute" &&
                attribute.ConstructorArguments.Count == 2 &&
                (string?)attribute.ConstructorArguments[0].Value == AvaloniaXmlns)
            .Select(attribute => (string)attribute.ConstructorArguments[1].Value!)
            .Distinct(StringComparer.Ordinal).OrderBy(name => name, StringComparer.Ordinal).ToList();
        var visible = new HashSet<string>(xmlNamespaces, StringComparer.Ordinal);

        // Property and routed-event registration happens in static initializers.
        foreach (var type in types.Where(type => !type.IsGenericTypeDefinition && _avaloniaObject.IsAssignableFrom(type)))
            RunStaticConstructor(type);
        foreach (var type in types.Where(type => !type.IsGenericTypeDefinition && !type.IsInterface && !_avaloniaObject.IsAssignableFrom(type) &&
                     type.GetFields(BindingFlags.Public | BindingFlags.Static).Any(IsRegistryField)))
            RunStaticConstructor(type);

        var document = new InventoryDocument { Framework = "Avalonia", Version = version, XmlNamespaces = xmlNamespaces };
        var enums = new Dictionary<string, Type>(StringComparer.Ordinal);
        foreach (var type in types)
        {
            if (type.IsGenericTypeDefinition || type.IsInterface || type.IsNested) continue;
            var xamlVisible = type.Namespace != null && visible.Contains(type.Namespace);
            if (type.IsEnum) { if (xamlVisible) enums[type.FullName!] = type; continue; }
            var entry = Describe(type, xamlVisible, enums);
            if (entry != null) document.Types.Add(entry);
        }
        document.Types.Sort((a, b) => string.CompareOrdinal(a.FullName, b.FullName));
        document.Enums = enums.Values.Select(DescribeEnum).OrderBy(entry => entry.FullName, StringComparer.Ordinal).ToList();
        document.Warnings = _warnings.Distinct().OrderBy(text => text, StringComparer.Ordinal).ToList();
        return document;
    }

    TypeEntry? Describe(Type type, bool xamlVisible, Dictionary<string, Type> enums)
    {
        string kind;
        if (_avaloniaObject.IsAssignableFrom(type)) kind = "Element";
        else if (IsMarkupExtension(type)) kind = "MarkupExtension";
        else
        {
            var attached = OwnedAttached(type);
            if (attached.Count == 0)
            {
                // Static value providers (Brushes...) are kept for their static members.
                var staticProvider = type.IsAbstract && type.IsSealed && StaticMembers(type).Count > 0;
                if (!xamlVisible || type.IsAbstract && !staticProvider || typeof(Attribute).IsAssignableFrom(type) || typeof(Delegate).IsAssignableFrom(type)) return null;
                if (type.GetConstructor(Type.EmptyTypes) == null && !type.IsValueType && !staticProvider) return null;
            }
            kind = attached.Count == 0 ? "Value" : "AttachedOwner";
        }

        var entry = new TypeEntry
        {
            Name = type.Name, FullName = type.FullName!, BaseType = type.BaseType?.FullName,
            Kind = kind, IsAbstract = type.IsAbstract, XamlVisible = xamlVisible,
        };
        entry.ContentProperty = type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .FirstOrDefault(property => property.GetCustomAttributesData().Any(attribute => attribute.AttributeType.FullName == "Avalonia.Metadata.ContentAttribute"))?.Name;
        foreach (var attribute in type.GetCustomAttributesData())
        {
            switch (attribute.AttributeType.FullName)
            {
                case "Avalonia.Controls.Metadata.PseudoClassesAttribute":
                    foreach (var value in attribute.ConstructorArguments.SelectMany(Flatten))
                        if (value is string name) entry.PseudoClasses.Add(name.TrimStart(':'));
                    break;
                case "Avalonia.Controls.Metadata.TemplatePartAttribute":
                    var part = new TemplatePartEntry();
                    if (attribute.ConstructorArguments.Count == 2)
                    {
                        part.Name = (string?)attribute.ConstructorArguments[0].Value ?? "";
                        part.Type = attribute.ConstructorArguments[1].Value is Type partType ? Display.TypeName(partType) : "";
                    }
                    foreach (var named in attribute.NamedArguments)
                    {
                        if (named.MemberName == "Name") part.Name = (string?)named.TypedValue.Value ?? "";
                        else if (named.MemberName == "Type" && named.TypedValue.Value is Type namedType) part.Type = Display.TypeName(namedType);
                        else if (named.MemberName == "IsRequired") part.IsRequired = named.TypedValue.Value is true;
                    }
                    entry.TemplateParts.Add(part);
                    break;
            }
        }
        entry.PseudoClasses = entry.PseudoClasses.Distinct().OrderBy(name => name, StringComparer.Ordinal).ToList();
        entry.TemplateParts = entry.TemplateParts.OrderBy(part => part.Name, StringComparer.Ordinal).ToList();

        if (kind == "Element")
        {
            var own = Registered("GetRegistered", type);
            var inherited = type.BaseType != null && _avaloniaObject.IsAssignableFrom(type.BaseType)
                ? new HashSet<object>(Registered("GetRegistered", type.BaseType), ReferenceEqualityComparer.Instance)
                : new HashSet<object>(ReferenceEqualityComparer.Instance);
            foreach (var property in own)
            {
                var described = DescribeProperty(property, type, enums);
                if (!inherited.Contains(property)) entry.Properties.Add(described);
                else if (type.BaseType != null && described.DefaultValue != DescribeProperty(property, type.BaseType, enums).DefaultValue)
                    entry.DefaultOverrides.Add(described);
            }
            foreach (var routed in RoutedEvents(type))
                entry.Events.Add(routed);
        }
        foreach (var property in OwnedAttached(type))
            entry.AttachedProperties.Add(DescribeProperty(property, type, enums));

        // CLR-only members used from XAML: collections (Classes, RowDefinitions, Styles...) and plain settable properties.
        var avaloniaNames = new HashSet<string>(kind == "Element" ? Registered("GetRegistered", type).Select(Name) : [], StringComparer.Ordinal);
        foreach (var clr in type.GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
        {
            if (clr.GetIndexParameters().Length > 0 || avaloniaNames.Contains(clr.Name)) continue;
            var settable = clr.SetMethod is { IsPublic: true };
            var collection = !settable && clr.PropertyType != typeof(string) && typeof(IEnumerable).IsAssignableFrom(clr.PropertyType);
            if (!settable && !collection) continue;
            TrackEnum(clr.PropertyType, enums);
            entry.Properties.Add(new PropertyEntry
            {
                Name = clr.Name, Owner = type.Name, ValueType = Display.TypeName(clr.PropertyType),
                Kind = "Clr", IsReadOnly = !settable,
            });
        }
        foreach (var clrEvent in type.GetEvents(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
        {
            if (entry.Events.Any(existing => existing.Name == clrEvent.Name)) continue;
            var args = clrEvent.EventHandlerType?.GetMethod("Invoke")?.GetParameters().LastOrDefault()?.ParameterType;
            entry.Events.Add(new EventEntry { Name = clrEvent.Name, Kind = "Clr", ArgsType = args is null ? "" : Display.TypeName(args) });
        }

        entry.Properties = entry.Properties.OrderBy(property => property.Name, StringComparer.Ordinal).ToList();
        entry.AttachedProperties = entry.AttachedProperties.OrderBy(property => property.Name, StringComparer.Ordinal).ToList();
        entry.DefaultOverrides = entry.DefaultOverrides.OrderBy(property => property.Name, StringComparer.Ordinal).ToList();
        entry.Events = entry.Events.OrderBy(item => item.Name, StringComparer.Ordinal).ToList();
        if (kind == "Value") entry.StaticMembers = StaticMembers(type);
        return entry;
    }

    PropertyEntry DescribeProperty(object property, Type forType, Dictionary<string, Type> enums)
    {
        var propertyType = property.GetType();
        var valueType = (Type)propertyType.GetProperty("PropertyType")!.GetValue(property)!;
        TrackEnum(valueType, enums);
        var isAttached = (bool)propertyType.GetProperty("IsAttached")!.GetValue(property)!;
        var isDirect = (bool)propertyType.GetProperty("IsDirect")!.GetValue(property)!;
        var owner = (Type)propertyType.GetProperty("OwnerType")!.GetValue(property)!;
        var entry = new PropertyEntry
        {
            Name = Name(property), Owner = owner.Name, ValueType = Display.TypeName(valueType),
            Kind = isAttached ? "Attached" : isDirect ? "Direct" : "Styled",
            IsReadOnly = (bool)propertyType.GetProperty("IsReadOnly")!.GetValue(property)!,
            Inherits = (bool)propertyType.GetProperty("Inherits")!.GetValue(property)!,
        };
        try
        {
            var metadata = propertyType.GetMethod("GetMetadata", [typeof(Type)])!.Invoke(property, [forType]);
            if (metadata != null)
            {
                entry.DefaultBindingMode = metadata.GetType().GetProperty("DefaultBindingMode")?.GetValue(metadata)?.ToString();
                var styled = metadata.GetType().GetInterfaces().FirstOrDefault(face => face.FullName == "Avalonia.IStyledPropertyMetadata");
                if (styled != null) entry.DefaultValue = Display.Value(styled.GetProperty("DefaultValue")!.GetValue(metadata));
            }
        }
        catch (Exception exception) { _warnings.Add($"metadata {forType.Name}.{entry.Name}: {Inner(exception).Message}"); }
        return entry;
    }

    IEnumerable<EventEntry> RoutedEvents(Type type)
    {
        IEnumerable? events;
        try { events = _routedRegistryType.GetMethod("GetRegistered", [typeof(Type)])!.Invoke(_routedRegistry, [type]) as IEnumerable; }
        catch (Exception exception) { _warnings.Add($"routed events {type.Name}: {Inner(exception).Message}"); yield break; }
        if (events is null) yield break;
        foreach (var routed in events)
        {
            var routedType = routed.GetType();
            var owner = routedType.GetProperty("OwnerType")?.GetValue(routed) as Type;
            if (owner != null && owner != type) continue;
            var args = routedType.GetProperty("EventArgsType")?.GetValue(routed) as Type;
            yield return new EventEntry
            {
                Name = (string)routedType.GetProperty("Name")!.GetValue(routed)!,
                Kind = "Routed",
                Strategy = routedType.GetProperty("RoutingStrategies")?.GetValue(routed)?.ToString(),
                ArgsType = args is null ? "" : Display.TypeName(args),
            };
        }
    }

    List<object> Registered(string method, Type type)
    {
        try
        {
            var result = _registryType.GetMethod(method, [typeof(Type)])!.Invoke(_registry, [type]) as IEnumerable;
            return result?.Cast<object>().ToList() ?? [];
        }
        catch (Exception exception) { _warnings.Add($"{method} {type.Name}: {Inner(exception).Message}"); return []; }
    }

    /// <summary>GetRegisteredAttached also returns properties owned by base types; keep the ones this type owns.</summary>
    // Avalonia indexes attached properties by host type (InputElement...), so a static owner such as KeyboardNavigation
    // is never a key: gather every host's attached properties once and group them by OwnerType.
    Dictionary<Type, List<object>>? _attachedByOwner;
    List<Type> _hostTypes = [];
    List<object> OwnedAttached(Type type)
    {
        _attachedByOwner ??= _hostTypes.SelectMany(host => Registered("GetRegisteredAttached", host)).Distinct()
            .GroupBy(property => (Type)property.GetType().GetProperty("OwnerType")!.GetValue(property)!)
            .ToDictionary(group => group.Key, group => group.ToList());
        return _attachedByOwner.TryGetValue(type, out var owned) ? owned : [];
    }

    /// <summary>XAML markup extensions are duck-typed: MarkupExtension subclasses, any type with a public
    /// ProvideValue, or binding objects used in {Binding}-style syntax.</summary>
    bool IsMarkupExtension(Type type)
    {
        if (type.IsAbstract) return false;
        if (_markupExtension.IsAssignableFrom(type) || type.GetMethods(BindingFlags.Public | BindingFlags.Instance).Any(method => method.Name == "ProvideValue"))
            return true;
        for (var current = type.BaseType; current != null; current = current.BaseType)
            if (current.FullName == "Avalonia.Data.BindingBase") return true;
        return false;
    }

    static string Name(object property) => (string)property.GetType().GetProperty("Name")!.GetValue(property)!;

    // Value providers (Colors, Brushes...): public static fields and properties declared on the type, by name.
    List<string> StaticMembers(Type type)
        => type.GetFields(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly).Where(field => !IsRegistryField(field)).Select(field => field.Name)
            .Concat(type.GetProperties(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly)
                .Where(property => property.GetIndexParameters().Length == 0 && property.GetMethod is { IsPublic: true }).Select(property => property.Name))
            .Distinct().OrderBy(name => name, StringComparer.Ordinal).ToList();
    bool IsRegistryField(FieldInfo field)
    {
        for (var type = field.FieldType; type != null; type = type.BaseType)
            if (type.FullName is "Avalonia.AvaloniaProperty" or "Avalonia.Interactivity.RoutedEvent") return true;
        return false;
    }

    void RunStaticConstructor(Type type)
    {
        try { RuntimeHelpers.RunClassConstructor(type.TypeHandle); }
        catch (Exception exception) { _warnings.Add($"static init {type.FullName}: {Inner(exception).Message}"); }
    }

    static void TrackEnum(Type type, Dictionary<string, Type> enums)
    {
        var target = Nullable.GetUnderlyingType(type) ?? type;
        if (target.IsEnum && target.FullName != null && target.FullName.StartsWith("Avalonia.", StringComparison.Ordinal))
            enums[target.FullName] = target;
    }

    static EnumEntry DescribeEnum(Type type) => new()
    {
        Name = type.Name, FullName = type.FullName!,
        IsFlags = type.GetCustomAttributesData().Any(attribute => attribute.AttributeType.FullName == "System.FlagsAttribute"),
        Members = type.GetFields(BindingFlags.Public | BindingFlags.Static).Select(field => field.Name).ToList(),
    };

    static IEnumerable<object?> Flatten(CustomAttributeTypedArgument argument) =>
        argument.Value is IReadOnlyCollection<CustomAttributeTypedArgument> items ? items.Select(item => item.Value) : [argument.Value];

    IEnumerable<Type> LoadableTypes(Assembly assembly)
    {
        try { return assembly.GetTypes(); }
        catch (ReflectionTypeLoadException exception)
        {
            _warnings.Add($"type load {assembly.GetName().Name}: {exception.LoaderExceptions.FirstOrDefault()?.Message}");
            return exception.Types.Where(type => type != null)!;
        }
    }

    static Type Find(List<Type> types, string fullName) =>
        types.FirstOrDefault(type => type.FullName == fullName) ?? throw new InvalidOperationException($"Avalonia type '{fullName}' not found.");

    static Exception Inner(Exception exception) => exception is TargetInvocationException { InnerException: { } inner } ? Inner(inner) :
        exception is TypeInitializationException { InnerException: { } init } ? Inner(init) : exception;
}
