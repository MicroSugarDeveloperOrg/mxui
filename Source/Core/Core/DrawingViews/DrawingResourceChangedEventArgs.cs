namespace MicroSugar.Mxui.DrawControls;

/// <summary>A resource key changed. A null key means that lookup structure changed and all keys may differ.</summary>
public sealed class DrawingResourceChangedEventArgs : EventArgs
{
    public DrawingResourceChangedEventArgs(object? key, object? theme = null)
        : this(key, theme, true) { }

    internal DrawingResourceChangedEventArgs(object? key, object? theme, bool mayChangeLookup)
    {
        Key = key;
        Theme = theme;
        MayChangeLookup = mayChangeLookup;
    }

    public object? Key { get; }
    public object? Theme { get; }
    // Empty dictionary insertion/removal still publishes the public structural event,
    // but internal resource consumers need not recompute every style in its subtree.
    internal bool MayChangeLookup { get; }
}
