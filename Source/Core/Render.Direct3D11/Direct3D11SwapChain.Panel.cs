using System.Numerics;
using static MicroSugar.Mxui.Rendering.Direct3D11.D3D11Native;

namespace MicroSugar.Mxui.Rendering.Direct3D11;

public sealed unsafe partial class Direct3D11SwapChain
{
    /// <summary>Match physical buffer pixels to the UI panel's logical size. Reapply after
    /// resize/DPI changes; never scale the scene or its pointer coordinates a second time.</summary>
    public void SetCompositionScale(double scaleX, double scaleY)
    {
        _device.Check();
        if (_swapChain == 0) throw new ObjectDisposedException(nameof(Direct3D11SwapChain));
        if (_bind is null) throw new InvalidOperationException("Panel scale requires an externally bound composition swap chain.");
        var matrix = CompositionScale(scaleX, scaleY); nint modern = 0;
        try
        {
            modern = QI(_swapChain, new("a8be2ac4-199f-4946-b331-79599fb98de7"));
            HR(((delegate* unmanaged[Stdcall]<nint, Matrix3x2*, int>)Table(modern)[34])(modern, &matrix));
        }
        finally { Release(ref modern); }
    }
    internal static Matrix3x2 CompositionScale(double x, double y)
    {
        if (!double.IsFinite(x) || !double.IsFinite(y) || x <= 0 || y <= 0 ||
            !float.IsFinite((float)(1 / x)) || !float.IsFinite((float)(1 / y)) || (float)(1 / x) == 0 || (float)(1 / y) == 0)
            throw new ArgumentOutOfRangeException(nameof(x));
        return Matrix3x2.CreateScale((float)(1 / x), (float)(1 / y));
    }
}
