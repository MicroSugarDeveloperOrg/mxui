extern alias WinUIBridge;

namespace MicroSugar.Mxui.Rendering.Win2D.Tests;

/// <summary>The WinUI bridge compiles its own copy of the Win2D session. A part missing from its file list would silently
/// take a capability away from the default drawing mode, as happened with projections and cached layers.</summary>
[TestClass]
public sealed class WinUIDrawingCapabilityTests
{
    [TestMethod]
    public void TheDefaultDrawingModeHasEveryCapabilityOfTheSharedSession()
    {
        static string[] Contracts(Type type) => type.GetInterfaces().Select(contract => contract.FullName!).Order().ToArray();
        var shared = Contracts(typeof(Win2DRasterDrawingSession));
        CollectionAssert.Contains(shared, typeof(ICachedLayerDrawingContext).FullName);
        CollectionAssert.AreEqual(shared, Contracts(typeof(WinUIBridge::MicroSugar.Mxui.Rendering.Win2D.Win2DRasterDrawingSession)));
    }
}
