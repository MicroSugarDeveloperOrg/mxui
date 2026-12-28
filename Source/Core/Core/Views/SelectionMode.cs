namespace MicroSugar.Mxui;

/// <summary>Shared selection behavior for native and drawing collection controls.</summary>
[Flags]
[Markup.XamlValue("selection-mode")]
public enum SelectionMode
{
    Single = 0,
    Multiple = 1,
    Toggle = 2,
    AlwaysSelected = 4
}

/// <summary>Borrowed data items added to or removed from the selection, including duplicate occurrences.</summary>
public sealed class SelectionChangedEventArgs : EventArgs
{
    public IReadOnlyList<object?> RemovedItems { get; }
    public IReadOnlyList<object?> AddedItems { get; }
    public SelectionChangedEventArgs(IEnumerable<object?> removedItems, IEnumerable<object?> addedItems)
    {
        RemovedItems = Array.AsReadOnly(removedItems.ToArray());
        AddedItems = Array.AsReadOnly(addedItems.ToArray());
    }
}
