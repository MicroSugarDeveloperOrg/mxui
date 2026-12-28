using MicroSugar.Mxui.Rendering.IndependentGpu;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class WaylandHdrTests
{
    [TestMethod]
    public void HdrRequiresCompleteOutputMetadataAndHeadroomAboveReferenceWhite()
    {
        var state = new WaylandHdrOutputState { ReferenceWhite = 203, PrimaryMaximum = 1000, TargetMaximum = 800 };
        Assert.ThrowsExactly<NotSupportedException>(state.Validate);
        state.Complete = true; state.Validate();
        state.TargetMaximum = 0; state.Validate();
        state.TargetMaximum = 203; Assert.ThrowsExactly<NotSupportedException>(state.Validate);
        state.TargetMaximum = 1000; state.PrimaryMaximum = 0; Assert.ThrowsExactly<NotSupportedException>(state.Validate);
        state.PrimaryMaximum = 1000; state.Changed(); Assert.ThrowsExactly<NotSupportedException>(state.Validate);
        Assert.AreEqual(0u, state.ReferenceWhite); Assert.AreEqual(0u, state.TargetMaximum);
    }
}
