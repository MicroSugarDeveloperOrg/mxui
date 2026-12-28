using System.Runtime.InteropServices;

namespace MicroSugar.Mxui.Rendering.NativeWindows;

// Private ABI from Windows SDK dcomp.h/d3d11.h. No runtime COM discovery/RCWs.
internal sealed unsafe class DirectCompositionInterop : IDisposable
{
    private nint _d3d, _context, _device, _target, _root;
    internal long CommitCount { get; private set; }
    internal Action? BeforeCommit { get; set; }
    internal event Action? Committed;
    internal long CommitTimestamp { get; private set; }
    internal long LastFrameTimestamp() => LastFrameTimestamp(CommitTimestamp);
    private long LastFrameTimestamp(long commit)
    {
        var value = default(FrameStatistics);
        HR(((delegate* unmanaged[Stdcall]<nint, FrameStatistics*, int>)Table(_device)[5])(_device, &value));
        if (value.Frequency != System.Diagnostics.Stopwatch.Frequency || value.Last <= 0) return 0;
        var timing = new DwmTiming { Size = (uint)sizeof(DwmTiming) };
        HR(DwmGetCompositionTimingInfo(0, ref timing));
        // Last is the processed COMMAND BATCH, not the continuously advancing animation
        // frame. Use the DWM-composed frame's QPC after that batch became eligible.
        return value.Last >= commit && timing.Composed >= value.Last ? timing.Composed : 0;
    }
    private long _shown, _sharedFrame;
    internal void MarkSharedFrame() => _sharedFrame = System.Diagnostics.Stopwatch.GetTimestamp();
    private int _flushing;
    /// <summary>The last commit and shared frame have reached the screen. DWM reports processed batches only, so one flush on a worker
    /// thread waits for the composition that contains it; the UI thread never blocks.</summary>
    internal bool IsShown() => IsShown(LastWrite);
    internal long LastWrite => Math.Max(CommitTimestamp, _sharedFrame);
    internal bool IsShown(long latest)
    {
        if (LastFrameTimestamp(Math.Min(latest, CommitTimestamp)) == 0) return false;
        if (Volatile.Read(ref _shown) >= latest) return true;
        if (Interlocked.CompareExchange(ref _flushing, 1, 0) == 0)
            ThreadPool.QueueUserWorkItem(_ => { _ = DwmFlush(); Volatile.Write(ref _shown, latest); Volatile.Write(ref _flushing, 0); });
        return false;
    }
    [DllImport("dwmapi.dll", ExactSpelling = true)] private static extern int DwmFlush();
    [DllImport("dwmapi.dll", ExactSpelling = true)] private static extern int DwmGetCompositionTimingInfo(nint hwnd, ref DwmTiming timing);
    // dwmapi.h uses pshpack1.h; the x86/x64 layout is identical.
    [StructLayout(LayoutKind.Explicit, Size = 292, Pack = 1)] private struct DwmTiming
    { [FieldOffset(0)] public uint Size; [FieldOffset(48)] public long Composed; }
    [StructLayout(LayoutKind.Sequential)] private struct FrameStatistics
    { public long Last; public uint Numerator, Denominator; public long Current, Frequency, Next; }
    private static void** Table(nint p) => (void**)*(void**)p;
    internal static void HR(int hr) => Marshal.ThrowExceptionForHR(hr);
    internal static void Release(ref nint p) { var owned = p; p = 0; if (owned != 0) ((delegate* unmanaged[Stdcall]<nint, uint>)Table(owned)[2])(owned); }
    private static nint Query(nint p, Guid id)
    { nint result = 0; HR(((delegate* unmanaged[Stdcall]<nint, Guid*, nint*, int>)Table(p)[0])(p, &id, &result)); return result; }
    [DllImport("d3d11.dll", ExactSpelling = true)]
    private static extern int D3D11CreateDevice(nint adapter, uint type, nint software, uint flags, nint levels, uint count, uint sdk, out nint device, out uint level, out nint context);
    [DllImport("dcomp.dll", ExactSpelling = true)]
    private static extern int DCompositionCreateDevice(nint dxgi, in Guid iid, out nint device);
    [DllImport("dwmapi.dll", ExactSpelling = true)]
    private static extern int DwmIsCompositionEnabled(out int enabled);
    internal static bool IsAvailable
    {
        get { if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows)) return false; try { return DwmIsCompositionEnabled(out var enabled) >= 0 && enabled != 0; } catch (DllNotFoundException) { return false; } }
    }
    internal DirectCompositionInterop(nint hwnd)
    {
        nint dxgi = 0;
        try
        {
            // No silent WARP fallback: this optional feature is a hardware path.
            HR(D3D11CreateDevice(0, 1, 0, 0x20, 0, 0, 7, out _d3d, out _, out _context));
            dxgi = Query(_d3d, new Guid("54ec77fa-1377-44e6-8c32-88fd5f44c84c"));
            HR(DCompositionCreateDevice(dxgi, new Guid("c37ea93a-e7aa-450d-b16f-9746cb0407f3"), out _device));
            nint target = 0;
            HR(((delegate* unmanaged[Stdcall]<nint, nint, int, nint*, int>)Table(_device)[6])(_device, hwnd, 1, &target)); _target = target;
            _root = Create(7); SetObject(_target, 3, _root); Commit();
        }
        catch { Dispose(); throw; }
        finally { Release(ref dxgi); }
    }
    internal nint Create(int method)
    { nint p = 0; HR(((delegate* unmanaged[Stdcall]<nint, nint*, int>)Table(_device)[method])(_device, &p)); return p; }
    internal static void SetObject(nint p, int method, nint value)
        => HR(((delegate* unmanaged[Stdcall]<nint, nint, int>)Table(p)[method])(p, value));
    internal static void SetScalar(nint p, int method, float value)
        => HR(((delegate* unmanaged[Stdcall]<nint, float, int>)Table(p)[method])(p, value));
    internal static void SetClip(nint p, float width, float height)
    { var rect = new FloatRect { Right = width, Bottom = height }; HR(((delegate* unmanaged[Stdcall]<nint, FloatRect*, int>)Table(p)[14])(p, &rect)); }
    internal static void SetClip(nint p, Rect? clip)
    {
        if (clip is not { } bounds) { SetObject(p, 13, 0); return; }
        var rect = new FloatRect { Left = (float)bounds.X, Top = (float)bounds.Y, Right = (float)bounds.Right, Bottom = (float)bounds.Bottom };
        HR(((delegate* unmanaged[Stdcall]<nint, FloatRect*, int>)Table(p)[14])(p, &rect));
    }
    /// <summary>In front of its siblings. AddVisual without a reference reads the flag the other way round: "above" no sibling is
    /// below all of them.</summary>
    internal static void Add(nint parent, nint child)
        => HR(((delegate* unmanaged[Stdcall]<nint, nint, int, nint, int>)Table(parent)[16])(parent, child, 0, 0));
    internal void AddRoot(nint child) => Add(_root, child);
    internal void RemoveRoot(nint child) => SetObject(_root, 17, child);
    internal void Clip(float width, float height) => SetClip(_root, width, height);
    internal void ScaleRoot(float x, float y) => SetMatrix(_root, x, y);
    internal static void SetMatrix(nint p, float x, float y)
    { var matrix = new Matrix { M11 = x, M22 = y }; HR(((delegate* unmanaged[Stdcall]<nint, Matrix*, int>)Table(p)[8])(p, &matrix)); }
    // IDCompositionMatrixTransform3D::SetMatrix(const D3DMATRIX&): 16 row-major floats, row-vector convention (as Matrix4x4).
    internal static void SetMatrix3D(nint p, System.Numerics.Matrix4x4 matrix)
        => HR(((delegate* unmanaged[Stdcall]<nint, System.Numerics.Matrix4x4*, int>)Table(p)[3])(p, &matrix));
    internal static void SetInt(nint p, int method, int value)
        => HR(((delegate* unmanaged[Stdcall]<nint, int, int>)Table(p)[method])(p, value));
    // IDCompositionDevice::CreateTransform3DGroup: transforms apply in array order.
    internal nint CreateTransform3DGroup(ReadOnlySpan<nint> transforms)
    {
        nint group = 0;
        fixed (nint* items = transforms)
            HR(((delegate* unmanaged[Stdcall]<nint, nint*, uint, nint*, int>)Table(_device)[22])(_device, items, (uint)transforms.Length, &group));
        return group;
    }
    private bool _batching, _batched;
    /// <summary>All writes of the action become visible in one commit. A failure before it leaves the writes uncommitted:
    /// the caller has to overwrite them and commit again.</summary>
    internal void Batch(Action action)
    {
        if (_batching) { action(); return; } // Part of the outer batch.
        _batching = true; _batched = false;
        try { action(); } finally { _batching = false; }
        if (_batched) Commit();
    }
    internal void Commit()
    { if (_batching) { _batched = true; return; } BeforeCommit?.Invoke(); var stamp = System.Diagnostics.Stopwatch.GetTimestamp(); HR(((delegate* unmanaged[Stdcall]<nint, int>)Table(_device)[3])(_device)); CommitTimestamp = stamp; CommitCount++; Committed?.Invoke(); }
    internal void CheckDevice() => HR(((delegate* unmanaged[Stdcall]<nint, int>)Table(_d3d)[39])(_d3d));
    internal nint Upload(int width, int height, byte[] bgra)
    {
        if (bgra.Length != checked(width * height * 4)) throw new ArgumentException("Expected tightly packed premultiplied BGRA pixels.", nameof(bgra));
        nint surface = 0, atlas = 0, texture = 0; var begun = false; Exception? failure = null;
        try
        {
            HR(((delegate* unmanaged[Stdcall]<nint, uint, uint, uint, uint, nint*, int>)Table(_device)[8])(_device, (uint)width, (uint)height, 87, 1, &surface));
            var iid = new Guid("cafcb56c-6ac3-4889-bf47-9e23bbd260ec"); var offset = default(IntPoint);
            HR(((delegate* unmanaged[Stdcall]<nint, void*, Guid*, nint*, IntPoint*, int>)Table(surface)[3])(surface, null, &iid, &atlas, &offset)); begun = true;
            texture = Query(atlas, new Guid("6f15aaf2-d208-4e89-9ab4-489535d34f9c"));
            var box = new Box { Left = checked((uint)offset.X), Top = checked((uint)offset.Y), Right = checked((uint)(offset.X + width)), Bottom = checked((uint)(offset.Y + height)), Back = 1 };
            fixed (byte* pixels = bgra)
                ((delegate* unmanaged[Stdcall]<nint, nint, uint, Box*, void*, uint, uint, void>)Table(_context)[48])(_context, texture, 0, &box, pixels, checked((uint)width * 4), 0);
            // Submit the one-time upload; Flush is not a GPU completion wait.
            ((delegate* unmanaged[Stdcall]<nint, void>)Table(_context)[111])(_context);
            CheckDevice(); HR(((delegate* unmanaged[Stdcall]<nint, int>)Table(surface)[4])(surface)); begun = false;
            var ready = surface; surface = 0; return ready;
        }
        catch (Exception error) { failure = error; throw; }
        finally
        {
            Release(ref texture); Release(ref atlas);
            try { if (begun) HR(((delegate* unmanaged[Stdcall]<nint, int>)Table(surface)[4])(surface)); }
            catch when (failure is not null) { /* A cleanup HRESULT must not hide device loss. */ }
            finally { Release(ref surface); }
        }
    }
    // dcompanimation.h: IUnknown, Reset, SetAbsoluteBeginTime(LARGE_INTEGER by value).
    // Windows Stopwatch timestamps use QueryPerformanceCounter, the DComp time domain.
    internal static void BeginTime(nint animation, long timestamp)
        => HR(((delegate* unmanaged[Stdcall]<nint, long, int>)Table(animation)[4])(animation, timestamp));
    internal static void Cubic(nint animation, double time, float value, float slope)
        => HR(((delegate* unmanaged[Stdcall]<nint, double, float, float, float, float, int>)Table(animation)[5])(animation, time, value, slope, 0, 0));
    internal static void Repeat(nint animation, double time, double period)
        => HR(((delegate* unmanaged[Stdcall]<nint, double, double, int>)Table(animation)[7])(animation, time, period));
    internal static void End(nint animation, double time, float value)
        => HR(((delegate* unmanaged[Stdcall]<nint, double, float, int>)Table(animation)[8])(animation, time, value));
    public void Dispose()
    {
        BeforeCommit = null;
        try
        {
            // Withdraw the native tree before dropping our own COM references.
            if (_target != 0 && _device != 0) { SetObject(_target, 3, 0); Commit(); }
        }
        catch (Exception error) { try { System.Diagnostics.Trace.TraceError(error.ToString()); } catch { } }
        finally
        {
            Release(ref _root); Release(ref _target); Release(ref _device);
            if (_context != 0)
            {
                ((delegate* unmanaged[Stdcall]<nint, void>)Table(_context)[110])(_context); // ClearState
                ((delegate* unmanaged[Stdcall]<nint, void>)Table(_context)[111])(_context); // Flush, no GPU wait
            }
            Release(ref _context); Release(ref _d3d);
        }
    }
    [StructLayout(LayoutKind.Sequential)] private struct FloatRect { public float Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] private struct Matrix { public float M11, M12, M21, M22, Dx, Dy; }
    [StructLayout(LayoutKind.Sequential)] private struct IntPoint { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] private struct Box { public uint Left, Top, Front, Right, Bottom, Back; }
}
