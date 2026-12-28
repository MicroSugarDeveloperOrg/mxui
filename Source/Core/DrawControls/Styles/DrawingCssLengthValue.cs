using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Compiled scalar lengths. Percentage layout constraints are deliberately not inferred from previous frames.</summary>
[System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Never)]
public sealed class DrawingCssLengthValue : IBindableValueDeclaration, IBindableValuePropertyMapper, IDrawingCssContextValue, IDrawingCssInputs
{
    public DrawingLength Length { get; }
    IEnumerable<object> IDrawingCssInputs.CssInputs=>Length.Expression?.Inputs??[];
    private readonly bool _defer;
    public DrawingCssLengthValue(DrawingLength length) : this(length, length.IsPercentage && length.Value != 0) { }
    public DrawingCssLengthValue(DrawingLength length, bool defer)
    {
        Length = length; _defer = defer;
    }
    public BindableProperty MapProperty(BindableObject target, BindableProperty requestedProperty)
        => _defer && requestedProperty.PropertyType != typeof(DrawingLength?) && requestedProperty != DrawingElement.FontSizeProperty
            ? DrawingElement.ConstraintProperty(requestedProperty) ?? (Length.Expression is not null?requestedProperty:throw new ArgumentException("Percentages require a supported sizing property.")) : requestedProperty;
    public object Evaluate(BindableObject target, BindableProperty property) => target is DrawingElement element && (property.PropertyType == typeof(double) || property.PropertyType == typeof(DrawingLength?))
        ? new Stream(this, element, property) : throw new ArgumentException("A scalar length needs a drawing double property.");
    public object Resolve(DrawingElement target, BindableProperty property)
    {
        var fontProperty = property == DrawingElement.FontSizeProperty;
        var font = fontProperty ? DrawingFontMetrics.Parent(target)?.FontSize ?? 14 : target.FontSize;
        var basis = fontProperty ? font : target.CssMotionLengthBasis(property);
        if (double.IsInfinity(basis) || double.IsNaN(basis)) basis = 0;
        var length=Length.WithContext(target,fontProperty);
        if(length.IsPercentage&&length.Value!=0&&!fontProperty&&DrawingElement.ConstraintProperty(property) is null&&property.PropertyType!=typeof(DrawingLength?))throw new ArgumentOutOfRangeException(nameof(property));
        var result = length.Resolve(basis, font, DrawingFontMetrics.RootFontSize(target, fontProperty));
        if (double.IsNaN(result) || double.IsInfinity(result)) throw new ArgumentOutOfRangeException(nameof(Length));
        return result;
    }
    private sealed class Stream(DrawingCssLengthValue value, DrawingElement target, BindableProperty property) : IBindableValueSource
    {
        public IDisposable Subscribe(Action<bool, object?> publish)
        {
            var fontProperty = property == DrawingElement.FontSizeProperty;
            void Refresh()
            {
                var font = fontProperty ? DrawingFontMetrics.Parent(target)?.FontSize ?? 14 : target.FontSize;
                if (target.IsDisposed) return;
                var root = DrawingFontMetrics.RootFontSize(target, fontProperty);
                DrawingLength length;try{length=value.Length.WithContext(target,font,root);}catch(ArgumentOutOfRangeException){publish(false,null);return;}
                if (property.PropertyType == typeof(DrawingLength?))
                { publish(true, length); return; }
                double result;try{result=(double)value.Resolve(target,property);}catch(ArgumentOutOfRangeException){publish(false,null);return;}
                var valid = !double.IsNaN(result) && !double.IsInfinity(result) && property.GetEffectiveMetadata(target.GetType()).ValidateValue?.Invoke(target, result) != false;
                publish(valid, valid ? result : null);
            }
            return new DrawingFontMetrics(target, fontProperty, Refresh,value.Length.Expression is not null);
        }
    }
}

/// <summary>Weak ancestor observation: a removed consumer never remains rooted by a live scene.</summary>
internal sealed class DrawingFontMetrics : IDisposable
{
    private readonly DrawingElement _target;
    private readonly bool _fontProperty;
    private readonly Action _refresh;
    private readonly bool _context;
    private readonly List<IDisposable> _subscriptions = new();
    private bool _disposed;
    internal DrawingFontMetrics(DrawingElement target, bool fontProperty, Action refresh,bool context=false)
    {
        _target = target; _fontProperty = fontProperty; _refresh = refresh;_context=context;
        target.AncestryChanged += AncestryChanged;
        try { Rebuild(); } catch { Dispose(); throw; }
    }
    internal static DrawingElement? Parent(DrawingElement target) => (target.LogicalParent ?? target.TemplatedParent ?? target.VisualParent) as DrawingElement;
    private static DrawingElement Root(DrawingElement target)
    {
        // Trees are shallow: walk without allocating, and only guard against an ancestry cycle when the walk runs long.
        var start = target;
        for (var depth = 0; depth < 512; depth++)
        {
            if (Parent(target) is not { } parent) return target;
            target = parent;
        }
        target = start;
        var seen = new HashSet<IDrawingElement>(DrawingElementIdentityComparer.Instance);
        while (seen.Add(target) && Parent(target) is { } next && !seen.Contains(next)) target = next;
        return target;
    }
    internal static double RootFontSize(DrawingElement target, bool fontProperty)
    { var root = Root(target); return fontProperty && ReferenceEquals(root, target) ? 14 : root.FontSize; }
    private void AncestryChanged(object? sender, EventArgs args) => Rebuild();
    private void Rebuild()
    {
        foreach (var subscription in _subscriptions) subscription.Dispose();
        _subscriptions.Clear();
        var owner = _fontProperty ? Parent(_target) : _target;
        var root = Root(_target);
        Observe(owner);
        // The root's font size and viewport are shared by every length below it: observe the root once per root, not once
        // per length (hundreds of consumers on one root made each mount and unmount quadratic).
        var rootFont = !ReferenceEquals(root, owner) && (!_fontProperty || !ReferenceEquals(root, _target));
        if (rootFont || _context) _subscriptions.Add(RootChannel.Join(root, this, rootFont, _context));
        if(_context)
        {
            _target.CssVariablesChanged+=_refresh;_subscriptions.Add(new ContextLease(()=>_target.CssVariablesChanged-=_refresh));
        }
        _refresh();
    }
    private void Observe(DrawingElement? owner)
    {
        if (owner is null) return;
        _subscriptions.Add(new DrawingWeakPropertySubscription<DrawingFontMetrics>(owner, this,
            static (lease, _, args, _) => { if (!lease._disposed && (string.IsNullOrEmpty(args.PropertyName) || args.PropertyName == nameof(DrawingElement.FontSize))) lease._refresh(); }));
    }
    // One root observation fanned out to its lengths. Members are held weakly, so a dropped consumer is not rooted by a live scene.
    private sealed class RootChannel
    {
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<DrawingElement, RootChannel> Channels = new();
        private readonly DrawingElement _root;
        private readonly LinkedList<Member> _members = new();
        private int _pruneAt = 64;
        private RootChannel(DrawingElement root) => _root = root;
        private readonly struct Member(WeakReference<DrawingFontMetrics> metrics, bool font, bool viewport)
        {
            public readonly WeakReference<DrawingFontMetrics> Metrics = metrics;
            public readonly bool Font = font, Viewport = viewport;
        }
        internal static IDisposable Join(DrawingElement root, DrawingFontMetrics metrics, bool font, bool viewport)
        {
            var channel = Channels.GetValue(root, static root => new RootChannel(root));
            if (channel._members.Count == 0) { root.PropertyChanged += channel.PropertyChanged; root.SizeChanged += channel.SizeChanged; }
            else if (channel._members.Count >= channel._pruneAt) { channel.Prune(); channel._pruneAt = Math.Max(64, channel._members.Count * 2); }
            var node = channel._members.AddLast(new Member(new(metrics), font, viewport));
            return new ContextLease(() => channel.Leave(node));
        }
        private void Leave(LinkedListNode<Member> node)
        {
            if (node.List is null) return;
            _members.Remove(node);
            if (_members.Count == 0) Detach();
        }
        private void Detach() { _root.PropertyChanged -= PropertyChanged; _root.SizeChanged -= SizeChanged; }
        private void Prune()
        {
            for (var node = _members.First; node is not null;)
            { var next = node.Next; if (!node.Value.Metrics.TryGetTarget(out _)) _members.Remove(node); node = next; }
        }
        private void PropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs args)
        { if (string.IsNullOrEmpty(args.PropertyName) || args.PropertyName == nameof(DrawingElement.FontSize)) Publish(font: true); }
        private void SizeChanged(object? sender, EventArgs args) => Publish(font: false);
        private void Publish(bool font)
        {
            if (_members.Count == 0) return;
            // A refresh can join or leave members of this channel: publish to a snapshot.
            var snapshot = new Member[_members.Count]; _members.CopyTo(snapshot, 0);
            var dead = false;
            foreach (var member in snapshot)
            {
                if (!(font ? member.Font : member.Viewport)) continue;
                if (!member.Metrics.TryGetTarget(out var metrics)) { dead = true; continue; }
                if (!metrics._disposed) metrics._refresh();
            }
            if (dead) { Prune(); if (_members.Count == 0) Detach(); }
        }
    }
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true; _target.AncestryChanged -= AncestryChanged;
        foreach (var subscription in _subscriptions) subscription.Dispose();
        _subscriptions.Clear();
    }
    private sealed class ContextLease(Action release):IDisposable {private Action? _release=release;public void Dispose(){var action=_release;_release=null;action?.Invoke();}}
}
