namespace MicroSugar.Mxui.Input;

/// <summary>
/// Modifier keys of a gesture declaration (key or pointer). <see cref="Primary"/> is the platform's command modifier and
/// matches Ctrl or ⌘ (Cmd): Windows and Linux press Ctrl, macOS and iPadOS press ⌘ (on macOS Control with the left
/// button is the secondary click). Default bindings use <see cref="Primary"/>; use <see cref="Ctrl"/> or <see cref="Cmd"/>
/// to require one physical key. Reported input state stays <see cref="ModifierKeys"/>, which never contains Primary.
/// </summary>
[Flags]
public enum GestureModifiers { None = 0, Shift = 1, Alt = 2, Primary = 4, Ctrl = 8, Cmd = 16 }

/// <summary>Matching and text form of <see cref="GestureModifiers"/>.</summary>
public static class GestureModifierMatching
{
    private const GestureModifiers All = GestureModifiers.Shift | GestureModifiers.Alt | GestureModifiers.Primary | GestureModifiers.Ctrl | GestureModifiers.Cmd;

    /// <summary>Throws for unknown flags and for Primary combined with Ctrl or Cmd (Primary already stands for them).</summary>
    public static GestureModifiers Validate(GestureModifiers modifiers)
    {
        if ((modifiers & ~All) != 0 || (modifiers & GestureModifiers.Primary) != 0 && (modifiers & (GestureModifiers.Ctrl | GestureModifiers.Cmd)) != 0)
            throw new ArgumentOutOfRangeException(nameof(modifiers), "Primary already stands for Ctrl or Cmd.");
        return modifiers;
    }

    /// <summary>Exact match: Shift and Alt must agree; Primary requires Ctrl or Cmd; explicit Ctrl and Cmd must agree.</summary>
    public static bool Matches(this GestureModifiers gesture, ModifierKeys input)
    {
        var shift = (input & ModifierKeys.Shift) != 0; var alt = (input & ModifierKeys.Alt) != 0;
        var ctrl = (input & ModifierKeys.Ctrl) != 0; var cmd = (input & ModifierKeys.Cmd) != 0;
        if (shift != ((gesture & GestureModifiers.Shift) != 0) || alt != ((gesture & GestureModifiers.Alt) != 0)) return false;
        if ((gesture & GestureModifiers.Primary) != 0) return ctrl || cmd;
        return ctrl == ((gesture & GestureModifiers.Ctrl) != 0) && cmd == ((gesture & GestureModifiers.Cmd) != 0);
    }

    /// <summary>True when Ctrl or ⌘ is held.</summary>
    public static bool HasPrimary(this ModifierKeys input) => (input & (ModifierKeys.Ctrl | ModifierKeys.Cmd)) != 0;

    public static GestureModifiers FromModifierKeys(ModifierKeys keys)
        => ((keys & ModifierKeys.Shift) != 0 ? GestureModifiers.Shift : 0) | ((keys & ModifierKeys.Alt) != 0 ? GestureModifiers.Alt : 0)
         | ((keys & ModifierKeys.Ctrl) != 0 ? GestureModifiers.Ctrl : 0) | ((keys & ModifierKeys.Cmd) != 0 ? GestureModifiers.Cmd : 0);

    internal static GestureModifiers Parse(string name) => name.Trim().ToUpperInvariant() switch
    {
        "SHIFT" => GestureModifiers.Shift, "ALT" or "OPTION" => GestureModifiers.Alt, "PRIMARY" or "MOD" => GestureModifiers.Primary,
        "CTRL" or "CONTROL" => GestureModifiers.Ctrl, "CMD" or "COMMAND" or "META" => GestureModifiers.Cmd,
        _ => throw new FormatException("Unknown gesture modifier: " + name)
    };

    internal static string Format(GestureModifiers modifiers)
    {
        var text = "";
        foreach (var value in new[] { GestureModifiers.Primary, GestureModifiers.Ctrl, GestureModifiers.Cmd, GestureModifiers.Alt, GestureModifiers.Shift })
            if ((modifiers & value) != 0) text += value + "+";
        return text;
    }
}
