using MicroSugar.Mxui.Rendering.NativeWindows;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>C325: when the compositor clock is unavailable or failing, raise Windows timer
/// resolution to 1 ms only while frames are active and always restore it cleanly.</summary>
[TestClass]
public sealed class WindowsTimerResolutionTests
{
    [TestMethod]
    public void AvailableCompositorClockNeverRaisesAndProbesOncePerStart()
    {
        var begins = 0; var ends = 0; var probes = 0;
        var resolution = new WindowsTimerResolution(() => begins++, () => ends++);
        using var controller = new WindowsTimerResolution.FallbackController(() => { probes++; return true; }, resolution);

        controller.SetActive(true);
        controller.SetActive(true); // Does not re-probe while active.
        Assert.AreEqual(1, probes);
        controller.SetActive(false);

        controller.SetActive(true);
        controller.SetActive(true);
        Assert.AreEqual(2, probes);
        controller.SetActive(false);

        Assert.AreEqual(0, begins);
        Assert.AreEqual(0, ends);
        Assert.IsFalse(resolution.IsRaised);
    }

    [TestMethod]
    public void UnavailableCompositorClockRaisesOnStartRestoresOnStopAndProbesOncePerStart()
    {
        var begins = 0; var ends = 0; var probes = 0;
        var resolution = new WindowsTimerResolution(() => begins++, () => ends++);
        using var controller = new WindowsTimerResolution.FallbackController(() => { probes++; return false; }, resolution);

        controller.SetActive(true);
        Assert.AreEqual(1, probes);
        Assert.AreEqual(1, begins);
        Assert.AreEqual(0, ends);
        Assert.IsTrue(resolution.IsRaised);

        // Does not re-probe or double-acquire while already active.
        controller.SetActive(true);
        Assert.AreEqual(1, probes);
        Assert.AreEqual(1, begins);

        controller.SetActive(false);
        Assert.AreEqual(1, ends);
        Assert.IsFalse(resolution.IsRaised);

        // Next start re-probes (so display or RDP changes take effect).
        controller.SetActive(true);
        Assert.AreEqual(2, probes);
        Assert.AreEqual(2, begins);

        controller.Dispose();
        Assert.AreEqual(2, ends);
        Assert.IsFalse(resolution.IsRaised);
    }

    [TestMethod]
    public void DisplayClockChangesTakeEffectOnNextAnimationStart()
    {
        var begins = 0; var ends = 0; var available = true;
        var resolution = new WindowsTimerResolution(() => begins++, () => ends++);
        using var controller = new WindowsTimerResolution.FallbackController(() => available, resolution);

        controller.SetActive(true);
        Assert.AreEqual(0, begins);
        controller.SetActive(false);

        available = false;
        controller.SetActive(true);
        Assert.AreEqual(1, begins);
        Assert.IsTrue(resolution.IsRaised);
        controller.SetActive(false);
        Assert.AreEqual(1, ends);

        available = true;
        controller.SetActive(true);
        Assert.AreEqual(1, begins);
        Assert.IsFalse(resolution.IsRaised);
        controller.SetActive(false);
        Assert.AreEqual(1, ends);
    }

    [TestMethod]
    public void TwoWindowsShareOneRaiseAndOnlyTheLastStopRestores()
    {
        var begins = 0; var ends = 0;
        var resolution = new WindowsTimerResolution(() => begins++, () => ends++);
        using var window1 = new WindowsTimerResolution.FallbackController(() => false, resolution);
        using var window2 = new WindowsTimerResolution.FallbackController(() => false, resolution);

        window1.SetActive(true);
        window2.SetActive(true);
        Assert.AreEqual(1, begins);
        Assert.AreEqual(0, ends);
        Assert.AreEqual(2, resolution.ActiveCount);

        window1.SetActive(false);
        Assert.AreEqual(0, ends);
        Assert.AreEqual(1, resolution.ActiveCount);
        Assert.IsTrue(resolution.IsRaised);

        window2.Dispose();
        Assert.AreEqual(1, ends);
        Assert.AreEqual(0, resolution.ActiveCount);
        Assert.IsFalse(resolution.IsRaised);
    }

    [TestMethod]
    public void ErrorOrReleaseAllRestoresAndStaysBalanced()
    {
        var begins = 0; var ends = 0;
        var resolution = new WindowsTimerResolution(() => begins++, () => ends++);
        using var window = new WindowsTimerResolution.FallbackController(() => false, resolution);

        window.SetActive(true);
        Assert.AreEqual(1, begins);
        window.Dispose();
        window.Dispose();
        Assert.AreEqual(1, ends);
        Assert.AreEqual(0, resolution.ActiveCount);

        // Process-exit fallback also stays balanced.
        using var w1 = new WindowsTimerResolution.Scope(resolution);
        using var w2 = new WindowsTimerResolution.Scope(resolution);
        w1.SetActive(true);
        w2.SetActive(true);
        resolution.ReleaseAll();
        resolution.ReleaseAll();
        Assert.AreEqual(2, ends);
        Assert.IsFalse(resolution.IsRaised);
    }
}
