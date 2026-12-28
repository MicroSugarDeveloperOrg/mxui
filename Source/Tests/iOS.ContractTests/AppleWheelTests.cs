using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MicroSugar.Mxui;

[TestClass]
public sealed class AppleWheelTests
{
    [TestMethod]
    public void ContinuousMotionPreservesDistancesWithPositiveUpAndLeft()
    {
        Assert.AreEqual((1.25, 3.5), AppleWheel.IPadDelta(1.25, 3.5, true));
        Assert.AreEqual((-2.5, -.125), AppleWheel.IPadDelta(-2.5, -.125, true));
    }

    [TestMethod]
    public void DiscreteEventsProduceSignedNotchesWithoutInventingCrossAxisInput()
    {
        Assert.AreEqual((-120d, 0d), AppleWheel.IPadDelta(-12, 0, false));
        Assert.AreEqual((0d, 120d), AppleWheel.IPadDelta(0, 4, false));
        Assert.AreEqual((0d, 0d), AppleWheel.IPadDelta(0, 0, false));
    }
}
