using System.Text;

namespace MicroSugar.Mxui.HarmonyOS.Native;

/// <summary>
/// Thin owning wrapper around HarmonyOS OH_NativeVSync (libnative_vsync.so).
/// </summary>
internal sealed unsafe class OhosNativeVsync : IDisposable
{
    private nint _handle;

    public OhosNativeVsync(string name)
    {
        if (string.IsNullOrEmpty(name))
            throw new ArgumentException("VSync name is required.", nameof(name));

        byte[] utf8 = Encoding.UTF8.GetBytes(name + "\0");
        fixed (byte* ptr = utf8)
        {
            _handle = Abi.OH_NativeVSync_Create((nint)ptr, (uint)(utf8.Length - 1));
        }
        if (_handle == 0)
            throw new InvalidOperationException($"OH_NativeVSync_Create failed for '{name}'.");
    }

    public nint Handle => Volatile.Read(ref _handle);

    public int RequestFrame(delegate* unmanaged[Cdecl]<long, void*, void> callback, void* userData)
    {
        nint handle = Handle;
        ObjectDisposedException.ThrowIf(handle == 0, this);
        return Abi.OH_NativeVSync_RequestFrame(handle, (nint)callback, (nint)userData);
    }

    public bool TryGetPeriodNanoseconds(out long periodNs)
    {
        periodNs = 0;
        nint handle = Handle;
        if (handle == 0) return false;
        long value = 0;
        if (Abi.OH_NativeVSync_GetPeriod(handle, (nint)(&value)) != 0 || value <= 0)
            return false;
        periodNs = value;
        return true;
    }

    public void Dispose()
    {
        nint handle = Interlocked.Exchange(ref _handle, 0);
        if (handle != 0)
        {
            Abi.OH_NativeVSync_Destroy(handle);
        }
    }
}
