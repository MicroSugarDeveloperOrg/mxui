using System.Globalization;
using MicroSugar.Mxui.Markup;

namespace MicroSugar.Mxui.Input;

/// <summary>A portable physical-key shortcut. No text injection or reflection. Ctrl and Cmd are distinct unless the
/// gesture declares <see cref="GestureModifiers.Primary"/> (<see cref="IsPrimary"/>), which matches either.</summary>
[XamlValue("key-gesture")]
public readonly record struct KeyGesture
{
    public Key Key { get; }
    /// <summary>Physical modifiers. With <see cref="IsPrimary"/>, Ctrl and Cmd are not listed here.</summary>
    public ModifierKeys Modifiers { get; }
    /// <summary>The platform command modifier: Ctrl or ⌘ (Cmd).</summary>
    public bool IsPrimary { get; }
    public KeyGesture(Key key, ModifierKeys modifiers = ModifierKeys.None)
    {
        if (key == Key.None || key == Key.ImeProcessed) throw new ArgumentOutOfRangeException(nameof(key));
        if ((modifiers & ~(ModifierKeys.Ctrl | ModifierKeys.Cmd | ModifierKeys.Alt | ModifierKeys.Shift)) != 0)
            throw new ArgumentOutOfRangeException(nameof(modifiers));
        Key = key; Modifiers = modifiers;
    }
    public KeyGesture(Key key, GestureModifiers modifiers)
    {
        if (key == Key.None || key == Key.ImeProcessed) throw new ArgumentOutOfRangeException(nameof(key));
        GestureModifierMatching.Validate(modifiers);
        Key = key; IsPrimary = (modifiers & GestureModifiers.Primary) != 0;
        Modifiers = ((modifiers & GestureModifiers.Shift) != 0 ? ModifierKeys.Shift : 0) | ((modifiers & GestureModifiers.Alt) != 0 ? ModifierKeys.Alt : 0)
            | ((modifiers & GestureModifiers.Ctrl) != 0 ? ModifierKeys.Ctrl : 0) | ((modifiers & GestureModifiers.Cmd) != 0 ? ModifierKeys.Cmd : 0);
    }
    public GestureModifiers GestureModifiers => GestureModifierMatching.FromModifierKeys(Modifiers) | (IsPrimary ? GestureModifiers.Primary : 0);
    public bool Matches(KeyEventArgs args) => Key != Key.None && args.Key == Key && (IsPrimary ? GestureModifiers.Matches(args.Modifiers) : args.Modifiers == Modifiers);
    public static KeyGesture Parse(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) throw new FormatException("A key gesture is required.");
        var parts = text.Split('+');
        var modifiers = GestureModifiers.None;
        for (var index = 0; index < parts.Length - 1; index++)
        {
            var modifier = GestureModifierMatching.Parse(parts[index]);
            if ((modifiers & modifier) != 0) throw new FormatException("Duplicate key gesture modifier.");
            modifiers |= modifier;
        }
        try { GestureModifierMatching.Validate(modifiers); }
        catch (ArgumentOutOfRangeException error) { throw new FormatException(error.Message); }
        var name = parts[parts.Length - 1].Trim().ToUpperInvariant();
        Key key;
        if (name.Length == 1 && name[0] >= 'A' && name[0] <= 'Z') key = (Key)name[0];
        else if (name.Length == 1 && name[0] >= '0' && name[0] <= '9') key = (Key)name[0];
        else if (name.Length == 2 && name[0] == 'D' && name[1] >= '0' && name[1] <= '9') key = (Key)name[1];
        else if (name.Length == 7 && name.StartsWith("NUMPAD", StringComparison.Ordinal) && name[6] >= '0' && name[6] <= '9') key = (Key)((int)Key.NumPad0 + name[6] - '0');
        else if (name.Length >= 2 && name[0] == 'F' && int.TryParse(name.Substring(1), NumberStyles.None,
            CultureInfo.InvariantCulture, out var function) && function >= 1 && function <= 24) key = (Key)((int)Key.F1 + function - 1);
        else key = name switch
        {
            "ENTER" or "RETURN" => Key.Return, "SPACE" => Key.Space, "ESC" or "ESCAPE" => Key.Escape,
            "TAB" => Key.Tab, "BACK" or "BACKSPACE" => Key.Backspace, "DELETE" or "DEL" => Key.Delete,
            "INSERT" => Key.Insert, "HOME" => Key.Home, "END" => Key.End, "PAGEUP" => Key.PageUp,
            "PAGEDOWN" => Key.PageDown, "UP" => Key.Up, "DOWN" => Key.Down, "LEFT" => Key.Left,
            "RIGHT" => Key.Right, "APPS" => Key.Apps, "PLUS" or "OEMPLUS" => Key.OemPlus, "MINUS" or "OEMMINUS" => Key.OemMinus,
            _ => throw new FormatException("Unknown key gesture key: " + name)
        };
        return (modifiers & GestureModifiers.Primary) != 0 ? new(key, modifiers) : new KeyGesture(key, ToModifierKeys(modifiers));
    }
    private static ModifierKeys ToModifierKeys(GestureModifiers modifiers)
        => ((modifiers & GestureModifiers.Shift) != 0 ? ModifierKeys.Shift : 0) | ((modifiers & GestureModifiers.Alt) != 0 ? ModifierKeys.Alt : 0)
         | ((modifiers & GestureModifiers.Ctrl) != 0 ? ModifierKeys.Ctrl : 0) | ((modifiers & GestureModifiers.Cmd) != 0 ? ModifierKeys.Cmd : 0);
    public override string ToString() =>
        (IsPrimary ? "Primary+" : "") +
        ((Modifiers & ModifierKeys.Ctrl) != 0 ? "Ctrl+" : "") +
        ((Modifiers & ModifierKeys.Cmd) != 0 ? "Cmd+" : "") +
        ((Modifiers & ModifierKeys.Alt) != 0 ? "Alt+" : "") +
        ((Modifiers & ModifierKeys.Shift) != 0 ? "Shift+" : "") + Key;
}
