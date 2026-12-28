using System.Text;
using System.Text.RegularExpressions;

namespace MicroSugar.Mxui.AvaloniaInventory;

public sealed class GapDocument
{
    public string AvaloniaVersion { get; set; } = "";
    public Dictionary<string, int> Summary { get; set; } = [];
    public List<TypeGap> Types { get; set; } = [];
    public List<TypeGap> AttachedOwners { get; set; } = [];
    public List<EnumGap> Enums { get; set; } = [];
    public List<NameGap> MarkupExtensions { get; set; } = [];
    public List<NameGap> ValueTypes { get; set; } = [];
}

public sealed class TypeGap
{
    public string Avalonia { get; set; } = "";
    public string? Mxui { get; set; }
    /// <summary>matched, renamed (seed), missing, outOfScope.</summary>
    public string Status { get; set; } = "";
    public string? Note { get; set; }
    public bool IsAbstract { get; set; }
    /// <summary>Set when the mapped Avalonia base type does not map to an ancestor of the Mxui type.</summary>
    public string? BaseMismatch { get; set; }
    public string? ContentProperty { get; set; }
    public List<PropertyGap> Properties { get; set; } = [];
    public List<string> MissingPseudoClasses { get; set; } = [];
    public List<string>? ConvertedPseudoClasses { get; set; }
    /// <summary>Mxui type that carries this type's visual states, from the seed's styleTypes.</summary>
    public string? StyleType { get; set; }
    public List<string> MissingTemplateParts { get; set; } = [];
    /// <summary>Parts with a structural conversion rule in the seed ("PART_x → merge PART_y").</summary>
    public List<string>? ConvertedTemplateParts { get; set; }
    public List<string> MissingEvents { get; set; } = [];
    /// <summary>Events without a same-named Mxui event that the converter expresses (seed converterHandled).</summary>
    public Dictionary<string, string> ConvertedEvents { get; set; } = [];
}

public sealed class PropertyGap
{
    public string Name { get; set; } = "";
    public string? MxuiName { get; set; }
    /// <summary>matched, renamed, mismatch, missing.</summary>
    public string Status { get; set; } = "";
    public string AvaloniaType { get; set; } = "";
    public string? MxuiType { get; set; }
    public List<string> Differences { get; set; } = [];
    public string? Note { get; set; }
}

public sealed class EnumGap
{
    public string Avalonia { get; set; } = "";
    public string? Mxui { get; set; }
    public string Status { get; set; } = "";
    public List<string> MissingMembers { get; set; } = [];
    public string? Note { get; set; }
    /// <summary>Members without a Mxui counterpart that the seed accounts for (out of scope, compiler or converter), with the reason.</summary>
    public Dictionary<string, string>? HandledMembers { get; set; }
}

public sealed class NameGap
{
    public string Avalonia { get; set; } = "";
    public string? Mxui { get; set; }
    public string Status { get; set; } = "";
    public string? Note { get; set; }
    /// <summary>Static values (Colors.AliceBlue...) the Mxui counterpart lacks, by name.</summary>
    public List<string>? MissingStaticMembers { get; set; }
}

/// <summary>Compares the two inventories through the hand-maintained seed. Name heuristics only propose
/// candidates (Drawing prefix, same name); every non-trivial decision belongs in the seed.</summary>
internal sealed class InventoryDiff(InventoryDocument avalonia, InventoryDocument mxui, MappingSeed seed)
{
    readonly Dictionary<string, TypeEntry> _avalonia = avalonia.Types.ToDictionary(type => type.FullName, StringComparer.Ordinal);
    readonly Dictionary<string, TypeEntry> _mxui = mxui.Types.ToDictionary(type => type.FullName, StringComparer.Ordinal);
    readonly ILookup<string, TypeEntry> _mxuiByName = mxui.Types.ToLookup(type => type.Name, StringComparer.Ordinal);

    readonly ILookup<string, PropertyEntry> _mxuiAttached = mxui.Types.SelectMany(type => type.AttachedProperties)
        .ToLookup(property => property.Name, StringComparer.Ordinal);

    /// <summary>Every Avalonia member is compared once, on the type that declares it, against the
    /// effective (inherited) surface of the mapped Mxui type. Abstract bases are included so that
    /// base-class properties are not counted again on every derived control.</summary>
    public GapDocument Compute()
    {
        var gap = new GapDocument { AvaloniaVersion = avalonia.Version };
        var propertiesInMissingTypes = 0;
        foreach (var type in avalonia.Types.Where(type => type.Kind == "Element" && type.XamlVisible))
        {
            var compared = CompareElement(type);
            if (compared.Mxui is null) propertiesInMissingTypes += type.Properties.Count;
            gap.Types.Add(compared);
        }
        foreach (var type in avalonia.Types.Where(type => type.AttachedProperties.Count > 0))
            gap.AttachedOwners.Add(CompareAttached(type));
        foreach (var type in avalonia.Types.Where(type => type.Kind == "MarkupExtension" && !type.IsAbstract))
            gap.MarkupExtensions.Add(CompareName(type));
        foreach (var type in avalonia.Types.Where(type => type.Kind == "Value" && type.XamlVisible))
            {
                var valueGap = CompareName(type);
                if (type.StaticMembers.Count > 0 && valueGap.Mxui is { } mxValue && mxui.Types.FirstOrDefault(candidate => candidate.FullName == mxValue) is { } mxEntry)
                {
                    var absent = type.StaticMembers.Where(member => !mxEntry.StaticMembers.Contains(member, StringComparer.Ordinal) &&
                        seed.OutOfScope.GetValueOrDefault(type.Name + "." + member) is null && seed.CompilerHandled.GetValueOrDefault(type.Name + "." + member) is null &&
                seed.ConverterHandled.GetValueOrDefault(type.Name + "." + member) is null).ToList();
                    if (absent.Count > 0) valueGap.MissingStaticMembers = absent;
                }
                gap.ValueTypes.Add(valueGap);
            }
        foreach (var entry in avalonia.Enums)
            gap.Enums.Add(CompareEnum(entry));

        var properties = gap.Types.SelectMany(type => type.Properties).ToList();
        var attached = gap.AttachedOwners.SelectMany(type => type.Properties).ToList();
        var concrete = gap.Types.Where(type => !type.IsAbstract).ToList();
        gap.Summary = new Dictionary<string, int>
        {
            ["types.total"] = concrete.Count,
            ["types.matched"] = concrete.Count(type => type.Status is "matched" or "renamed"),
            ["types.missing"] = concrete.Count(type => type.Status == "missing"),
            ["types.outOfScope"] = concrete.Count(type => type.Status == "outOfScope"),
            ["types.compiler"] = concrete.Count(type => type.Status == "compiler"),
            ["abstractTypes.total"] = gap.Types.Count - concrete.Count,
            ["abstractTypes.missing"] = gap.Types.Count(type => type.IsAbstract && type.Status == "missing"),
            ["types.baseMismatch"] = gap.Types.Count(type => type.BaseMismatch != null),
            ["properties.inMissingTypes"] = propertiesInMissingTypes,
            ["properties.total"] = properties.Count,
            ["properties.matched"] = properties.Count(property => property.Status is "matched" or "renamed"),
            ["properties.mismatch"] = properties.Count(property => property.Status == "mismatch"),
            ["properties.missing"] = properties.Count(property => property.Status == "missing"),
            ["properties.converter"] = properties.Count(property => property.Status == "converter"),
            ["properties.reviewed"] = properties.Count(property => property.Status == "reviewed"),
            ["attached.total"] = attached.Count,
            ["attached.matched"] = attached.Count(property => property.Status is "matched" or "renamed"),
            ["attached.mismatch"] = attached.Count(property => property.Status == "mismatch"),
            ["attached.missing"] = attached.Count(property => property.Status == "missing"),
            ["attached.converter"] = attached.Count(property => property.Status == "converter"),
            ["attached.reviewed"] = attached.Count(property => property.Status == "reviewed"),
            ["pseudoClasses.missing"] = gap.Types.Sum(type => type.MissingPseudoClasses.Count),
            ["templateParts.missing"] = gap.Types.Sum(type => type.MissingTemplateParts.Count),
            ["templateParts.converter"] = gap.Types.Sum(type => type.ConvertedTemplateParts?.Count ?? 0),
            ["events.missing"] = gap.Types.Sum(type => type.MissingEvents.Count),
            ["events.converter"] = gap.Types.Sum(type => type.ConvertedEvents.Count),
            ["enums.total"] = gap.Enums.Count,
            ["enums.matched"] = gap.Enums.Count(entry => entry.Status == "matched"),
            ["enums.incomplete"] = gap.Enums.Count(entry => entry.Status == "incomplete"),
            ["enums.missing"] = gap.Enums.Count(entry => entry.Status == "missing"),
            ["enums.outOfScope"] = gap.Enums.Count(entry => entry.Status == "outOfScope"),
            ["enums.handled"] = gap.Enums.Count(entry => entry.Status is "compiler" or "converter"),
            ["markupExtensions.total"] = gap.MarkupExtensions.Count,
            ["markupExtensions.supported"] = gap.MarkupExtensions.Count(entry => entry.Status != "missing"),
            ["valueTypes.total"] = gap.ValueTypes.Count,
            ["valueTypes.missing"] = gap.ValueTypes.Count(entry => entry.Status == "missing"),
            ["valueTypes.staticMembers.missing"] = gap.ValueTypes.Sum(entry => entry.MissingStaticMembers?.Count ?? 0),
        };
        return gap;
    }

    TypeGap CompareElement(TypeEntry type)
    {
        var result = new TypeGap { Avalonia = type.Name, IsAbstract = type.IsAbstract };
        if (seed.OutOfScope.TryGetValue(type.Name, out var reason)) { result.Status = "outOfScope"; result.Note = reason; return result; }
        if (seed.CompilerHandled.TryGetValue(type.Name, out var compiler)) { result.Status = "compiler"; result.Note = compiler; return result; }
        var target = Resolve(type, out var renamed);
        if (target is null) { result.Status = "missing"; return result; }
        result.Mxui = target.FullName;
        result.Status = renamed ? "renamed" : "matched";

        // 1:1 type selectors and :is() need the mapped Avalonia base to be an ancestor of the mapped Mxui type.
        var mxChain = Chain(_mxui, target).Select(entry => entry.FullName).ToHashSet(StringComparer.Ordinal);
        foreach (var ancestor in Chain(_avalonia, type).Reverse().Skip(1))
        {
            var mappedBase = Resolve(ancestor, out _);
            if (mappedBase is null) continue;
            if (!mxChain.Contains(mappedBase.FullName))
                result.BaseMismatch = $"Avalonia 基类 {ancestor.Name} → {Short(mappedBase.FullName)}，不在 {target.Name} 的继承链上（{string.Join(" → ", Chain(_mxui, target).Select(entry => entry.Name))}）";
            break;
        }

        var avContent = type.ContentProperty;
        var mxContent = Chain(_mxui, target).Select(entry => entry.ContentProperty).LastOrDefault(name => name != null);
        if (avContent != null && PropertyName(type.Name, avContent) != mxContent)
            result.ContentProperty = $"{avContent} → {mxContent ?? "(无)"}";

        var mxProperties = Effective(_mxui, target);
        foreach (var property in type.Properties.Concat(type.DefaultOverrides).OrderBy(property => property.Name, StringComparer.Ordinal))
        {
            // Attached properties declared by this type (Grid.Row, Canvas.Left, DockPanel.Dock, …): Mxui registers them as
            // attached on DrawingElement and XAML resolves Owner.Name by property name.
            if (property.Kind == "Attached" && !mxProperties.ContainsKey(PropertyName(type.Name, property.Name)) &&
                _mxuiAttached[PropertyName(type.Name, property.Name)].FirstOrDefault() is { } attached)
            {
                var candidates = new Dictionary<string, PropertyEntry>(StringComparer.Ordinal) { [PropertyName(type.Name, property.Name)] = attached };
                result.Properties.Add(CompareProperty(type.Name, property, candidates));
                continue;
            }
            result.Properties.Add(CompareProperty(type.Name, property, mxProperties));
        }

        var mxStates = PseudoClasses(_mxui, target);
        if (seed.StyleTypes.TryGetValue(type.Name, out var styleType) && _mxui.TryGetValue(styleType, out var styleEntry))
        {
            mxStates.UnionWith(PseudoClasses(_mxui, styleEntry));
            result.StyleType = Short(styleEntry.FullName);
        }
        foreach (var state in type.PseudoClasses.Where(state => !mxStates.Contains(state)).OrderBy(state => state, StringComparer.Ordinal))
        {
            if (seed.PseudoClassRenames.TryGetValue(type.Name + ":" + state, out var rename)) (result.ConvertedPseudoClasses ??= []).Add($":{state} → {rename}");
            else result.MissingPseudoClasses.Add(state);
        }

        var mxParts = Chain(_mxui, target).SelectMany(entry => entry.TemplateParts)
            .SelectMany(part => part.AvaloniaName is null ? [part.Name] : new[] { part.Name, part.AvaloniaName }).ToHashSet(StringComparer.Ordinal);
        foreach (var part in type.TemplateParts.Where(part => !mxParts.Contains(part.Name)))
        {
            if (seed.TemplateParts.TryGetValue(type.Name + "." + part.Name, out var rule) &&
                (rule.Kind is "owned" or "drawn" or "slot" || rule.Into is { } intoPart && mxParts.Contains(intoPart)))
                (result.ConvertedTemplateParts ??= []).Add($"{part.Name} → {rule.Kind}{(rule.Into is { } into ? " " + into : "")}{(rule.Note is { } note ? "（" + note + "）" : "")}");
            else
                result.MissingTemplateParts.Add(part.Name + ": " + part.Type + (part.IsRequired ? " (required)" : ""));
        }

        var mxEvents = Chain(_mxui, target).SelectMany(entry => entry.Events).Select(item => item.Name.EndsWith("Event", StringComparison.Ordinal) ? item.Name[..^5] : item.Name)
            .ToHashSet(StringComparer.Ordinal);
        result.MissingEvents = type.Events.Select(item => item.Name).Distinct()
            .Where(name => !mxEvents.Contains(name)).OrderBy(name => name, StringComparer.Ordinal).ToList();
        result.ConvertedEvents = result.MissingEvents.Where(name => seed.ConverterHandled.ContainsKey(type.Name + "." + name)).ToDictionary(name => name, name => seed.ConverterHandled[type.Name + "." + name]);
        result.MissingEvents = result.MissingEvents.Except(result.ConvertedEvents.Keys).ToList();
        return result;
    }

    TypeGap CompareAttached(TypeEntry owner)
    {
        var result = new TypeGap { Avalonia = owner.Name, IsAbstract = owner.IsAbstract };
        if (seed.OutOfScope.TryGetValue(owner.Name, out var reason)) { result.Status = "outOfScope"; result.Note = reason; return result; }
        var target = Resolve(owner, out var renamed);
        result.Mxui = target?.FullName;
        result.Status = target is null ? "missing" : renamed ? "renamed" : "matched";
        foreach (var property in owner.AttachedProperties)
        {
            // Mxui registers most layout attached properties on DrawingElement; XAML resolves Owner.Name by property name.
            var name = PropertyName(owner.Name, property.Name);
            var onOwner = target?.AttachedProperties.FirstOrDefault(candidate => candidate.Name == name);
            var any = onOwner ?? _mxuiAttached[name].FirstOrDefault();
            var candidates = new Dictionary<string, PropertyEntry>(StringComparer.Ordinal);
            if (any != null) candidates[name] = any;
            var compared = CompareProperty(owner.Name, property, candidates);
            if (onOwner is null && any != null) compared.Note = $"Mxui 所有者为 {any.Owner}";
            result.Properties.Add(compared);
        }
        return result;
    }

    static string Short(string fullName) => fullName.StartsWith("MicroSugar.Mxui.", StringComparison.Ordinal) ? fullName["MicroSugar.Mxui.".Length..] : fullName;

    PropertyGap CompareProperty(string typeName, PropertyEntry property, Dictionary<string, PropertyEntry> candidates)
    {
        var name = PropertyName(typeName, property.Name);
        var result = new PropertyGap { Name = property.Name, AvaloniaType = property.ValueType };
        if (!candidates.ContainsKey(name) && seed.ConverterHandled.TryGetValue(typeName + "." + property.Name, out var converted))
        { result.Status = "converter"; result.Note = converted; return result; }
        if (!candidates.ContainsKey(name) && seed.CompilerHandled.TryGetValue(typeName + "." + property.Name, out var compiled))
        { result.Status = "compiler"; result.Note = compiled; return result; }
        if (!candidates.ContainsKey(name) && seed.OutOfScope.TryGetValue(typeName + "." + property.Name, out var excluded))
        { result.Status = "outOfScope"; result.Note = excluded; return result; }
        if (!candidates.TryGetValue(name, out var target))
        {
            result.Status = "missing";
            if (name != property.Name) result.MxuiName = name;
            return result;
        }
        result.MxuiName = name == property.Name ? null : name;
        result.MxuiType = target.ValueType;
        if (NormalizeType(property.ValueType) != NormalizeType(target.ValueType, mxuiSide: true)) result.Differences.Add($"type {property.ValueType} ≠ {target.ValueType}");
        if (property.IsReadOnly != target.IsReadOnly) result.Differences.Add(property.IsReadOnly ? "Avalonia 只读" : "Mxui 只读");
        if (property.Inherits != target.Inherits) result.Differences.Add(property.Inherits ? "Avalonia 继承值" : "Mxui 继承值");
        if (property.Kind != "Clr" && target.Kind != "Clr" && property.DefaultBindingMode != null && target.DefaultBindingMode != null &&
            NormalizeMode(property.DefaultBindingMode) != NormalizeMode(target.DefaultBindingMode))
            result.Differences.Add($"mode {property.DefaultBindingMode} ≠ {target.DefaultBindingMode}");
        if (Comparable(property.DefaultValue) && Comparable(target.DefaultValue) &&
            !string.Equals(property.DefaultValue, target.DefaultValue, StringComparison.OrdinalIgnoreCase))
            result.Differences.Add($"default {property.DefaultValue} ≠ {target.DefaultValue}");
        result.Status = result.Differences.Count > 0 ? "mismatch" : name == property.Name ? "matched" : "renamed";
        // Reviewed: binding modes are written by the page converter; read-only differences are validated by it (writes go only to
        // writable properties, read-only collections fill as content); seed sourceDefaults / designDifferences record the rest.
        var design = seed.DesignDifferences.GetValueOrDefault(typeName + "." + property.Name) ?? seed.DesignDifferences.GetValueOrDefault("*." + property.Name);
        var written = seed.SourceDefaults.ContainsKey(target.Owner + "." + name) || seed.SourceDefaults.ContainsKey("Drawing" + typeName + "." + name);
        if (result.Differences.Count > 0 && result.Differences.All(difference => difference.StartsWith("mode ", StringComparison.Ordinal) ||
                difference is "Avalonia 只读" or "Mxui 只读" || design is not null || written && difference.StartsWith("default ", StringComparison.Ordinal)))
        {
            result.Status = "reviewed";
            result.Note = design ?? (written ? "转换器补写 Avalonia 默认值" : "转换器处理（写出源绑定模式／只按可写属性转换）");
        }
        return result;
    }

    NameGap CompareName(TypeEntry type)
    {
        if (seed.OutOfScope.TryGetValue(type.Name, out var reason)) return new NameGap { Avalonia = type.Name, Status = "outOfScope", Note = reason };
        if (seed.CompilerHandled.TryGetValue(type.Name, out var compiler)) return new NameGap { Avalonia = type.Name, Status = "compiler", Note = compiler };
        if (seed.ConverterHandled.TryGetValue(type.Name, out var converted)) return new NameGap { Avalonia = type.Name, Status = "converter", Note = converted };
        var target = Resolve(type, out var renamed);
        return new NameGap { Avalonia = type.Name, Mxui = target?.FullName, Status = target is null ? "missing" : renamed ? "renamed" : "matched" };
    }

    EnumGap CompareEnum(EnumEntry entry)
    {
        // Enums are classified like their owning types: out of scope (code-only API, host internals, decided not to do)
        // or expressed by the compiler/converter; individual members likewise as "Enum.Member".
        if (seed.OutOfScope.TryGetValue(entry.Name, out var reason)) return new EnumGap { Avalonia = entry.Name, Status = "outOfScope", Note = reason };
        if (seed.CompilerHandled.TryGetValue(entry.Name, out var compiler)) return new EnumGap { Avalonia = entry.Name, Status = "compiler", Note = compiler };
        if (seed.ConverterHandled.TryGetValue(entry.Name, out var converter)) return new EnumGap { Avalonia = entry.Name, Status = "converter", Note = converter };
        var name = seed.ValueTypes.TryGetValue(entry.Name, out var mapped) ? mapped : entry.Name;
        var target = mxui.Enums.FirstOrDefault(candidate => candidate.Name == name)
                     ?? mxui.Enums.FirstOrDefault(candidate => candidate.Name == "Drawing" + name);
        if (target is null) return new EnumGap { Avalonia = entry.Name, Status = "missing" };
        var renames = seed.EnumMembers.GetValueOrDefault(entry.Name);
        var absent = entry.Members.Where(member => !target.Members.Contains(renames?.GetValueOrDefault(member) ?? member, StringComparer.Ordinal)).ToList();
        string? MemberNote(string member) => seed.OutOfScope.GetValueOrDefault(entry.Name + "." + member) ??
            seed.CompilerHandled.GetValueOrDefault(entry.Name + "." + member) ?? seed.ConverterHandled.GetValueOrDefault(entry.Name + "." + member);
        var handled = absent.Where(member => MemberNote(member) is not null).ToDictionary(member => member, member => MemberNote(member)!);
        var missing = absent.Where(member => !handled.ContainsKey(member)).ToList();
        return new EnumGap { Avalonia = entry.Name, Mxui = target.FullName, Status = missing.Count == 0 ? "matched" : "incomplete", MissingMembers = missing,
            HandledMembers = handled.Count == 0 ? null : handled };
    }

    /// <summary>Seed first; otherwise the best of "Drawing" + name and the same name. Kind compatibility
    /// (property-system object ↔ BindableObject) outranks the prefix, so Avalonia Transform maps to the
    /// Mxui Transform element rather than the unrelated DrawingTransform struct.</summary>
    TypeEntry? Resolve(TypeEntry avaloniaType, out bool renamed)
    {
        renamed = false;
        if (seed.Types.TryGetValue(avaloniaType.Name, out var explicitName))
        {
            renamed = true;
            return _mxui.TryGetValue(explicitName, out var explicitType) ? explicitType : null;
        }
        string[] names = ["Drawing" + avaloniaType.Name, avaloniaType.Name];
        return names.SelectMany((name, order) => _mxuiByName[name].Select(match => (match, order)))
            .OrderByDescending(item => (avaloniaType.Kind == "Element") == (item.match.Kind == "Element") ? 1 : 0)
            .ThenBy(item => item.order)
            .ThenByDescending(item => item.match.FullName.StartsWith("MicroSugar.Mxui.DrawControls.", StringComparison.Ordinal) ? 1 : 0)
            .Select(item => item.match).FirstOrDefault();
    }

    string PropertyName(string typeName, string name) =>
        seed.Properties.TryGetValue(typeName + "." + name, out var specific) ? specific :
        seed.Properties.TryGetValue("*." + name, out var common) ? common : name;

    static IEnumerable<TypeEntry> Chain(Dictionary<string, TypeEntry> index, TypeEntry type)
    {
        var chain = new Stack<TypeEntry>();
        for (TypeEntry? current = type; current != null; current = current.BaseType != null && index.TryGetValue(current.BaseType, out var next) ? next : null)
            chain.Push(current);
        return chain;
    }

    static Dictionary<string, PropertyEntry> Effective(Dictionary<string, TypeEntry> index, TypeEntry type)
    {
        var result = new Dictionary<string, PropertyEntry>(StringComparer.Ordinal);
        foreach (var entry in Chain(index, type))
        {
            foreach (var property in entry.Properties) result[property.Name] = property;
            foreach (var property in entry.DefaultOverrides) result[property.Name] = property;
        }
        return result;
    }

    static HashSet<string> PseudoClasses(Dictionary<string, TypeEntry> index, TypeEntry type)
    {
        var result = new HashSet<string>(StringComparer.Ordinal);
        foreach (var entry in Chain(index, type))
        {
            if (entry.PseudoClassesReplaceBase) result.Clear();
            result.UnionWith(entry.PseudoClasses);
        }
        return result;
    }

    string NormalizeType(string name, bool mxuiSide = false)
    {
        // Seed values are Mxui names; normalize them like the Mxui side (Drawing prefix) so both sides meet.
        foreach (var pair in seed.ValueTypes)
            name = Regex.Replace(name, $@"\b{Regex.Escape(pair.Key)}\b", Regex.Replace(Regex.Replace(pair.Value, @"\bI([A-Z][a-z])", "$1"), @"\bDrawing([A-Z])", "$1"));
        name = Regex.Replace(name, @"\bI([A-Z][a-z])", "$1");
        if (mxuiSide) name = Regex.Replace(name, @"\bDrawing([A-Z])", "$1");
        return name;
    }

    static string NormalizeMode(string mode) => mode == "Default" ? "OneWay" : mode;

    static bool Comparable(string? value) => value != null && !value.StartsWith('<');
}

internal static class GapReport
{
    public static string Render(GapDocument gap, InventoryDocument avalonia, InventoryDocument mxui)
    {
        var text = new StringBuilder();
        string Count(string key) => gap.Summary.TryGetValue(key, out var value) ? value.ToString() : "0";
        text.AppendLine("# Avalonia " + gap.AvaloniaVersion + " → Mxui 差距报告");
        text.AppendLine();
        text.AppendLine("> 由 `Source/Tools/Mxui.Avalonia.Inventory` 生成，请勿手工编辑。映射决策写在 `mapping.seed.json`，修改后重新运行工具。");
        text.AppendLine("> 名称匹配规则：seed 显式映射 → `Drawing` + 同名 → 同名。只比对 Avalonia XAML 命名空间（`https://github.com/avaloniaui`）可见的类型，Mxui 侧排除 native 控件（IView）。");
        text.AppendLine();
        text.AppendLine("## 汇总");
        text.AppendLine();
        text.AppendLine("| 类别 | 总数 | 已对应 | 不一致 | 缺失 | 其他 |");
        text.AppendLine("|---|---|---|---|---|---|");
        text.AppendLine($"| 控件/元素类型（具体类） | {Count("types.total")} | {Count("types.matched")} | 继承链不一致 {Count("types.baseMismatch")} | {Count("types.missing")} | 编译器内建 {Count("types.compiler")}，范围外 {Count("types.outOfScope")} |");
        text.AppendLine($"| 标记扩展 / 绑定对象 | {Count("markupExtensions.total")} | {Count("markupExtensions.supported")} | | {int.Parse(Count("markupExtensions.total")) - int.Parse(Count("markupExtensions.supported"))} | |");
        text.AppendLine($"| 抽象基类 | {Count("abstractTypes.total")} | | | {Count("abstractTypes.missing")} | |");
        text.AppendLine($"| 属性（按声明类型计一次） | {Count("properties.total")} | {Count("properties.matched")} | {Count("properties.mismatch")} | {Count("properties.missing")} | 所属类型缺失 {Count("properties.inMissingTypes")}，转换器处理 {Count("properties.converter")}，已核对差异 {Count("properties.reviewed")} |");
        text.AppendLine($"| 附加属性 | {Count("attached.total")} | {Count("attached.matched")} | {Count("attached.mismatch")} | {Count("attached.missing")} | 转换器处理 {Count("attached.converter")}，已核对差异 {Count("attached.reviewed")} |");
        text.AppendLine($"| 枚举 | {Count("enums.total")} | {Count("enums.matched")} | 成员不全 {Count("enums.incomplete")} | {Count("enums.missing")} | 编译器／转换器处理 {Count("enums.handled")}，范围外 {Count("enums.outOfScope")} |");
        text.AppendLine($"| 值类型 | {Count("valueTypes.total")} | | 静态成员缺失 {Count("valueTypes.staticMembers.missing")} | {Count("valueTypes.missing")} | |");
        text.AppendLine($"| 伪类（缺失项合计） | | | | {Count("pseudoClasses.missing")} | |");
        text.AppendLine($"| 模板部件（缺失项合计） | | | | {Count("templateParts.missing")} | 转换规则 {Count("templateParts.converter")} |");
        text.AppendLine($"| 事件（缺失项合计） | | | | {Count("events.missing")} | 转换器处理 {Count("events.converter")} |");
        text.AppendLine();
        text.AppendLine("- 每个属性、伪类、事件、模板部件只在 Avalonia 声明它的类型上比较一次，对照对象是映射后 Mxui 类型的有效（含继承）成员。");
        text.AppendLine("- Mxui 伪类来自 `[DrawingPseudoClasses]` 声明（契约测试保证与 `GetStyleStates()` 一致）；其余数据来自两侧运行时注册表。");
        text.AppendLine("- 默认值按字符串比较，Thickness、Brush 等结构的格式差异可能造成误报，需人工确认。");
        text.AppendLine();

        text.AppendLine("## 缺失的控件/元素类型");
        text.AppendLine();
        var missing = gap.Types.Where(type => type.Status == "missing" && !type.IsAbstract).Select(type => "`" + type.Avalonia + "`").ToList();
        text.AppendLine(missing.Count == 0 ? "无。" : string.Join("、", missing));
        text.AppendLine();
        text.AppendLine("### 缺失的抽象基类");
        text.AppendLine();
        var missingAbstract = gap.Types.Where(type => type.Status == "missing" && type.IsAbstract).Select(type => "`" + type.Avalonia + "`").ToList();
        text.AppendLine(missingAbstract.Count == 0 ? "无。" : string.Join("、", missingAbstract));
        text.AppendLine();
        var mismatched = gap.Types.Where(type => type.BaseMismatch != null).OrderBy(type => type.Avalonia, StringComparer.Ordinal).ToList();
        if (mismatched.Count > 0)
        {
            text.AppendLine("### 继承链不一致");
            text.AppendLine();
            text.AppendLine("类型选择器两侧都是精确匹配，不受影响；`:is()` 由转换器按 Avalonia 继承补列 Mxui 类型（抽象基类列出其派生类型）。祖先查找（`AncestorType`、`$parent[]`）由转换器按源文件中实际包围的控件（ControlTemplate 按其 TargetType）改为具体的 Mxui 类型；源文件看不出时（如资源中的模板）在转换报告中列出受影响的 Mxui 类型。");
            text.AppendLine();
            foreach (var type in mismatched) text.AppendLine($"- `{type.Avalonia}`：{type.BaseMismatch}");
            text.AppendLine();
        }
        var compilerHandled = gap.Types.Where(type => type.Status == "compiler").OrderBy(type => type.Avalonia, StringComparer.Ordinal).ToList();
        if (compilerHandled.Count > 0)
        {
            text.AppendLine("### 编译器内建（语法元素，不按运行时类型比对）");
            text.AppendLine();
            foreach (var type in compilerHandled) text.AppendLine($"- `{type.Avalonia}`：{type.Note}");
            text.AppendLine();
        }
        var outOfScope = gap.Types.Where(type => type.Status == "outOfScope").ToList();
        if (outOfScope.Count > 0)
        {
            text.AppendLine("### 范围外");
            text.AppendLine();
            foreach (var type in outOfScope) text.AppendLine($"- `{type.Avalonia}`：{type.Note}");
            text.AppendLine();
        }

        text.AppendLine("## 已对应类型的差距");
        text.AppendLine();
        foreach (var type in gap.Types.Where(type => type.Mxui != null).OrderBy(type => type.Avalonia, StringComparer.Ordinal))
        {
            var issues = type.Properties.Where(property => property.Status is "missing" or "mismatch").ToList();
            if (issues.Count == 0 && type.MissingPseudoClasses.Count == 0 && type.MissingTemplateParts.Count == 0 &&
                type.ConvertedTemplateParts is null && type.MissingEvents.Count == 0 && type.ContentProperty == null) continue;
            var ok = type.Properties.Count(property => property.Status is "matched" or "renamed");
            text.AppendLine($"### {type.Avalonia}{(type.IsAbstract ? "（抽象）" : "")} → `{Short(type.Mxui!)}`（本类声明属性 {ok}/{type.Properties.Count}）");
            text.AppendLine();
            if (type.ContentProperty != null) text.AppendLine($"- 内容属性：{type.ContentProperty}");
            var absent = issues.Where(property => property.Status == "missing").Select(property => property.Name + (property.MxuiName != null ? "→" + property.MxuiName : "")).ToList();
            if (absent.Count > 0) text.AppendLine("- 缺失属性：" + string.Join("、", absent.Select(name => "`" + name + "`")));
            foreach (var property in issues.Where(property => property.Status == "mismatch"))
                text.AppendLine($"- `{property.Name}`{(property.MxuiName != null ? "→`" + property.MxuiName + "`" : "")}：{string.Join("；", property.Differences)}");
            if (type.StyleType is { } styled) text.AppendLine($"- 视觉状态（伪类）由 `{styled}` 承载");
            if (type.ConvertedPseudoClasses is { Count: > 0 } convertedStates) text.AppendLine("- 转换器对应的伪类：" + string.Join("；", convertedStates.Select(state => "`" + state + "`")));
            if (type.MissingPseudoClasses.Count > 0) text.AppendLine("- 缺失伪类：" + string.Join(" ", type.MissingPseudoClasses.Select(state => "`:" + state + "`")));
            if (type.MissingTemplateParts.Count > 0) text.AppendLine("- 缺失模板部件：" + string.Join("、", type.MissingTemplateParts.Select(part => "`" + part + "`")));
            if (type.ConvertedTemplateParts is { Count: > 0 }) text.AppendLine("- 模板部件转换规则（mapping.seed.json `templateParts`）：" + string.Join("、", type.ConvertedTemplateParts.Select(part => "`" + part + "`")));
            if (type.MissingEvents.Count > 0) text.AppendLine("- 缺失事件：" + string.Join("、", type.MissingEvents.Select(name => "`" + name + "`")));
            text.AppendLine();
        }

        text.AppendLine("## 附加属性");
        text.AppendLine();
        text.AppendLine("| Avalonia 所有者 | Mxui 所有者 | 已对应 | 缺失 | 不一致 |");
        text.AppendLine("|---|---|---|---|---|");
        foreach (var owner in gap.AttachedOwners.OrderBy(owner => owner.Avalonia, StringComparer.Ordinal))
        {
            var found = owner.Properties.Where(property => property.Status is "matched" or "renamed").Select(property => property.Name + (property.Note != null ? "（" + property.Note + "）" : ""));
            var absent = owner.Properties.Where(property => property.Status == "missing").Select(property => property.Name);
            var different = owner.Properties.Where(property => property.Status == "mismatch").Select(property => property.Name + "（" + string.Join("；", property.Differences) + "）");
            text.AppendLine($"| {owner.Avalonia} | {(owner.Mxui is null ? "缺失" : "`" + Short(owner.Mxui) + "`")} | {string.Join("、", found)} | {string.Join("、", absent)} | {string.Join("、", different)} |");
        }
        text.AppendLine();

        var converted = gap.Types.SelectMany(type => type.Properties.Where(property => property.Status == "converter").Select(property => (Member: type.Avalonia + "." + property.Name, property.Note)))
            .Concat(gap.AttachedOwners.SelectMany(owner => owner.Properties.Where(property => property.Status == "converter").Select(property => (Member: owner.Avalonia + "." + property.Name + "（附加）", property.Note))))
            .Concat(gap.Types.SelectMany(type => type.ConvertedEvents.Select(entry => (Member: type.Avalonia + "." + entry.Key + "（事件）", Note: (string?)entry.Value))))
            .OrderBy(entry => entry.Member, StringComparer.Ordinal).ToList();
        if (converted.Count > 0)
        {
            text.AppendLine("## 转换器处理");
            text.AppendLine();
            text.AppendLine("Mxui 没有同名成员，由页面 / 主题转换器改写（种子 `converterHandled`），不计入缺失。");
            text.AppendLine();
            foreach (var (member, note) in converted) text.AppendLine($"- `{member}`：{note}");
            text.AppendLine();
        }

        text.AppendLine("## 枚举");
        text.AppendLine();
        text.AppendLine("| Avalonia | Mxui | 状态 | 缺失成员 |");
        text.AppendLine("|---|---|---|---|");
        foreach (var entry in gap.Enums.Where(entry => entry.Status is "missing" or "incomplete").OrderBy(entry => entry.Avalonia, StringComparer.Ordinal))
            text.AppendLine($"| {entry.Avalonia} | {(entry.Mxui is null ? "" : "`" + Short(entry.Mxui) + "`")} | {entry.Status} | {string.Join(", ", entry.MissingMembers)} |");
        text.AppendLine();
        var accounted = gap.Enums.Where(entry => entry.Status is "outOfScope" or "compiler" or "converter").OrderBy(entry => entry.Avalonia, StringComparer.Ordinal).ToList();
        if (accounted.Count > 0)
        {
            text.AppendLine("按设计处理的枚举：");
            text.AppendLine();
            foreach (var entry in accounted)
                text.AppendLine($"- `{entry.Avalonia}`（{(entry.Status == "outOfScope" ? "范围外" : entry.Status == "compiler" ? "编译器处理" : "转换器处理")}）：{entry.Note}");
            text.AppendLine();
        }
        var members = gap.Enums.Where(entry => entry.HandledMembers is { Count: > 0 }).OrderBy(entry => entry.Avalonia, StringComparer.Ordinal).ToList();
        if (members.Count > 0)
        {
            text.AppendLine("按设计处理的枚举成员：");
            text.AppendLine();
            foreach (var entry in members)
                foreach (var (member, note) in entry.HandledMembers!.OrderBy(pair => pair.Key, StringComparer.Ordinal))
                    text.AppendLine($"- `{entry.Avalonia}.{member}`：{note}");
            text.AppendLine();
        }
        text.AppendLine("完全一致的枚举：" + string.Join("、", gap.Enums.Where(entry => entry.Status == "matched").Select(entry => entry.Avalonia)));
        text.AppendLine();

        text.AppendLine("## 标记扩展");
        text.AppendLine();
        text.AppendLine("Mxui 的标记扩展由 XAML 编译器内建处理，状态以 `mapping.seed.json` 的 `compilerHandled` 为准；missing 表示编译器尚不支持。");
        text.AppendLine("`x:` 语言内建（x:Type、x:Static、x:Null、x:True/x:False、x:DataType、x:CompileBindings、x:Arguments 等）不在程序集里，需在编译器兼容矩阵中单独核对。");
        text.AppendLine();
        foreach (var entry in gap.MarkupExtensions.OrderBy(entry => entry.Avalonia, StringComparer.Ordinal))
            text.AppendLine($"- `{entry.Avalonia}`：{entry.Status}{(entry.Mxui != null ? "（`" + Short(entry.Mxui) + "`）" : "")}{(entry.Note != null ? "，" + entry.Note : "")}");
        text.AppendLine();

        text.AppendLine("## 值类型 / XAML 可创建对象");
        text.AppendLine();
        var values = gap.ValueTypes.OrderBy(entry => entry.Avalonia, StringComparer.Ordinal).ToList();
        text.AppendLine("缺失：" + string.Join("、", values.Where(entry => entry.Status == "missing").Select(entry => "`" + entry.Avalonia + "`")));
        text.AppendLine();
        text.AppendLine("已对应：" + string.Join("、", values.Where(entry => entry.Status != "missing").Select(entry => "`" + entry.Avalonia + "`")));
        text.AppendLine();
        foreach (var entry in values.Where(entry => entry.MissingStaticMembers is { Count: > 0 }))
        {
            text.AppendLine($"- `{entry.Avalonia}` 缺失静态成员 {entry.MissingStaticMembers!.Count}：" + string.Join("、", entry.MissingStaticMembers.Select(member => "`" + member + "`")));
        }
        if (values.Any(entry => entry.MissingStaticMembers is { Count: > 0 })) text.AppendLine();

        text.AppendLine("## 提取告警");
        text.AppendLine();
        text.AppendLine($"Avalonia {avalonia.Warnings.Count} 条，Mxui {mxui.Warnings.Count} 条，明细见 `data/*.inventory.json` 的 `warnings`。");
        return text.ToString();
    }

    static string Short(string fullName) => fullName.StartsWith("MicroSugar.Mxui.", StringComparison.Ordinal) ? fullName["MicroSugar.Mxui.".Length..] : fullName;
}
