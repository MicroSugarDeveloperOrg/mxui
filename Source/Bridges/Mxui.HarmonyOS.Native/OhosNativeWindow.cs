using System.Runtime.InteropServices;

namespace MicroSugar.Mxui.HarmonyOS.Native;

/// <summary>
/// Hand-typed P/Invoke bindings for OHNativeWindow entry points that pass structs
/// by value (not representable in the uniform Abi.g.cs TSV schema).
/// </summary>
internal static partial class OhosNativeWindowApi
{
    [LibraryImport("libnative_window.so", EntryPoint = "OH_NativeWindow_NativeWindowFlushBuffer")]
    internal static partial int FlushBuffer(nint window, nint buffer, int fenceFd, OhosNativeWindowRegion region);
}

/// <summary>Retains HarmonyOS native windows for external presenters.</summary>
public static class OhosWindowLifetime
{
    /// <summary>Acquires a native window reference. Dispose the returned lease to release it.</summary>
    public static IDisposable Retain(nint borrowedHandle) => new OhosNativeWindowRef(borrowedHandle);
}

/// <summary>
/// Owning RAII reference wrapper around a native OHNativeWindow* handle.
/// Acquires one strong reference on construction and releases it exactly once
/// on Dispose. Injectable ref/unref delegates allow offline contract testing.
/// </summary>
internal sealed class OhosNativeWindowRef : IDisposable
{
    private readonly Func<nint, int> _unref;
    private nint _handle;

    public OhosNativeWindowRef(nint borrowedHandle)
        : this(borrowedHandle, Abi.OH_NativeWindow_NativeObjectReference, Abi.OH_NativeWindow_NativeObjectUnreference)
    {
    }

    internal OhosNativeWindowRef(nint borrowedHandle, Func<nint, int> reference, Func<nint, int> unreference)
    {
        if (borrowedHandle == 0)
            throw new ArgumentException("OHNativeWindow handle cannot be zero.", nameof(borrowedHandle));
        ArgumentNullException.ThrowIfNull(reference);
        ArgumentNullException.ThrowIfNull(unreference);

        int rc = reference(borrowedHandle);
        if (rc != 0)
            throw new InvalidOperationException($"OH_NativeWindow_NativeObjectReference failed with error {rc}.");

        _handle = borrowedHandle;
        _unref = unreference;
    }

    public nint Handle => Volatile.Read(ref _handle);
    public bool IsDisposed => Volatile.Read(ref _handle) == 0;

    public void Dispose()
    {
        nint handle = Interlocked.Exchange(ref _handle, 0);
        if (handle != 0)
        {
            _unref(handle);
        }
    }
}
