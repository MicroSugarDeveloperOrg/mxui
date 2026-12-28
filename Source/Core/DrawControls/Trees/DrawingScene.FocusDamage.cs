namespace MicroSugar.Mxui.DrawControls;

public sealed partial class DrawingScene
{
    // Raised after the whole logical focus transfer, never between an editor's
    // LostFocus and the next editor's GotFocus.
    internal event EventHandler? InputFocusChanged;
    private int _focusChangeDepth;
    private Dictionary<IDrawingElement, bool>? _focusWithinBefore;
    private FocusChange BeginFocusChange(IDrawingElement? next)
    {
        var update = IsDisposed ? null : BeginUpdate();
        _focusChangeDepth++;
        var before = _focusWithinBefore ??= new(DrawingElementIdentityComparer.Instance);
        try
        {
            if (!IsDisposed) { Capture(_focused); Capture(next); }
            return new(this, update);
        }
        catch
        {
            if (--_focusChangeDepth == 0) _focusWithinBefore = null;
            update?.Dispose();
            throw;
        }
        void Capture(IDrawingElement? leaf)
        {
            for (var element = leaf; element is not null; element = element.VisualParent)
                if (!before.ContainsKey(element)) before.Add(element, DrawingFocus.IsFocusWithin(element));
        }
    }
    private readonly struct FocusChange(DrawingScene scene, IDisposable? update) : IDisposable
    {
        public void Dispose()
        {
            try
            {
                if (--scene._focusChangeDepth != 0) return;
                var before = scene._focusWithinBefore;
                scene._focusWithinBefore = null; // A callback may start another focus transaction.
                if (before is null || scene.IsDisposed) return;
                foreach (var entry in before)
                {
                    if (entry.Key.IsDisposed) continue;
                    if (entry.Key is DrawingControl focusControl) focusControl.SyncKeyboardFocusWithin();
                    if (entry.Value != DrawingFocus.IsFocusWithin(entry.Key)) entry.Key.InvalidateVisual();
                    // Shared ancestors still refresh custom pseudo-states and selector inputs,
                    // but an unchanged focus-within state does not imply changed pixels.
                    else if (entry.Key is DrawingControl control) control.RefreshFocusStyleStates();
                }
                scene.InputFocusChanged?.Invoke(scene, EventArgs.Empty);
                scene.SyncFocusAdorner();
            }
            finally { update?.Dispose(); }
        }
    }
}
