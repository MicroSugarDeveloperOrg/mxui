using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class RenderSurfaceResourceStateTests
{
    [TestMethod]
    public void RotationPublishesLogicalAndBufferSizesWithoutRetiringLiveResources()
    {
        var state = new RenderSurfaceResourceState();
        Assert.IsTrue(state.Update(new(new Size(411, 627), 1080, 1647, 2.625, 1), true));
        var generation = state.Info.Generation;
        Assert.IsTrue(state.Update(new(new Size(731, 307), 1080, 1647, 2.625, 1), true));
        Assert.AreEqual(generation, state.Info.Generation);
        Assert.IsTrue(state.Update(new(new Size(731, 307), 1920, 807, 2.625, 1), true));
        Assert.AreEqual(generation, state.Info.Generation);
        Assert.AreEqual(new Size(731, 307), state.Info.LogicalSize);
        Assert.AreEqual(1920, state.Info.PixelWidth);
        Assert.AreEqual(807, state.Info.PixelHeight);
        var unchanged = state.Info;
        Assert.IsFalse(state.Update(new(new Size(731, 307), 1920, 807, 2.625, 1), true));
        Assert.AreSame(unchanged, state.Info);
    }

    [TestMethod]
    public void NativeReplacementAvailabilityAndExplicitRetryStillRetireResources()
    {
        var state = new RenderSurfaceResourceState();
        var info = new RenderSurfaceInfo(new Size(731, 307), 1920, 807, 2.625, 1);
        state.Update(info, true);
        var generation = state.Info.Generation;
        Assert.IsTrue(state.Update(info, false));
        Assert.AreEqual(++generation, state.Info.Generation);
        Assert.IsTrue(state.Update(info, true));
        Assert.AreEqual(++generation, state.Info.Generation);
        Assert.IsTrue(state.Update(new(info.LogicalSize, 1920, 807, 2.625, 2), true));
        Assert.AreEqual(++generation, state.Info.Generation);
        Assert.IsTrue(state.Update(new(info.LogicalSize, 1920, 807, 2.625, 2), true, invalidate: true));
        Assert.AreEqual(++generation, state.Info.Generation);
    }

    [TestMethod]
    public void DensityChangeInvalidatesMetricsEvenWhenTheLogicalSizeIsStable()
    {
        var state = new RenderSurfaceResourceState();
        state.Update(new(new Size(100, 80), 200, 160, 2, 2, 7), true);
        var generation = state.Info.Generation;
        Assert.IsTrue(state.Update(new(new Size(100, 80), 300, 200, 3, 2.5, 7), true));
        Assert.AreEqual(generation + 1, state.Info.Generation);
        Assert.AreEqual(3d, state.Info.ScaleX);
        Assert.AreEqual(2.5, state.Info.ScaleY);
    }
}
