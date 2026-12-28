namespace MicroSugar.Mxui.ContractTests;

/// <summary>Standard platform window settings on the Core window and application.</summary>
[TestClass]
public sealed class PlatformWindowTests
{
    [TestMethod]
    public void CornerPreferenceAndAppIdAreWindowSettings()
    {
        TestAppContext.EnsureInitialized(); // a view needs the application, whatever ran before
        var window = new Window();
        Assert.AreEqual(WindowCornerPreference.Default, window.CornerPreference, "CornerRadius decides by default.");
        window.CornerPreference = WindowCornerPreference.RoundSmall;
        Assert.AreEqual(WindowCornerPreference.RoundSmall, ((IWindowCornerPreference)window).CornerPreference);
        window.CornerPreference = (WindowCornerPreference)9;
        Assert.AreEqual(WindowCornerPreference.RoundSmall, window.CornerPreference, "Invalid values are rejected.");
        window.AppId = "com.example.app";
        Assert.AreEqual("com.example.app", ((IWindowAppId)window).AppId);
    }
}
