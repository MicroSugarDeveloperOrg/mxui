namespace MicroSugar.Mxui.DrawControls;

public enum DrawingTemplatePartRequirement { Optional, Required, Conditional }

/// <summary>Build-time declaration. Derived declarations replace, not merge, base declarations.
/// Pair with static TemplateParts descriptors; attributes are never scanned at runtime.</summary>
[AttributeUsage(AttributeTargets.Class, AllowMultiple = true, Inherited = false)]
public sealed class DrawingTemplatePartAttribute(string name, Type type,
    DrawingTemplatePartRequirement requirement = DrawingTemplatePartRequirement.Optional) : Attribute
{
    public string Name { get; } = name;
    public Type Type { get; } = type;
    public DrawingTemplatePartRequirement Requirement { get; } = requirement;
    public string? RequiredWhen { get; set; }
    /// <summary>Explicit migration alternative; never inferred from base contracts.</summary>
    public Type? CompatibleType { get; set; }
    /// <summary>Conventional alternative name of the semantically equivalent part (e.g. ScrollBar PART_LineUpButton),
    /// so templates written with that name convert unchanged. Build-time only: the compiler rewrites template x:Name
    /// values and <c>/template/ #name</c> selectors to <see cref="Name"/>, so runtime lookups always use the Mxui
    /// name. Declare only true equivalents.</summary>
    public string? Alias { get; set; }
}

/// <summary>Explicit (possibly empty) build-time contract boundary.</summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class DrawingTemplateContractAttribute : Attribute { }

/// <summary>Static AOT-safe name/type/mode contract; type checks use typed delegates, not reflection.</summary>
public sealed class DrawingTemplatePart
{
    private readonly Func<IDrawingElement, bool> _matches;
    private readonly Func<IDrawingTemplatedControl, bool>? _required;
    public string Name { get; }
    public Type Type { get; }
    public Type? CompatibleType { get; private init; }
    public DrawingTemplatePartRequirement Requirement { get; }
    public string? RequiredWhen { get; }
    private DrawingTemplatePart(string name, Type type, DrawingTemplatePartRequirement requirement,
        Func<IDrawingElement, bool> matches, string? requiredWhen, Func<IDrawingTemplatedControl, bool>? required)
    {
        if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("A part name is required.", nameof(name));
        if (requirement is not (DrawingTemplatePartRequirement.Optional or DrawingTemplatePartRequirement.Required or DrawingTemplatePartRequirement.Conditional))
            throw new ArgumentOutOfRangeException(nameof(requirement));
        if (requirement == DrawingTemplatePartRequirement.Conditional && (required is null || string.IsNullOrWhiteSpace(requiredWhen)))
            throw new ArgumentException("Conditional parts require a mode name and a static predicate.");
        Name = name; Type = type; Requirement = requirement; _matches = matches; RequiredWhen = requiredWhen; _required = required;
    }
    public static DrawingTemplatePart Create<T>(string name,
        DrawingTemplatePartRequirement requirement = DrawingTemplatePartRequirement.Optional,
        string? requiredWhen = null, Func<IDrawingTemplatedControl, bool>? required = null) where T : class, IDrawingElement
        => new(name, typeof(T), requirement, static element => element is T, requiredWhen, required);

    public static DrawingTemplatePart Create<T, TCompatible>(string name,
        DrawingTemplatePartRequirement requirement = DrawingTemplatePartRequirement.Optional,
        string? requiredWhen = null, Func<IDrawingTemplatedControl, bool>? required = null)
        where T : class, IDrawingElement where TCompatible : class, IDrawingElement
        => new(name, typeof(T), requirement, static element => element is T || element is TCompatible,
            requiredWhen, required) { CompatibleType = typeof(TCompatible) };

    /// <summary>Optional parts may be absent, but must be correctly typed when present.
    /// A pending Boolean mode can be validated before committing a mode change.</summary>
    public void Validate(IDrawingTemplatedControl owner, DrawingNameScope scope, string? pendingMode = null, bool pendingValue = false)
    {
        var element = scope.Find(Name);
        var required = Requirement == DrawingTemplatePartRequirement.Required ||
            Requirement == DrawingTemplatePartRequirement.Conditional &&
            (pendingMode is not null && RequiredWhen == pendingMode ? pendingValue : _required!(owner));
        if (element is null && !required) return;
        if (element is null || !_matches(element))
            throw new DrawingTemplatePartException(Name, Type, RequiredWhen,
                (element is null ? "is missing" : $"has incompatible type '{element.GetType().Name}'") +
                (CompatibleType is null ? "" : $"; compatibility alternative '{CompatibleType.Name}'"));
    }
}

public sealed class DrawingTemplatePartException : InvalidOperationException
{
    public string PartName { get; }
    public Type ExpectedType { get; }
    public string? RequiredWhen { get; }
    public DrawingTemplatePartException(string partName, Type expectedType, string? requiredWhen, string reason)
        : base($"Template part '{partName}' {reason}; expected '{expectedType.Name}'" +
            (requiredWhen is null ? "." : $" (mode '{requiredWhen}')."))
        => (PartName, ExpectedType, RequiredWhen) = (partName, expectedType, requiredWhen);
}
