using MicroSugar.Mxui.Rendering.Metal;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class MetalRecoverySlotsTests
{
    [TestMethod]
    public void LostQueueSlotsCanBeRetiredWithoutCompletionAndLateLeasesDoNotAffectTheNewPool()
    {
        var wakes = 0;
        var old = new MetalSubmissionSlots(2, () => wakes++);
        var first = old.TryAcquire()!; var second = old.TryAcquire()!;
        Assert.IsNull(old.TryAcquire()); old.Dispose();
        using var next = new MetalSubmissionSlots(2, () => wakes++);
        using var a = next.TryAcquire()!; using var b = next.TryAcquire()!;
        Assert.IsNull(next.TryAcquire()); first.Dispose(); second.Dispose();
        Assert.AreEqual(0, wakes); Assert.IsNull(next.TryAcquire());
        a.Dispose(); Assert.AreEqual(1, wakes);
        using var replacement = next.TryAcquire(); Assert.IsNotNull(replacement);
    }
}
