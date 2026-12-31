using System.Collections.ObjectModel;
using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Style metadata and state notifications, not a style engine. No native mapping.</summary>
[DrawingPseudoClasses("disabled", "error", "focus", "focus-visible", "focus-within", "focused", "forced-colors", "high-contrast", "hover", "pointerover", "reduced-motion", "validation-pending")]
public abstract partial class DrawingControl : DrawingElement, IDrawingControl, IDrawingContextMenuHost
{
    private bool _pointerOverStyle;
    internal bool SetPointerOverStyle(bool value)
    {
        if (_pointerOverStyle == value) return false;
        _pointerOverStyle = value;
        if (!IsDisposed) SetValue(IsPointerOverKey, value);
        return true;
    }
    internal void RefreshPointerStyleStates() => RefreshStyleStates();
    public static readonly BindableProperty<DrawingControl, bool> IsEnabledProperty =
        BindableProperty<DrawingControl, bool>.Create(nameof(IsEnabled), true,
            inherits: true, options: BindablePropertyOptions.AffectsRender);
    public bool IsEnabled { get => GetValue(IsEnabledProperty); set => SetValue(IsEnabledProperty, value); }
    [ThreadStatic] private static InputQueryPath? _inputQueries;
    private sealed class InputQueryPath
    {
        private readonly IDrawingElement?[] _near = new IDrawingElement?[16];
        private HashSet<IDrawingElement>? _deep;
        private int _count;
        internal bool Enter(IDrawingElement element)
        {
            // Ordinary input paths are shallow. Avoid identity hashes/weak-table
            // traffic for each ancestor, retaining a bounded fallback for deep trees.
            for (var index = 0; index < Math.Min(_count, _near.Length); index++)
                if (ReferenceEquals(_near[index], element)) return false;
            if (_count < _near.Length) _near[_count] = element;
            else if (!(_deep ??= new(DrawingElementIdentityComparer.Instance)).Add(element)) return false;
            _count++; return true;
        }
        internal void Exit(IDrawingElement element)
        {
            if (--_count < _near.Length) _near[_count] = null;
            else _deep!.Remove(element);
        }
    }
    public override bool IsInputEnabled
    {
        get
        {
            if (IsDisposed || !IsEnabled) return false;
            // Logical ownership and visual presentation can legally cross. Their combined
            // input-parent path may cycle even though each tree is acyclic. Keep virtual
            // ancestor policy (including CanExecute) without infinite recursion or per-query garbage.
            var queries = _inputQueries ??= new InputQueryPath();
            if (!queries.Enter(this)) return false;
            try
            {
                var parent = VisualParent ?? LogicalParent ?? TemplatedParent;
                return parent is DrawingElement drawing ? drawing.IsInputEnabledForChildren : parent?.IsInputEnabled ?? true;
            }
            finally { queries.Exit(this); }
        }
    }
    public static readonly BindableProperty<DrawingControl, DrawingControlTheme?> ThemeProperty =
        BindableProperty<DrawingControl, DrawingControlTheme?>.Create(nameof(Theme), defaultValue: null,
            validateValue: (control, theme) => theme is null || theme.TargetType.IsAssignableFrom(control.StyleKey));

    public static readonly BindableProperty<DrawingControl, string?> StyleIdProperty =
        BindableProperty<DrawingControl, string?>.Create(nameof(StyleId), defaultValue: null,
            propertyChanged: (control, _, _) => control.NotifyStyleChanged());
    private readonly ObservableCollection<string> _classes = new();
    private readonly DrawingControlThemeSession _themeSession;
    internal HashSet<DrawingResourceDictionary> ThemeResourceScopes { get; } = new();
    private string[] _states = Array.Empty<string>();
    private Action? _refreshStyleStates;
    public string? StyleId { get => GetValue(StyleIdProperty); set => SetValue(StyleIdProperty, value); }
    /// <summary>An explicit theme. A local null suppresses implicit resource lookup.</summary>
    public DrawingControlTheme? Theme { get => GetValue(ThemeProperty); set => SetValue(ThemeProperty, value); }
    public virtual Type StyleKey => GetType();
    public ICollection<string> StyleClasses => _classes;
    public IReadOnlyCollection<string> StyleStates => Array.AsReadOnly(SnapshotStyleStates());
    private bool _stateSamplingSuspended;
    internal readonly bool HasFrameworkStatePolicy;
    internal virtual bool CoalesceStylePresentation => false;
    internal IReadOnlyCollection<string> ReadSelectorStates()
    {
        if (!HasFrameworkStatePolicy)
        {
            // An application control can explicitly reimplement IStyleable.
            // Keep its interface policy rather than bypassing it via our painter.
            var custom = ((IStyleable)this).StyleStates;
            if (_stateSamplingSuspended) { _states = custom.ToArray(); _stateSamplingSuspended = false; }
            return custom;
        }
        var states = SnapshotStyleStates();
        // A new matching rule establishes the current baseline after a period
        // with no state readers. Never substitute its obsolete unobserved history.
        if (_stateSamplingSuspended) { _states = states; _stateSamplingSuspended = false; }
        return Array.AsReadOnly(states);
    }
    public virtual IStyleable? StyleParent
    {
        get
        {
            for (var p = LogicalParent ?? TemplatedParent;
                 p != null;
                 p = p.LogicalParent ?? p.TemplatedParent)
                if (p is IStyleable styleable) return styleable;
            return null;
        }
    }
    private EventHandler? _styleChanged;
    private EventHandler? _styleMetadataObservers;
    private DrawingStyleCascade? _soleStyleCascade;
    private DrawingStyleInputObserver? _styleInputObserver;
    private bool _hasStateObservers;
    private bool _unknownStateObservers;
    public event EventHandler? StyleChanged
    {
        add { _styleChanged += value; RefreshStyleObserverKind(); }
        remove { _styleChanged -= value; RefreshStyleObserverKind(); }
    }
    // Same ordered notification list, but these framework observers explicitly
    // ignore state events and must not cause otherwise unused state sampling.
    internal event EventHandler? StyleMetadataChanged
    {
        add { _styleMetadataObservers += value; _styleChanged += value; RefreshStyleObserverKind(); }
        remove { _styleMetadataObservers -= value; _styleChanged -= value; RefreshStyleObserverKind(); }
    }
    private void RefreshStyleObserverKind()
    {
        var handlers = _styleChanged?.GetInvocationList();
        var metadata = _styleMetadataObservers?.GetInvocationList();
        var consumed = metadata is null ? null : new bool[metadata.Length];
        _soleStyleCascade = null; _styleInputObserver = null;
        _hasStateObservers = _unknownStateObservers = false;
        if (handlers is null) return;
        foreach (var handler in handlers)
        {
            var metadataOnly = false;
            if (metadata is not null)
                for (var index = 0; index < metadata.Length; index++)
                    if (!consumed![index] && Equals(metadata[index], handler))
                    { consumed[index] = true; metadataOnly = true; break; }
            if (metadataOnly) continue;
            _hasStateObservers = true;
            switch (handler.Target)
            {
                case DrawingStyleCascade cascade when _soleStyleCascade is null || ReferenceEquals(_soleStyleCascade, cascade):
                    _soleStyleCascade = cascade; break;
                case DrawingStyleInputObserver input when _styleInputObserver is null || ReferenceEquals(_styleInputObserver, input):
                    _styleInputObserver = input; break;
                default: _unknownStateObservers = true; return;
            }
        }
    }
    private bool NeedsStateSnapshot => _hasStateObservers &&
        (_unknownStateObservers || _soleStyleCascade?.NeedsStateSnapshot == true || _styleInputObserver?.NeedsStateSnapshot == true);
    protected DrawingControl()
    {
        HasFrameworkStatePolicy = GetType().Assembly == typeof(DrawingControl).Assembly;
        _classes.CollectionChanged += (_, _) => NotifyStyleChanged();
        _themeSession = new DrawingControlThemeSession(this);
    }
    internal void RefreshControlTheme(bool resourceAncestryChanged = false) => _themeSession?.Refresh(resourceAncestryChanged);
    internal override bool ShouldInvalidateOnPropertyChanged(BindableProperty property)
        => property != IsPointerOverProperty && property != IsKeyboardFocusWithinProperty;
    protected virtual void OnEffectiveInputStateChanged() => InvalidateVisual();
    protected override void OnBindablePropertyValueChanged(BindableProperty property, object? oldValue, object? newValue)
    {
        base.OnBindablePropertyValueChanged(property, oldValue, newValue);
        if (property == HasValidationErrorsProperty || property == ValidationMessageProperty || property == IsValidationPendingProperty) InvalidateVisual();
        // State-diff publication compares against the last published snapshot, which never saw states that were
        // already true before observation (e.g. :empty). Re-match against live states without invalidating qualifiers.
        if (IsPseudoClassSource(property) && !IsDisposed) _styleChanged?.Invoke(this, StyleStateSourceNotification);
        if (property != IsEnabledProperty) return;
        // A local IsEnabled=true must not hide a disabled ancestor, including in templates.
        NotifyDescendantInputStateChanged();
    }
    /// <summary>Tells descendants (including template parts) that their effective input state changed because this
    /// control's input enablement changed without an IsEnabled change (e.g. a popup that starts or cancels closing).</summary>
    internal void NotifyDescendantInputStateChanged()
    {
        // Snapshot first: style notifications may change the tree.
        var descendants = InputDescendants(this).ToArray();
        var batch = new DrawingNotificationBatch();
        foreach (var descendant in descendants)
            if (descendant is DrawingControl control && !control.IsDisposed)
                batch.Run(control.OnEffectiveInputStateChanged);
        batch.ThrowIfAny();
    }
    private static IEnumerable<IDrawingElement> InputDescendants(IDrawingElement root)
    {
        var seen = new HashSet<IDrawingElement>(DrawingElementIdentityComparer.Instance);
        var pending = new Stack<IDrawingElement>();
        pending.Push(root);
        while (pending.Count != 0)
        {
            var element = pending.Pop();
            if (!seen.Add(element)) continue;
            yield return element;
            foreach (var child in element.LogicalChildren) pending.Push(child);
            if (element is IDrawingContainer container)
                foreach (var child in container.Children) pending.Push(child);
        }
    }
    internal void RefreshThemeVariant()
    {
        _themeSession?.RefreshVariant();
        if (DrawingStyleCascade.TryGet(this, out var cascade)) cascade!.RefreshThemeVariant();
    }
    protected override void OnBindablePropertyContributorsChanged(BindableProperty property)
    {
        base.OnBindablePropertyContributorsChanged(property);
        if (property == ThemeProperty) RefreshControlTheme();
    }
    /// <summary>True when <paramref name="property"/> feeds <see cref="GetStyleStates"/>; its changes ask
    /// style observers to re-match against live states (e.g. Content for :empty).</summary>
    protected virtual bool IsPseudoClassSource(BindableProperty property) => false;
    protected virtual IEnumerable<string> GetStyleStates()
    {
        if (_pointerOverStyle && IsInputEnabled) { yield return "hover"; yield return "pointerover"; }
        if (HasValidationErrors) yield return "error";
        if (IsValidationPending) yield return "validation-pending";
        if (IsHighContrastPreferred) yield return "high-contrast";
        if (IsForcedColorsPreferred) yield return "forced-colors";
        if (!IsMotionEnabled) yield return "reduced-motion";
        if (!IsInputEnabled) yield return "disabled";
        if (IsFocused) { yield return "focused"; yield return "focus"; } // "focus": standard XAML :focus
        if (DrawingFocus.IsFocusWithin(this)) yield return "focus-within";
        if (DrawingFocus.IsFocusVisible(this)) yield return "focus-visible";
    }
    // Public subscribers still receive the ancestry notification. Style sessions
    // already observe AncestryChanged on every target and must not refresh once
    // for each ancestor before their own ancestry walk reaches them.
    internal static readonly EventArgs StyleAncestryNotification = new();
    internal static readonly EventArgs StyleStateSourceNotification = new();
    internal long StyleMetadataVersion { get; private set; }
    protected void NotifyStyleChanged()
    {
        if (IsDisposed) return;
        StyleMetadataVersion++; // Commit before any public callback, including one that throws.
        _styleChanged?.Invoke(this, EventArgs.Empty);
    }
    public override void InvalidateVisual()
    {
        InvalidateStyleStates();
        base.InvalidateVisual();
    }
    internal void InvalidateStyleStates()
    {
        // Matching reads StyleStates directly on attachment. Controls with no state
        // observers need neither state arrays nor ancestor input/focus queries here.
        if (_hasStateObservers && !IsDisposed)
        {
            // A style transaction can set many properties while building/rebinding
            // a template. Sample its final pseudo-state once, not on every paint
            // invalidation (each sample also queries ancestor input/focus policy).
            // Explicit selector matching still reads live states. Damage and
            // public input/tree/binding notifications are not deferred here.
            // Prove state interest at the flush boundary: construction can add
            // many sessions before any state callback runs.
            if (!DrawingStyleUpdateBatch.IsActive ||
                !DrawingStyleUpdateBatch.Defer(this, _refreshStyleStates ??= RefreshStyleStates))
                RefreshStyleStates();
        }
        else if (!IsDisposed) _stateSamplingSuspended = true;
    }
    internal void RefreshFocusStyleStates() => RefreshStyleStates();
    private string[] SnapshotStyleStates()
    {
        var states = GetStyleStates().ToArray();
        if (!_pointerOverStyle) return states;
        // Existing controls may already publish their own hover states. Keep the
        // observable state set unchanged when generic ancestor hover also applies.
        var count = 0;
        foreach (var state in states)
        {
            var duplicate = false;
            for (var i = 0; i < count; i++) if (states[i] == state) { duplicate = true; break; }
            if (!duplicate) states[count++] = state;
        }
        if (count != states.Length) Array.Resize(ref states, count);
        return states;
    }
    private void RefreshStyleStates()
    {
        if (IsDisposed) return;
        if (!NeedsStateSnapshot) { _stateSamplingSuspended = true; return; }
        var states = SnapshotStyleStates();
        _stateSamplingSuspended = false;
        if (!_states.SequenceEqual(states))
        {
            var previous = _states; _states = states;
            _styleChanged?.Invoke(this, new DrawingStyleStateChange(previous, states));
        }
    }
    public override void OnAncestryChanged()
    {
        OnEffectiveInputStateChanged();
        if (!IsDisposed) _styleChanged?.Invoke(this, StyleAncestryNotification);
        base.OnAncestryChanged();
    }

    protected override void OnDispose()
    {
        DrawingStyleUpdateBatch.Forget(this);
        var cleanup = new DrawingNotificationBatch();
        if (_templateMenu is not null) cleanup.Run(ReleaseTemplateMenu);
        if (ContextMenu is { } menu)
        { menu.Disposed -= ContextMenuDisposed; cleanup.Run(() => menu.Close(false)); }
        cleanup.Run(_themeSession.Dispose); cleanup.Run(() => base.OnDispose()); cleanup.ThrowIfAny();
    }
}
