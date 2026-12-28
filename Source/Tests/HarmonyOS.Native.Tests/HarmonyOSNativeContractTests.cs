using System.Runtime.InteropServices;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MicroSugar.Mxui.HarmonyOS.Native.Tests;

[TestClass]
public sealed unsafe class HarmonyOSNativeContractTests
{
    [TestMethod]
    public void AZeroWindowCannotBeRetained() => Assert.ThrowsExactly<ArgumentException>(() => OhosWindowLifetime.Retain(0));

    [TestMethod]
    public void NativeWindowRegionAndDrawingFormatsMatchCAbi()
    {
        Assert.AreEqual(8, sizeof(OhosDrawingBitmapFormat));
        Assert.AreEqual(0, (int)Marshal.OffsetOf<OhosDrawingBitmapFormat>(nameof(OhosDrawingBitmapFormat.ColorFormat)));
        Assert.AreEqual(4, (int)Marshal.OffsetOf<OhosDrawingBitmapFormat>(nameof(OhosDrawingBitmapFormat.AlphaFormat)));

        Assert.AreEqual(16, sizeof(OhosNativeWindowRect));
        Assert.AreEqual(2 * sizeof(nint), sizeof(OhosNativeWindowRegion));
        Assert.AreEqual(0, (int)Marshal.OffsetOf<OhosNativeWindowRegion>(nameof(OhosNativeWindowRegion.Rects)));
        Assert.AreEqual(sizeof(nint), (int)Marshal.OffsetOf<OhosNativeWindowRegion>(nameof(OhosNativeWindowRegion.RectNumber)));
    }

    [TestMethod]
    public void NativeWindowRefAcquiresAndReleasesExactlyOnce()
    {
        int refs = 0;
        int unrefs = 0;
        nint lastHandle = 0;

        var handle = (nint)0x55AA;
        var owned = new OhosNativeWindowRef(
            handle,
            h => { refs++; lastHandle = h; return 0; },
            h => { unrefs++; lastHandle = h; return 0; });

        Assert.AreEqual(1, refs);
        Assert.AreEqual(0, unrefs);
        Assert.AreEqual(handle, owned.Handle);
        Assert.IsFalse(owned.IsDisposed);

        owned.Dispose();
        owned.Dispose();

        Assert.AreEqual(1, refs);
        Assert.AreEqual(1, unrefs);
        Assert.AreEqual(handle, lastHandle);
        Assert.AreEqual(0, owned.Handle);
        Assert.IsTrue(owned.IsDisposed);
    }

    [TestMethod]
    public void NativeWindowRefRejectsZeroHandleAndFailedRef()
    {
        Assert.ThrowsExactly<ArgumentException>(() => new OhosNativeWindowRef(0, _ => 0, _ => 0));

        int unrefs = 0;
        Assert.ThrowsExactly<InvalidOperationException>(() =>
            new OhosNativeWindowRef((nint)0x1234, _ => -1, _ => { unrefs++; return 0; }));
        Assert.AreEqual(0, unrefs);
    }
}
