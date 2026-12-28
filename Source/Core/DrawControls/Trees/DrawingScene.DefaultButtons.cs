using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Buttons with IsDefault/IsCancel (standard XAML semantics): an Enter/Escape that no focused element,
/// input binding, hot key, access key or popup handled raises Click on the first eligible button.</summary>
public sealed partial class DrawingScene
{
    private readonly List<DrawingButton> _defaultCancelButtons = new();
    internal void RegisterDefaultCancelButton(DrawingButton button) { if (!_defaultCancelButtons.Contains(button)) _defaultCancelButtons.Add(button); }
    internal void UnregisterDefaultCancelButton(DrawingButton button) => _defaultCancelButtons.Remove(button);
    private void HandleDefaultCancelButton(KeyEventArgs e)
    {
        if (e.Handled || e.IsRepeat || e.IsComposing) return;
        foreach (var (command, isDefault) in new[] { (DrawingSceneCommands.ActivateDefaultButton, true), (DrawingSceneCommands.ActivateCancelButton, false) })
            if (TrySceneCommand(e, command, () => _defaultCancelButtons.ToArray().Any(button => (isDefault ? button.IsDefault : button.IsCancel) && button.TryActivateDefaultOrCancel())))
            { e.Handled = true; return; }
    }
}
