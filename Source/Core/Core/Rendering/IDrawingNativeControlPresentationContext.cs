using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.Rendering;

/// <summary>Optional control-level native presentation within an ordinary drawing session.
/// The backend may wrap the control's existing template ink in a native control without
/// replacing its model, input policy or third-party appearance.</summary>
public interface IDrawingNativeControlPresentationContext : IDrawingContext
{
    /// <summary>Begin a native container in the current element-local transform, clip,
    /// opacity and effect scope. Return null when unsupported, leaving drawing unchanged.
    /// The caller continues to draw the element and all children, then disposes the scope.
    /// Implementations must balance their native container on disposal; they must not
    /// retain the element or session after its frame. Snapshot rendering does not call this.</summary>
    IDisposable? BeginNativeControl(IDrawingElement element);
}

/// <summary>Optional native viewport scope that keeps a bounded source paint buffer
/// outside the visible viewport. The backend must clip the final native output to
/// the viewport. This changes paint traversal only, never layout, realization,
/// input hit testing or semantic bounds. Snapshot drawing does not use this scope.</summary>
public interface IDrawingNativeViewportPresentationScope : IDisposable
{
    /// <summary>Buffered source bounds in the viewport element's local coordinates,
    /// or null to keep ordinary scene culling. The backend owns the source clip.</summary>
    Rect? ContentPaintBounds { get; }
}

/// <summary>Optional backend reuse of an element's own ink, excluding its children.
/// Geometry, input, native containers and child composition are still visited.</summary>
public interface IDrawingRetainedContentPresentationContext : IDrawingContext
{
    /// <summary>Returns a recording on a miss, or sets reused when the current own
    /// ink was replayed. Null with reused=false leaves ordinary painting active.</summary>
    IDrawingContentRecording? BeginElementContent(IDrawingElement element, IDrawingPath? contentClip, out bool reused);
}

public interface IDrawingContentRecording : IDisposable
{
    /// <summary>Called only after painting succeeds. Disposal without completion
    /// must balance recording without publishing a reusable entry.</summary>
    void Complete();
}
