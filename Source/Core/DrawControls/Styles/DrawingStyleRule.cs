using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>A statically typed literal for an extension value in CSS variable IR.
/// The compiler emits From&lt;T&gt;; no attribute inspection or runtime type discovery is needed.
/// This wrapper is removed before the target property's normal type validation.</summary>
[System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Never)]
public sealed class DrawingStyleLiteral
{
    public object? Value { get; }
    private DrawingStyleLiteral(object? value) => Value = value;
    public static DrawingStyleLiteral From<T>(T value) => new(value);
}

/// <summary>A style value resolved from the target's resource scope on each resource change.</summary>
public sealed class DrawingStyleResourceReference
{
    public object Key { get; }
    public Func<object?,object?>? Converter { get; }
    public DrawingStyleResourceReference(object key) : this(key,null) { }
    public DrawingStyleResourceReference(object key,Func<object?,object?>? converter)
    {
        Key = key is not null && (key is not string text || !string.IsNullOrWhiteSpace(text)) ? key :
            throw new ArgumentException("A style resource key is required.", nameof(key));
        Converter=converter;
    }
    internal object? ConvertValue(object? value)=>Converter is {} convert?convert(value):value;
}

/// <summary>A statically generated custom-property lookup; values inherit within one sheet.</summary>
[System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Never)]
public sealed class DrawingStyleVariableReference
{
    public string Name { get; }
    public object? Fallback { get; }
    public bool HasFallback { get; }

    public DrawingStyleVariableReference(string name) : this(name, null, false) { }
    public DrawingStyleVariableReference(string name, object? fallback) : this(name, fallback, true) { }
    private DrawingStyleVariableReference(string name, object? fallback, bool hasFallback)
    {
        Name = ValidName(name);
        if (hasFallback) ValidateValue(fallback);
        Fallback = fallback;
        HasFallback = hasFallback;
    }

    internal static string ValidName(string name)
    {
        if (string.IsNullOrEmpty(name) || name.Length < 3 || name[0] != '-' || name[1] != '-' ||
            !(IsAsciiLetter(name[2]) || name[2] == '_') ||
            name.Skip(3).Any(c => !(IsAsciiLetter(c) || c is >= '0' and <= '9' or '_' or '-')))
            throw new ArgumentException("A style variable name must be a valid '--name' identifier.", nameof(name));
        return name;

        static bool IsAsciiLetter(char c) => c is >= 'A' and <= 'Z' or >= 'a' and <= 'z';
    }

    internal static void ValidateValue(object? value)
    {
        if (value is not (null or string or double or int or bool or Orientation or HorizontalAlignment or VerticalAlignment or ImageStretch or ImageSampling or
            TextLayoutWrapping or TextLayoutAlignment or TextLayoutTrimming or TextLayoutDirection or
            Color or Brush or ImageSource or MicroSugar.Mxui.Typography.FontFamily or MicroSugar.Mxui.Typography.FontWeight or
            MicroSugar.Mxui.Typography.FontStyle or Thickness or CornerRadius or GridLength or DrawingTransform or IDrawingEffectChain or
            DrawingStyleVariableReference or DrawingStyleResourceReference or DrawingStyleLiteral or DrawingCurrentColor or DrawingCssPaint or DrawingCssLengthValue or DrawingLength))
            throw new ArgumentException("A style variable needs a static scalar, color, brush, variable, or resource reference.", nameof(value));
    }
}

/// <summary>A custom-property contribution in the shared style IR.</summary>
[System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Never)]
public sealed class DrawingStyleVariable
{
    public string Name { get; }
    public object? Value { get; }
    public DrawingStyleVariable(string name, object? value)
    {
        Name = DrawingStyleVariableReference.ValidName(name);
        DrawingStyleVariableReference.ValidateValue(value);
        Value = value;
    }
}

/// <summary>One statically referenced property assignment in a drawing style rule.</summary>
public sealed class DrawingStyleSetter
{
    public BindableProperty Property { get; }
    public object? Value { get; }

    public DrawingStyleSetter(BindableProperty property, object? value)
    {
        Validate(property, value);
        Property = property;
        Value = value;
    }

    // Template contributions need the same validation, without allocating a discarded setter.
    internal static void Validate(BindableProperty property, object? value)
    {
        if (property is null) throw new ArgumentNullException(nameof(property));
        if (property.IsReadOnly) throw new ArgumentException("A style cannot set a read-only property.", nameof(property));
        if (value is DrawingStyleResourceReference or DrawingStyleVariableReference or IBindableValueFactory) return;
        if (value is null ? property.PropertyType.IsValueType && Nullable.GetUnderlyingType(property.PropertyType) is null :
            !property.PropertyType.IsInstanceOfType(value))
            throw new ArgumentException("The setter value does not match the property type.", nameof(value));
    }
}

[Flags]
public enum DrawingAnimationFillMode { None = 0, Forward = 1, Backward = 2, Both = 3 }
/// <summary>Standard Animation.PlaybackBehavior. OnlyIfVisible (and Auto, as for style animations on visuals) holds the animation
/// while its target or an ancestor is not visible; Always keeps it running. Style animations without the setting keep running.</summary>
public enum DrawingAnimationPlaybackBehavior { Auto, Always, OnlyIfVisible }

/// <summary>A statically constructed keyframe animation activated while its rule matches.</summary>
public sealed class DrawingStyleAnimation
{
    private readonly Func<DrawingScene, DrawingElement, DrawingValueAnimationHandle> _start;
    internal DrawingDoubleKeyframeTimeline? IndependentTimeline { get; }
    internal DrawingTransformKeyframeTimeline? TransformTimeline { get; }
    internal MicroSugar.Mxui.Rendering.Composition.IndependentSpringAnimation? SpringRequest { get; private set; }
    public DrawingAnimationFillMode FillMode { get; }
    public bool StartsPaused { get; }
    /// <summary>The element property that identifies this declaration in a group. A projection declaration reports the
    /// element's RenderTransformSource; the animated angle of its Rotate3DTransform is <see cref="ProjectionAngle"/>.</summary>
    public BindableProperty Property { get; }
    /// <summary>The Rotate3DTransform angle animated by a <see cref="ForProjection"/> declaration; null otherwise.</summary>
    public BindableProperty<Rotate3DTransform, double>? ProjectionAngle { get; }
    /// <summary>Style animations defer to a local value or binding of their property. A projection animates its
    /// Rotate3DTransform, whose local values are the base: it defers only to a binding of the angle (or a missing transform).</summary>
    internal bool DefersTo(DrawingElement target) => ProjectionAngle is { } angle
        ? target.RenderTransformSource is not Rotate3DTransform projection || projection.GetValueSourceWithoutAnimation(angle) == ValueSource.Binding
        : target.GetValueSourceWithoutAnimation(Property) is ValueSource.Local or ValueSource.Binding;

    private DrawingStyleAnimation(BindableProperty property,
        Func<DrawingScene, DrawingElement, DrawingValueAnimationHandle> start,
        DrawingDoubleKeyframeTimeline? independentTimeline = null,
        DrawingAnimationFillMode fillMode = DrawingAnimationFillMode.Both, bool startsPaused = false,
        DrawingTransformKeyframeTimeline? transformTimeline = null, BindableProperty<Rotate3DTransform, double>? projectionAngle = null)
    {
        if (property.IsReadOnly)
            throw new ArgumentException("A style cannot animate a read-only property.", nameof(property));
        Property = property; _start = start; IndependentTimeline = independentTimeline;
        FillMode = fillMode; StartsPaused = startsPaused;
        TransformTimeline = transformTimeline; ProjectionAngle = projectionAngle;
    }

    public DrawingStyleAnimation WithFillMode(DrawingAnimationFillMode fillMode)
    {
        if (!Enum.IsDefined(typeof(DrawingAnimationFillMode), fillMode)) throw new ArgumentOutOfRangeException(nameof(fillMode));
        return new(Property, (scene, target) => { var handle = _start(scene, target); handle.FillMode = fillMode; return handle; },
            IndependentTimeline, fillMode, StartsPaused, TransformTimeline, ProjectionAngle);
    }

    /// <summary>Standard PlaybackBehavior. Visibility-gated playback stays on the scene clock (not offloaded to a compositor).</summary>
    public DrawingStyleAnimation WithPlaybackBehavior(DrawingAnimationPlaybackBehavior behavior)
    {
        if (!Enum.IsDefined(typeof(DrawingAnimationPlaybackBehavior), behavior)) throw new ArgumentOutOfRangeException(nameof(behavior));
        if (behavior == DrawingAnimationPlaybackBehavior.Always) return this;
        return new(Property, (scene, target) => { var handle = _start(scene, target); handle.OnlyWhileVisible = true; return handle; },
            null, FillMode, StartsPaused, null, ProjectionAngle);
    }

    public DrawingStyleAnimation WithPaused(bool paused)
        => new(Property, (scene, target) => { var handle = _start(scene, target); if (paused) handle.Pause(); return handle; },
            IndependentTimeline, FillMode, StartsPaused || paused, TransformTimeline, ProjectionAngle);

    /// <summary>Keyframes on an angle of the target's <see cref="Rotate3DTransform"/> (its RenderTransformSource), such as a 3D
    /// flip. Shared playback uses the scene clock; a fixed two-keyframe AngleX / AngleY flip can be published to a platform
    /// compositor that declares exact projection (see DrawingComposition.AnimationMode).</summary>
    public static DrawingStyleAnimation ForProjection(BindableProperty<Rotate3DTransform, double> angle, DrawingDoubleKeyframeTimeline timeline)
    {
        if (angle is null) throw new ArgumentNullException(nameof(angle));
        if (timeline is null) throw new ArgumentNullException(nameof(timeline));
        return new(DrawingElement.RenderTransformSourceProperty, (scene, target) => scene.Animations.StartProjectionKeyframes(target, angle, timeline),
            timeline, projectionAngle: angle);
    }

    public static DrawingStyleAnimation ForValue<TOwner, TValue>(BindableProperty<TOwner, TValue> property,
        DrawingKeyframeTimeline<TValue> timeline) where TOwner : class
    {
        if (property is null) throw new ArgumentNullException(nameof(property));
        if (timeline is null) throw new ArgumentNullException(nameof(timeline));
        return new(property, (scene, target) => scene.Animations.StartKeyframes(target, property, timeline));
    }

    public static DrawingStyleAnimation ForDouble(BindableProperty<DrawingElement, double> property,
        DrawingDoubleKeyframeTimeline timeline)
    {
        if (property is null) throw new ArgumentNullException(nameof(property));
        if (timeline is null) throw new ArgumentNullException(nameof(timeline));
        return new(property, (scene, target) => scene.Animations.StartKeyframes(target, property, timeline), timeline);
    }
    internal static DrawingStyleAnimation ForSpringTransition(MicroSugar.Mxui.Rendering.Composition.IndependentSpringAnimation request)
    {
        var duration = request.Parameters.MaximumDuration;
        var timeline = new DrawingKeyframeTimeline<double>(new[] { new DrawingKeyframe<double>(0, request.DisplayValue(TimeSpan.Zero)), new DrawingKeyframe<double>(1, request.To) },
            duration, (_, _, progress) => request.DisplayValue(request.Delay + TimeSpan.FromTicks((long)(duration.Ticks * progress))), delay: request.Delay);
        return new(DrawingElement.OpacityProperty, (scene, target) => scene.Animations.StartKeyframes(target, DrawingElement.OpacityProperty, timeline)) { SpringRequest = request };
    }

    public static DrawingStyleAnimation ForDouble<TOwner>(BindableProperty<TOwner, double> property,
        DrawingDoubleKeyframeTimeline timeline) where TOwner : class
    {
        if (property is null) throw new ArgumentNullException(nameof(property));
        if (timeline is null) throw new ArgumentNullException(nameof(timeline));
        return new(property, (scene, target) => scene.Animations.StartKeyframes(target, property, timeline), timeline);
    }

    public static DrawingStyleAnimation ForTransform(
        BindableProperty<DrawingElement, DrawingTransform> property, DrawingTransformKeyframeTimeline timeline)
    {
        if (property is null) throw new ArgumentNullException(nameof(property));
        if (timeline is null) throw new ArgumentNullException(nameof(timeline));
        return new(property, (scene, target) => scene.Animations.StartKeyframes(target, property, timeline), transformTimeline: timeline);
    }

    public static DrawingStyleAnimation ForColor<TOwner>(
        BindableProperty<TOwner, Color?> property, DrawingColorKeyframeTimeline timeline) where TOwner : class
    {
        if (property is null) throw new ArgumentNullException(nameof(property));
        if (timeline is null) throw new ArgumentNullException(nameof(timeline));
        return new(property, (scene, target) => scene.Animations.StartKeyframes(target, property, timeline));
    }

    public static DrawingStyleAnimation ForColor<TOwner>(
        BindableProperty<TOwner, Brush?> property, DrawingColorKeyframeTimeline timeline) where TOwner : class
    {
        if (property is null) throw new ArgumentNullException(nameof(property));
        if (timeline is null) throw new ArgumentNullException(nameof(timeline));
        return new(property, (scene, target) => scene.Animations.StartKeyframes(target, property, timeline));
    }

    /// <summary>Explicit shared playback without activating a selector. Caller owns the handle;
    /// useful for a decorative publisher's fallback after native eligibility/publication fails.</summary>
    public DrawingValueAnimationHandle Start(DrawingScene scene, DrawingElement target)
    {
        if (scene is null) throw new ArgumentNullException(nameof(scene));
        if (target is null) throw new ArgumentNullException(nameof(target));
        Property.ValidateOwner(target);
        return _start(scene, target);
    }
}

/// <summary>Shared rule IR for future XAML and CSS frontends.</summary>
public sealed class DrawingStyleRule
{
    public DrawingStyleSelector Selector { get; }
    public IReadOnlyList<DrawingStyleSetter> Setters { get; }
    public IReadOnlyList<DrawingStyleVariable> Variables { get; }
    public IReadOnlyList<DrawingStyleAnimation> Animations { get; }
    public DrawingCssMotion? CssMotion { get; }
    internal bool UsesVariables { get; }
    public BindableValuePriority Priority { get; }
    /// <summary>CSS uses specificity; conventional XAML styles use scope and declaration order.</summary>
    public bool UseSelectorSpecificity { get; }

    // The public constructor has already frozen and validated these declarations.
    // Theme normalization changes only selector/priority; keep the immutable
    // collections and every motion declaration, without copying/validating again.
    internal DrawingStyleRule WithSelectorAndPriority(DrawingStyleSelector selector, BindableValuePriority priority)
        => new(this, selector, priority);
    private DrawingStyleRule(DrawingStyleRule source, DrawingStyleSelector selector, BindableValuePriority priority)
    {
        Selector = selector; Priority = priority;
        Setters = source.Setters; Variables = source.Variables; Animations = source.Animations;
        CssMotion = source.CssMotion; UseSelectorSpecificity = source.UseSelectorSpecificity;
        UsesVariables = source.UsesVariables;
    }

    public DrawingStyleRule(DrawingStyleSelector selector, IEnumerable<DrawingStyleSetter> setters,
        BindableValuePriority priority = BindableValuePriority.Style,
        IEnumerable<DrawingStyleVariable>? variables = null,
        IEnumerable<DrawingStyleAnimation>? animations = null, bool useSelectorSpecificity = true,
        DrawingCssMotion? cssMotion = null)
    {
        Selector = selector ?? throw new ArgumentNullException(nameof(selector));
        if (setters is null) throw new ArgumentNullException(nameof(setters));
        if (priority is not (BindableValuePriority.Style or BindableValuePriority.StyleTrigger or
            BindableValuePriority.Theme or BindableValuePriority.ThemeTrigger))
            throw new ArgumentOutOfRangeException(nameof(priority));
        var snapshot = setters.ToArray();
        var variableSnapshot = variables?.ToArray() ?? Array.Empty<DrawingStyleVariable>();
        var animationSnapshot = animations?.ToArray() ?? Array.Empty<DrawingStyleAnimation>();
        if (snapshot.Length == 0 && variableSnapshot.Length == 0 && animationSnapshot.Length == 0 && cssMotion is null ||
            snapshot.Any(setter => setter is null) || variableSnapshot.Any(variable => variable is null) ||
            animationSnapshot.Any(animation => animation is null))
            throw new ArgumentException("A rule needs at least one non-null setter, variable, or animation.", nameof(setters));
        if (snapshot.Select(setter => setter.Property).Distinct().Count() != snapshot.Length)
            throw new ArgumentException("A rule cannot assign the same property twice.", nameof(setters));
        if (variableSnapshot.Select(variable => variable.Name).Distinct(StringComparer.Ordinal).Count() != variableSnapshot.Length)
            throw new ArgumentException("A rule cannot declare the same variable twice.", nameof(variables));
        if (animationSnapshot.Select(animation => animation.Property).Distinct().Count() != animationSnapshot.Length)
            throw new ArgumentException("A rule cannot animate the same property twice.", nameof(animations));
        Setters = Array.AsReadOnly(snapshot);
        Variables = Array.AsReadOnly(variableSnapshot);
        Animations = Array.AsReadOnly(animationSnapshot);
        CssMotion = cssMotion;
        UsesVariables = snapshot.Any(setter => DrawingStyleDependencies.UsesVariable(setter.Value)) ||
            cssMotion?.Names?.SelectMany(name => name.Tracks).SelectMany(track => track.Inputs)
                .Any(DrawingStyleDependencies.UsesVariable) == true;
        Priority = priority;
        UseSelectorSpecificity = useSelectorSpecificity;
    }
}

public sealed class DrawingStyleMatch
{
    public DrawingStyleRule Rule { get; }
    public DrawingStyleSpecificity Specificity => Rule.UseSelectorSpecificity ? Rule.Selector.Specificity : default;
    public int DeclarationOrder { get; }
    internal DrawingStyleMatch(DrawingStyleRule rule, int declarationOrder)
    { Rule = rule; DeclarationOrder = declarationOrder; }
}

/// <summary>Ordered rule set. Matching is scoped to the supplied logical style ancestor.</summary>
public sealed class DrawingStyleSheet : IDrawingPassiveLayoutStyle
{
    DrawingResourceDictionary? IDrawingStyle.Resources => null;
    private static readonly object InvalidVariable = new();
    private static readonly object NullVariable = new();
    public IReadOnlyList<DrawingStyleRule> Rules { get; }
    public IReadOnlyList<DrawingStyleVariable> Variables { get; }

    public DrawingStyleSheet(IEnumerable<DrawingStyleRule> rules, IEnumerable<DrawingStyleVariable>? variables = null)
    {
        if (rules is null) throw new ArgumentNullException(nameof(rules));
        var snapshot = rules.ToArray();
        if (snapshot.Any(rule => rule is null)) throw new ArgumentException("Rules cannot contain null.", nameof(rules));
        var variableSnapshot = variables?.ToArray() ?? Array.Empty<DrawingStyleVariable>();
        if (variableSnapshot.Any(variable => variable is null) ||
            variableSnapshot.Select(variable => variable.Name).Distinct(StringComparer.Ordinal).Count() != variableSnapshot.Length)
            throw new ArgumentException("Global style variables must have unique names.", nameof(variables));
        Rules = Array.AsReadOnly(snapshot);
        Variables = Array.AsReadOnly(variableSnapshot);
        Dependencies = new DrawingStyleDependencies(this);
        // Matches contain only immutable rule identity/order, never target state.
        _matches = snapshot.Select((rule, index) => new DrawingStyleMatch(rule, index)).ToArray();
        _variableMatches = _matches.Where(match => match.Rule.Variables.Count > 0).ToArray();
        _stateMatches = _matches.Where(match => match.Rule.Selector.HasStateInputs).ToArray();
        _themeVariantRules = snapshot.Select(DrawingStyleDependencies.RuleHasThemeVariantInputs).ToArray();
        _allCandidates = new(_matches, _themeVariantRules);
        _createCandidates = type => new(_matches.Where(match => match.Rule.Selector.CanMatchType(type)).ToArray(), _themeVariantRules);
        _createOwnerValidation = _ => new bool[_matches.Length];
    }

    internal DrawingStyleDependencies Dependencies { get; }
    internal bool HasStateRules => _stateMatches.Length > 0;
    private readonly DrawingStyleMatch[] _matches;
    private readonly DrawingStyleMatch[] _variableMatches;
    private readonly DrawingStyleMatch[] _stateMatches;
    private readonly bool[] _themeVariantRules;
    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<Type, CandidatePlan> _typeCandidates = new();
    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<Type, CandidatePlan>.CreateValueCallback _createCandidates;
    private readonly CandidatePlan _allCandidates;
    // Ownership depends on immutable declarations and the actual CLR type, not
    // StyleKey, state, resource values or the particular template instance.
    // Keep successful checks weakly by type instead of repeating their loops and
    // allocating an array in every card/part session. AddOwner can only add valid
    // owners; failures must remain uncached so later registration can recover.
    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<Type, bool[]> _validatedOwners = new();
    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<Type, bool[]>.CreateValueCallback _createOwnerValidation;
    internal void ValidateOwners(IReadOnlyList<DrawingStyleMatch> matches, Type targetType, ref bool[]? validated)
    {
        if (matches.Count == 0) return;
        validated ??= _validatedOwners.GetValue(targetType, _createOwnerValidation);
        for (var index = 0; index < matches.Count; index++)
        {
            var match = matches[index];
            if (System.Threading.Volatile.Read(ref validated[match.DeclarationOrder])) continue;
            foreach (var setter in match.Rule.Setters)
                if (!setter.Property.IsValidOwner(targetType))
                    throw new ArgumentException($"Property '{setter.Property.Name}' is not valid for '{targetType.Name}'.");
            foreach (var animation in match.Rule.Animations)
                if (!animation.Property.IsValidOwner(targetType))
                    throw new ArgumentException($"Animation property '{animation.Property.Name}' is not valid for '{targetType.Name}'.");
            System.Threading.Volatile.Write(ref validated[match.DeclarationOrder], true);
        }
    }
    internal bool CanMatchType(Type styleKey)
    {
        if (_matches.Length >= 8) return _typeCandidates.GetValue(styleKey, _createCandidates).Declared.Length != 0;
        foreach (var match in _matches) if (match.Rule.Selector.CanMatchType(styleKey)) return true;
        return false;
    }
    internal bool CanMatchTarget(IStyleable target, Type styleKey)
    {
        var plan = _matches.Length < 8 ? _allCandidates : _typeCandidates.GetValue(styleKey, _createCandidates);
        foreach (var match in plan.Declared)
            if ((_matches.Length >= 8 || match.Rule.Selector.CanMatchType(styleKey)) &&
                match.Rule.Selector.CanMatchTargetQualifiers(target, styleKey)) return true;
        return false;
    }
    internal bool CanObserveThemeVariant(Type styleKey)
    {
        if (!Dependencies.HasThemeVariantInputs) return false;
        // Consumers retain live variable resolution across all sheets/ancestors.
        // An unused declaration alone does not make a target theme-dependent.
        // Cache only immutable type eligibility, never matches or input values.
        if (_matches.Length >= 8) return _typeCandidates.GetValue(styleKey, _createCandidates).HasThemeVariantInputs;
        foreach (var match in _matches)
            if (_themeVariantRules[match.DeclarationOrder] && match.Rule.Selector.CanMatchType(styleKey)) return true;
        return false;
    }
    internal bool CanObserveSourceStates(IStyleable source, Type styleKey, IStyleable? scope)
    {
        foreach (var match in _stateMatches)
            if (match.Rule.Selector.CanObserveStateSource(source, styleKey, scope)) return true;
        return false;
    }
    private sealed class CandidatePlan
    {
        internal readonly DrawingStyleMatch[] Declared;
        internal readonly (DrawingStyleMatch Match, int Index)[] Ordered;
        internal readonly bool HasThemeVariantInputs;
        internal CandidatePlan(DrawingStyleMatch[] matches, bool[] themeVariantRules)
        {
            Declared = matches;
            HasThemeVariantInputs = matches.Any(match => themeVariantRules[match.DeclarationOrder]);
            Ordered = new (DrawingStyleMatch Match, int Index)[matches.Length];
            for (var index = 0; index < matches.Length; index++) Ordered[index] = (matches[index], index);
            if (Ordered.Length > 1) Array.Sort(Ordered, Order.Instance);
        }
        private sealed class Order : IComparer<(DrawingStyleMatch Match, int Index)>
        {
            internal static readonly Order Instance = new();
            public int Compare((DrawingStyleMatch Match, int Index) left, (DrawingStyleMatch Match, int Index) right)
            {
                var specificity = left.Match.Specificity.CompareTo(right.Match.Specificity);
                return specificity != 0 ? specificity : left.Match.DeclarationOrder.CompareTo(right.Match.DeclarationOrder);
            }
        }
    }

    internal bool StateChangeAffectsMatches(IStyleable target, IStyleable? scope,
        IStyleable source, DrawingStyleStateChange change)
    {
        // Keep subscriptions broad, but a known state input only needs a cascade
        // if a selector's result changes for this target. In particular ^:hover
        // in a control theme must not react to every outer ancestor's hover.
        // Both evaluations read live classes, properties and ownership; only the
        // notifying source's previous states are substituted, never cached.
        var plan = _matches.Length < 8 ? _allCandidates : _typeCandidates.GetValue(target.StyleKey, _createCandidates);
        DrawingStyleSelector.MatchContext? before = null, after = null;
        foreach (var match in plan.Declared)
        {
            var selector = match.Rule.Selector;
            if (!selector.ObservesStateChange(change) ||
                !selector.CanReadStateChange(target, scope, source, change)) continue;
            before ??= new(source, change.Previous); after ??= new();
            if (selector.Matches(target, scope, before) != selector.Matches(target, scope, after)) return true;
        }
        // A variable declaration can match inherited nodes even when a different
        // sheet owns the consumer's ancestor subscription. Test those declarations
        // too; constant/unrelated variables must not turn every hover into a full
        // subtree cascade just because they share an application stylesheet.
        foreach (var match in _variableMatches)
        {
            var selector = match.Rule.Selector;
            if (!selector.HasStateInputs) continue;
            // Without a parent/template relation every state reads the selector's
            // subject. Only the notifying source could change this declaration.
            // Reject its live type/class/scope before walking each consumer's
            // ancestry; ordinary before/after matching remains authoritative.
            if (!selector.ObservesStyleAncestors && !selector.CrossesTemplate &&
                (!selector.CanMatchScope(source, scope) ||
                 !selector.CanMatchTargetQualifiers(source, source.StyleKey))) continue;
            if (!selector.ObservesStateChange(change)) continue;
            using var walk = DrawingStyleAncestryWalk.Borrow();
            for (IStyleable? node = target; node is not null && walk.Seen.Add(node); node = node.StyleParent)
            {
                if (!selector.CanReadStateChange(node, scope, source, change)) continue;
                before ??= new(source, change.Previous); after ??= new();
                if (selector.Matches(node, scope, before) != selector.Matches(node, scope, after)) return true;
            }
        }
        return false;
    }

    // Variable resolution needs declarations, not setters/animations. Keep only
    // immutable candidate rules; evaluate their selectors against live state.
    internal IReadOnlyList<DrawingStyleMatch> MatchVariables(IStyleable target, IStyleable? scope)
        => MatchVariables(target, scope, new DrawingStyleSelector.MatchContext());

    internal IReadOnlyList<DrawingStyleMatch> MatchVariables(IStyleable target, IStyleable? scope,
        DrawingStyleSelector.MatchContext context)
    {
        if (_variableMatches.Length == 0 || scope is not null && !InScope(target, scope))
            return Array.Empty<DrawingStyleMatch>();
        var matches = new List<DrawingStyleMatch>();
        foreach (var match in _variableMatches)
            if (match.Rule.Selector.Matches(target, scope, context)) matches.Add(match);
        return matches;
    }

    /// <summary>Least to most specific; declaration order breaks specificity ties.</summary>
    public IReadOnlyList<DrawingStyleMatch> Match(IStyleable target, IStyleable? scope = null)
        => Match(target, scope, new DrawingStyleSelector.MatchContext());

    internal IReadOnlyList<DrawingStyleMatch> Match(IStyleable target, IStyleable? scope,
        DrawingStyleSelector.MatchContext context)
    {
        if (target is null) throw new ArgumentNullException(nameof(target));
        if (scope != null && !InScope(target, scope)) return Array.Empty<DrawingStyleMatch>();
        // No setters run until matching finishes. Sample state once per target for
        // this evaluation, not once for every pseudo-class in every theme rule.
        // Small control themes fit in a value mask. Broad application sheets keep
        // the ordinary array path; neither path caches mutable target state.
        var plan = _matches.Length < 8 ? _allCandidates : _typeCandidates.GetValue(context.StyleKey(target), _createCandidates);
        var selected = plan.Declared.Length > 64 ? new bool[plan.Declared.Length] : null;
        ulong selectedMask = 0;
        var count = 0;
        // Preserve declaration-order evaluation, including the first state snapshot.
        for (var candidate = 0; candidate < plan.Declared.Length; candidate++)
        {
            var match = plan.Declared[candidate];
            if (match.Rule.Selector.Matches(target, scope, context))
            {
                if (selected is not null) selected[candidate] = true;
                else selectedMask |= 1UL << candidate;
                count++;
            }
        }
        if (count == 0) return Array.Empty<DrawingStyleMatch>();
        var matches = new DrawingStyleMatch[count];
        var index = 0;
        foreach (var item in plan.Ordered)
            if (selected is not null ? selected[item.Index] :
                (selectedMask & (1UL << item.Index)) != 0) matches[index++] = item.Match;
        return matches;
    }

    /// <summary>Apply this sheet to one built-in drawing control until the returned lease is disposed.</summary>
    public IDisposable Attach(DrawingControl target, IStyleable? scope = null)
        => new DrawingStyleSession(this, target, scope);

    /// <summary>Apply this sheet to current and future built-in controls under a drawing subtree.</summary>
    public IDisposable AttachScope(IDrawingElement root) => new DrawingStyleHost(this, root);

    IDisposable IDrawingStyle.Attach(IDrawingElement root, bool applicationScope, int scopeDepth)
        => new DrawingStyleHost(this, root, applicationScope, scopeDepth);

    internal static bool TryResolveVariable(DrawingStyleVariableReference reference,
        IReadOnlyDictionary<string, object> variables, IDrawingElement target, out object? value)
    {
        var resolved = variables.TryGetValue(reference.Name, out var raw) &&
            raw is not (DrawingStyleVariableReference or DrawingStyleResourceReference) &&
            !ReferenceEquals(raw, InvalidVariable)
            ? ResolveValue(raw, target)
            : ResolveReference(reference, variables, target, new HashSet<string>(StringComparer.Ordinal));
        value = ReferenceEquals(resolved, NullVariable) ? null : resolved;
        return !ReferenceEquals(resolved, InvalidVariable);
    }

    internal static Dictionary<string, object> ResolveAll(IReadOnlyDictionary<string, object> declarations,
        IDrawingElement? owner, out bool isComputed)
    {
        using var timing = RenderPerformanceDiagnostics.Begin("Styles.Variables.ResolveDeclarations", nameof(DrawingStyleSheet));
        var checkedDeclarations = declarations.Values.Any(MayContainVariableReferences)
            ? ExcludeVariableCycles(declarations) : declarations;
        var resolved = new Dictionary<string, object>(declarations.Count, StringComparer.Ordinal);
        isComputed = true;
        foreach (var name in declarations.Keys)
        {
            var raw = checkedDeclarations[name];
            var value = raw is DrawingStyleVariableReference
                ? ResolveReference(new DrawingStyleVariableReference(name), checkedDeclarations, owner,
                    new HashSet<string>(StringComparer.Ordinal))
                : ResolveValue(raw, owner);
            resolved.Add(name, value);
            // A resource converter or literal may return another unresolved
            // value. In that case preserve resolution at the next element.
            isComputed &= !MayContainVariableReferences(value) &&
                value is not (DrawingStyleResourceReference or DrawingStyleLiteral);
        }
        return resolved;
    }

    private static bool MayContainVariableReferences(object? value)
        => value is DrawingStyleVariableReference or IDrawingCssInputs or DrawingCssPaint;

    private static IReadOnlyDictionary<string, object> ExcludeVariableCycles(IReadOnlyDictionary<string, object> declarations)
    {
        var states = new HashSet<string>(StringComparer.Ordinal);
        var path = new List<string>();
        var invalid = new HashSet<string>(StringComparer.Ordinal);
        void Visit(string name)
        {
            var cycle=path.IndexOf(name);if(cycle>=0){foreach(var member in path.Skip(cycle))invalid.Add(member);return;}
            if(!states.Add(name))return;
            if(path.Count>=64){invalid.Add(name);return;}
            path.Add(name);
            if(declarations.TryGetValue(name,out var value))foreach(var reference in References(value))Visit(reference);
            path.RemoveAt(path.Count-1);
        }
        foreach (var name in declarations.Keys) Visit(name);
        if (invalid.Count == 0) return declarations;
        var checkedDeclarations = declarations.ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
        foreach (var name in invalid) checkedDeclarations[name] = InvalidVariable;
        return checkedDeclarations;
    }
    private static IEnumerable<string> References(object? value)
    {
        if(value is DrawingStyleVariableReference variable){yield return variable.Name;if(variable.HasFallback)foreach(var name in References(variable.Fallback))yield return name;}
        else if(value is IDrawingCssInputs inputs)foreach(var input in inputs.CssInputs)foreach(var name in References(input))yield return name;
        else if(value is DrawingCssPaint paint)foreach(var input in paint.Inputs)foreach(var name in References(input))yield return name;
    }

    private static object ResolveReference(DrawingStyleVariableReference reference,
        IReadOnlyDictionary<string, object> declarations, IDrawingElement? owner, HashSet<string> active)
    {
        if (active.Add(reference.Name))
        {
            try
            {
                if (declarations.TryGetValue(reference.Name, out var raw))
                {
                    var resolved = raw is DrawingStyleVariableReference nested
                        ? ResolveReference(nested, declarations, owner, active)
                        : ResolveValue(raw, owner);
                    if (!ReferenceEquals(resolved, InvalidVariable)) return resolved;
                }
            }
            finally { active.Remove(reference.Name); }
        }
        return reference.HasFallback
            ? reference.Fallback is DrawingStyleVariableReference fallback
                ? ResolveReference(fallback, declarations, owner, active)
                : ResolveValue(reference.Fallback, owner)
            : InvalidVariable;
    }

    private static object ResolveValue(object? value, IDrawingElement? owner)
    {
        if (value is DrawingStyleResourceReference resource) return ResolveResource(resource, owner);
        if (value is DrawingStyleLiteral literal) value = literal.Value;
        return value ?? NullVariable;
    }

    private static object ResolveResource(DrawingStyleResourceReference reference, IDrawingElement? owner)
        => owner is not null && DrawingTree.TryFindResource(owner, reference.Key,
            (owner as DrawingElement)?.ThemeVariant, out var value)
            ? reference.ConvertValue(value) ?? NullVariable : InvalidVariable;

    private static bool InScope(IStyleable target, IStyleable scope)
    {
        if (ReferenceEquals(target, scope)) return true;
        using var walk = DrawingStyleAncestryWalk.Borrow();
        for (IStyleable? current = target; current != null && walk.Seen.Add(current); current = current.StyleParent)
            if (ReferenceEquals(current, scope)) return true;
        return false;
    }
}
