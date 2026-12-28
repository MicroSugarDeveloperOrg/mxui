using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls;

public partial class DrawingScrollViewer
{
    private IDisposable? _focusRevealLayout;
    private DrawingScene? _focusRevealScene;
    private IDrawingElement? _focusRevealTarget;

    internal void RevealViewportFocus(IDrawingElement focus)
    {
        _revealingFocus = true;
        try
        {
            if (VisualRoot is DrawingScene scene && scene.TryGetNativeFocus(out var host, out var bounds) && ReferenceEquals(host, focus)) BringIntoView(focus, bounds);
            else if (focus is ITextCaretSource { CaretBounds: { } caret }) BringIntoView(focus, caret);
            else if (VisualRoot is IDrawingScene { FocusVisible: true } &&
                DrawingFocusInk.GetBounds(focus) is { } ink &&
                GetScrollContentBounds(focus, ink) is { } inkBounds &&
                GetScrollContentBounds(focus, new Rect(0, 0, focus.LayoutRect.Width, focus.LayoutRect.Height)) is { } elementBounds)
            {
                var x = VerticalItems is not null ? 0 : FocusOffset(HorizontalOffset, ViewportWidth,
                    inkBounds.Left, inkBounds.Right, elementBounds.Left, elementBounds.Right);
                var y = FocusOffset(VerticalOffset, ViewportHeight,
                    inkBounds.Top, inkBounds.Bottom, elementBounds.Top, elementBounds.Bottom);
                ApplyRevealOffsets(x, y);
            }
            else BringIntoView(focus);
        }
        finally { _revealingFocus = false; }
    }

    private static double FocusOffset(double offset, double viewport, double inkStart, double inkEnd, double start, double end)
    {
        if (!(viewport > 0) || !ScrollViewport.IsFinite(viewport)) return offset;
        if (inkEnd - inkStart <= viewport) return ScrollViewport.VisibleOffset(offset, viewport, inkStart, inkEnd);

        var aligned = ScrollViewport.VisibleOffset(offset, viewport, start, end);
        if (end - start <= viewport) return aligned;
        // If the element itself exceeds the viewport, retain the visible side.
        // Once the outline is in view, a repeated request leaves that inset alone.
        if (offset == inkStart || offset == inkEnd - viewport) return offset;
        if (aligned == start) return inkStart;
        if (aligned == end - viewport) return inkEnd - viewport;
        return aligned;
    }

    private void RequestViewportFocusReveal(DrawingScene scene, IDrawingElement focus)
    {
        if (ReferenceEquals(scene, _focusRevealScene) && ReferenceEquals(focus, _focusRevealTarget)) return;
        CancelViewportFocusReveal();
        _focusRevealScene = scene; _focusRevealTarget = focus;
        try
        {
            _focusRevealLayout = ((IDrawingPostLayoutHost)scene).RegisterPostLayout(this, RefreshViewportFocusReveal);
            scene.SharedContentPresented += ViewportFocusPresented;
            focus.LostFocus += ViewportFocusPresented;
        }
        catch { CancelViewportFocusReveal(); throw; }
    }

    private void RefreshViewportFocusReveal()
    {
        if (_revealingFocus) return;
        if (_focusRevealScene is not { } scene || _focusRevealTarget is not { IsDisposed: false } focus ||
            !ReferenceEquals(VisualRoot, scene) || !ReferenceEquals(scene.ViewportFocus, focus) || !DrawingInputOwnership.IsWithin(focus, this))
        { CancelViewportFocusReveal(); return; }
        // Exact text preparation can reflow content after the first arrange.
        // Retain this one shrink request through those bounded layout passes,
        // then retire it when this frame has actually been presented.
        RevealViewportFocus(focus);
    }

    private void ViewportFocusPresented(object? sender, EventArgs args) => CancelViewportFocusReveal();
    private void CancelViewportFocusReveal()
    {
        var registration = _focusRevealLayout; var scene = _focusRevealScene; var focus = _focusRevealTarget;
        _focusRevealLayout = null; _focusRevealScene = null; _focusRevealTarget = null;
        if (scene is not null) scene.SharedContentPresented -= ViewportFocusPresented;
        if (focus is not null) focus.LostFocus -= ViewportFocusPresented;
        registration?.Dispose();
    }
}
