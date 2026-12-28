using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Lookless content flyout. Borrowed content and scene-local popup behavior are shared with Popup.</summary>
public class DrawingFlyout : DrawingPopup, IDrawingFlyout, IDrawingFlyoutShowMode
{
    public static readonly BindableProperty<DrawingFlyout, FlyoutShowMode> ShowModeProperty = BindableProperty<DrawingFlyout, FlyoutShowMode>.Create(nameof(ShowMode), FlyoutShowMode.Standard,
        validateValue: static (_, value) => value is >= FlyoutShowMode.Standard and <= FlyoutShowMode.TransientWithDismissOnPointerMoveAway);
    /// <summary>Standard FlyoutShowMode: Transient modes leave focus in place; the pointer-away mode also closes when the pointer leaves.</summary>
    public FlyoutShowMode ShowMode { get => GetValue(ShowModeProperty); set => SetValue(ShowModeProperty, value); }
    public override bool TakesFocusOnOpen => ShowMode == FlyoutShowMode.Standard && base.TakesFocusOnOpen;
    // A logically owned, closed flyout needs no visual chrome until it is opened.
    protected override bool DeferTemplateApplication => !IsOpen && VisualParent is null && LogicalParent is not null;
    public override bool DismissOnTab => false;
    public DrawingFlyout() { MatchTargetWidth = false; MaxPopupHeight = 480; }
    /// <summary>Opens the flyout for a target element.</summary>
    /// <param name="target">The element that owns the flyout while it is open, also for its theme and data.</param>
    /// <returns>False when nothing was opened: the target is not in a loaded scene, is disposed, hidden or not enabled.
    /// Without a window, as in a test, use Mxui.Headless or call <c>scene.OnLoaded()</c> first.</returns>
    public bool ShowAt(IDrawingElement target)
    {
        if (IsDisposed) throw new ObjectDisposedException(nameof(DrawingFlyout));
        if (target is null) throw new ArgumentNullException(nameof(target));
        if (target.IsDisposed || !target.IsInputEnabled || DrawingTree.GetVisualRoot(target) is not IDrawingPopupHost scene || scene.IsDisposed) return false;
        for (var element = target; element is not null; element = element.VisualParent)
            if (!element.IsVisible) return false;
        PlacementTarget = target; IsOpen = true;
        return MountedHost is not null;
    }
    public void Hide() => Close();
    public static readonly BindableProperty<DrawingElement, IDrawingFlyout?> AttachedFlyoutProperty =
        BindableProperty<DrawingElement, IDrawingFlyout?>.CreateAttached("AttachedFlyout", null);
    public static IDrawingFlyout? GetAttachedFlyout(DrawingElement element) => element.GetValue(AttachedFlyoutProperty);
    public static void SetAttachedFlyout(DrawingElement element, IDrawingFlyout? value) => element.SetValue(AttachedFlyoutProperty, value);
    public static bool ShowAttachedFlyout(DrawingElement element) => GetAttachedFlyout(element)?.ShowAt(element) ?? false;
}
