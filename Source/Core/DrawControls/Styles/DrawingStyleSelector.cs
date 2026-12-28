namespace MicroSugar.Mxui.DrawControls;

/// <summary>Immutable selector IR built by code or a future XAML/CSS compiler; no runtime text parsing.</summary>
public sealed class DrawingStyleSelector
{
    internal sealed class MatchContext
    {
        private readonly IStyleable? _previousTarget;
        private readonly IReadOnlyCollection<string>? _previousStates;
        internal MatchContext(IStyleable? previousTarget = null, IReadOnlyCollection<string>? previousStates = null)
        { _previousTarget = previousTarget; _previousStates = previousStates; }
        private sealed class Identity : IEqualityComparer<IStyleable>
        {
            internal static readonly Identity Instance = new();
            public bool Equals(IStyleable? left, IStyleable? right) => ReferenceEquals(left, right);
            public int GetHashCode(IStyleable value) => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(value);
        }
        private Dictionary<IStyleable, IReadOnlyCollection<string>>? _states;
        private IStyleable? _firstTarget;
        private IReadOnlyCollection<string>? _firstStates;
        private IStyleable? _firstTypeTarget;
        private Type? _firstType;
        private Dictionary<IStyleable, Type>? _types;
        // Compare only keys actually read by the preceding match pass. Never
        // reuse its state snapshot or matches to evaluate a later notification.
        internal bool StyleKeyChanged(IStyleable target)
            => ReferenceEquals(target, _firstTypeTarget) ? _firstType != target.StyleKey :
                _types is not null && _types.TryGetValue(target, out var previous) && previous != target.StyleKey;
        internal Type StyleKey(IStyleable target)
        {
            if (_firstTypeTarget is null) { _firstTypeTarget = target; return _firstType = target.StyleKey; }
            if (ReferenceEquals(target, _firstTypeTarget)) return _firstType!;
            _types ??= new(Identity.Instance);
            if (!_types.TryGetValue(target, out var type)) _types.Add(target, type = target.StyleKey);
            return type;
        }
        internal IReadOnlyCollection<string> States(IStyleable target)
        {
            if (ReferenceEquals(target, _previousTarget)) return _previousStates!;
            if (_firstTarget is null)
            { _firstTarget = target; return _firstStates = ReadStates(target); }
            if (ReferenceEquals(target, _firstTarget)) return _firstStates!;
            _states ??= new(Identity.Instance);
            if (!_states.TryGetValue(target, out var states)) _states.Add(target, states = ReadStates(target));
            return states;
        }
        private static IReadOnlyCollection<string> ReadStates(IStyleable target)
            => target is DrawingControl control ? control.ReadSelectorStates() : target.StyleStates;
    }
    private enum Kind { Any, Scope, Type, ExactType, Property, Id, Class, State, TemplatePart, And, Or, Not, NthChild, NthLastChild, Child, Descendant, Template }
    private readonly Kind _kind;
    private readonly Type? _type;
    private readonly string? _name;
    private readonly MicroSugar.Mxui.Data.BindableProperty? _property;
    private readonly object? _value;
    private readonly DrawingStyleSelector? _left, _right;
    private readonly int _step, _offset;

    private DrawingStyleSelector(Kind kind, DrawingStyleSpecificity specificity, Type? type = null,
        string? name = null, DrawingStyleSelector? left = null, DrawingStyleSelector? right = null,
        MicroSugar.Mxui.Data.BindableProperty? property = null, object? value = null, int step = 0, int offset = 0)
    {
        _kind = kind; Specificity = specificity; _type = type; _name = name; _left = left; _right = right;
        _property = property; _value = value; _step = step; _offset = offset;
        HasStateInputs = kind == Kind.State || (left?.HasStateInputs ?? false) || (right?.HasStateInputs ?? false);
        HasPropertyInputs = kind == Kind.Property || (left?.HasPropertyInputs ?? false) || (right?.HasPropertyInputs ?? false);
        // Only immutable IR structure is folded here. Matching still reads the
        // current target, ancestors, classes, properties and states every pass.
        TemplateDepth = Math.Max(left?.TemplateDepth ?? 0, (kind == Kind.Template ? 1 : 0) + (right?.TemplateDepth ?? 0));
        ObservesPositions = kind is Kind.NthChild or Kind.NthLastChild || (left?.ObservesPositions ?? false) || (right?.ObservesPositions ?? false);
        ObservesStyleAncestors = kind is Kind.Child or Kind.Descendant || (left?.ObservesStyleAncestors ?? false) || (right?.ObservesStyleAncestors ?? false);
        IsScopeOnly = kind switch
        {
            Kind.Scope => true,
            Kind.And => left!.IsScopeOnly || right!.IsScopeOnly,
            Kind.Or => left!.IsScopeOnly && right!.IsScopeOnly,
            Kind.Child or Kind.Descendant => left!.IsScopeOnly,
            _ => false
        };
        // This folds only the conservative membership predicate below. It never
        // folds selector matches, classes, states, StyleKey or live ancestry.
        IsScopeUnrestricted = kind switch
        {
            Kind.Scope => false,
            Kind.And => left!.IsScopeUnrestricted && right!.IsScopeUnrestricted,
            Kind.Or => left!.IsScopeUnrestricted || right!.IsScopeUnrestricted,
            Kind.Child or Kind.Descendant => left!.IsScopeUnrestricted,
            Kind.Template => left!.IsScopeUnrestricted && !right!.IsScopeOnly,
            _ => true
        };
    }

    public DrawingStyleSpecificity Specificity { get; }
    internal bool HasStateInputs { get; }
    internal bool HasPropertyInputs { get; }
    internal bool HasSameStructure(DrawingStyleSelector other)
        => _kind == other._kind && _type == other._type && _name == other._name &&
            ReferenceEquals(_property, other._property) && _step == other._step && _offset == other._offset &&
            DrawingStyleSnapshot.SameValue(_value, other._value) &&
            (_left is null ? other._left is null : other._left is not null && _left.HasSameStructure(other._left)) &&
            (_right is null ? other._right is null : other._right is not null && _right.HasSameStructure(other._right));
    public override string ToString() => _kind switch
    {
        Kind.Any => "*",
        Kind.Scope => "^",
        Kind.Type => _type!.Name,
        Kind.ExactType => _type!.Name,
        Kind.Property => "[" + _property!.Name + "=" + _value + "]",
        Kind.Id => "#" + _name,
        Kind.Class => "." + _name,
        Kind.State => ":" + _name,
        Kind.TemplatePart => ":template-part",
        Kind.And => _left + _right!.ToString(),
        Kind.Or => _left + ", " + _right,
        Kind.Not => ":not(" + _left + ")",
        Kind.NthChild => ":nth-child(" + _step + "n" + (_offset < 0 ? "" : "+") + _offset + ")",
        Kind.NthLastChild => ":nth-last-child(" + _step + "n" + (_offset < 0 ? "" : "+") + _offset + ")",
        Kind.Child => _right + " > " + _left,
        Kind.Descendant => _right + " " + _left,
        Kind.Template => _right + " /template/ " + _left,
        _ => throw new InvalidOperationException("Unknown selector kind.")
    };
    public static DrawingStyleSelector Any { get; } = new(Kind.Any, default);
    /// <summary>Matches exactly the root of the attached style scope.</summary>
    public static DrawingStyleSelector Scope { get; } = new(Kind.Scope, default);
    internal int TemplateDepth { get; }
    internal bool CrossesTemplate => TemplateDepth != 0;
    internal bool ObservesPositions { get; }
    internal bool ObservesStyleAncestors { get; }
    // Only terminal classes/IDs qualify positional subscriptions. Their explicit
    // StyleChanged notifications recheck this gate; states, StyleKey, properties,
    // negation and ancestor predicates stay conservative and are not cached here.
    internal bool CanObservePositions(IStyleable target, IStyleable? scope) => _kind switch
    {
        Kind.Class => StyleClass.Matches(target, _name!),
        Kind.Id => string.Equals(target.StyleId, _name, StringComparison.Ordinal),
        Kind.Scope => ReferenceEquals(target, scope),
        Kind.And => _left!.CanObservePositions(target, scope) && _right!.CanObservePositions(target, scope),
        Kind.Or => _left!.CanObservePositions(target, scope) || _right!.CanObservePositions(target, scope),
        Kind.Child or Kind.Descendant or Kind.Template => _left!.CanObservePositions(target, scope),
        _ => true
    };

    // Only siblings of an actual positional subject can change :nth-child.
    // Unrelated ancestor collections do not affect that subject's ordinal.
    // Inspect all And/Or/Not branches even if classes/states currently don't match.
    internal IEnumerable<IDrawingElement> PositionSubjects(IStyleable target, IStyleable? scope)
    {
        if (!ObservesPositions) yield break;
        if (_kind is Kind.NthChild or Kind.NthLastChild)
        {
            if (target is IDrawingElement element) yield return element;
            yield break;
        }
        if (_left is not null)
            foreach (var subject in _left.PositionSubjects(target, scope)) yield return subject;
        if (_right is null || !_right.ObservesPositions) yield break;
        if (_kind == Kind.Template)
        {
            if (target is IDrawingElement element && DrawingTree.GetTemplateOwner(element) is { } owner)
                foreach (var subject in _right.PositionSubjects(owner, scope)) yield return subject;
        }
        else if (_kind == Kind.Child)
        {
            if (!ReferenceEquals(target, scope) && target.StyleParent is { } parent && !ReferenceEquals(parent, target))
                foreach (var subject in _right.PositionSubjects(parent, scope)) yield return subject;
        }
        else if (_kind == Kind.Descendant)
        {
            var seen = new HashSet<IStyleable>();
            for (var ancestor = target.StyleParent; !ReferenceEquals(target, scope) && ancestor is not null && seen.Add(ancestor);
                 ancestor = ancestor.StyleParent)
            {
                foreach (var subject in _right.PositionSubjects(ancestor, scope)) yield return subject;
                if (ReferenceEquals(ancestor, scope)) break;
            }
        }
        else
            foreach (var subject in _right.PositionSubjects(target, scope)) yield return subject;
    }

    // Proven identity restrictions only: dynamic classes/properties must never prune
    // membership. These rules can only target the attached scope itself.
    internal bool IsScopeOnly { get; }
    internal bool IsScopeUnrestricted { get; }

    /// <summary>Negates a precompiled selector. No selector text is parsed at runtime.</summary>
    public static DrawingStyleSelector Not(DrawingStyleSelector selector)
        => new(Kind.Not, (selector ?? throw new ArgumentNullException(nameof(selector))).Specificity, left: selector);
    /// <summary>Matches a one-based logical sibling position a*n+b, for n >= 0.</summary>
    public static DrawingStyleSelector NthChild(int step, int offset)
        => new(Kind.NthChild, new(0, 1, 0), step: step, offset: offset);
    public static DrawingStyleSelector NthLastChild(int step, int offset)
        => new(Kind.NthLastChild, new(0, 1, 0), step: step, offset: offset);

    public static DrawingStyleSelector ForType(Type type)
    {
        if (type is null) throw new ArgumentNullException(nameof(type));
        if (!typeof(IStyleable).IsAssignableFrom(type))
            throw new ArgumentException("Selector type must implement IStyleable.", nameof(type));
        return new(Kind.Type, new(0, 0, 1), type: type);
    }
    public static DrawingStyleSelector ForType<T>() where T : IStyleable => ForType(typeof(T));
    /// <summary>Standard XAML type selection uses StyleKey equality; ForType includes derived types.</summary>
    public static DrawingStyleSelector OfType<T>() where T : IStyleable
        => OfType(typeof(T));
    /// <summary>Exact StyleKey selection for statically registered tooling types.</summary>
    public static DrawingStyleSelector OfType(Type type)
    {
        if (type is null || !typeof(IStyleable).IsAssignableFrom(type)) throw new ArgumentException("Selector type must implement IStyleable.", nameof(type));
        return new(Kind.ExactType, new(0, 0, 1), type: type);
    }
    public static DrawingStyleSelector PropertyEquals(MicroSugar.Mxui.Data.BindableProperty property, object? value)
    {
        if (property is null) throw new ArgumentNullException(nameof(property));
        if (value is null ? property.PropertyType.IsValueType && Nullable.GetUnderlyingType(property.PropertyType) is null :
            !property.PropertyType.IsInstanceOfType(value))
            throw new ArgumentException("The selector value must match the property type.", nameof(value));
        return new(Kind.Property, new(0, 1, 0), property: property, value: value);
    }
    /// <summary>Standard style query: a numeric double property compared with <paramref name="value"/> (re-evaluated when it
    /// changes). <see cref="StyleQueryComparisonOperator.None"/> never matches.</summary>
    public static DrawingStyleSelector PropertyCompare(MicroSugar.Mxui.Data.BindableProperty property, StyleQueryComparisonOperator comparison, double value)
    {
        if (property is null) throw new ArgumentNullException(nameof(property));
        if (property.PropertyType != typeof(double)) throw new ArgumentException("A style query compares a double property.", nameof(property));
        if (comparison is < StyleQueryComparisonOperator.None or > StyleQueryComparisonOperator.GreaterThanOrEquals || double.IsNaN(value) || double.IsInfinity(value))
            throw new ArgumentOutOfRangeException(nameof(comparison));
        return new(Kind.Property, new(0, 1, 0), property: property, value: new DrawingStyleQueryComparison(comparison, value));
    }
    /// <summary>Standard container query: matches elements inside a query container (DrawingContainer.Sizing reading that
    /// dimension, and named <paramref name="containerName"/> when given) whose width (or height) satisfies the comparison.</summary>
    public static DrawingStyleSelector ContainerQuery(string? containerName, bool height, StyleQueryComparisonOperator comparison, double value)
    {
        var container = PropertyCompare(height ? DrawingContainer.HeightProperty : DrawingContainer.WidthProperty, comparison, value);
        if (containerName is not null) container = container.And(PropertyEquals(DrawingContainer.NameProperty, containerName));
        return Any.DescendantOf(container);
    }
    internal void CollectObservedInputs(HashSet<string> properties, HashSet<string> states,
        HashSet<string> ancestorStates, bool ancestor = false)
    {
        // The immutable IR is acyclic. Visit it once without building recursive
        // LINQ iterator chains for every property/state during theme construction.
        if (_property is not null) properties.Add(_property.Name);
        if (_kind == Kind.State)
        {
            states.Add(_name!);
            if (ancestor) ancestorStates.Add(_name!);
        }
        _left?.CollectObservedInputs(properties, states, ancestorStates, ancestor);
        _right?.CollectObservedInputs(properties, states, ancestorStates,
            ancestor || _kind is Kind.Child or Kind.Descendant or Kind.Template);
    }
    internal bool ObservesStateChange(DrawingStyleStateChange change)
        => HasStateInputs && (_kind == Kind.State && change.Changes(_name!) ||
           (_left?.ObservesStateChange(change) ?? false) || (_right?.ObservesStateChange(change) ?? false));

    // A state selector reads one particular subject, not every observed ancestor.
    // Inspect identities/relationships only; never sample classes, properties,
    // StyleKey or states here, and never retain a result across notifications.
    // The ordinary before/after match remains authoritative for relevant inputs.
    internal bool CanReadStateChange(IStyleable target, IStyleable? scope,
        IStyleable source, DrawingStyleStateChange change)
    {
        switch (_kind)
        {
            case Kind.State:
                return ReferenceEquals(target, source) && change.Changes(_name!);
            case Kind.And:
            case Kind.Or:
                return _left!.CanReadStateChange(target, scope, source, change) ||
                    _right!.CanReadStateChange(target, scope, source, change);
            case Kind.Not:
                return _left!.CanReadStateChange(target, scope, source, change);
            case Kind.Template:
                return _left!.CanReadStateChange(target, scope, source, change) ||
                    _right!.ObservesStateChange(change) && target is IDrawingElement element &&
                    DrawingTree.GetTemplateOwner(element) is { } owner &&
                    _right.CanReadStateChange(owner, scope, source, change);
            case Kind.Child:
                return _left!.CanReadStateChange(target, scope, source, change) ||
                    _right!.ObservesStateChange(change) && !ReferenceEquals(target, scope) &&
                    target.StyleParent is { } parent && !ReferenceEquals(parent, target) &&
                    _right.CanReadStateChange(parent, scope, source, change);
            case Kind.Descendant:
                if (_left!.CanReadStateChange(target, scope, source, change)) return true;
                if (!_right!.ObservesStateChange(change) || ReferenceEquals(target, scope)) return false;
                using (var walk = DrawingStyleAncestryWalk.Borrow())
                    for (var ancestor = target.StyleParent; ancestor is not null && walk.Seen.Add(ancestor);
                         ancestor = ancestor.StyleParent)
                    {
                        if (_right.CanReadStateChange(ancestor, scope, source, change)) return true;
                        if (ReferenceEquals(ancestor, scope)) break;
                    }
                return false;
            default:
                return false;
        }
    }
    public static DrawingStyleSelector ForId(string id) => Named(Kind.Id, id, new(1, 0, 0));
    public static DrawingStyleSelector ForClass(string name) => Named(Kind.Class, name, new(0, 1, 0));
    public static DrawingStyleSelector ForState(string name) => Named(Kind.State, name, new(0, 1, 0));
    /// <summary>Matches an element inside an instantiated control template, but not projected logical content.</summary>
    public static DrawingStyleSelector ForTemplatePart { get; } = new(Kind.TemplatePart, new(0, 1, 0));
    private static DrawingStyleSelector Named(Kind kind, string name, DrawingStyleSpecificity specificity)
    {
        if (string.IsNullOrEmpty(name)) throw new ArgumentException("Selector name is required.", nameof(name));
        return new(kind, specificity, name: name);
    }

    public DrawingStyleSelector And(DrawingStyleSelector other) => Combine(Kind.And, other);
    public DrawingStyleSelector Or(DrawingStyleSelector other)
    {
        if (other is null) throw new ArgumentNullException(nameof(other));
        return new(Kind.Or, Specificity.CompareTo(other.Specificity) >= 0 ? Specificity : other.Specificity,
            left: this, right: other);
    }
    public DrawingStyleSelector ChildOf(DrawingStyleSelector parent) => Combine(Kind.Child, parent);
    public DrawingStyleSelector DescendantOf(DrawingStyleSelector ancestor) => Combine(Kind.Descendant, ancestor);
    /// <summary>Matches only nodes generated by the selected owner's template, never projected content or nested templates.</summary>
    public DrawingStyleSelector TemplateOf(DrawingStyleSelector owner) => Combine(Kind.Template, owner);
    private DrawingStyleSelector Combine(Kind kind, DrawingStyleSelector other)
    {
        if (other is null) throw new ArgumentNullException(nameof(other));
        return new(kind, Specificity + other.Specificity, left: this, right: other);
    }

    public bool Matches(IStyleable target)
        => Matches(target, null);

    // Only eliminate impossible scope identities. Classes, states, StyleKey and ancestry
    // can change after attachment, so their current values must not prune subscriptions.
    internal bool CanMatchScope(IStyleable target, IStyleable? scope) => _kind switch
    {
        Kind.Scope => ReferenceEquals(target, scope),
        Kind.And => _left!.CanMatchScope(target, scope) && _right!.CanMatchScope(target, scope),
        Kind.Or => _left!.CanMatchScope(target, scope) || _right!.CanMatchScope(target, scope),
        Kind.Child or Kind.Descendant => _left!.CanMatchScope(target, scope),
        // Template ownership is assigned to fresh detached nodes before insertion.
        // Retain collection traversal so later owned parts inside borrowed content
        // are discovered, but don't allocate this owner's session on other templates.
        Kind.Template => _left!.CanMatchScope(target, scope) &&
            (!_right!.IsScopeOnly || scope is not null && target is IDrawingElement element &&
                ReferenceEquals(DrawingTree.GetTemplateOwner(element), scope)),
        _ => true
    };

    // Immutable type constraints only. Classes, state, properties, scope and
    // ancestry are always matched live. Negation stays conservative.
    internal bool CanMatchType(Type styleKey) => _kind switch
    {
        Kind.Type => _type!.IsAssignableFrom(styleKey),
        Kind.ExactType => _type == styleKey,
        Kind.And => _left!.CanMatchType(styleKey) && _right!.CanMatchType(styleKey),
        Kind.Or => _left!.CanMatchType(styleKey) || _right!.CanMatchType(styleKey),
        Kind.Child or Kind.Descendant or Kind.Template => _left!.CanMatchType(styleKey),
        _ => true
    };

    // Session admission only. A rejected target keeps its own style-input
    // observer, so changing its terminal class/ID can activate this sheet later.
    // Ancestors, states, properties, negation and positions stay conservative.
    internal bool CanMatchTargetQualifiers(IStyleable target, Type styleKey) => _kind switch
    {
        Kind.Type => _type!.IsAssignableFrom(styleKey),
        Kind.ExactType => _type == styleKey,
        Kind.Class => StyleClass.Matches(target, _name!),
        Kind.Id => string.Equals(target.StyleId, _name, StringComparison.Ordinal),
        Kind.And => _left!.CanMatchTargetQualifiers(target, styleKey) && _right!.CanMatchTargetQualifiers(target, styleKey),
        Kind.Or => _left!.CanMatchTargetQualifiers(target, styleKey) || _right!.CanMatchTargetQualifiers(target, styleKey),
        Kind.Child or Kind.Descendant or Kind.Template => _left!.CanMatchTargetQualifiers(target, styleKey),
        _ => true
    };

    // A conservative source proof, not a selector match. Relational selectors
    // inspect each side independently; local type/class/scope qualifiers can
    // prove that changing this source's states cannot affect that branch.
    internal bool CanObserveStateSource(IStyleable source, Type styleKey, IStyleable? scope)
    {
        if (!HasStateInputs) return false;
        return _kind switch
        {
            Kind.State => true,
            Kind.And when !ObservesStyleAncestors && TemplateDepth == 0 => StateSourceQualifiers(source, styleKey, scope),
            Kind.And or Kind.Or or Kind.Child or Kind.Descendant or Kind.Template =>
                _left!.CanObserveStateSource(source, styleKey, scope) || _right!.CanObserveStateSource(source, styleKey, scope),
            Kind.Not => _left!.CanObserveStateSource(source, styleKey, scope),
            _ => true
        };
    }
    private bool StateSourceQualifiers(IStyleable source, Type styleKey, IStyleable? scope) => _kind switch
    {
        Kind.Scope => ReferenceEquals(source, scope),
        Kind.Type => _type!.IsAssignableFrom(styleKey),
        Kind.ExactType => _type == styleKey,
        Kind.Class => StyleClass.Matches(source, _name!),
        Kind.Id => string.Equals(source.StyleId, _name, StringComparison.Ordinal),
        Kind.And => _left!.StateSourceQualifiers(source, styleKey, scope) && _right!.StateSourceQualifiers(source, styleKey, scope),
        Kind.Or => _left!.StateSourceQualifiers(source, styleKey, scope) || _right!.StateSourceQualifiers(source, styleKey, scope),
        _ => true // Negation, properties and positions remain conservative.
    };

    internal bool Matches(IStyleable target, IStyleable? scope)
        => Matches(target, scope, new MatchContext());

    // A sharing proof, not a cached match. Unknown means the original instance
    // must exist: data/property/state/position and external topology can differ.
    internal bool? PassiveLayoutMatch(IStyleable target, IStyleable? scope)
    {
        switch (_kind)
        {
            case Kind.Any: return true;
            case Kind.Scope: return ReferenceEquals(target, scope);
            case Kind.Type: return _type!.IsAssignableFrom(target.StyleKey);
            case Kind.ExactType: return _type == target.StyleKey;
            case Kind.Id: return string.Equals(target.StyleId, _name, StringComparison.Ordinal);
            case Kind.Class: return StyleClass.Matches(target, _name!);
            case Kind.Not: return _left!.PassiveLayoutMatch(target, scope) is { } match ? !match : null;
            case Kind.And:
            {
                var left = _left!.PassiveLayoutMatch(target, scope);
                var right = _right!.PassiveLayoutMatch(target, scope);
                return left == false || right == false ? false : left == true && right == true ? true : null;
            }
            case Kind.Or:
            {
                var left = _left!.PassiveLayoutMatch(target, scope);
                var right = _right!.PassiveLayoutMatch(target, scope);
                return left is null || right is null ? null : left == true || right == true;
            }
            case Kind.Child: case Kind.Descendant: case Kind.Template:
                return _left!.PassiveLayoutMatch(target, scope) == false ? false : null;
            default: return null;
        }
    }

    internal bool Matches(IStyleable target, IStyleable? scope, MatchContext context)
    {
        if (target is null) throw new ArgumentNullException(nameof(target));
        return MatchesCore(target, scope, context);
    }

    private bool MatchesCore(IStyleable target, IStyleable? scope,
        MatchContext active)
    {
        // Private construction only links existing immutable selectors: the IR is
        // acyclic. Guard ancestry walks, not every scalar/compound selector node.
        switch (_kind)
        {
            case Kind.Any: return true;
            case Kind.Scope: return ReferenceEquals(target, scope);
            case Kind.Type: return _type!.IsAssignableFrom(active.StyleKey(target));
            case Kind.ExactType: return _type == active.StyleKey(target);
            case Kind.Property:
                return target is BindableObject bindable && _property!.IsValidOwner(bindable.GetType()) &&
                    (_value is DrawingStyleQueryComparison comparison ? comparison.Matches(bindable.GetValue(_property)) : Equals(bindable.GetValue(_property), _value));
            case Kind.Id: return string.Equals(target.StyleId, _name, StringComparison.Ordinal);
            case Kind.Class: return StyleClass.Matches(target, _name!);
            case Kind.State: return active.States(target).Contains(_name!);
            case Kind.TemplatePart:
            {
                using var walk = DrawingStyleAncestryWalk.Borrow();
                for (IStyleable? current = target; current is not null && walk.Seen.Add(current);
                     current = current.StyleParent)
                    if (current is IDrawingElement { TemplatedParent: not null }) return true;
                return false;
            }
            case Kind.And: return _left!.MatchesCore(target, scope, active) &&
                _right!.MatchesCore(target, scope, active);
            case Kind.Or: return _left!.MatchesCore(target, scope, active) ||
                _right!.MatchesCore(target, scope, active);
            case Kind.Not: return !_left!.MatchesCore(target, scope, active);
            case Kind.NthChild:
            case Kind.NthLastChild:
                if (target is not IDrawingElement positioned || positioned.LogicalParent is not { } logicalParent)
                    return false;
                if(logicalParent is IDrawingChildIndexProvider provider)
                {
                    var index=provider.GetChildIndex(positioned);if(index<0)return false;
                    var ordinal=index+1;if(_kind==Kind.NthLastChild){if(!provider.TryGetTotalCount(out var count)||index>=count)return false;ordinal=count-index;}
                    var difference=(long)ordinal-_offset;return _step==0?difference==0:difference%_step==0&&difference/_step>=0;
                }
                var siblings = logicalParent.LogicalChildren;
                for (var index = 0; index < siblings.Count; index++)
                {
                    if (!ReferenceEquals(siblings[index], positioned)) continue;
                    var ordinal = _kind == Kind.NthChild ? index + 1 : siblings.Count - index;
                    var difference = (long)ordinal - _offset;
                    return _step == 0 ? difference == 0 : difference % _step == 0 && difference / _step >= 0;
                }
                return false;
            case Kind.Template:
                return _left!.MatchesCore(target, scope, active) &&
                    target is IDrawingElement element && DrawingTree.GetTemplateOwner(element) is { } owner &&
                    _right!.MatchesCore(owner, scope, active);
            case Kind.Child:
                return _left!.MatchesCore(target, scope, active) &&
                    !ReferenceEquals(target, scope) && target.StyleParent is { } parent &&
                    !ReferenceEquals(parent, target) && _right!.MatchesCore(parent, scope, active);
            case Kind.Descendant:
            {
                if (!_left!.MatchesCore(target, scope, active)) return false;
                using var walk = DrawingStyleAncestryWalk.Borrow();
                for (var ancestor = target.StyleParent; ancestor != null && walk.Seen.Add(ancestor); ancestor = ancestor.StyleParent)
                {
                    if (ReferenceEquals(target, scope)) break;
                    if (_right!.MatchesCore(ancestor, scope, active)) return true;
                    if (ReferenceEquals(ancestor, scope)) break;
                }
                return false;
            }
            default: throw new InvalidOperationException("Unknown selector kind.");
        }
    }
}
