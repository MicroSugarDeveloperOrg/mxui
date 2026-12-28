namespace MicroSugar.Mxui.Input;

/// <summary>
/// Application-wide routed commands shared by native views and drawn elements (WPF <c>ApplicationCommands</c>).
/// Controls bind their default gestures to these through <see cref="InputDefaults"/> and implement them with class
/// bindings; an application can rebind, take over or disable them on any view, element or window.
/// </summary>
public static class ApplicationCommands
{
    private static RoutedCommand Create(string name) => new(name, typeof(ApplicationCommands));
    public static readonly RoutedCommand Copy = Create(nameof(Copy));
    public static readonly RoutedCommand Cut = Create(nameof(Cut));
    public static readonly RoutedCommand Paste = Create(nameof(Paste));
    public static readonly RoutedCommand SelectAll = Create(nameof(SelectAll));
    public static readonly RoutedCommand Undo = Create(nameof(Undo));
    public static readonly RoutedCommand Redo = Create(nameof(Redo));
    public static readonly RoutedCommand Find = Create(nameof(Find));
    public static readonly RoutedCommand FindNext = Create(nameof(FindNext));
    public static readonly RoutedCommand FindPrevious = Create(nameof(FindPrevious));
}
