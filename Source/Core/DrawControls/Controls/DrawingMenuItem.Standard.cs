using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

// Standard MenuItem.StaysOpenOnClick (a click runs the item without closing the menu, e.g. for check items) and
// SubmenuOpened (raised when this item's submenu opens).
public partial class DrawingMenuItem
{
    public static readonly BindableProperty<DrawingMenuItem, bool> StaysOpenOnClickProperty =
        BindableProperty<DrawingMenuItem, bool>.Create(nameof(StaysOpenOnClick), false);
    /// <summary>Keep the menu open after this item is clicked.</summary>
    public bool StaysOpenOnClick { get => GetValue(StaysOpenOnClickProperty); set => SetValue(StaysOpenOnClickProperty, value); }
    /// <summary>Raised when this item's submenu opens.</summary>
    public event EventHandler? SubmenuOpened;
}
