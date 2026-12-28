using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.Input;

/// <summary>A shared native/drawing physical-key command binding, independent of any view or handler.</summary>
public sealed class KeyBinding : InputBinding
{
    public static readonly BindableProperty<KeyBinding, KeyGesture?> GestureProperty =
        BindableProperty<KeyBinding, KeyGesture?>.Create(nameof(Gesture), null);
    public KeyGesture? Gesture { get => GetValue(GestureProperty); set => SetValue(GestureProperty, value); }
    public override bool Matches(KeyEventArgs args) => Gesture?.Matches(args) == true;
}
