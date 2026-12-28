using System.Threading;

namespace MicroSugar.Mxui;

/// <summary>Conservative mutation clock for cached drawing-subtree input policy. Does not retain UI objects.</summary>
public static class DrawingInputPolicyRevision
{
    private static long _current;
    public static long Current => Volatile.Read(ref _current);
    /// <summary>Call after committing policy state and before observable callbacks. UI access remains UI-thread only.</summary>
    public static void Invalidate() => Interlocked.Increment(ref _current);
}

/// <summary>
/// Exact-type opt-in to revision tracking, not to native input eligibility. Policy properties must use
/// AffectsInputPolicy; custom child storage and plain policy state must invalidate DrawingInputPolicyRevision
/// before notifications. Derived types must explicitly opt in again. Unknown types remain uncached.
/// </summary>
public interface IDrawingInputPolicyTracking
{
    Type InputPolicyStateOwner { get; }
}
