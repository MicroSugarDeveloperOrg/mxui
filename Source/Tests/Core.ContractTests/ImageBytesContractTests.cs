using System.Runtime.CompilerServices;
using MicroSugar.Mxui.Shared;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>Encoded bytes of in-memory image sources live exactly as long as their source.</summary>
[TestClass]
public class ImageBytesContractTests
{
    [TestMethod]
    public void ConsumedStreamStaysReadableForEverySourceThatWrapsIt()
    {
        using var stream = new MemoryStream([1, 2, 3]);
        var source = ImageSource.FromStream(stream);
        CollectionAssert.AreEqual(new byte[] { 1, 2, 3 }, ImageBytes.Of(source));
        Assert.AreEqual(3L, stream.Position);
        CollectionAssert.AreEqual(new byte[] { 1, 2, 3 }, ImageBytes.Of(source));
        CollectionAssert.AreEqual(new byte[] { 1, 2, 3 }, ImageBytes.Of(ImageSource.FromStream(stream)));
    }

    [TestMethod]
    public void ReplacedSourcesReleaseTheirBytes()
    {
        var released = new List<WeakReference>();
        for (var i = 0; i < 4; i++) Read(released, (byte)i);
        Collect();
        Assert.AreEqual(0, released.Count(reference => reference.IsAlive),
            "Bytes of sources nobody uses any more must be collectable.");
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void Read(List<WeakReference> released, byte value)
    {
        var stream = ImageBytes.Of(ImageSource.FromStream(new MemoryStream([value, 1])));
        var bytes = ImageBytes.Of(ImageSource.FromBytes([value, 2]));
        Assert.IsNotNull(stream); Assert.IsNotNull(bytes);
        released.Add(new WeakReference(stream)); released.Add(new WeakReference(bytes));
    }

    internal static void Collect()
    {
        for (var i = 0; i < 3; i++) { GC.Collect(); GC.WaitForPendingFinalizers(); }
    }
}
