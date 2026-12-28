using System.Collections;

namespace MicroSugar.Mxui.Input;

/// <summary>One pointer input in the host's coordinates (for a chart, its plot presenter).</summary>
public sealed class InteractionPointerInput
{
    public InteractionPointerInput(PointerEventArgs args, Point position)
    {
        if (args is null) throw new ArgumentNullException(nameof(args));
        Position = position; Button = args.Button; Modifiers = args.Modifiers; Device = args.Device; PointerId = args.PointerId ?? 0; DeltaX = args.DeltaX; DeltaY = args.DeltaY;
    }
    public InteractionPointerInput(Point position, MouseButton button, ModifierKeys modifiers, PointerDeviceType device, int pointerId = 0, double? deltaX = null, double? deltaY = null)
    { Position = position; Button = button; Modifiers = modifiers; Device = device; PointerId = pointerId; DeltaX = deltaX; DeltaY = deltaY; }
    public Point Position { get; }
    public MouseButton Button { get; }
    public ModifierKeys Modifiers { get; }
    public PointerDeviceType Device { get; }
    public int PointerId { get; }
    public double? DeltaX { get; }
    public double? DeltaY { get; }
}

/// <summary>
/// A user-behavior response of a control (ScottPlot-style). A host keeps an ordered <see cref="InteractionCollection{TContext}"/>
/// and an <see cref="InteractionDispatcher{TContext}"/>: the first interaction that handles a press owns that pointer
/// (moves, release of the same button, cancellation) until it ends; click, double click, wheel and keys go to the first
/// interaction that handles them. <typeparamref name="TContext"/> is what the host lets interactions use.
/// </summary>
public abstract class Interaction<TContext> where TContext : class
{
    public bool IsEnabled { get; set; } = true;
    /// <summary>False for interactions whose drag state the host keeps itself (its built-in ones); the dispatcher then
    /// does not route moves and releases to them.</summary>
    protected internal virtual bool OwnsPointerAfterPress => true;
    protected internal virtual bool OnPressed(TContext context, InteractionPointerInput input) => false;
    /// <summary>A move of the owned pointer. Return false to let the host's routed move continue to the element's own
    /// handlers and subscribers as well (the drag goes on either way); true (the default) consumes it.</summary>
    protected internal virtual bool OnMoved(TContext context, InteractionPointerInput input) => true;
    /// <summary>The owned button's release; the drag has ended. Return false to let the host's routed release continue to
    /// the element's own handlers and subscribers; true (the default) consumes it.</summary>
    protected internal virtual bool OnReleased(TContext context, InteractionPointerInput input) => true;
    protected internal virtual bool OnClick(TContext context, InteractionPointerInput input) => false;
    protected internal virtual bool OnDoubleClick(TContext context, InteractionPointerInput input) => false;
    protected internal virtual bool OnWheel(TContext context, InteractionPointerInput input) => false;
    /// <summary>Pointer movement without an owned drag (hover).</summary>
    protected internal virtual bool OnHover(TContext context, InteractionPointerInput input) => false;
    protected internal virtual bool OnKey(TContext context, KeyEventArgs input) => false;
    protected internal virtual bool OnKeyUp(TContext context, KeyEventArgs input) => false;
    /// <summary>The host ended an owned drag (Escape, pointer cancel, focus loss, unload, data or layout change).</summary>
    protected internal virtual void OnCanceled(TContext context) { }
}

/// <summary>An interaction with a configurable pointer gesture.</summary>
public abstract class GestureInteraction<TContext> : Interaction<TContext> where TContext : class
{
    protected GestureInteraction(PointerGesture gesture) => Gesture = gesture;
    public PointerGesture Gesture { get; set; }
}

/// <summary>An interaction with a configurable key gesture.</summary>
public abstract class KeyGestureInteraction<TContext> : Interaction<TContext> where TContext : class
{
    protected KeyGestureInteraction(KeyGesture gesture) => Gesture = gesture;
    public KeyGesture Gesture { get; set; }
}

/// <summary>Ordered interactions of one host. <see cref="Reset"/> restores the host's defaults.</summary>
public sealed class InteractionCollection<TContext> : IList<Interaction<TContext>> where TContext : class
{
    private readonly List<Interaction<TContext>> _items = new();
    private readonly Func<IEnumerable<Interaction<TContext>>> _defaults;
    private Interaction<TContext>[]? _snapshot;
    public InteractionCollection(Func<IEnumerable<Interaction<TContext>>> defaults)
    { _defaults = defaults ?? throw new ArgumentNullException(nameof(defaults)); _items.AddRange(_defaults()); }
    /// <summary>Raised after any edit, so the host can end a drag owned by a removed interaction.</summary>
    public event EventHandler? Changed;
    public void Reset() { _items.Clear(); _items.AddRange(_defaults()); OnChanged(); }
    public int RemoveAll<T>() where T : Interaction<TContext> { var count = _items.RemoveAll(item => item is T); if (count > 0) OnChanged(); return count; }
    public T? Find<T>() where T : Interaction<TContext> => _items.OfType<T>().FirstOrDefault();
    internal Interaction<TContext>[] Snapshot() => _snapshot ??= _items.ToArray();
    private void OnChanged() { _snapshot = null; Changed?.Invoke(this, EventArgs.Empty); }
    public Interaction<TContext> this[int index] { get => _items[index]; set { _items[index] = value ?? throw new ArgumentNullException(nameof(value)); OnChanged(); } }
    public int Count => _items.Count;
    public bool IsReadOnly => false;
    public void Add(Interaction<TContext> item) { _items.Add(item ?? throw new ArgumentNullException(nameof(item))); OnChanged(); }
    public void Clear() { _items.Clear(); OnChanged(); }
    public bool Contains(Interaction<TContext> item) => _items.Contains(item);
    public void CopyTo(Interaction<TContext>[] array, int arrayIndex) => _items.CopyTo(array, arrayIndex);
    public IEnumerator<Interaction<TContext>> GetEnumerator() => _items.GetEnumerator();
    public int IndexOf(Interaction<TContext> item) => _items.IndexOf(item);
    public void Insert(int index, Interaction<TContext> item) { _items.Insert(index, item ?? throw new ArgumentNullException(nameof(item))); OnChanged(); }
    public bool Remove(Interaction<TContext> item) { var removed = _items.Remove(item); if (removed) OnChanged(); return removed; }
    public void RemoveAt(int index) { _items.RemoveAt(index); OnChanged(); }
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}

/// <summary>
/// Routes a host's input through its <see cref="InteractionCollection{TContext}"/> and tracks the pointer an interaction
/// owns. A mouse reuses one pointer id for all buttons, so only the button that started an owned drag ends it.
/// </summary>
public sealed class InteractionDispatcher<TContext> where TContext : class
{
    private readonly InteractionCollection<TContext> _items;
    private readonly TContext _context;
    private (Interaction<TContext> Interaction, int Pointer, MouseButton Button)? _owner;
    public InteractionDispatcher(InteractionCollection<TContext> items, TContext context)
    { _items = items ?? throw new ArgumentNullException(nameof(items)); _context = context ?? throw new ArgumentNullException(nameof(context)); }
    /// <summary>An interaction owns a pointer (a drag is in progress).</summary>
    public bool IsOwned => _owner is not null;
    public bool Owns(int pointerId) => _owner is { } owner && owner.Pointer == pointerId;

    /// <summary>Offers a press; returns the interaction that handled it, or null.</summary>
    public Interaction<TContext>? Press(InteractionPointerInput input)
    {
        if (_owner is not null) return null;
        foreach (var interaction in _items.Snapshot())
        {
            if (!interaction.IsEnabled || !interaction.OnPressed(_context, input)) continue;
            if (interaction.OwnsPointerAfterPress) _owner = (interaction, input.PointerId, input.Button);
            return interaction;
        }
        return null;
    }
    /// <summary>Routes a move to the owner; true when the owner consumed it, false when it let the move continue or no
    /// interaction owns this pointer.</summary>
    public bool Move(InteractionPointerInput input)
    {
        if (_owner is not { } owner || owner.Pointer != input.PointerId) return false;
        return owner.Interaction.OnMoved(_context, input);
    }
    /// <summary>Routes a release to the owner; true when consumed. The owned button's release ends the drag and the owner
    /// decides whether to consume it; another button's release on the same mouse is consumed and does not end the drag.</summary>
    public bool Release(InteractionPointerInput input)
    {
        if (_owner is not { } owner || owner.Pointer != input.PointerId) return false;
        if (input.Button != owner.Button && input.Button != MouseButton.None) return true;
        _owner = null;
        return owner.Interaction.OnReleased(_context, input);
    }
    public bool Click(InteractionPointerInput input) => First(interaction => interaction.OnClick(_context, input));
    public bool DoubleClick(InteractionPointerInput input) => First(interaction => interaction.OnDoubleClick(_context, input));
    public bool Wheel(InteractionPointerInput input) => First(interaction => interaction.OnWheel(_context, input));
    public bool Hover(InteractionPointerInput input) => First(interaction => interaction.OnHover(_context, input));
    public bool Key(KeyEventArgs input) => First(interaction => interaction.OnKey(_context, input));
    /// <summary>Key release goes to every enabled interaction until one handles it (a key pressed in one interaction is released there).</summary>
    public bool KeyUp(KeyEventArgs input) => First(interaction => interaction.OnKeyUp(_context, input));
    /// <summary>Ends an owned drag and notifies its interaction.</summary>
    public void Cancel()
    {
        if (_owner is not { } owner) return;
        _owner = null; owner.Interaction.OnCanceled(_context);
    }
    private bool First(Func<Interaction<TContext>, bool> handle)
    {
        foreach (var interaction in _items.Snapshot())
            if (interaction.IsEnabled && handle(interaction)) return true;
        return false;
    }
}

/// <summary>Base of policy requests raised before a control applies a default user behavior (marking, selection,
/// legend toggling...). Handlers may change the request's action, set <see cref="Cancel"/> to drop it, or set
/// <see cref="Handled"/> after applying their own behavior.</summary>
public abstract class InteractionRequestEventArgs : EventArgs
{
    protected InteractionRequestEventArgs(ModifierKeys modifiers) => Modifiers = modifiers;
    public ModifierKeys Modifiers { get; }
    public bool Cancel { get; set; }
    public bool Handled { get; set; }
}
