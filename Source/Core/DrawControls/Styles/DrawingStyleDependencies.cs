using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Immutable sheet dependency analysis, shared by every target and scope.</summary>
internal sealed class DrawingStyleDependencies
{
    private readonly HashSet<string> _selectorProperties = new(StringComparer.Ordinal);
    private readonly HashSet<string> _selectorStates = new(StringComparer.Ordinal);
    private readonly HashSet<string> _ancestorStates = new(StringComparer.Ordinal);
    private readonly HashSet<BindableProperty> _animationProperties = new();
    private readonly HashSet<object> _resourceKeys = new();
    internal bool ObservesPositions { get; }
    internal bool ObservesStyleAncestors { get; }
    internal bool CrossesTemplate { get; }
    internal int TemplateDepth { get; }
    internal bool IsScopeOnly { get; }
    internal bool HasUnrestrictedScopeRule { get; }
    internal bool HasVariables { get; }
    internal bool UsesVariables { get; }
    internal bool HasSelectorProperties => _selectorProperties.Count > 0;
    internal bool HasAnimations => HasCssMotion || _animationProperties.Count > 0;
    internal bool HasKeyframeAnimations => _animationProperties.Count > 0;
    internal bool HasCssMotion { get; }
    internal bool HasResources => _resourceKeys.Count > 0;
    private bool _hasValueFactories;
    internal bool HasThemeVariantInputs => HasResources || HasVariables || UsesVariables || HasAnimations ||
        HasSelectorProperties || _selectorStates.Count > 0 || ObservesStyleAncestors || CrossesTemplate || _hasValueFactories;
    internal static bool RuleHasThemeVariantInputs(DrawingStyleRule rule) =>
        rule.UsesVariables || rule.Variables.Count > 0 || rule.Animations.Count > 0 || rule.CssMotion is not null ||
        rule.Selector.HasPropertyInputs || rule.Selector.HasStateInputs || rule.Selector.ObservesStyleAncestors ||
        rule.Selector.CrossesTemplate || rule.Setters.Any(setter => ThemeValue(setter.Value));
    private static bool ThemeValue(object? value) => value is IBindableValueFactory or DrawingStyleResourceReference or DrawingStyleVariableReference ||
        value is DrawingCssPaint paint && paint.Inputs.Any(ThemeValue) ||
        value is DrawingCssBackgroundPart background && ThemeValue(background.Input) ||
        value is IDrawingCssInputs inputs && inputs.CssInputs.Any(ThemeValue);
    internal bool ObservesProperty(string name) => _selectorProperties.Contains(name);
    internal bool ObservesStateChange(DrawingStyleStateChange change)
    {
        foreach (var state in _selectorStates) if (change.Changes(state)) return true;
        return false;
    }
    internal bool ObservesAncestorStateChange(DrawingStyleStateChange change)
    {
        foreach (var state in _ancestorStates) if (change.Changes(state)) return true;
        return false;
    }
    internal bool AnimatesProperty(BindableProperty property) => _animationProperties.Contains(property);
    internal bool ReferencesResource(object key) => _resourceKeys.Contains(key);

    internal DrawingStyleDependencies(DrawingStyleSheet sheet)
    {
        IsScopeOnly = true;
        HasVariables = sheet.Variables.Count > 0;
        foreach (var variable in sheet.Variables) AddResource(variable.Value);
        foreach (var rule in sheet.Rules)
        {
            UsesVariables |= rule.UsesVariables;
            HasCssMotion |= rule.CssMotion is not null;
            ObservesPositions |= rule.Selector.ObservesPositions;
            ObservesStyleAncestors |= rule.Selector.ObservesStyleAncestors;
            CrossesTemplate |= rule.Selector.CrossesTemplate;
            TemplateDepth = Math.Max(TemplateDepth, rule.Selector.TemplateDepth);
            IsScopeOnly &= rule.Selector.IsScopeOnly;
            HasUnrestrictedScopeRule |= rule.Selector.IsScopeUnrestricted;
            rule.Selector.CollectObservedInputs(_selectorProperties, _selectorStates, _ancestorStates);
            foreach (var animation in rule.Animations) _animationProperties.Add(animation.Property);
            HasVariables |= rule.Variables.Count > 0;
            foreach (var variable in rule.Variables) AddResource(variable.Value);
            if(rule.CssMotion?.Names is {} names)
                foreach(var input in names.SelectMany(name=>name.Tracks).SelectMany(track=>track.Inputs)) AddResource(input);
            foreach (var setter in rule.Setters)
            {
                AddResource(setter.Value);
            }
        }
        ObservesStyleAncestors |= UsesVariables;
    }

    private void AddResource(object? value)
    {
        _hasValueFactories |= value is IBindableValueFactory;
        if (value is DrawingStyleResourceReference resource) _resourceKeys.Add(resource.Key);
        else if (value is DrawingStyleVariableReference variable && variable.HasFallback) AddResource(variable.Fallback);
        else if (value is DrawingCssPaint paint) foreach (var input in paint.Inputs) AddResource(input);
        else if (value is DrawingCssBackgroundPart background) AddResource(background.Input);
        else if(value is IDrawingCssInputs inputs)foreach(var input in inputs.CssInputs)AddResource(input);
    }
    internal static bool UsesVariable(object? value) => value is DrawingStyleVariableReference ||
        value is DrawingCssPaint paint && paint.Inputs.Any(UsesVariable) || value is DrawingCssBackgroundPart background && UsesVariable(background.Input) || value is IDrawingCssInputs inputs&&inputs.CssInputs.Any(UsesVariable);
}
