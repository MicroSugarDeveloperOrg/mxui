using MicroSugar.Mxui.Data;
namespace MicroSugar.Mxui;

// Standard DefinitionBase.SharedSizeGroup: tracks with the same group name inside one shared-size scope
// (DrawingGrid.IsSharedSizeScope on an ancestor) take the largest natural size among them. Auto and Pixel tracks
// participate; Star tracks in a group size like Auto.
public partial class RowDefinition
{
    public static readonly BindableProperty<RowDefinition, string?> SharedSizeGroupProperty =
        BindableProperty<RowDefinition, string?>.Create(nameof(SharedSizeGroup), null, propertyChanged: (d, _, _) => d.OnMutated?.Invoke());
    /// <summary>Shared size group name (null: none).</summary>
    public string? SharedSizeGroup { get => GetValue(SharedSizeGroupProperty); set => SetValue(SharedSizeGroupProperty, value); }
}

public partial class ColumnDefinition
{
    public static readonly BindableProperty<ColumnDefinition, string?> SharedSizeGroupProperty =
        BindableProperty<ColumnDefinition, string?>.Create(nameof(SharedSizeGroup), null, propertyChanged: (d, _, _) => d.OnMutated?.Invoke());
    /// <summary>Shared size group name (null: none).</summary>
    public string? SharedSizeGroup { get => GetValue(SharedSizeGroupProperty); set => SetValue(SharedSizeGroupProperty, value); }
}
