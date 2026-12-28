namespace MicroSugar.Mxui.DrawControls;

/// <summary>Positions live children in the backend. The arranged Drawing rectangles
/// remain authoritative for hit testing, clipping, and accessibility.</summary>
internal interface IDrawingNativeChildLayoutScope : IDisposable
{
    /// <summary>A non-null scope supplies this child's parent-local translation.</summary>
    IDisposable? BeginChild(IDrawingElement child);
}
