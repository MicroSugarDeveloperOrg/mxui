using System.Collections.ObjectModel;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>
/// Items declared directly on an items control (the XAML content of a ListBox or ItemsControl, as in standard XAML).
/// Mutually exclusive with <c>ItemsSource</c>. Entries are data: strings and other objects, or a declared
/// <see cref="DrawingListBoxItem"/> whose data <c>Content</c> is the item and whose <c>IsEnabled</c> enables it.
/// </summary>
public sealed class DrawingItemCollection : ObservableCollection<object?>
{
    private readonly Func<bool> _hasItemsSource;
    internal DrawingItemCollection(Func<bool> hasItemsSource) => _hasItemsSource = hasItemsSource;

    protected override void InsertItem(int index, object? item)
    { Validate(item); base.InsertItem(index, item); }

    protected override void SetItem(int index, object? item)
    { Validate(item); base.SetItem(index, item); }

    private void Validate(object? item)
    {
        if (_hasItemsSource()) throw new InvalidOperationException("Items cannot be added while ItemsSource is set; use one of them.");
        _ = DataOf(item);
    }

    /// <summary>The data an entry contributes. Visual content stays with ItemTemplate: an item is data, never an
    /// element the control would have to re-parent and own inside recycled containers.</summary>
    internal static object? DataOf(object? entry) => entry switch
    {
        DrawingTabItem tab => tab,
        DrawingStepsItem step => step,
        DrawingBreadcrumbItem crumb => crumb,
        DrawingTimelineItem timeline => timeline,
        DrawingListBoxItem { Content: IDrawingElement } =>
            throw new InvalidOperationException("A declared item must have data Content (text or an object); render visual content with ItemTemplate."),
        DrawingListBoxItem declared => declared.Content,
        IDrawingElement => throw new InvalidOperationException("Items are data: declare a DrawingListBoxItem with data Content, a value, or bind ItemsSource."),
        _ => entry
    };
}
