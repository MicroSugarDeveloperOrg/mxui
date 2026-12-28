namespace MicroSugar.Mxui.Rendering;

/// <summary>Saved transform and clip, not pixels. Dispose in LIFO order on the drawing thread.
/// An out-of-order Dispose throws without consuming the scope. Repeated Dispose is harmless.
/// Session completion restores outstanding scopes; their later Dispose becomes a no-op.</summary>
public interface IDrawingState : IDisposable { }
