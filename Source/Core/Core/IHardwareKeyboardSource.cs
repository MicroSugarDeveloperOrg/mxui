namespace MicroSugar.Mxui;

public enum HardwareKeyboardPresence { Unknown, Absent, Present }

/// <summary>Optional keyboard-provider facet for an OS-observed hardware text keyboard.
/// Unknown is not absence. Device idiom, pointer capability and received key events
/// do not prove this fact. Unsupported probes and native failures return Unknown.</summary>
public interface IHardwareKeyboardSource
{
    /// <summary>Presence of a keyboard capable of text entry. Navigation-only devices,
    /// game controllers and the system's software keyboard do not establish presence.</summary>
    HardwareKeyboardPresence HardwareKeyboard { get; }
    /// <summary>Raised when an observable native connection changes. Platforms without
    /// reliable connection notifications remain query-only; consumers also query on focus.</summary>
    event EventHandler? HardwareKeyboardChanged;
}
