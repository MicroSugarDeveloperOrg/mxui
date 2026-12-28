using MicroSugar.Mxui.Rendering.Hosting;
namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class DomRenderConfigurationTests
{
    [TestMethod]
    public void DomIsExplicitAndDoesNotReplaceAnyPixelRoute()
    {
        var settings = new RenderConfiguration();
        settings.Register(Route("software", RenderDrawingMode.Software));
        settings.Register(Route("dom", RenderDrawingMode.Dom));
        Assert.AreEqual("software", settings.Resolve().Key);
        settings.Dom = true; Assert.AreEqual("dom", settings.Resolve().Key);
        settings.Dom = false; Assert.AreEqual("software", settings.Resolve().Key);
    }
    [TestMethod]
    [DataRow(true, false)]
    [DataRow(false, true)]
    [DataRow(true, true)]
    public void DomRejectsImplicitSoftwareGpuCombination(bool gpu, bool skia)
    {
        var settings = new RenderConfiguration { Dom = true, NativeGpu = gpu, Skia = skia };
        settings.Register(Route("dom", RenderDrawingMode.Dom));
        Assert.ThrowsExactly<InvalidOperationException>(() => settings.Resolve());
    }
    [TestMethod]
    public void UnregisteredDomFailsWithoutFallingBackToSoftware()
    {
        var settings = new RenderConfiguration { Dom = true };
        settings.Register(Route("software", RenderDrawingMode.Software));
        Assert.ThrowsExactly<NotSupportedException>(() => settings.Resolve());
    }
    private static RenderBackendRegistration Route(string name, RenderDrawingMode mode)
        => new(name, mode, _ => throw new InvalidOperationException("Registration must not create a native host."));
}
