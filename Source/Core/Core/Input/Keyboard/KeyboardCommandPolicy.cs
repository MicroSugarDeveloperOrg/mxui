namespace MicroSugar.Mxui.Input;

/// <summary>Keys retained by a text editor even when its native default processing occurs after Core.</summary>
public static class KeyboardCommandPolicy
{
    public static bool IsEditorKey(KeyEventArgs args)
    {
        if (args.Key is Key.None or Key.ImeProcessed || args.IsComposing) return true;
        var primary = (args.Modifiers & (ModifierKeys.Ctrl | ModifierKeys.Cmd)) != 0;
        if (primary && args.Key is Key.A or Key.C or Key.V or Key.X or Key.Z or Key.Y) return true;
        if ((args.Modifiers & ModifierKeys.Ctrl) != 0 && args.Key == Key.Space) return true; // IME toggle
        if (args.Key is Key.Backspace or Key.Delete or Key.Left or Key.Right or Key.Up or Key.Down or
            Key.Home or Key.End or Key.PageUp or Key.PageDown or Key.Insert) return true;
        // Plain/Shift text and AltGr belong to text input, not command declarations.
        return (args.Modifiers & (ModifierKeys.Ctrl | ModifierKeys.Cmd | ModifierKeys.Alt)) == 0 &&
            args.Key is not (>= Key.F1 and <= Key.F24) && args.Key is not (Key.Tab or Key.Apps) ||
            (args.Modifiers & (ModifierKeys.Ctrl | ModifierKeys.Alt)) == (ModifierKeys.Ctrl | ModifierKeys.Alt);
    }
}
