namespace MicroSugar.Mxui;

/// <summary>Optional bridge feedback: native owned windows stay above their owner even
/// when that owner is active. Core lifecycle ownership alone does not imply this.</summary>
public interface INativeWindowOwner
{
    bool HasNativeOwner { get; }
}

/// <summary>Shared rule for bridges that map <see cref="IWindow.Owner"/> to a native owner.</summary>
public static class NativeWindowOwnership
{
    /// <summary>
    /// The owner whose native window should own <paramref name="window"/>, or null when it has none or the
    /// owner chain loops back (an invalid cycle stays a Core lifecycle concern and is not given to the platform).
    /// </summary>
    public static IWindow? GetOwner(IWindow window)
    {
        if (window is null) throw new ArgumentNullException(nameof(window));
        var seen = new HashSet<IWindow>();
        for (var current = window.Owner; current is not null; current = current.Owner)
            if (ReferenceEquals(current, window) || !seen.Add(current)) return null;
        return window.Owner;
    }
}
