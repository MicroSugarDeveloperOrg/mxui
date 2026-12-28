namespace MicroSugar.Mxui.DrawControls;

/// <summary>Optional, conservative permission to carry a native clip bound across an element's Draw.</summary>
public interface IDrawingChildClipState
{
    /// <summary>The exact runtime type whose own Draw preserves the native transform and clip
    /// for child traversal, or null when unproven. Declare with typeof(YourType), not GetType().
    /// Inherited declarations do not authorize subclasses: each extensible painter must opt in
    /// explicitly. This only permits redundant clip elision; it does not promise ink bounds,
    /// authorize raster-layer clip elision, or change layout, drawing or input semantics.</summary>
    Type? ChildClipStateOwner { get; }
}
