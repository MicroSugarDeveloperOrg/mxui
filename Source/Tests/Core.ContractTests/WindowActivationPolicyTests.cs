namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class WindowActivationPolicyTests
{
    [TestMethod]
    public void ShowAndClickActivationDefaultToEnabledAndAreIndependent()
    {
        TestAppContext.EnsureInitialized();
        using var window = new Window();

        Assert.IsTrue(window.ShowActivated);
        Assert.IsTrue(window.CanActivate);

        window.SetValue(Window.ShowActivatedProperty, false);
        Assert.IsFalse(window.ShowActivated);
        Assert.IsTrue(window.CanActivate);

        window.CanActivate = false;
        window.ClearValue(Window.ShowActivatedProperty);
        Assert.IsTrue(window.ShowActivated);
        Assert.IsFalse(window.GetValue(Window.CanActivateProperty));
    }
}
