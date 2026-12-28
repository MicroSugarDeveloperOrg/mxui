namespace MicroSugar.Mxui;

[Flags]
public enum DrawingUiPreferencePolicy { None = 0, ReducedMotion = 1, TextScale = 2, ContrastStates = 4, All = 7 }
/// <summary>Opt-in drawing consumption. Native typography/safe-area handling remains platform-owned.</summary>
public interface IDrawingUiPreferencePolicyHost
{
    DrawingUiPreferencePolicy DrawingUiPreferencePolicy { get; set; }
    event EventHandler? DrawingUiPreferencePolicyChanged;
}
