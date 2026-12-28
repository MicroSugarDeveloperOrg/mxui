using System.Collections.Specialized;
using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

public abstract partial class DrawingElement
{
    public static readonly BindableProperty<DrawingElement, Transitions?> TransitionsProperty =
        BindableProperty<DrawingElement, Transitions?>.Create(nameof(Transitions), null,
            propertyChanged: static (element, _, _) => element.UpdateTransitions());
    public Transitions? Transitions { get => GetValue(TransitionsProperty); set => SetValue(TransitionsProperty, value); }
    private DrawingTransitionController? _transitions;
    private void UpdateTransitions()
    {
        if (IsDisposed) return;
        _transitions ??= new DrawingTransitionController(this);
        _transitions.Update();
    }
}

internal sealed class DrawingTransitionController : IDisposable
{
    private readonly DrawingElement _target;
    private Transitions? _collection;
    private readonly HashSet<TransitionBase> _declarations = new();
    private readonly List<DrawingPropertyTransitionState> _states = new();
    private readonly HashSet<TransitionBase> _changed = new();
    private bool _updating, _again, _disposed;
    internal DrawingTransitionController(DrawingElement target)
    { _target = target; target.VisualRootChanged += RootChanged; }
    private void RootChanged(object? sender, DrawingRootChangedEventArgs args) => Update();
    private void CollectionChanged(object? sender, NotifyCollectionChangedEventArgs args) => Update();
    private void DeclarationChanged(object? sender, EventArgs args)
    { if (sender is TransitionBase declaration) _changed.Add(declaration); Update(); }
    internal void Update()
    {
        if (_disposed) return;
        if (_updating) { _again = true; return; }
        _updating = true;
        try
        {
            var passes = 0;
            do
            {
                if (++passes > 16) throw new InvalidOperationException("Transitions changes did not settle.");
                _again = false;
                var previous = _states.ToList(); _states.Clear();
                if (_collection is not null) _collection.CollectionChanged -= CollectionChanged;
                foreach (var declaration in _declarations) declaration.Changed -= DeclarationChanged;
                _declarations.Clear(); _collection = null;
                try
                {
                    if (_target.IsDisposed || _target.VisualRoot is not DrawingScene { IsDisposed: false } scene ||
                        _target.Transitions is not { } collection) continue;
                    foreach (var declaration in collection) declaration.Property?.ValidateOwner(_target);
                    _collection = collection; collection.CollectionChanged += CollectionChanged;
                    var properties = new HashSet<BindableProperty>();
                    for (var i = collection.Count - 1; i >= 0; i--)
                    {
                        var declaration = collection[i];
                        if (_declarations.Add(declaration)) declaration.Changed += DeclarationChanged;
                        if (declaration.Property is not { } property || !properties.Add(property)) continue;
                        var retained = previous.FirstOrDefault(state => !state.IsDisposed &&
                            ReferenceEquals(state.Clock, scene.Animations) && ReferenceEquals(state.Declaration, declaration) &&
                            ReferenceEquals(state.Property, property) && !_changed.Contains(declaration));
                        if (retained is not null) { previous.Remove(retained); _states.Add(retained); }
                        else _states.Add(scene.Animations.ObservePropertyTransition(_target, declaration, property));
                    }
                }
                finally
                {
                    _changed.Clear();
                    var cleanup = new DrawingNotificationBatch();
                    foreach (var state in previous) cleanup.Run(state.Dispose);
                    cleanup.ThrowIfAny();
                }
            } while (_again && !_disposed);
        }
        finally { _updating = false; }
    }
    internal void EffectiveChanged(BindableProperty property, object? oldValue)
    { foreach (var state in _states.ToArray()) state.EffectiveChanged(property, oldValue); }
    internal void ContributorsChanged(BindableProperty property)
    {
        var strictPolicy = (ReferenceEquals(property, DrawingComposition.AnimationModeProperty) ||
            ReferenceEquals(property, DrawingComposition.PreferNativeStyleAnimationsProperty)) &&
            DrawingComposition.GetAnimationMode(_target) == DrawingAnimationMode.IndependentRequired;
        foreach (var state in _states.ToArray())
            if (strictPolicy) state.RequireIndependent(); else state.ContributorsChanged(property);
    }
    internal void SetCompleted(BindableProperty property)
    { foreach (var state in _states.ToArray()) if (ReferenceEquals(state.Property, property)) state.StartPending(); }
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true; _target.VisualRootChanged -= RootChanged;
        if (_collection is not null) _collection.CollectionChanged -= CollectionChanged;
        foreach (var declaration in _declarations) declaration.Changed -= DeclarationChanged;
        _declarations.Clear(); _collection = null;
        var states = _states.ToArray(); _states.Clear();
        foreach (var state in states) state.Dispose();
    }
}
