namespace MicroSugar.Mxui;

/// <summary>Presents message boxes using the current application or a registered replacement.</summary>
public interface IMessageBoxService
{
    /// <summary>Checks support. A default service's first background query schedules a UI probe and returns false.</summary>
    bool IsSupported { get; }

    /// <summary>Shows a message box using the supplied options and owner. Returns null when unavailable.</summary>
    /// <remarks>A known unsupported default service returns null at once on any thread. Otherwise a call from another thread waits until
    /// the configured dispatcher runs it on the UI thread, as with WPF <c>Dispatcher.InvokeAsync</c>. A dispatcher that never runs queued work
    /// keeps the task pending, so headless hosts should not configure one.</remarks>
    Task<MessageBoxResult?> ShowAsync(MessageBoxOptions options, IVirtualView? owner = null);
}

/// <summary>Options for one message box presentation. Null button text uses the normal localized default.</summary>
public sealed record MessageBoxOptions
{
    public string? Title { get; init; }
    public string? Message { get; init; }
    public string? Detail { get; init; }
    public MessageBoxButtons Buttons { get; init; } = MessageBoxButtons.Ok;
    public string? OkText { get; init; }
    public string? CancelText { get; init; }
    public string? YesText { get; init; }
    public string? NoText { get; init; }
    public MessageBoxIcon Icon { get; init; } = MessageBoxIcon.None;
    public MessageBoxResult DefaultResult { get; init; } = MessageBoxResult.None;
}
