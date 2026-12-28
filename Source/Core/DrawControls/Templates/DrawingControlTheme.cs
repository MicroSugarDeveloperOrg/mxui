using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>
/// Type-keyed defaults with immutable rules and mutable resources for one drawing control family. Put an instance in a drawing
/// resource dictionary under its TargetType to make it an implicit theme.
/// </summary>
public sealed class DrawingControlTheme : IDrawingControlTheme
{
    private readonly DrawingStyleSheet? _effectiveSheet;
    public DrawingResourceDictionary Resources { get; }

    public Type TargetType { get; }
    public DrawingStyleSheet? Styles { get; }
    public IDrawingTemplate? Template { get; }
    public DrawingControlTheme? BasedOn { get; }

    public DrawingControlTheme(Type targetType, DrawingStyleSheet? styles = null,
        IDrawingTemplate? template = null, DrawingControlTheme? basedOn = null,
        DrawingResourceDictionary? resources = null)
    {
        if (targetType is null) throw new ArgumentNullException(nameof(targetType));
        if (!typeof(DrawingControl).IsAssignableFrom(targetType))
            throw new ArgumentException("A control theme target must derive from DrawingControl.", nameof(targetType));
        if (basedOn is not null && !basedOn.TargetType.IsAssignableFrom(targetType))
            throw new ArgumentException("BasedOn must target this type or a base control type.", nameof(basedOn));
        var templatedTarget = typeof(DrawingTemplatedControl).IsAssignableFrom(targetType);
        if (template is not null && !templatedTarget)
            throw new ArgumentException("Only a templated control can have a theme template.", nameof(template));
        TargetType = targetType;
        Styles = styles;
        Template = template;
        BasedOn = basedOn;
        Resources = resources ?? new DrawingResourceDictionary();

        var rules = new List<DrawingStyleRule>();
        var variables = new Dictionary<string, DrawingStyleVariable>(StringComparer.Ordinal);
        if (basedOn?._effectiveSheet is { } inherited)
        {
            foreach (var rule in inherited.Rules) if (!IsTemplateRule(rule)) rules.Add(rule);
            foreach (var variable in inherited.Variables) variables[variable.Name] = variable;
        }
        if (styles is not null)
        {
            foreach (var rule in styles.Rules)
            {
                // A rule's selector and the target contract are immutable. Resolve
                // these once, not once per setter/animation in a composite selector.
                var crossesTemplate = rule.Selector.CrossesTemplate;
                for (var index = 0; index < rule.Setters.Count; index++)
                {
                    var property = rule.Setters[index].Property;
                    if ((!crossesTemplate && !property.IsValidOwner(targetType)) ||
                        (property == DrawingControl.ThemeProperty && !crossesTemplate) ||
                        property == DrawingElement.ThemeVariantProperty ||
                        (property == DrawingTemplatedControl.TemplateProperty && !templatedTarget))
                        throw new ArgumentException("A theme style contains an invalid or recursive setter.", nameof(styles));
                }
                for (var index = 0; index < rule.Animations.Count; index++)
                {
                    var property = rule.Animations[index].Property;
                    if (InvalidAnimationProperty(property, targetType, crossesTemplate))
                        throw new ArgumentException("A theme animation contains an invalid or recursive property.", nameof(styles));
                }
                if (rule.CssMotion is { } motion)
                {
                    foreach (var name in motion.Names ?? Array.Empty<DrawingCssAnimationName>())
                        foreach (var track in name.Tracks)
                            if (InvalidAnimationProperty(track.Descriptor.Property, targetType, crossesTemplate))
                                throw new ArgumentException("A theme animation contains an invalid or recursive property.", nameof(styles));
                    // Transition-all lists may contain descriptors for other
                    // control types; the controller filters those at application.
                    foreach (var descriptor in motion.TransitionProperties ?? Array.Empty<DrawingCssProperty>())
                        if (RecursiveAnimationProperty(descriptor.Property))
                            throw new ArgumentException("A theme animation contains an invalid or recursive property.", nameof(styles));
                    foreach (var descriptor in motion.DefaultTransitionProperties ?? Array.Empty<DrawingCssProperty>())
                        if (RecursiveAnimationProperty(descriptor.Property))
                            throw new ArgumentException("A theme animation contains an invalid or recursive property.", nameof(styles));
                }
                var selector = crossesTemplate ? rule.Selector : DrawingStyleSelector.Scope.And(rule.Selector);
                // Template attributes are Template-priority defaults. A conditional part style must be able to override them.
                var priority = crossesTemplate && rule.Priority is BindableValuePriority.StyleTrigger or BindableValuePriority.ThemeTrigger
                    ? BindableValuePriority.StyleTrigger : ToThemePriority(rule.Priority);
                var effectiveRule = rule.WithSelectorAndPriority(selector, priority);
                if (DrawingSourceMap.Get(rule) is { } source) DrawingSourceMap.Set(effectiveRule, source);
                rules.Add(effectiveRule);
            }
            foreach (var variable in styles.Variables) variables[variable.Name] = variable;
        }
        var effectiveTemplate = template ?? basedOn?.EffectiveTemplate;
        if (effectiveTemplate is not null)
        {
            if (!templatedTarget)
                throw new ArgumentException("The inherited theme template requires a templated control.", nameof(targetType));
            rules.Add(new DrawingStyleRule(DrawingStyleSelector.Scope,
                [new DrawingStyleSetter(DrawingTemplatedControl.TemplateProperty, effectiveTemplate)],
                BindableValuePriority.Theme));
        }
        if (rules.Count > 0 || variables.Count > 0)
            _effectiveSheet = new DrawingStyleSheet(rules, variables.Values);
    }

    internal IDrawingTemplate? EffectiveTemplate => Template ?? BasedOn?.EffectiveTemplate;
    private static bool RecursiveAnimationProperty(BindableProperty property) => property == DrawingControl.ThemeProperty ||
        property == DrawingElement.ThemeVariantProperty || property == DrawingTemplatedControl.TemplateProperty;
    private static bool InvalidAnimationProperty(BindableProperty property, Type targetType, bool crossesTemplate)
        => !crossesTemplate && !property.IsValidOwner(targetType) || RecursiveAnimationProperty(property);
    internal IDisposable Attach(DrawingControl target)
    {
        var scope = new DrawingResourceDictionary();
        var chain = new List<DrawingResourceDictionary>();
        for (var theme = this; theme is not null; theme = theme.BasedOn) chain.Add(theme.Resources);
        // Subscriptions belong to the attachment, not to a permanently retained theme graph.
        foreach (var dictionary in chain.AsEnumerable().Reverse()) scope.MergedDictionaries.Add(dictionary);
        target.ThemeResourceScopes.Add(scope);
        IDisposable? styles = null;
        try
        {
            target.Resources.MergedDictionaries.Insert(0, scope);
            styles = _effectiveSheet?.AttachScope(target);
            if (styles is not null && DrawingStyleUpdateBatch.IsActive && target is DrawingTemplatedControl { TemplateRoot: not null })
                DrawingStyleCascade.For(target).FlushThemeAttachment();
            return new ThemeLease(target, scope, styles);
        }
        catch (Exception error)
        {
            var cleanup = new DrawingNotificationBatch();
            if (styles is not null) cleanup.Run(styles.Dispose);
            target.ThemeResourceScopes.Remove(scope);
            cleanup.Run(() => target.Resources.MergedDictionaries.Remove(scope));
            cleanup.Run(scope.MergedDictionaries.Clear);
            try { cleanup.ThrowIfAny(); }
            catch (Exception cleanupError) { throw new AggregateException(error, cleanupError); }
            throw;
        }
    }

    private sealed class ThemeLease(DrawingControl target, DrawingResourceDictionary scope, IDisposable? styles) : IDisposable
    {
        private bool _disposed;
        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            var batch = new DrawingNotificationBatch();
            if (styles is not null) batch.Run(styles.Dispose);
            // Exclude the scope from implicit-theme lookup until it has been detached.
            batch.Run(() => target.Resources.MergedDictionaries.Remove(scope));
            target.ThemeResourceScopes.Remove(scope);
            batch.Run(scope.MergedDictionaries.Clear);
            batch.ThrowIfAny();
        }
    }

    private static bool IsTemplateRule(DrawingStyleRule rule)
        => ReferenceEquals(rule.Selector, DrawingStyleSelector.Scope) && rule.Priority == BindableValuePriority.Theme &&
            rule.Setters.Count == 1 && rule.Setters[0].Property == DrawingTemplatedControl.TemplateProperty;

    private static BindableValuePriority ToThemePriority(BindableValuePriority priority) => priority switch
    {
        BindableValuePriority.Style or BindableValuePriority.Theme => BindableValuePriority.Theme,
        BindableValuePriority.StyleTrigger or BindableValuePriority.ThemeTrigger => BindableValuePriority.ThemeTrigger,
        _ => throw new ArgumentOutOfRangeException(nameof(priority))
    };
}
