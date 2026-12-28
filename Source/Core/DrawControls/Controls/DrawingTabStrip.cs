using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>
/// Standard XAML TabStrip: a selector of tab headers without page content. It is a <see cref="DrawingListBox"/>
/// (selection, keyboard, items and templates are the list box's) laid out horizontally, always keeping a selection,
/// with <see cref="DrawingTabStripItem"/> containers so themes can style the items as tabs.
/// </summary>
public class DrawingTabStrip : DrawingListBox
{
    /// <summary>The default horizontal items panel.</summary>
    public static IDrawingItemsPanelTemplate HorizontalPanel { get; } =
        new DrawingItemsPanelTemplate(static () => new DrawingStack { Orientation = Orientation.Horizontal });

    static DrawingTabStrip()
    {
        ItemsPanelProperty.OverrideMetadata<DrawingTabStrip, IDrawingItemsPanelTemplate?>(HorizontalPanel);
        SelectionModeProperty.OverrideMetadata<DrawingTabStrip, SelectionMode>(SelectionMode.Single | SelectionMode.AlwaysSelected);
    }

    public override DrawingSemanticRole SemanticRole => DrawingSemanticRole.Tab;
    protected override bool IsKeyboardNavigationHorizontal => true;
    protected internal override DrawingListBoxItem CreateItemContainer() => new DrawingTabStripItem();
}

/// <summary>Standard XAML TabStripItem: the container of one <see cref="DrawingTabStrip"/> header.</summary>
public class DrawingTabStripItem : DrawingListBoxItem
{
    public override DrawingSemanticRole SemanticRole => DrawingSemanticRole.TabItem;
    public override string? SemanticName => base.SemanticName ?? Content as string;
}
