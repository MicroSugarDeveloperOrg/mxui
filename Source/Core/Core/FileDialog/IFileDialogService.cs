namespace MicroSugar.Mxui;

/// <summary>Presents file dialogs using the current application or a registered replacement.</summary>
public interface IFileDialogService
{
    /// <summary>Checks support for the specified mode. A default service's first background query schedules a UI probe and returns false.</summary>
    bool IsSupported(FileDialogMode mode);

    /// <summary>Shows a dialog using the supplied options and owner. A normal cancellation returns an empty result, and an unavailable dialog returns null.</summary>
    /// <remarks>Pass the owning window, for example <c>DrawingScene.Window</c>. A known unsupported default service returns null at once on any thread.
    /// Otherwise a call from another thread waits until the configured dispatcher runs it on the UI thread, as with WPF <c>Dispatcher.InvokeAsync</c>.
    /// A dispatcher that never runs queued work keeps the task pending, so headless hosts should not configure one.</remarks>
    Task<FileDialogResult?> ShowAsync(FileDialogOptions options, IVirtualView? owner = null);
}

/// <summary>Options for one file dialog presentation.</summary>
public sealed record FileDialogOptions
{
    public FileDialogMode Mode { get; init; } = FileDialogMode.Open;
    public string? Title { get; init; }
    public bool AllowMultiple { get; init; }
    public string? InitialDirectory { get; init; }
    public FilePickerLocation SuggestedStartLocation { get; init; } = FilePickerLocation.Unspecified;
    public string? SuggestedFileName { get; init; }
    public FilePickerViewMode ViewMode { get; init; } = FilePickerViewMode.List;
    public string? CommitButtonText { get; init; }

    /// <summary>Filters copied by the default service before presentation or UI dispatch.</summary>
    public IReadOnlyList<FileTypeFilter> Filters { get; init; } = Array.Empty<FileTypeFilter>();
}
