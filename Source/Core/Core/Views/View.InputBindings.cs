using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui;

public abstract partial class View : ICommandTarget, ICommandBindingSource
{
    private CommandBindingCollection? _commandBindings;
    /// <summary>Application handlers for routed commands on this view; they run before the class bindings of its type.</summary>
    public CommandBindingCollection CommandBindings => _commandBindings ??= new();
    CommandBindingCollection? ICommandBindingSource.CommandBindingsIfCreated => _commandBindings;
    /// <summary>Commands route on to the parent view, up to the window.</summary>
    ICommandTarget? ICommandTarget.CommandParent => Parent as ICommandTarget;
    private InputBindingCollection? _inputBindings;
    private List<(InputBinding Target, BindableProperty Property, BindingBase Binding)>? _inputBindingLeases;
    private int _inputBindingAttachDepth;
    public InputBindingCollection InputBindings
    {
        get
        {
            if (_inputBindings is null)
            {
                // Defaults declared for this view type (InputDefaults) are materialized on first use; ResetToDefaults restores them.
                _inputBindings = new(() => !IsDisposed, () => InputDefaults.Create(GetType()));
                _inputBindings.CollectionChanged += (_, _) => ReleaseInputBindings();
            }
            return _inputBindings;
        }
    }
    /// <summary>Attach an AOT-safe explicit-source binding whose subscription belongs to this scope.
    /// Declarations/commands remain borrowed; removal or disposal releases only attached bindings.</summary>
    public void BindInputBinding(InputBinding declaration, BindableProperty property, BindingBase binding)
    {
        if (IsDisposed) throw new ObjectDisposedException(nameof(View));
        if (!InputBindings.Contains(declaration)) throw new ArgumentException("The declaration must belong to this owner.");
        var leases = _inputBindingLeases ??= new();
        var lease = (declaration, property, binding);
        leases.Add(lease);
        _inputBindingAttachDepth++;
        try
        {
            declaration.SetBinding(property, binding);
            foreach (var previous in leases.ToArray())
                if (ReferenceEquals(previous.Target, declaration) && ReferenceEquals(previous.Property, property) &&
                    !ReferenceEquals(previous.Binding, binding))
                { leases.Remove(previous); previous.Binding.Dispose(); }
        }
        catch (Exception error)
        {
            leases.Remove(lease);
            try { binding.Dispose(); } catch (Exception cleanup) { throw new AggregateException(error, cleanup); }
            throw;
        }
        finally { _inputBindingAttachDepth--; ReleaseInputBindings(); }
    }
    public bool TryInvokeInputBinding(KeyEventArgs args) => !IsDisposed && _inputBindings?.TryInvoke(args) == true;
    // own: the focused view's bindings may take keys reserved for its editing; ancestors' may not.
    /// <summary>Offers a key to this view's bindings once (the window's bubble or a direct OnKeyDown); true when one took it.</summary>
    internal bool PreprocessKey(KeyEventArgs args, bool own)
    {
        if (ReferenceEquals(args.InputPreprocessedBy, this) || IsDisposed) return false;
        args.InputPreprocessedBy = this;
        return TryInvokeInputBinding(args, own);
    }
    internal bool TryInvokeInputBinding(KeyEventArgs args, bool own)
    {
        if (IsDisposed || _inputBindings is null && !InputDefaults.HasDefaults(GetType())) return false;
        return InputBindings.TryInvoke(args, own, this, own ? _yieldCheck ??= IsDefaultKeyYielded : null);
    }
    private Func<KeyEventArgs, bool>? _yieldCheck;
    /// <summary>Asked once per key before this view's default bindings run on a key it received itself: true lets the key
    /// pass the defaults (a text box in the middle of a composition); the application's own bindings still run.</summary>
    protected virtual bool YieldsDefaultKey(KeyEventArgs e) => false;
    /// <summary>The cached <see cref="YieldsDefaultKey"/> decision for this key and view.</summary>
    public bool IsDefaultKeyYielded(KeyEventArgs e)
    {
        if (e is null) throw new ArgumentNullException(nameof(e));
        if (!ReferenceEquals(e.YieldDecidedBy, this)) { e.YieldDecidedBy = this; e.YieldDecision = !IsDisposed && YieldsDefaultKey(e); }
        return e.YieldDecision;
    }
    /// <summary>Evaluate a build-generated markup factory and retain any resulting subscription in this scope.</summary>
    public void BindInputBindingValue(InputBinding declaration, BindableProperty property, IBindableValueFactory factory)
    {
        if (IsDisposed) throw new ObjectDisposedException(nameof(View));
        if (!InputBindings.Contains(declaration)) throw new ArgumentException("The declaration must belong to this owner.");
        property.ValidateOwner(declaration);
        if (property.IsReadOnly) throw new ArgumentException("Input bindings cannot write a read-only property.");
        var value = factory.Evaluate(declaration, property);
        if (value is BindingBase binding) BindInputBinding(declaration, property, binding);
        else if (value is IBindableValueSource source) BindInputBinding(declaration, property, BindableValueSubscription.FromSource(source));
        else declaration.SetValue(property, value);
    }
    private void ReleaseInputBindings()
    {
        if (_inputBindingAttachDepth != 0 || _inputBindingLeases is null) return;
        List<Exception>? errors = null;
        foreach (var lease in _inputBindingLeases.ToArray())
            if (IsDisposed || _inputBindings?.Contains(lease.Target) != true)
            {
                _inputBindingLeases.Remove(lease);
                try { lease.Binding.Dispose(); } catch (Exception error) { (errors ??= new()).Add(error); }
            }
        if (errors is not null) throw new AggregateException(errors);
    }
}
