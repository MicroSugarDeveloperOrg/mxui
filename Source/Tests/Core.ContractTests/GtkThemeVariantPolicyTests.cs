using MicroSugar.Mxui.PlatformPreferences;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class GtkThemeVariantPolicyTests
{
    [TestMethod]
    public void FixedVariantNamesChooseInstalledCounterpartsWithoutLosingTheThemeFamily()
    {
        var installed = new HashSet<string> { "Mint-Y-Aqua", "Mint-Y-Dark-Aqua", "adw-gtk3", "adw-gtk3-dark", "Example-Light", "Example-Dark" };
        bool NoVariant(string _) => false;
        Assert.AreEqual("Mint-Y-Aqua", GtkThemeVariantPolicy.Select("Mint-Y-Dark-Aqua", false, installed.Contains, NoVariant));
        Assert.AreEqual("Mint-Y-Dark-Aqua", GtkThemeVariantPolicy.Select("Mint-Y-Aqua", true, installed.Contains, NoVariant));
        Assert.AreEqual("adw-gtk3", GtkThemeVariantPolicy.Select("adw-gtk3-dark", false, installed.Contains, NoVariant));
        Assert.AreEqual("adw-gtk3-dark", GtkThemeVariantPolicy.Select("adw-gtk3", true, installed.Contains, NoVariant));
        Assert.AreEqual("Example-Dark", GtkThemeVariantPolicy.Select("Example-Light", true, installed.Contains, NoVariant));
    }

    [TestMethod]
    public void BundledAndInPlaceVariantsStaySelectedAndUnavailableCounterpartsUseGtkBuiltInTheme()
    {
        Assert.AreEqual("Adwaita", GtkThemeVariantPolicy.Select("Adwaita", true, _ => false, _ => false));
        Assert.AreEqual("UserTheme", GtkThemeVariantPolicy.Select("UserTheme", true, _ => false, _ => true));
        Assert.AreEqual("UserTheme", GtkThemeVariantPolicy.Select("UserTheme", false, _ => false, _ => false));
        Assert.AreEqual("Adwaita", GtkThemeVariantPolicy.Select("DarkOnly-dark", false, _ => false, _ => false));
        Assert.AreEqual("Adwaita", GtkThemeVariantPolicy.Select("LightOnly-Light", true, name => name == "LightOnly", _ => false));
        Assert.IsFalse(GtkThemeVariantPolicy.ThemeFileExists("../../outside", 3, "gtk.css"));
    }

    [TestMethod]
    public void ReturningToSystemWithoutAPortalRestoresGtkSettingsAndDisposeRetiresUpdates()
    {
        var previous = MxuiApplication.SharedApplication; MxuiApplication.SharedApplication = null!;
        var app = TestAppContext.EnsureInitialized(); app.AttachSystemThemeProvider(null);
        var name = "Original"; var dark = true; var writes = 0;
        try
        {
            using var session = new GtkNativeThemeSession(app,3,()=>name,()=>dark,(value,preferDark)=>{ name=value;dark=preferDark;writes++; });
            app.RequestedThemeVariant = ThemeVariant.Light; Assert.IsFalse(dark);
            app.RequestedThemeVariant = ThemeVariant.Default; Assert.AreEqual("Original",name);Assert.IsTrue(dark);
            name="DesktopChanged";dark=false;session.SettingsChanged();
            app.RequestedThemeVariant = ThemeVariant.Dark; Assert.IsTrue(dark);
            app.RequestedThemeVariant = ThemeVariant.Default; Assert.AreEqual("DesktopChanged",name);Assert.IsFalse(dark);
            session.Dispose();var count=writes;app.RequestedThemeVariant=ThemeVariant.Light;Assert.AreEqual(count,writes);
        }
        finally { MxuiApplication.SharedApplication=previous; }
    }
}
