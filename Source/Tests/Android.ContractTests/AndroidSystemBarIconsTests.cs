using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class AndroidSystemBarIconsTests
{
    private static readonly Color White = Color.FromRgb(255, 255, 255), Black = Color.FromRgb(0, 0, 0);

    [TestMethod]
    public void WithoutABarColorTheIconsFollowTheTheme()
    {
        Assert.AreEqual(true, SystemBarIcons.UseDark(null, true, null, lightTheme: true));
        Assert.AreEqual(false, SystemBarIcons.UseDark(null, true, null, lightTheme: false));
    }

    [TestMethod]
    public void AnOpaqueWindowBackgroundCountsMoreThanTheTheme()
    {
        Assert.AreEqual(false, SystemBarIcons.UseDark(null, true, Black, lightTheme: true));
        Assert.AreEqual(true, SystemBarIcons.UseDark(null, true, White, lightTheme: false));
        Assert.AreEqual(true, SystemBarIcons.UseDark(null, true, Color.FromArgb(0, 0, 0, 0), lightTheme: true));
    }

    [TestMethod]
    public void ABarColorDecidesAlone()
    {
        Assert.AreEqual(false, SystemBarIcons.UseDark(Black, true, White, lightTheme: true));
        Assert.AreEqual(true, SystemBarIcons.UseDark(White, false, Black, lightTheme: false));
    }

    [TestMethod]
    public void ClearingTheOverrideRestoresTheBackgroundAndThenTheTheme()
    {
        Assert.AreEqual(true, SystemBarIcons.UseDark(White, true, Black, lightTheme: true));
        Assert.AreEqual(false, SystemBarIcons.UseDark(null, true, Black, lightTheme: true));
        Assert.AreEqual(true, SystemBarIcons.UseDark(null, true, null, lightTheme: true));
        Assert.AreEqual(false, SystemBarIcons.UseDark(null, true, Color.FromArgb(127, 255, 255, 255), lightTheme: false));
        Assert.AreEqual(true, SystemBarIcons.UseDark(null, true, Color.FromArgb(128, 255, 255, 255), lightTheme: false));
    }

    [TestMethod]
    public void BarsThatThePlatformPaintsKeepTheirIcons() =>
        Assert.IsNull(SystemBarIcons.UseDark(null, false, White, lightTheme: true));
}
