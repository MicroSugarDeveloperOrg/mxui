using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui;

public partial class Window
{
    public static readonly BindableProperty<Window, WindowClosingBehavior> ClosingBehaviorProperty =
        BindableProperty<Window, WindowClosingBehavior>.Create(nameof(ClosingBehavior), WindowClosingBehavior.OwnerAndChildWindows,
            validateValue: static (_, value) => value is WindowClosingBehavior.OwnerAndChildWindows or WindowClosingBehavior.OwnerWindowOnly);
    /// <inheritdoc cref="WindowClosingBehavior"/>
    public WindowClosingBehavior ClosingBehavior { get => GetValue(ClosingBehaviorProperty); set => SetValue(ClosingBehaviorProperty, value); }

    // Set on owned windows once their owner's close has been decided: closing them with the owner does not ask again.
    private bool _closingDecided;

    private IEnumerable<Window> OwnedWindows()
        => MxuiApplication.SharedApplication?.Windows?.All.OfType<Window>().Where(window => ReferenceEquals(window.Owner, this)).ToArray() ?? Enumerable.Empty<Window>();

    /// <summary>Raises Closing on this window and, for OwnerAndChildWindows, on its owned windows (recursively).</summary>
    private void RaiseClosing(WindowClosingEventArgs e)
    {
        if (_closingDecided) { _closingDecided = false; return; }
        Closing?.Invoke(this, e);
        if (e.IsCancelable && e.Cancel || ClosingBehavior != WindowClosingBehavior.OwnerAndChildWindows) return;
        foreach (var owned in OwnedWindows())
        {
            var asked = new WindowClosingEventArgs(e.IsCancelable);
            owned.RaiseClosing(asked);
            if (e.IsCancelable && asked.Cancel) { e.Cancel = true; return; }
        }
    }

    /// <summary>The owner has closed: its owned windows close without asking again (already asked, or OwnerWindowOnly).</summary>
    private void MarkOwnedClosingDecided()
    {
        // Iterative with a visited set: an owner cycle (a owns b, b owns a) must end, not recurse until the stack overflows.
        var seen = new HashSet<Window> { this }; // windows compare by reference
        var pending = new Stack<Window>(OwnedWindows());
        while (pending.Count > 0)
        {
            var owned = pending.Pop();
            if (!seen.Add(owned)) continue;
            owned._closingDecided = true;
            foreach (var next in owned.OwnedWindows()) pending.Push(next);
        }
    }
}
