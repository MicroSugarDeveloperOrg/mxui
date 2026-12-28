using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

// Standard ItemsControl members on the list box: ItemContainerTheme styles every generated row; ItemCount.
public partial class DrawingListBox
{
    public static readonly BindableProperty<DrawingListBox, DrawingControlTheme?> ItemContainerThemeProperty =
        BindableProperty<DrawingListBox, DrawingControlTheme?>.Create(nameof(ItemContainerTheme), null, propertyChanged: static (box, old, theme) => box.ApplyContainerTheme(old, theme));
    /// <summary>The theme of generated item containers (rows); null keeps the container type's theme.</summary>
    public DrawingControlTheme? ItemContainerTheme { get => GetValue(ItemContainerThemeProperty); set => SetValue(ItemContainerThemeProperty, value); }
    public int ItemCount => Items.Count;
    private void ApplyContainerTheme(DrawingControlTheme? old, DrawingControlTheme? theme)
    {
        foreach (var row in DrawingTemplatedControl.EnumerateGeneratedTree(this).OfType<DrawingListBoxItem>())
            if (ReferenceEquals(row.Theme, old)) row.Theme = theme;
        (ActiveRows as DrawingVirtualizingItemsControl)?.InvalidateListBoxExtentMeasurements();
    }

    protected override void OnBindablePropertyValueChanged(BindableProperty property, object? oldValue, object? newValue)
    {
        base.OnBindablePropertyValueChanged(property, oldValue, newValue);
        if (property == ItemTemplateProperty || property == DisplayMemberBindingProperty || property == FontSizeProperty || property == FontFamilyProperty ||
            property == FontWeightProperty || property == FontStyleProperty)
            (ActiveRows as DrawingVirtualizingItemsControl)?.InvalidateListBoxExtentMeasurements();
    }
}
