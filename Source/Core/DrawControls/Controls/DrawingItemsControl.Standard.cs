using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

// Standard ItemsControl members: ItemCount, ItemContainerTheme (theme of generated containers) and PreparingContainer
// (raised for each new container just before ContainerPrepared).
public partial class DrawingItemsControl
{
    /// <summary>The number of items (standard ItemsControl.ItemCount).</summary>
    public int ItemCount => Items.Count;

    public static readonly BindableProperty<DrawingItemsControl, DrawingControlTheme?> ItemContainerThemeProperty =
        BindableProperty<DrawingItemsControl, DrawingControlTheme?>.Create(nameof(ItemContainerTheme), null,
            propertyChanged: static (control, old, theme) => control.ApplyContainerTheme(old, theme));
    /// <summary>Theme of generated item containers; null keeps the container type's theme.</summary>
    public DrawingControlTheme? ItemContainerTheme { get => GetValue(ItemContainerThemeProperty); set => SetValue(ItemContainerThemeProperty, value); }
    /// <summary>A new container is about to be reported by <c>ContainerPrepared</c> (standard PreparingContainer).</summary>
    private EventHandler<DrawingContainerPreparedEventArgs>? _preparingContainer;
    public event EventHandler<DrawingContainerPreparedEventArgs>? PreparingContainer
    { add { _preparingContainer += value; StartContainerTracking(); } remove => _preparingContainer -= value; }
    private void RaisePreparingContainer(DrawingContainerPreparedEventArgs e) => _preparingContainer?.Invoke(this, e);

    private void ApplyContainerTheme(DrawingControlTheme? old, DrawingControlTheme? theme)
    {
        foreach (var container in _containers.ToArray())
            if (!container.IsDisposed && (container.Theme is null || ReferenceEquals(container.Theme, old))) container.Theme = theme;
    }
}
