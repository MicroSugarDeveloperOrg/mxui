using System.Collections.ObjectModel;

namespace MicroSugar.Mxui.Input;

/// <summary>Ordered borrowed declarations; collection edits do not destroy commands or bindings.</summary>
public sealed class InputBindingCollection : ObservableCollection<InputBinding>
{
    private InputBinding[]? _snapshot;
    private readonly Func<bool>? _isActive;
    private readonly Func<IEnumerable<InputBinding>>? _defaults;
    public InputBindingCollection() { }
    internal InputBindingCollection(Func<bool> isActive) => _isActive = isActive;
    internal InputBindingCollection(Func<bool> isActive, Func<IEnumerable<InputBinding>> defaults)
    { _isActive = isActive; _defaults = defaults; foreach (var binding in defaults()) { binding.IsDefault = true; Add(binding); } }
    /// <summary>Replaces the list with the owner's default bindings (none for a free-standing collection).</summary>
    public void ResetToDefaults()
    {
        Clear();
        if (_defaults is not null) foreach (var binding in _defaults()) { binding.IsDefault = true; Add(binding); }
    }
    internal bool IsCurrent(InputBinding binding) => (_isActive?.Invoke() ?? true) && Contains(binding);
    // yieldDefaults: asked (lazily, at most once per call) before a default binding runs; true skips default bindings.
    internal bool TryInvoke(KeyEventArgs args, bool allowReserved = false, object? target = null, Func<KeyEventArgs, bool>? yieldDefaults = null)
    {
        if (args.Handled || args.IsComposing || args.IsTextInputReserved && !allowReserved || Count == 0 || _isActive?.Invoke() == false) return false;
        // Rebuild only on collection edits, not every key; executing commands can edit the collection.
        var snapshot = _snapshot ??= this.ToArray();
        foreach (var binding in snapshot)
        {
            if (!IsCurrent(binding)) continue;
            if (binding.IsDefault && yieldDefaults is not null && binding.Matches(args) && yieldDefaults(args)) continue;
            if (binding.TryInvoke(args, this, allowReserved, target)) return true;
        }
        return false;
    }
    internal bool TryInvokePointer(PointerGestureAction action, PointerEventArgs args, object? target)
    {
        if (args.Handled || Count == 0 || _isActive?.Invoke() == false) return false;
        var snapshot = _snapshot ??= this.ToArray();
        foreach (var binding in snapshot)
            if (binding is PointerBinding pointer && IsCurrent(binding) && pointer.TryInvoke(action, args, this, target)) return true;
        return false;
    }
    protected override void OnCollectionChanged(System.Collections.Specialized.NotifyCollectionChangedEventArgs e)
    { _snapshot = null; base.OnCollectionChanged(e); }
    protected override void InsertItem(int index, InputBinding item)
    { if (item is null) throw new ArgumentNullException(nameof(item)); base.InsertItem(index, item); }
    protected override void SetItem(int index, InputBinding item)
    { if (item is null) throw new ArgumentNullException(nameof(item)); base.SetItem(index, item); }
}
