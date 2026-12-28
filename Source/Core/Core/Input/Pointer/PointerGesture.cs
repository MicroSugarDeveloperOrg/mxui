using MicroSugar.Mxui.Markup;

namespace MicroSugar.Mxui.Input;

/// <summary>What a pointer gesture does with its button.</summary>
public enum PointerGestureAction { Drag, Click, DoubleClick, Wheel }

[Flags]
public enum PointerGestureDevices { Mouse = 1, Pen = 2, Touch = 4, All = Mouse | Pen | Touch }

/// <summary>
/// A pointer gesture declaration. <see cref="Modifiers"/> null matches any modifier keys; otherwise they must match
/// exactly (<see cref="GestureModifiers.Primary"/> standing for Ctrl or ⌘). Touch carries no modifier keys, and touch and
/// pen contacts report no button or the primary one, which a <see cref="MouseButton.Left"/> gesture accepts.
/// </summary>
[XamlValue("pointer-gesture")]
public readonly record struct PointerGesture
{
    public PointerGestureAction Action { get; }
    public MouseButton Button { get; }
    public GestureModifiers? Modifiers { get; }
    public PointerGestureDevices Devices { get; }
    public PointerGesture(PointerGestureAction action, MouseButton button = MouseButton.Left, GestureModifiers? modifiers = GestureModifiers.None,
        PointerGestureDevices devices = PointerGestureDevices.Mouse | PointerGestureDevices.Pen)
    {
        if (action is < PointerGestureAction.Drag or > PointerGestureAction.Wheel) throw new ArgumentOutOfRangeException(nameof(action));
        if (devices == 0 || (devices & ~PointerGestureDevices.All) != 0) throw new ArgumentOutOfRangeException(nameof(devices));
        if (modifiers is { } keys) GestureModifierMatching.Validate(keys);
        Action = action; Button = action == PointerGestureAction.Wheel ? MouseButton.None : button; Modifiers = modifiers; Devices = devices;
    }

    public bool Matches(MouseButton button, ModifierKeys modifiers, PointerDeviceType device)
    {
        if ((Devices & DeviceOf(device)) == 0) return false;
        if (Action != PointerGestureAction.Wheel && button != Button && !(Button == MouseButton.Left && button == MouseButton.None)) return false;
        return Modifiers is not { } keys || keys.Matches(modifiers);
    }
    public bool Matches(InteractionPointerInput input) => Matches(input.Button, input.Modifiers, input.Device);

    internal static PointerGestureDevices DeviceOf(PointerDeviceType device)
        => device switch { PointerDeviceType.Touch => PointerGestureDevices.Touch, PointerDeviceType.Pen => PointerGestureDevices.Pen, _ => PointerGestureDevices.Mouse };

    /// <summary>Parses "LeftDrag", "Shift+LeftDrag", "Primary+LeftClick", "RightDrag", "LeftDoubleClick", "MiddleClick",
    /// "Wheel", "Shift+Wheel", or "Any+RightDrag" (any modifiers). Devices default to mouse and pen.</summary>
    public static PointerGesture Parse(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) throw new FormatException("A pointer gesture is required.");
        var parts = text.Split('+'); GestureModifiers? modifiers = GestureModifiers.None;
        for (var index = 0; index < parts.Length - 1; index++)
        {
            var name = parts[index].Trim();
            if (name.Equals("Any", StringComparison.OrdinalIgnoreCase)) { if (modifiers != GestureModifiers.None) throw new FormatException("Any excludes other modifiers."); modifiers = null; continue; }
            var modifier = GestureModifierMatching.Parse(name);
            if (modifiers is not { } keys || (keys & modifier) != 0) throw new FormatException("Duplicate or conflicting gesture modifier.");
            modifiers = keys | modifier;
        }
        if (modifiers is { } declared)
            try { GestureModifierMatching.Validate(declared); } catch (ArgumentOutOfRangeException error) { throw new FormatException(error.Message); }
        var last = parts[parts.Length - 1].Trim();
        if (last.Equals("Wheel", StringComparison.OrdinalIgnoreCase)) return new(PointerGestureAction.Wheel, MouseButton.None, modifiers);
        foreach (var button in new[] { MouseButton.Left, MouseButton.Right, MouseButton.Middle })
        {
            var prefix = button.ToString();
            if (!last.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;
            PointerGestureAction? action = last.Substring(prefix.Length).ToUpperInvariant() switch
            { "DRAG" => PointerGestureAction.Drag, "CLICK" => PointerGestureAction.Click, "DOUBLECLICK" => PointerGestureAction.DoubleClick, _ => null };
            if (action is { } value) return new(value, button, modifiers);
        }
        throw new FormatException("Unknown pointer gesture: " + text);
    }
    public override string ToString()
        => (Modifiers is { } keys ? GestureModifierMatching.Format(keys) : "Any+") + (Action == PointerGestureAction.Wheel ? "Wheel" : Button + Action.ToString());
}
