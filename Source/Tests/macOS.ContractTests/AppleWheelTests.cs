using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MicroSugar.Mxui;

[TestClass]
public sealed class AppleWheelTests
{
    [TestMethod]
    [DataRow(0d, 0d)]
    [DataRow(.125, 40d)]
    [DataRow(-.5, -40d)]
    [DataRow(3d, 120d)]
    [DataRow(-4.5, -180d)]
    public void MouseUsesLineUnitsWhilePreciseDistancesPassThrough(double input, double wheel)
    {
        Assert.AreEqual(wheel, AppleWheel.MacDelta(input, false));
        Assert.AreEqual(input, AppleWheel.MacDelta(input, true));
    }
}
