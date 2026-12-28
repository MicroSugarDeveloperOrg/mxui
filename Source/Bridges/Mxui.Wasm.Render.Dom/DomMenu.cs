using System.Runtime.InteropServices.JavaScript;
using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.Wasm.Rendering.Dom;

internal static partial class DomNativeControlPolicy
{
    internal static bool HasInteractiveMenuHeader(DrawingMenuItem item)
        => item.GetType() == typeof(DrawingMenuItem) && !item.IsDisposed && item.IsVisible &&
            item.IsSemanticVisible && !item.IsGroupHeader && DrawingMenuNavigation.Root(item) is not null &&
            HitTestPath(item) && InteractiveRowContent(item) is not null;
}

internal sealed partial class WasmDrawingSession
{
    private IDisposable? TryBeginMenu(IDrawingElement element)
    {
        if (ContentIdentities is not { } identities) return null;
        if (element is DrawingMenuItem item && DomNativeControlPolicy.HasInteractiveMenuHeader(item) &&
            NativeSemantics?.GetElementId(item) is int id && id > 0)
            return BeginMenuItem(item, id, interactiveHeader: true);
        var role = element switch
        {
            DrawingMenu { Mode: DrawingMenuMode.Horizontal } menu when menu.GetType() == typeof(DrawingMenu) => "menubar",
            DrawingMenu menu when menu.GetType() == typeof(DrawingMenu) => "menu",
            DrawingContextMenu { IsOpen: true } context when context.GetType() == typeof(DrawingContextMenu) ||
                context.GetType() == typeof(DrawingMenuFlyout) => "menu",
            DrawingMenuPopup { IsOpen: true } => "menu",
            _ => null
        };
        if (role is null) return null;
        var owner = (element as DrawingMenuPopup)?.Owner;
        var ownerId = owner is null ? 0 : NativeSemantics?.GetElementId(owner) ?? 0;
        var trigger = element is DrawingMenuFlyout flyout ? DropDownPopupTrigger(flyout) : null;
        var popupId = trigger is null ? 0 : DomNativeControlPolicy.DropDownId(trigger);
        if (!DomInterop.BeginMenu(ImmediateSession, identities.GetId(element), ownerId,
            owner?.SemanticName ?? trigger?.SemanticName ?? "", element.LayoutRect.Width, element.LayoutRect.Height, role, popupId)) return null;
        return new MenuScope(this);
    }

    private IDisposable BeginMenuItem(DrawingMenuItem item, int id, bool interactiveHeader = false)
    {
        var role = item.ToggleType switch
        {
            MenuItemToggleType.CheckBox => "menuitemcheckbox",
            MenuItemToggleType.Radio => "menuitemradio",
            _ => "menuitem"
        };
        DomInterop.BeginNativeControl(ImmediateSession, id, item.SemanticName ?? "",
            item.IsSemanticEnabled && item.IsInputEnabled, item.LayoutRect.Width, item.LayoutRect.Height,
            role, item.IsChecked ? "true" : "false", false, item.HasSubMenu && !item.UsesInlineChildren ? id : 0, "select", false, interactiveRow: interactiveHeader);
        return new NativeControlScope(this);
    }

    private sealed class MenuScope(WasmDrawingSession owner) : IDisposable
    {
        public void Dispose() => DomInterop.EndMenu(owner.ImmediateSession);
    }
}

internal static partial class DomInterop
{
    [JSImport("beginMenu", WasmDrawingInterop.Module)]
    internal static partial bool BeginMenu(JSObject session, double id, int ownerId, string name, double width, double height, string role, int popupId);
    [JSImport("endMenu", WasmDrawingInterop.Module)]
    internal static partial void EndMenu(JSObject session);
}
