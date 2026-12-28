using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace MicroSugar.Mxui.Drawing.Css.Compiler;

// One validated symbol catalogue per output in a compiler session. Discovery still
// runs for each document; only identical semantic inputs reuse these read-only tables.
internal sealed class DrawingCompilerSymbols
{
    internal string Signature { get; }
    internal JsonObject? ValueTypes { get; }
    internal readonly Dictionary<string, string> types;
    internal readonly Dictionary<string, DrawingCssPropertySymbol> properties;
    internal readonly Dictionary<string, DrawingXamlObjectSymbol> objects;
    // The pool holds entries weakly; these tables keep the ones they use.
    private readonly List<ObjectEntry> objectEntries = new();
    internal readonly Dictionary<string, NativeXamlObjectSymbol> nativeObjects;
    /// <summary>Declared pseudo-classes per type (full name without global::), merged along base types.</summary>
    internal readonly Dictionary<string, string[]> pseudoClasses = new(StringComparer.Ordinal);
    /// <summary>Avalonia template part name → Mxui part name, per type (full name without global::).</summary>
    internal readonly Dictionary<string, Dictionary<string, string>> partAliases = new(StringComparer.Ordinal);
    internal readonly Dictionary<string, DrawingXamlBorrowedObjectSymbol> borrowedObjects;
    internal readonly Dictionary<string, DrawingXamlAttachedPropertySymbol> attachedProperties;
    internal readonly Dictionary<string, DrawingXamlBindingSourceSymbol> bindingSources;
    internal readonly Dictionary<string, DrawingXamlBindingConverterSymbol> bindingConverters;
    internal readonly Dictionary<string, DrawingXamlStaticMemberSymbol> staticMembers;
    internal readonly Dictionary<string, DrawingXamlFactoryResourceSymbol> resourceFactories;
    internal readonly Dictionary<string, DrawingEffectSymbol> effects;
    internal readonly Dictionary<string, IReadOnlyList<string>> definitions;
    internal readonly IReadOnlyDictionary<string, DrawingXamlObjectSymbol> mappedObjects;
    internal readonly IReadOnlyDictionary<string, NativeXamlObjectSymbol> mappedNativeObjects;
    internal readonly IReadOnlyDictionary<string, string> mappedTypes;
    internal DrawingCompilerSymbols(string signature, string? extensions, string[] indexes, JsonObject? discovered, string symbolsPath,
        DrawingCompilerSymbolPool? pool = null)
    {
        pool ??= new DrawingCompilerSymbolPool();
        Signature = signature;
        using var manifest = BuiltInCompilerMetadata.Merge(extensions, indexes, discovered);
        ValueTypes = manifest.RootElement.TryGetProperty("valueTypes", out var values)
            ? JsonNode.Parse(values.GetRawText()) as JsonObject : null;
        using var valueScope = DrawingClrValueScope.Enter(ValueTypes);
        // Numeric value kinds have a meaning only together with these contracts.
        var contracts = ValueTypes is null ? "" : DrawingCompilerDriver.SymbolSignature([values.GetRawText()]);
        types = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var symbol in manifest.RootElement.GetProperty("types").EnumerateObject())
            types.Add(symbol.Name, symbol.Value.GetString() ?? throw new FormatException("A type symbol cannot be null."));

        properties = new Dictionary<string, DrawingCssPropertySymbol>(StringComparer.Ordinal);
        foreach (var symbol in manifest.RootElement.GetProperty("properties").EnumerateObject())
            properties.Add(symbol.Name, pool.Share("properties", contracts, symbol, ReadProperty));

        objects = new Dictionary<string, DrawingXamlObjectSymbol>(StringComparer.Ordinal);
        if (manifest.RootElement.TryGetProperty("objects", out var objectTable))
            foreach (var symbol in objectTable.EnumerateObject())
            {
                var entry = pool.Share("objects", contracts, symbol, ReadObject);
                objectEntries.Add(entry);
                objects.Add(symbol.Name, entry.Symbol);
                var type = entry.Symbol.TypeName.StartsWith("global::", StringComparison.Ordinal) ? entry.Symbol.TypeName["global::".Length..] : entry.Symbol.TypeName;
                if (entry.PseudoClasses is not null) pseudoClasses[type] = entry.PseudoClasses;
                if (entry.PartAliases is { Count: > 0 }) partAliases[type] = entry.PartAliases;
            }

        nativeObjects = new Dictionary<string, NativeXamlObjectSymbol>(StringComparer.Ordinal);
        if (manifest.RootElement.TryGetProperty("nativeObjects", out var nativeTable))
            foreach (var symbol in nativeTable.EnumerateObject())
                nativeObjects.Add(symbol.Name, pool.Share("nativeObjects", contracts, symbol, ReadNativeObject));

        borrowedObjects = new Dictionary<string, DrawingXamlBorrowedObjectSymbol>(StringComparer.Ordinal);
        if (manifest.RootElement.TryGetProperty("borrowedObjects", out var borrowedTable))
            foreach (var symbol in borrowedTable.EnumerateObject())
            {
                var type = symbol.Value.GetProperty("type").GetString()
                    ?? throw new FormatException($"Borrowed object '{symbol.Name}' needs a type.");
                borrowedObjects.Add(symbol.Name, new DrawingXamlBorrowedObjectSymbol(type));
            }

        attachedProperties = new Dictionary<string, DrawingXamlAttachedPropertySymbol>(StringComparer.Ordinal);
        if (manifest.RootElement.TryGetProperty("attachedProperties", out var attachedTable))
            foreach (var symbol in attachedTable.EnumerateObject())
                attachedProperties.Add(symbol.Name, pool.Share("attachedProperties", contracts, symbol, ReadAttachedProperty));

        bindingSources = new Dictionary<string, DrawingXamlBindingSourceSymbol>(StringComparer.Ordinal);
        if (manifest.RootElement.TryGetProperty("bindingSources", out var bindingTable))
            foreach (var symbol in bindingTable.EnumerateObject())
            {
                var kindText = symbol.Value.GetProperty("kind").GetString();
                if (!Enum.TryParse<DrawingCssValueKind>(kindText, ignoreCase: false, out var kind) ||
                    !DrawingCssCompiler.IsBindingKind(kind))
                    throw new FormatException($"Binding source '{symbol.Name}' has an invalid kind.");
                var sourceNullable = ReadOptionalBoolean(symbol.Value, "nullable");
                if (symbol.Value.TryGetProperty("segments", out var segmentTable))
                {
                    var segments = new List<DrawingXamlBindingPathSegmentSymbol>();
                    foreach (var segment in segmentTable.EnumerateArray())
                        segments.Add(new DrawingXamlBindingPathSegmentSymbol(
                            segment.GetProperty("type").GetString() ?? throw new FormatException("A binding segment needs a type."),
                            segment.GetProperty("property").GetString() ?? throw new FormatException("A binding segment needs a property."),
                            segment.TryGetProperty("index", out var indexer) ? indexer.GetString() : null));
                    if (segments.Count < 1)
                        throw new FormatException($"Binding source '{symbol.Name}' needs at least one segment.");
                    bindingSources.Add(symbol.Name, new DrawingXamlBindingSourceSymbol(
                        segments[0].TypeName, segments[segments.Count - 1].PropertyName, kind, segments, sourceNullable, ReadOptionalBoolean(symbol.Value, "writable"),
                        symbol.Value.TryGetProperty("valueType", out var valueType) ? valueType.GetString() : null));
                }
                else
                {
                    var type = symbol.Value.GetProperty("type").GetString()
                        ?? throw new FormatException($"Binding source '{symbol.Name}' needs a type.");
                    var propertyName = symbol.Value.GetProperty("property").GetString()
                        ?? throw new FormatException($"Binding source '{symbol.Name}' needs a property.");
                    bindingSources.Add(symbol.Name, new DrawingXamlBindingSourceSymbol(type, propertyName, kind, IsNullable: sourceNullable, IsWritable: ReadOptionalBoolean(symbol.Value, "writable"),
                        ValueTypeName: symbol.Value.TryGetProperty("valueType", out var valueType) ? valueType.GetString() : null));
                }
            }

        bindingConverters = new Dictionary<string, DrawingXamlBindingConverterSymbol>(StringComparer.Ordinal);
        if (manifest.RootElement.TryGetProperty("bindingConverters", out var converterTable))
            foreach (var symbol in converterTable.EnumerateObject())
            {
                if (symbol.Value.TryGetProperty("assignment", out var assignment))
                {
                    var fromType = symbol.Value.GetProperty("source").GetString()!;
                    var toType = symbol.Value.GetProperty("destination").GetString()!;
                    if (!DrawingBindingPathSyntax.ValidType(fromType) || !DrawingBindingPathSyntax.ValidType(toType))
                        throw new FormatException("Invalid binding assignment types.");
                    bindingConverters.Add(symbol.Name, new DrawingXamlBindingConverterSymbol(fromType, "", default, default)
                    {
                        Assignment = new(fromType, toType, assignment.GetString()!)
                    });
                    continue;
                }
                var type = symbol.Value.GetProperty("type").GetString()
                    ?? throw new FormatException($"Binding converter '{symbol.Name}' needs a type.");
                var method = symbol.Value.GetProperty("method").GetString()
                    ?? throw new FormatException($"Binding converter '{symbol.Name}' needs a method.");
                var from = symbol.Value.GetProperty("from").GetString();
                var to = symbol.Value.GetProperty("to").GetString();
                if (!Enum.TryParse<DrawingCssValueKind>(from, ignoreCase: false, out var sourceKind) ||
                    !DrawingCssCompiler.IsBindingKind(sourceKind) ||
                    !Enum.TryParse<DrawingCssValueKind>(to, ignoreCase: false, out var targetKind) ||
                    !DrawingCssCompiler.IsBindingKind(targetKind))
                    throw new FormatException($"Binding converter '{symbol.Name}' has invalid value kinds.");
                DrawingCssValueKind? parameterKind = null;
                if (symbol.Value.TryGetProperty("parameterKind", out var parameterToken))
                {
                    if (!Enum.TryParse<DrawingCssValueKind>(parameterToken.GetString(), ignoreCase: false, out var parsedKind) ||
                        !DrawingCssCompiler.IsBindingKind(parsedKind))
                        throw new FormatException($"Binding converter '{symbol.Name}' has an invalid parameter kind.");
                    parameterKind = parsedKind;
                }
                var parameterNullable = ReadOptionalBoolean(symbol.Value, "parameterNullable");
                if (parameterNullable && (parameterKind is not { } optionalKind || !DrawingCssCompiler.IsNullableKind(optionalKind)))
                    throw new FormatException($"Binding converter '{symbol.Name}' requires a scalar parameterKind for parameterNullable.");
                var convertBackMethod = symbol.Value.TryGetProperty("convertBack", out var reverseToken)
                    ? reverseToken.GetString() : null;
                if (convertBackMethod is not null && !DrawingCssCompiler.IsValidIdentifier(convertBackMethod))
                    throw new FormatException($"Binding converter '{symbol.Name}' has an invalid convertBack method.");
                bindingConverters.Add(symbol.Name, new DrawingXamlBindingConverterSymbol(
                    type, method, sourceKind, targetKind, parameterKind, parameterNullable, convertBackMethod,
                    symbol.Value.TryGetProperty("inputNullable", out var inputNullable) ? inputNullable.GetBoolean() : null,
                    symbol.Value.TryGetProperty("reverseInputNullable", out var reverseInputNullable) ? reverseInputNullable.GetBoolean() : null));
            }

        staticMembers = new Dictionary<string, DrawingXamlStaticMemberSymbol>(StringComparer.Ordinal);
        if (manifest.RootElement.TryGetProperty("staticMembers", out var staticTable))
            foreach (var symbol in staticTable.EnumerateObject())
            {
                var type = symbol.Value.GetProperty("type").GetString()
                    ?? throw new FormatException($"Static member '{symbol.Name}' needs a type.");
                var member = symbol.Value.GetProperty("member").GetString()
                    ?? throw new FormatException($"Static member '{symbol.Name}' needs a member.");
                var kindText = symbol.Value.GetProperty("kind").GetString();
                if (!Enum.TryParse<DrawingCssValueKind>(kindText, ignoreCase: false, out var kind) ||
                    !DrawingCssCompiler.IsBindingKind(kind) ||
                    !DrawingCssCompiler.IsValidQualifiedType(type) ||
                    !DrawingCssCompiler.IsValidIdentifier(member))
                    throw new FormatException($"Static member '{symbol.Name}' has an invalid symbol.");
                staticMembers.Add(symbol.Name, new DrawingXamlStaticMemberSymbol(type, member, kind));
            }

        resourceFactories = new Dictionary<string, DrawingXamlFactoryResourceSymbol>(StringComparer.Ordinal);
        if (manifest.RootElement.TryGetProperty("resourceFactories", out var factoryTable))
            foreach (var symbol in factoryTable.EnumerateObject())
            {
                var type = symbol.Value.GetProperty("type").GetString()
                    ?? throw new FormatException($"Resource factory '{symbol.Name}' needs a type.");
                var method = symbol.Value.GetProperty("factory").GetString()
                    ?? throw new FormatException($"Resource factory '{symbol.Name}' needs a factory.");
                if (!DrawingCssCompiler.IsValidIdentifier(symbol.Name) ||
                    !DrawingCssCompiler.IsValidQualifiedType(type) ||
                    !DrawingCssCompiler.IsValidQualifiedType(method))
                    throw new FormatException($"Resource factory '{symbol.Name}' has an invalid symbol.");
                resourceFactories.Add(symbol.Name, new DrawingXamlFactoryResourceSymbol(type, method));
            }

        effects = new Dictionary<string, DrawingEffectSymbol>(StringComparer.Ordinal);
        if (manifest.RootElement.TryGetProperty("effects", out var effectTable))
            foreach (var symbol in effectTable.EnumerateObject())
            {
                var type = symbol.Value.GetProperty("type").GetString()
                    ?? throw new FormatException($"Effect '{symbol.Name}' needs a type.");
                var factory = symbol.Value.TryGetProperty("factory", out var factoryToken)
                    ? factoryToken.GetString() : null;
                var arguments = new List<DrawingCssValueKind>();
                foreach (var token in symbol.Value.GetProperty("arguments").EnumerateArray())
                {
                    if (!Enum.TryParse<DrawingCssValueKind>(token.GetString(), ignoreCase: false, out var kind) ||
                        !Enum.IsDefined(kind))
                        throw new FormatException($"Effect '{symbol.Name}' has an invalid argument kind.");
                    arguments.Add(kind);
                }
                effects.Add(symbol.Name, new DrawingEffectSymbol(type, arguments, factory));
            }

        var xmlnsDefinitions = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        if (manifest.RootElement.TryGetProperty("xmlnsAssemblies", out var xmlnsAssemblies))
        {
            var paths = xmlnsAssemblies.EnumerateArray().Select(entry =>
                Path.GetFullPath(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(symbolsPath))!,
                    entry.GetString() ?? throw new FormatException("An xmlns assembly path cannot be null."))));
            foreach (var definition in XamlNamespaceMappings.ReadAssemblies(paths))
                foreach (var clr in definition.Value)
                    XamlNamespaceMappings.Add(xmlnsDefinitions, definition.Key, clr);
        }
        if (manifest.RootElement.TryGetProperty("xmlnsDefinitions", out var xmlnsTable))
            foreach (var entry in xmlnsTable.EnumerateArray())
                XamlNamespaceMappings.Add(xmlnsDefinitions,
                    entry.GetProperty("xmlNamespace").GetString(), entry.GetProperty("clrNamespace").GetString());
        definitions = xmlnsDefinitions.ToDictionary(entry => entry.Key,
            entry => (IReadOnlyList<string>)entry.Value, StringComparer.Ordinal);
        mappedObjects = XamlNamespaceMappings.Expand(objects, definitions, static symbol => symbol.TypeName);
        mappedNativeObjects = XamlNamespaceMappings.Expand(nativeObjects, definitions, static symbol => symbol.TypeName);
        mappedTypes = XamlNamespaceMappings.Expand(types, definitions, static symbol => symbol);
    }
    // "Auto,Unlimited" XAML keyword meanings ([XamlKeywords] on the property field).
    private sealed record ObjectEntry(DrawingXamlObjectSymbol Symbol, string[]? PseudoClasses, Dictionary<string, string>? PartAliases);
    private static DrawingCssPropertySymbol ReadProperty(JsonProperty symbol)
    {
        var field = symbol.Value.GetProperty("field").GetString()
            ?? throw new FormatException($"Property '{symbol.Name}' needs a field.");
        var kindText = symbol.Value.GetProperty("kind").GetString();
        if (!Enum.TryParse<DrawingCssValueKind>(kindText, ignoreCase: false, out var kind) ||
            !DrawingCssCompiler.IsBindingKind(kind))
            throw new FormatException($"Property '{symbol.Name}' has an invalid kind.");
        var nullable = ReadOptionalBoolean(symbol.Value, "nullable");
        if (nullable && !DrawingCssCompiler.IsNullableKind(kind))
            throw new FormatException($"Property '{symbol.Name}' cannot declare nullable for kind '{kind}'.");
        Dictionary<string, string>? owners = null;
        if (symbol.Value.TryGetProperty("owners", out var ownerFields))
        {
            if (ownerFields.ValueKind != JsonValueKind.Object)
                throw new FormatException($"Property '{symbol.Name}' needs an owners object.");
            owners = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var owner in ownerFields.EnumerateObject())
            {
                var ownerField = owner.Value.GetString();
                if (!DrawingCssCompiler.IsValidQualifiedType(owner.Name) || ownerField is null ||
                    !DrawingCssCompiler.IsValidQualifiedType(ownerField))
                    throw new FormatException($"Property '{symbol.Name}' has invalid owner metadata.");
                owners.Add(owner.Name, ownerField);
            }
            if (owners.Count == 0) throw new FormatException($"Property '{symbol.Name}' needs at least one owner.");
        }
        Dictionary<string, bool>? ownerNullable = null;
        if (symbol.Value.TryGetProperty("ownerNullable", out var nullability))
        {
            if (owners is null || nullability.ValueKind != JsonValueKind.Object)
                throw new FormatException($"Property '{symbol.Name}' requires supported nullable owners for ownerNullable.");
            ownerNullable = new Dictionary<string, bool>(StringComparer.Ordinal);
            foreach (var owner in nullability.EnumerateObject())
            {
                var identity = owner.Name.StartsWith("global::", StringComparison.Ordinal) ? owner.Name : "global::" + owner.Name;
                if (!owners.Keys.Any(key => (key.StartsWith("global::", StringComparison.Ordinal) ? key : "global::" + key) == identity) ||
                    owner.Value.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
                    throw new FormatException($"Property '{symbol.Name}' has invalid ownerNullable metadata.");
                var optional = owner.Value.GetBoolean();
                if (ownerNullable.TryGetValue(identity, out var previous) && previous != optional)
                    throw new FormatException($"Property '{symbol.Name}' has conflicting ownerNullable metadata.");
                ownerNullable[identity] = optional;
            }
        }
        var defaultMode = symbol.Value.TryGetProperty("defaultBindingMode", out var modeToken) ? modeToken.GetString() : "OneWay";
        if (defaultMode is not ("OneWay" or "TwoWay" or "OneTime" or "OneWayToSource")) throw new FormatException($"Property '{symbol.Name}' has an invalid defaultBindingMode.");
        var readOnly = symbol.Value.TryGetProperty("readOnly", out var readOnlyToken) && readOnlyToken.GetBoolean();
        Dictionary<string, bool>? readOwners = null;
        if (symbol.Value.TryGetProperty("ownerReadOnly", out var readOwnerToken))
        {
            if (owners is null || readOwnerToken.ValueKind != JsonValueKind.Object) throw new FormatException("Invalid ownerReadOnly metadata.");
            readOwners = new Dictionary<string, bool>(StringComparer.Ordinal);
            foreach (var owner in readOwnerToken.EnumerateObject())
            {
                if (!owners.ContainsKey(owner.Name)) throw new FormatException("Unknown read-only property owner: " + owner.Name);
                readOwners.Add(owner.Name, owner.Value.GetBoolean());
            }
        }
        Dictionary<string, DrawingCssValueKind>? ownerKinds = null;
        if (symbol.Value.TryGetProperty("ownerKinds", out var kindOwners))
        {
            if (owners is null || kindOwners.ValueKind != JsonValueKind.Object) throw new FormatException("Invalid ownerKinds metadata.");
            ownerKinds = new(StringComparer.Ordinal);
            foreach (var owner in kindOwners.EnumerateObject())
            {
                if (!owners.ContainsKey(owner.Name) || !Enum.TryParse<DrawingCssValueKind>(owner.Value.GetString(), out var ownerKind))
                    throw new FormatException("Invalid property kind for owner: " + owner.Name);
                ownerKinds.Add(owner.Name, ownerKind);
            }
        }
        if (ownerNullable is not null)
            foreach (var owner in ownerNullable)
                if (owner.Value && !DrawingCssCompiler.IsNullableKind(ownerKinds?.GetValueOrDefault(owner.Key, kind) ?? kind))
                    throw new FormatException($"Property '{symbol.Name}' has unsupported nullability for owner '{owner.Key}'.");
        Dictionary<string, string>? bindingModes = null;
        if (symbol.Value.TryGetProperty("ownerBindingModes", out var modes))
        {
            if (owners is null || modes.ValueKind != JsonValueKind.Object) throw new FormatException("Invalid ownerBindingModes metadata.");
            bindingModes = new(StringComparer.Ordinal);
            foreach (var owner in modes.EnumerateObject())
            {
                if (!owners.ContainsKey(owner.Name) || owner.Value.GetString() is not ("OneWay" or "TwoWay" or "OneTime" or "OneWayToSource"))
                    throw new FormatException("Invalid binding mode for owner: " + owner.Name);
                bindingModes.Add(owner.Name, owner.Value.GetString()!);
            }
        }
        Dictionary<string, string>? ownerKeywords = null;
        if (symbol.Value.TryGetProperty("ownerKeywords", out var keywordOwners))
        {
            if (owners is null || keywordOwners.ValueKind != JsonValueKind.Object) throw new FormatException("Invalid ownerKeywords metadata.");
            ownerKeywords = new(StringComparer.Ordinal);
            foreach (var owner in keywordOwners.EnumerateObject())
                ownerKeywords.Add(owner.Name, ValidKeywords(owner.Value.GetString(), symbol.Name));
        }
        return new DrawingCssPropertySymbol(field, kind, nullable, owners, ownerNullable, defaultMode, readOnly, readOwners, ownerKinds, bindingModes,
            ReadKeywords(symbol.Value, "keywords"), ownerKeywords);
    }

    private static ObjectEntry ReadObject(JsonProperty symbol)
    {
        var type = symbol.Value.GetProperty("type").GetString()
            ?? throw new FormatException($"Object '{symbol.Name}' needs a type.");
        string[]? states = null;
        if (symbol.Value.TryGetProperty("pseudoClasses", out var declaredStates) && declaredStates.ValueKind == JsonValueKind.Array)
            states = declaredStates.EnumerateArray().Select(state => state.GetString() ?? "").Where(state => state.Length != 0).ToArray();
        Dictionary<string, string>? aliases = null;
        var contentText = symbol.Value.GetProperty("content").GetString();
        if (!Enum.TryParse<DrawingXamlContentKind>(contentText, ignoreCase: false, out var content) ||
            !Enum.IsDefined(content))
            throw new FormatException($"Object '{symbol.Name}' has an invalid content mode.");
        var allowed = new List<string>();
        foreach (var property in symbol.Value.GetProperty("properties").EnumerateArray())
            allowed.Add(property.GetString() ?? throw new FormatException("An object property cannot be null."));
        var contentProperty = symbol.Value.TryGetProperty("contentProperty", out var field)
            ? field.GetString() : null;
        var contentPropertyName = symbol.Value.TryGetProperty("contentPropertyName", out var contentName)
            ? contentName.GetString() : null;
        var collections = new Dictionary<string, DrawingXamlCollectionSymbol>(StringComparer.Ordinal);
        if (symbol.Value.TryGetProperty("collections", out var collectionTable))
            foreach (var collection in collectionTable.EnumerateObject())
            {
                var member = collection.Value.GetProperty("member").GetString()
                    ?? throw new FormatException($"Collection '{collection.Name}' needs a member.");
                var kindText = collection.Value.GetProperty("kind").GetString();
                DrawingCssValueKind? kind = null;
                if (kindText != "Object")
                {
                    if (!Enum.TryParse<DrawingCssValueKind>(kindText, ignoreCase: false, out var parsedKind) ||
                        !DrawingCssCompiler.IsBindingKind(parsedKind))
                        throw new FormatException($"Collection '{collection.Name}' has an invalid kind.");
                    kind = parsedKind;
                }
                collections.Add(collection.Name, new DrawingXamlCollectionSymbol(member, kind,
                    collection.Value.TryGetProperty("collectionType", out var collectionType) ? collectionType.GetString() : null,
                    ReadOptionalBoolean(collection.Value, "assign")));
            }
        var objectProperties = new Dictionary<string, DrawingXamlObjectPropertySymbol>(StringComparer.Ordinal);
        if (symbol.Value.TryGetProperty("objectProperties", out var objectPropertyTable))
            foreach (var property in objectPropertyTable.EnumerateObject())
            {
                var member = property.Value.GetProperty("member").GetString()
                    ?? throw new FormatException($"Object property '{property.Name}' needs a member.");
                objectProperties.Add(property.Name, new DrawingXamlObjectPropertySymbol(
                    member, ReadOptionalBoolean(property.Value, "nullable"), ReadOptionalBoolean(property.Value, "anyObject")));
            }
        var clrContent = ReadOptionalBoolean(symbol.Value, "clrContent");
        var contentNullable = ReadOptionalBoolean(symbol.Value, "contentNullable");
        if (contentNullable && (content != DrawingXamlContentKind.Content || !clrContent && contentProperty is null))
            throw new FormatException($"Object '{symbol.Name}' needs a Content property field for contentNullable.");
        List<DrawingXamlTemplatePartSymbol>? parts = null;
        if (symbol.Value.TryGetProperty("templateParts", out var partTable))
        {
            parts = new(); var partNames = new HashSet<string>(StringComparer.Ordinal);
            foreach (var part in partTable.EnumerateArray())
            {
                var partName = part.GetProperty("name").GetString(); var partType = part.GetProperty("type").GetString();
                var requirement = part.GetProperty("requirement").GetString();
                var condition = part.TryGetProperty("requiredWhen", out var when) && when.ValueKind != JsonValueKind.Null ? when.GetString() : null;
                var compatible = part.TryGetProperty("compatibleType", out var alternative) && alternative.ValueKind != JsonValueKind.Null ? alternative.GetString() : null;
                if (string.IsNullOrWhiteSpace(partName) || !partNames.Add(partName) || partType is null || !DrawingCssCompiler.IsValidQualifiedType(partType) ||
                    compatible is not null && !DrawingCssCompiler.IsValidQualifiedType(compatible) ||
                    requirement is not ("Optional" or "Required" or "Conditional") || requirement == "Conditional" && string.IsNullOrWhiteSpace(condition))
                    throw new FormatException("Invalid template part metadata for " + symbol.Name);
                var partAlias = part.TryGetProperty("alias", out var aliasValue) && aliasValue.ValueKind != JsonValueKind.Null ? aliasValue.GetString() : null;
                parts.Add(new(partName, partType, requirement, condition, compatible, partAlias));
            }
            aliases = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var part in parts.Where(part => part.Alias is not null))
                if (string.IsNullOrWhiteSpace(part.Alias) || partNames.Contains(part.Alias!) || !aliases.TryAdd(part.Alias!, part.Name))
                    throw new FormatException($"Invalid template part alias '{part.Alias}' for {symbol.Name}: it must be unique and differ from every Mxui part name.");
        }
        var assignable = symbol.Value.TryGetProperty("assignableTypes", out var typeTable)
            ? typeTable.EnumerateArray().Select(value => value.GetString() ?? throw new FormatException("Invalid assignable type metadata.")).ToArray() : null;
        var itemContent = ReadOptionalBoolean(symbol.Value, "itemContent");
        if (itemContent && (content != DrawingXamlContentKind.Children || contentPropertyName is null))
            throw new FormatException($"Object '{symbol.Name}' declares itemContent without a Children-mode content property.");
        var clrProperties = new Dictionary<string, DrawingXamlClrPropertySymbol>(StringComparer.Ordinal);
        if (symbol.Value.TryGetProperty("clrProperties", out var clrTable))
            foreach (var clr in clrTable.EnumerateObject())
                if (Enum.TryParse<DrawingCssValueKind>(clr.Value.GetProperty("kind").GetString(), false, out var clrKind))
                    clrProperties.Add(clr.Name, new DrawingXamlClrPropertySymbol(clr.Value.GetProperty("member").GetString()!, clrKind, ReadOptionalBoolean(clr.Value, "nullable")));
        return new ObjectEntry(new DrawingXamlObjectSymbol(type, content, allowed,
            contentProperty, contentPropertyName, collections, objectProperties, contentNullable, parts, assignable, clrContent, itemContent, clrProperties.Count == 0 ? null : clrProperties), states, aliases);
    }

    private static NativeXamlObjectSymbol ReadNativeObject(JsonProperty symbol)
    {
        var type = symbol.Value.GetProperty("type").GetString()
            ?? throw new FormatException($"Native object '{symbol.Name}' needs a type.");
        if (!DrawingCssCompiler.IsValidQualifiedType(type) ||
            !Enum.TryParse<NativeXamlContentKind>(symbol.Value.GetProperty("content").GetString(),
                ignoreCase: false, out var content) || !Enum.IsDefined(content))
            throw new FormatException($"Native object '{symbol.Name}' has an invalid type or content mode.");
        var nativeProperties = new Dictionary<string, DrawingCssValueKind>(StringComparer.Ordinal);
        foreach (var property in symbol.Value.GetProperty("properties").EnumerateObject())
        {
            if (!DrawingCssCompiler.IsValidIdentifier(property.Name) ||
                !Enum.TryParse<DrawingCssValueKind>(property.Value.GetString(),
                    ignoreCase: false, out var kind) ||
                !DrawingCssCompiler.IsBindingKind(kind))
                throw new FormatException($"Native property '{property.Name}' has an unsupported kind.");
            nativeProperties.Add(property.Name, kind);
        }
        var nullableProperties = new List<string>();
        if (symbol.Value.TryGetProperty("nullableProperties", out var optionalProperties))
        {
            if (optionalProperties.ValueKind != JsonValueKind.Array)
                throw new FormatException("Nullable native property metadata must be an array of property names.");
            foreach (var optional in optionalProperties.EnumerateArray())
            {
                if (optional.ValueKind != JsonValueKind.String)
                    throw new FormatException("Nullable native property names must be strings.");
                var name = optional.GetString();
                if (name is null || !nativeProperties.ContainsKey(name) || nullableProperties.Contains(name))
                    throw new FormatException("Invalid nullable native property metadata.");
                nullableProperties.Add(name);
            }
        }
        var nativeFields = symbol.Value.TryGetProperty("fields", out var fields) ? fields.EnumerateObject()
            .ToDictionary(field => field.Name, field => field.Value.GetString()!, StringComparer.Ordinal) : null;
        return new NativeXamlObjectSymbol(type, content, nativeProperties, nullableProperties, nativeFields);
    }

    private static DrawingXamlAttachedPropertySymbol ReadAttachedProperty(JsonProperty symbol)
    {
        var field = symbol.Value.GetProperty("field").GetString()
            ?? throw new FormatException($"Attached property '{symbol.Name}' needs a field.");
        var kindText = symbol.Value.GetProperty("kind").GetString();
        if (!Enum.TryParse<DrawingCssValueKind>(kindText, ignoreCase: false, out var kind) ||
            !DrawingCssCompiler.IsNullableKind(kind))
            throw new FormatException($"Attached property '{symbol.Name}' has an invalid kind.");
        var targets = new List<string>();
        foreach (var target in symbol.Value.GetProperty("targets").EnumerateArray())
            targets.Add(target.GetString() ?? throw new FormatException("An attached target cannot be null."));
        var nullable = ReadOptionalBoolean(symbol.Value, "nullable");
        if (nullable && !DrawingCssCompiler.IsNullableKind(kind))
            throw new FormatException($"Attached property '{symbol.Name}' has an unsupported nullable kind.");
        return new DrawingXamlAttachedPropertySymbol(
            new DrawingCssPropertySymbol(field, kind, nullable, Keywords: ReadKeywords(symbol.Value, "keywords")), targets);
    }

    static string? ReadKeywords(JsonElement element, string name) =>
        element.TryGetProperty(name, out var token) ? ValidKeywords(token.GetString(), name) : null;
    static string ValidKeywords(string? value, string owner)
    {
        var parts = value?.Split(',');
        if (parts is not { Length: 2 } || parts.Any(part => part is not ("Invalid" or "Zero" or "NaN" or "Null" or "Unset" or "PositiveInfinity")))
            throw new FormatException($"Invalid XAML keyword metadata for '{owner}': '{value}'.");
        return value!;
    }
    static bool ReadOptionalBoolean(JsonElement element, string name)
    {
        if (!element.TryGetProperty(name, out var value)) return false;
        if (value.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
            throw new FormatException($"'{name}' must be a JSON Boolean.");
        return value.GetBoolean();
    }
}
