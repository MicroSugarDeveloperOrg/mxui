namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class GtkThemeStartupTests
{
    [TestMethod]
    public void PortalDecodesItsSpecifiedUnsignedWireValuesAndRetainsUnknownState()
    {
        Assert.AreEqual("default",PortalTheme.PortalColorScheme.Decode(0u));
        Assert.AreEqual("prefer-dark",PortalTheme.PortalColorScheme.Decode(1u));
        Assert.AreEqual("prefer-light",PortalTheme.PortalColorScheme.Decode(2u));
        Assert.IsNull(PortalTheme.PortalColorScheme.Decode(3u));Assert.IsNull(PortalTheme.PortalColorScheme.Decode(1));Assert.IsNull(PortalTheme.PortalColorScheme.Decode(null));
        Assert.AreEqual("prefer-dark",PortalTheme.PortalColorScheme.Decode("prefer-dark"));Assert.IsNull(PortalTheme.PortalColorScheme.Decode("unknown"));
    }
    [TestMethod]
    public void NativeBaselineSupportsNamedDarkVariantsAndExplicitToolkitPreference()
    {
        Assert.AreEqual(SystemTheme.Dark,PlatformPreferences.GtkSystemThemeBaseline.Resolve("Mint-Y-Dark-Aqua",false));
        Assert.AreEqual(SystemTheme.Light,PlatformPreferences.GtkSystemThemeBaseline.Resolve("Adwaita",false));
        Assert.AreEqual(SystemTheme.Dark,PlatformPreferences.GtkSystemThemeBaseline.Resolve("Adwaita",true));
    }
}
