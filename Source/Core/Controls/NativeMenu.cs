namespace MicroSugar.Mxui;

/// <summary>
/// A window's native application menu (standard NativeMenu / NativeMenuBar). Top-level items are the menus of the bar
/// (TrayMenuItem with child Items); TrayMenuSeparator separates entries. Assign it to <see cref="Window.NativeMenu"/>.
/// </summary>
public sealed class NativeMenu : INativeMenu
{
    private readonly TrayMenuItemCollection _items = new(null, null);
    public IList<ITrayMenuItemBase> Items => _items;
    /// <summary>The window that shows this menu; item changes ask its handler to refresh the native menu.</summary>
    internal void SetOwner(IVirtualView? owner) => _items.SetOwner(owner);
}
