using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.Wasm.Rendering.Dom;

internal static partial class DomNativeControlPolicy
{
    internal static int DropDownId(DrawingButton trigger) => ComboId(trigger).Id;

    internal static bool StandardSplit(DrawingSplitButton button)
        => (button.GetType() == typeof(DrawingSplitButton) || button.GetType() == typeof(DrawingToggleSplitButton)) &&
           !button.IsDisposed && button.IsVisible && button.IsSemanticVisible && HitTestPath(button);

    internal static DrawingSplitButton? SplitPrimaryOwner(IDrawingElement element)
        => element is DrawingBorder { IsDisposed: false, IsVisible: true } border &&
           DrawingTree.ResolveSource(border, DrawingSourceReference.TemplatedParent) is DrawingSplitButton owner && StandardSplit(owner) &&
           ReferenceEquals(owner.TemplateNameScope?.Find<DrawingBorder>("PART_Container"), border) &&
           ReferenceEquals(DrawingTree.GetVisualRoot(border), DrawingTree.GetVisualRoot(owner)) &&
           PassiveChildren(border) ? owner : null;

    internal static DrawingSplitButton? SplitSecondaryOwner(IDrawingElement element)
        => element is DrawingButton { IsDisposed: false, IsVisible: true, IsSemanticVisible: true } button &&
           button.GetType() == typeof(DrawingButton) &&
           DrawingTree.ResolveSource(button, DrawingSourceReference.TemplatedParent) is DrawingSplitButton owner &&
           StandardSplit(owner) && ReferenceEquals(owner.SecondaryButton, button) &&
           HitTestPath(button) && PassiveChildren(button) ? owner : null;

    internal static bool StandardDropDownButton(DrawingButton button)
        => button.GetType() == typeof(DrawingDropDownButton) && !button.IsDisposed && button.IsVisible &&
           button.IsSemanticVisible && HitTestPath(button) && PassiveChildren(button);
}

internal sealed partial class WasmDrawingSession
{
    private IDisposable? TryBeginDropDownButton(IDrawingElement element)
    {
        if (DomNativeControlPolicy.SplitPrimaryOwner(element) is { } primary)
            return BeginDropDownPeer(element, primary, "split-primary", null,
                primary is DrawingToggleSplitButton { IsChecked: true }, primary is DrawingToggleSplitButton);

        if (element is DrawingButton button)
        {
            if (DomNativeControlPolicy.SplitSecondaryOwner(button) is { } owner)
                return BeginDropDownPeer(button, button, DropDownMode(owner.DropDownFlyout), owner.DropDownFlyout,
                    owner.DropDownFlyout?.IsOpen == true);
            if (DomNativeControlPolicy.BreadcrumbMenuOwner(button) is { HasMenu: true } crumb)
                return BeginDropDownPeer(button, button, DropDownMode(crumb.DropDownFlyout), crumb.DropDownFlyout, crumb.DropDownFlyout?.IsOpen == true);
            if (DomNativeControlPolicy.StandardDropDownButton(button))
                return BeginDropDownPeer(button, button, DropDownMode(button.Flyout), button.Flyout, button.Flyout?.IsOpen == true);
            if (StandardButtonFlyout(button) is { } buttonPopup && buttonPopup is IDrawingFlyout buttonFlyout)
                return BeginDropDownPeer(button, button, DropDownMode(buttonFlyout), buttonFlyout,
                    buttonPopup.IsOpen && ReferenceEquals(buttonPopup.PlacementTarget, button));
        }

        if (element is DrawingFlyout { IsOpen: true } flyout && flyout.GetType() == typeof(DrawingFlyout) &&
            DropDownPopupTrigger(flyout) is { } trigger)
        {
            DomInterop.BeginPickerPanel(ImmediateSession, DomNativeControlPolicy.DropDownId(trigger),
                trigger.SemanticName ?? "", element.LayoutRect.Width, element.LayoutRect.Height, false, 0);
            return new NativeControlScope(this, pickerPanel: true);
        }
        return null;
    }

    private IDisposable? BeginDropDownPeer(IDrawingElement geometry, DrawingButton button, string mode,
        IDrawingFlyout? flyout, bool state, bool toggle = false)
    {
        var id = NativeSemantics?.GetElementId(button) ?? 0;
        if (id <= 0) return null;
        var popupId = flyout is null || mode == "select" ? 0 : DomNativeControlPolicy.DropDownId(button);
        DomInterop.BeginNativeControl(ImmediateSession, id, button.SemanticName ?? "", button.CanActivate,
            geometry.LayoutRect.Width, geometry.LayoutRect.Height, toggle ? "togglebutton" : "button",
            state ? "true" : "false", false, popupId, mode, false);
        return new NativeControlScope(this);
    }

    private static string DropDownMode(IDrawingFlyout? flyout)
        => flyout is not null && flyout.GetType() == typeof(DrawingMenuFlyout) ? "button-menu" :
           flyout is not null && flyout.GetType() == typeof(DrawingFlyout) ? "button-flyout" : "select";

    private static DrawingPopup? StandardButtonFlyout(DrawingButton button)
    {
        if (button.GetType() != typeof(DrawingButton) || !DomNativeControlPolicy.IsSupported(button)) return null;
        return (button.Flyout ?? DrawingFlyout.GetAttachedFlyout(button)) switch
        {
            DrawingFlyout flyout when flyout.GetType() == typeof(DrawingFlyout) && !flyout.IsDisposed => flyout,
            DrawingMenuFlyout menu when menu.GetType() == typeof(DrawingMenuFlyout) && !menu.IsDisposed => menu,
            _ => null
        };
    }

    private static DrawingButton? DropDownPopupTrigger(DrawingPopup popup)
    {
        if (popup.LogicalParent is DrawingSplitButton split && ReferenceEquals(split.DropDownFlyout, popup) &&
            (ReferenceEquals(popup.PlacementTarget, split) || ReferenceEquals(popup.PlacementTarget, split.SecondaryButton)) &&
            split.SecondaryButton is { } secondary && DomNativeControlPolicy.SplitSecondaryOwner(secondary) is not null)
            return secondary;
        if (popup.LogicalParent is DrawingBreadcrumbItem crumb && ReferenceEquals(crumb.DropDownFlyout, popup) &&
            ReferenceEquals(popup.PlacementTarget, crumb) && crumb.MenuButton is { } menu &&
            DomNativeControlPolicy.BreadcrumbMenuOwner(menu) is not null)
            return menu;
        if (popup.LogicalParent is DrawingButton button && ReferenceEquals(button.Flyout, popup) &&
            ReferenceEquals(popup.PlacementTarget, button) && DomNativeControlPolicy.StandardDropDownButton(button))
            return button;
        return popup.PlacementTarget is DrawingButton anchor && ReferenceEquals(StandardButtonFlyout(anchor), popup)
            ? anchor : null;
    }
}
