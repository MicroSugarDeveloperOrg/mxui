namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class WindowLayoutUpdateTests
{
    private sealed class Content : Border
    {
        internal readonly List<Size> Allocations = new();
        protected override void ArrangeOverride(Size size) => Allocations.Add(size);
    }

    [TestMethod]
    public void NativeClientMetricsPublishOneFinalAllocationAndKeepNotificationsSynchronous()
    {
        TestAppContext.EnsureInitialized();
        using var content = new Content();
        using var window = new Window { Content = content, ClientWidth = 800, ClientHeight = 600 };
        content.Allocations.Clear();
        window.ClientWidth = 900; window.ClientHeight = 700;
        Assert.AreEqual(2, content.Allocations.Count, "Separate metrics cause two synchronous layouts without the native update scope.");
        content.Allocations.Clear();
        var notifications = new List<string>();
        window.PropertyChanged += (_, args) =>
        { if (args.PropertyName is nameof(Window.ClientWidth) or nameof(Window.ClientHeight)) notifications.Add(args.PropertyName); };
        var scope = WindowLayout.BeginUpdate(window)!;
        using (scope)
        {
            window.ClientWidth = 1000; window.ClientHeight = 800;
            CollectionAssert.AreEqual(new[] { nameof(Window.ClientWidth), nameof(Window.ClientHeight) }, notifications);
            Assert.AreEqual(0, content.Allocations.Count);
        }
        scope.Dispose();
        CollectionAssert.AreEqual(new[] { new Size(1000, 800) }, content.Allocations);
    }
}
