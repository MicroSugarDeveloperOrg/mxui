namespace MicroSugar.Mxui.DrawControls;

/// <summary>Contract for the scene root of a drawing tree, owning logical focus and per-pointer capture state.
/// Controls and focus helpers depend on this interface, so alternative scene implementations can be substituted
/// without referencing the DrawControls implementation assembly.</summary>
public interface IDrawingScene : IDrawingRoot
{
    /// <summary>The current logical focus leaf, or null if nothing is focused.</summary>
    IDrawingElement? FocusedElement { get; }

    /// <summary>Whether the current focused leaf should display a keyboard focus indicator.</summary>
    bool FocusVisible { get; }

    /// <summary>Whether this scene is currently showing mnemonic hints.</summary>
    bool ShowAccessKeys { get; }
    /// <summary>Route a key symbol in this focused scene without synthesizing text input.</summary>
    bool ProcessAccessKey(string key);

    /// <summary>The captured target of a pointer, or null if that pointer is not captured.</summary>
    IDrawingElement? GetCapturedElement(int? pointerId);

    /// <summary>
    /// Optional text-clipboard override for self-drawn editors. The application owns the instance;
    /// the scene never creates one itself. When left <c>null</c>, consuming controls fall back to the
    /// application-level clipboard (<c>MxuiApplication.SharedApplication.Clipboard</c>) —
    /// an explicit assignment always wins (unit-test doubles / custom implementations).
    /// </summary>
    ITextClipboard? TextClipboard { get; set; }

    /// <summary>
    /// Optional UI dispatcher for asynchronous clipboard completion. When <c>null</c>, consuming
    /// controls fall back to the initialized application dispatcher
    /// (<c>MxuiApplication.SharedApplication.Dispatcher</c>).
    /// </summary>
    IMxuiDispatcher? TextClipboardDispatcher { get; set; }
}
