using System.Runtime.InteropServices.JavaScript;
using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.Wasm.Rendering.Dom;

internal static partial class DomNativeControlPolicy
{
    private static DrawingBreadcrumbItem? BreadcrumbPartOwner(IDrawingElement element)
        => DrawingTree.ResolveSource(element, DrawingSourceReference.TemplatedParent) is DrawingBreadcrumbItem item &&
           item.GetType() == typeof(DrawingBreadcrumbItem) && !item.IsDisposed && item.IsVisible &&
           item.IsSemanticVisible && HitTestPath(item) && PassiveChildren(element) ? item : null;

    internal static DrawingBreadcrumbItem? BreadcrumbMenuOwner(DrawingButton button)
        => button.GetType() == typeof(DrawingButton) && button.IsVisible && button.IsSemanticVisible && HitTestPath(button) &&
           BreadcrumbPartOwner(button) is { } item && ReferenceEquals(item.MenuButton, button) ? item : null;

    internal static DrawingBreadcrumbItem? BreadcrumbPrimaryOwner(DrawingContentPresenter presenter)
        => BreadcrumbPartOwner(presenter) is { } item &&
           ReferenceEquals(item.TemplateNameScope?.Find<DrawingContentPresenter>("PART_ContentPresenter"), presenter) ? item : null;
}

internal sealed partial class WasmDrawingSession
{
    private IDisposable? TryBeginNavigationControl(IDrawingElement element)
    {
        if (element.IsDisposed || !element.IsVisible) return null;
        if (element is DrawingContentPresenter crumb && DomNativeControlPolicy.BreadcrumbPrimaryOwner(crumb) is { } item)
        {
            var id = NativeSemantics?.GetElementId(item) ?? 0;
            if (id <= 0) return null;
            DomInterop.BeginNativeControl(ImmediateSession, id, item.SemanticName ?? "", item.CanActivate,
                crumb.LayoutRect.Width, crumb.LayoutRect.Height, "pagebutton", item.IsCurrent ? "true" : "false", false, 0, "select", false);
            return new NativeControlScope(this);
        }

        if (element is not (DrawingBorder or DrawingContentPresenter) ||
            DrawingTree.ResolveSource(element, DrawingSourceReference.TemplatedParent) is not DrawingNavigationView view ||
            view.GetType() != typeof(DrawingNavigationView) || !view.HasNavigationBar || view.IsDisposed ||
            view.TemplateNameScope?.Find<DrawingBorder>("PART_NavigationBar") is not { IsVisible: true } bar)
            return null;

        if (ReferenceEquals(element, bar))
        {
            var id = NativeSemantics?.GetElementId(view) ?? 0;
            if (id <= 0) return null;
            DomInterop.BeginNativeControl(ImmediateSession, id, view.SemanticName ?? "", view.IsInputEnabled,
                bar.LayoutRect.Width, bar.LayoutRect.Height, "navigation", "false", false, 0, "navigation-bar", false);
            return new NativeControlScope(this);
        }
        if (ReferenceEquals(element, view.TemplateNameScope?.Find<DrawingContentPresenter>("PART_HeaderPresenter")) &&
            view.CurrentHeader is string header && DomInterop.BeginCurrentRoute(ImmediateSession, header, element.LayoutRect.Width, element.LayoutRect.Height))
            return new CurrentRouteScope(this);
        return null;
    }

    private sealed class CurrentRouteScope(WasmDrawingSession owner) : IDisposable
    {
        public void Dispose() => DomInterop.EndCurrentRoute(owner.ImmediateSession);
    }
}

internal static partial class DomInterop
{
    [JSImport("beginCurrentRoute", WasmDrawingInterop.Module)]
    internal static partial bool BeginCurrentRoute(JSObject session, string name, double width, double height);
    [JSImport("endCurrentRoute", WasmDrawingInterop.Module)]
    internal static partial void EndCurrentRoute(JSObject session);
}
