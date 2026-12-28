using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.DrawControls;

public sealed partial class DrawingScene
{
    public bool ShowAccessKeys => DrawingAccessKeyHandler.GetShowAccessKey(this);
    private void HideAccessKeyHints()
    { if (ShowAccessKeys) DrawingAccessKeyHandler.SetShowAccessKey(this, false); }
    // the access-key modifiers are a scene setting (AccessKeyModifiers, default Alt).
    private bool MnemonicModifiers(ModifierKeys modifiers)
    {
        var required = AccessKeyModifiers;
        if (required == GestureModifiers.None || (modifiers & (ModifierKeys.Ctrl | ModifierKeys.Cmd)) != 0 && (required & (GestureModifiers.Primary | GestureModifiers.Ctrl | GestureModifiers.Cmd)) == 0) return false;
        return ((required & GestureModifiers.Alt) == 0 || (modifiers & ModifierKeys.Alt) != 0)
            && ((required & GestureModifiers.Shift) == 0 || (modifiers & ModifierKeys.Shift) != 0)
            && ((required & GestureModifiers.Primary) == 0 || modifiers.HasPrimary())
            && ((required & GestureModifiers.Ctrl) == 0 || (modifiers & ModifierKeys.Ctrl) != 0)
            && ((required & GestureModifiers.Cmd) == 0 || (modifiers & ModifierKeys.Cmd) != 0);
    }
    private void UpdateAccessKeyHints(KeyEventArgs e)
    {
        if (e.Key == Key.Escape) { HideAccessKeyHints(); return; }
        if ((e.Modifiers & (ModifierKeys.Ctrl | ModifierKeys.Cmd)) != 0) { HideAccessKeyHints(); return; }
        if (e.Key is Key.Menu or Key.LeftAlt or Key.RightAlt || MnemonicModifiers(e.Modifiers))
            if (!ShowAccessKeys) DrawingAccessKeyHandler.SetShowAccessKey(this, true);
    }
    private void TryHandleAccessKey(KeyEventArgs e)
    {
        if (!MnemonicModifiers(e.Modifiers)) return;
        var symbol = e.KeySymbol;
        if (string.IsNullOrEmpty(symbol))
        {
            var code = (int)e.Key;
            if (code >= (int)Key.A && code <= (int)Key.Z || code >= (int)Key.D0 && code <= (int)Key.D9)
                symbol = ((char)code).ToString();
        }
        if (!string.IsNullOrEmpty(symbol)) e.Handled = ProcessAccessKey(symbol!, e.IsRepeat);
    }
    /// <summary>Dispatch a layout-aware mnemonic within this focused scene. Does not inject text input.</summary>
    public bool ProcessAccessKey(string key) => ProcessAccessKey(key, false);
    private bool ProcessAccessKey(string key, bool isRepeat)
    {
        if (string.IsNullOrEmpty(key)) throw new ArgumentException("An access key is required.", nameof(key));
        if (IsDisposed || !IsFocused || !IsInputEnabled || !IsVisible) return false;
        // Scan realized visuals only on a mnemonic press, never on invalidation/render.
        // No registrations retain retired templates, recycled rows, or detached scenes.
        var targets = new List<(IDrawingElement Element, bool FocusOnly)>();
        foreach (var element in Elements(this).ToArray())
        {
            if (element is not IDrawingAccessText text || !string.Equals(text.AccessKey, key, StringComparison.OrdinalIgnoreCase) ||
                !AccessKeyUsable(element)) continue;
            var resolution = new DrawingAccessKeyPressedEventArgs(key);
            DrawingTree.RaiseEvent(element, DrawingAccessKeyHandler.AccessKeyPressedEvent, resolution);
            var target = resolution.Target;
            if (target is null && !resolution.Handled)
                for (var ancestor = element.VisualParent; ancestor is not null && !ReferenceEquals(ancestor, this); ancestor = ancestor.VisualParent)
                    if (ancestor.Focusable) { target = ancestor; break; }
            if (target is not null && AccessKeyUsable(target))
            {
                var index = targets.FindIndex(existing => ReferenceEquals(existing.Element, target));
                if (index < 0) targets.Add((target, resolution.FocusOnly));
                else if (!resolution.FocusOnly) targets[index] = (target, false);
            }
        }
        if (targets.Count == 0) return false;
        if (isRepeat) return true; // Consume repeats without activating/cycling again.
        var selected = 0;
        if (targets.Count > 1)
            for (var index = 0; index < targets.Count; index++)
                if (FocusWithin(targets[index].Element)) { selected = (index + 1) % targets.Count; break; }
        var (next, focusOnly) = targets[selected];
        if (!AccessKeyUsable(next)) return false;
        SetFocusModality(true);
        if (focusOnly)
        { if (!next.Focusable) return false; SetFocus(next); return ReferenceEquals(_focused, next); }
        var args = new DrawingAccessKeyEventArgs(key, targets.Count > 1);
        DrawingTree.RaiseEvent(next, DrawingAccessKeyHandler.AccessKeyEvent, args);
        if (!args.Handled && next.Focusable) { SetFocus(next); args.Handled = ReferenceEquals(_focused, next); }
        return args.Handled;
    }
    private bool FocusWithin(IDrawingElement target)
    {
        for (var current = _focused; current is not null; current = current.VisualParent)
            if (ReferenceEquals(current, target)) return true;
        return false;
    }
    private bool AccessKeyUsable(IDrawingElement element)
    {
        for (IDrawingElement? current = element; current is not null; current = current.VisualParent)
        {
            // Passive template visuals may be IsHitTestVisible=false without disabling keyboard access.
            if (current.IsDisposed || !current.IsVisible || !current.IsInputEnabled) return false;
            if (ReferenceEquals(current, this)) return true;
        }
        return false;
    }
}
