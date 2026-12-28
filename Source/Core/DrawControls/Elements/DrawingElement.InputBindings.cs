using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

public abstract partial class DrawingElement : IInputBindingHost, ICommandTarget, ICommandBindingSource
{
    private InputBindingCollection? _inputBindings;
    private int _inputBindingAttachDepth;
    private List<(InputBinding Target, BindableProperty Property, BindingBase Binding)>? _inputBindingLeases;
    private CommandBindingCollection? _commandBindings;
    /// <summary>Application handlers for routed commands on this element; they run before the control's class bindings.</summary>
    public CommandBindingCollection CommandBindings => _commandBindings ??= new();
    internal CommandBindingCollection? CommandBindingsIfCreated => _commandBindings;
    CommandBindingCollection? ICommandBindingSource.CommandBindingsIfCreated => _commandBindings;
    /// <summary>Commands route on to the visual parent; a scene continues at the native view hosting it.</summary>
    ICommandTarget? ICommandTarget.CommandParent => VisualParent as ICommandTarget ?? HostCommandTarget;
    internal virtual ICommandTarget? HostCommandTarget => null;
    public InputBindingCollection InputBindings
    {
        get
        {
            if (_inputBindings is null)
            {
                // Defaults declared for this control type (InputDefaults) are materialized on first use;
                // InputBindings.ResetToDefaults() restores them after the application edited the list.
                _inputBindings = new(() => !IsDisposed && IsVisible && IsInputEnabled, () => InputDefaults.Create(GetType()));
                _inputBindings.CollectionChanged += (_, _) => ReleaseRemovedInputBindings();
            }
            return _inputBindings;
        }
    }
    public void BindInputBinding(InputBinding binding, BindableProperty property,
        DrawingBindingValueOptions? options, params DrawingBindingPathSegment[] segments)
    {
        if (IsDisposed) throw new ObjectDisposedException(nameof(DrawingElement));
        if (!InputBindings.Contains(binding)) throw new ArgumentException("The declaration must belong to this owner.");
        var expression = new DrawingInputBindingExpression(this, options, segments);
        var lease = (binding, property, (BindingBase)expression);
        var leases = _inputBindingLeases ??= new();
        leases.Add(lease);
        _inputBindingAttachDepth++;
        try
        {
            binding.SetBinding(property, expression);
            foreach (var previous in leases.ToArray())
                if (ReferenceEquals(previous.Target, binding) && ReferenceEquals(previous.Property, property) && !ReferenceEquals(previous.Binding, expression))
                { leases.Remove(previous); previous.Binding.Dispose(); }
            // The initial binding write can remove its declaration or destroy its owner.
            ReleaseRemovedInputBindings();
        }
        catch (Exception error)
        {
            leases.Remove(lease);
            try { expression.Dispose(); } catch (Exception cleanup) { throw new AggregateException(error, cleanup); }
            throw;
        }
        finally
        {
            _inputBindingAttachDepth--;
            ReleaseRemovedInputBindings();
        }
    }
    private void ReleaseRemovedInputBindings()
    {
        // SetBinding must finish its property transition before removing its initial contribution.
        if (_inputBindingAttachDepth != 0 || _inputBindingLeases is null) return;
        var cleanup = new DrawingNotificationBatch();
        foreach (var lease in _inputBindingLeases.ToArray())
            if (IsDisposed || _inputBindings?.Contains(lease.Target) != true)
            { _inputBindingLeases.Remove(lease); cleanup.Run(lease.Binding.Dispose); }
        cleanup.ThrowIfAny();
    }
    public bool TryInvokeInputBinding(KeyEventArgs args) => TryInvokeInputBinding(args, false);
    /// <summary>Offers a click, double click or wheel to this element's <see cref="PointerBinding"/>s before its own handling.</summary>
    internal bool TryInvokePointerBinding(PointerGestureAction action, PointerEventArgs args, IDrawingElement? commandTarget)
    {
        if (IsDisposed || !IsVisible || !IsInputEnabled) return false;
        if (_inputBindings is null && !InputDefaults.HasDefaults(GetType())) return false;
        if (InputBindings.Count == 0) return false;
        return _inputBindings!.TryInvokePointer(action, args, commandTarget ?? this);
    }
    /// <summary>The routed key-down bubble phase calls this on each element before the element's own handling;
    /// <paramref name="ownKey"/> is true on the focused element, whose bindings may take keys reserved for its editing.</summary>
    internal bool TryInvokeInputBinding(KeyEventArgs args, bool ownKey, IDrawingElement? commandTarget = null)
    {
        if (IsDisposed || !IsVisible || !IsInputEnabled) return false;
        if (_inputBindings is null && !InputDefaults.HasDefaults(GetType())) return false;
        if (InputBindings.Count == 0) return false;
        return _inputBindings!.TryInvoke(args, ownKey, commandTarget ?? this, ownKey ? _yieldCheck ??= IsDefaultKeyYielded : null);
    }
    /// <summary>Asked at most once per key, before this element's default bindings run for a key it has the focus for:
    /// true leaves the key to a composite owner (a text editor yielding a key its combo box reserved). The application's
    /// own bindings still run. Default interactions can ask <see cref="IsDefaultKeyYielded"/>.</summary>
    protected virtual bool YieldsDefaultKey(KeyEventArgs e) => false;
    private Func<KeyEventArgs, bool>? _yieldCheck;
    /// <summary>The cached <see cref="YieldsDefaultKey"/> decision for this key and element.</summary>
    public bool IsDefaultKeyYielded(KeyEventArgs e)
    {
        if (e is null) throw new ArgumentNullException(nameof(e));
        if (!ReferenceEquals(e.YieldDecidedBy, this)) { e.YieldDecidedBy = this; e.YieldDecision = !IsDisposed && YieldsDefaultKey(e); }
        return e.YieldDecision;
    }
}
