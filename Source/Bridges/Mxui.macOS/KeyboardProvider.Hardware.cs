namespace MicroSugar.Mxui.macOS;

public sealed partial class KeyboardProvider : IHardwareKeyboardSource, IApplicationInitializationProvider
{
    private readonly Platform.AppleHardwareKeyboardSource _hardwareKeyboard = new("Mxui.macOS.HardwareKeyboard");
    public HardwareKeyboardPresence HardwareKeyboard => _hardwareKeyboard.HardwareKeyboard;
    public event EventHandler? HardwareKeyboardChanged
    { add => _hardwareKeyboard.HardwareKeyboardChanged += value; remove => _hardwareKeyboard.HardwareKeyboardChanged -= value; }
    public IEnumerable<ApplicationInitialization> GetInitializations() => _hardwareKeyboard.GetInitializations();
}
