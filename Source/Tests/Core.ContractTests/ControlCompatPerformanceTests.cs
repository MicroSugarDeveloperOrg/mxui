using System.Diagnostics;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>Targeted micro-measurements for the compatibility property/pseudo-class batch. They record time and
/// allocation and guard allocation budgets; they are not window-level acceptance.</summary>
[TestClass, DoNotParallelize]
public class ControlCompatPerformanceTests
{
    private const int Count = 600;

    private static (DrawingScene Scene, DrawingStack Root, List<DrawingButton> Buttons) Create(Action<DrawingButton, int>? configure = null)
    {
        var scene = new DrawingScene(null);
        var root = new DrawingStack();
        scene.Children.Add(root);
        var buttons = new List<DrawingButton>(Count);
        for (var i = 0; i < Count; i++)
        {
            var button = new DrawingButton { Theme = null, Width = 80, Height = 24 };
            configure?.Invoke(button, i);
            root.Children.Add(button); buttons.Add(button);
        }
        scene.Arrange(new Rect(0, 0, 800, 600)); scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty);
        return (scene, root, buttons);
    }

    private static (double Ms, long Bytes) Measure(Action action)
    {
        action(); // warm
        var allocated = GC.GetAllocatedBytesForCurrentThread();
        var watch = Stopwatch.StartNew();
        action();
        watch.Stop();
        return (watch.Elapsed.TotalMilliseconds, GC.GetAllocatedBytesForCurrentThread() - allocated);
    }

    [TestCategory("Performance")]
    [TestMethod]
    public void StyleObservationAndPseudoClassRefreshStayCheap()
    {
        var (scene, _, buttons) = Create();
        using (scene)
        {
            var handlers = new EventHandler[Count];
            for (var i = 0; i < Count; i++) handlers[i] = (_, _) => { };
            var subscribe = Measure(() =>
            {
                for (var i = 0; i < Count; i++) buttons[i].StyleChanged += handlers[i];
                for (var i = 0; i < Count; i++) buttons[i].StyleChanged -= handlers[i];
            });
            Console.WriteLine($"Subscribe/unsubscribe StyleChanged on {Count} buttons: {subscribe.Ms:F3} ms, {subscribe.Bytes} B");
            Assert.IsLessThan(64L * 1024, subscribe.Bytes, "Observation stays lazy: no state snapshot on subscription.");

            var contents = new List<DrawingContentControl>();
            for (var i = 0; i < Count; i++) { var content = new DrawingContentControl(); content.StyleChanged += handlers[i]; contents.Add(content); }
            var refresh = Measure(() =>
            {
                foreach (var content in contents) content.Content = "x";
                foreach (var content in contents) content.Content = null;
            });
            Console.WriteLine($"Toggle :empty on {Count} observed content controls (x2): {refresh.Ms:F3} ms, {refresh.Bytes} B");
            Assert.IsLessThan(8L * 1024 * 1024, refresh.Bytes);
            foreach (var content in contents) content.Dispose();
        }
    }

    [TestCategory("Performance")]
    [TestMethod]
    public void TabIndexNavigationAndDefaultButtonDispatchStayCheap()
    {
        var (baseline, _, baselineButtons) = Create();
        (double Ms, long Bytes) treeOrder;
        using (baseline)
        {
            baselineButtons[0].Focus();
            treeOrder = Measure(() => { for (var i = 0; i < 50; i++) baseline.OnKeyDown(new KeyEventArgs(Key.Tab)); });
            Console.WriteLine($"Baseline: 50 Tab moves across {Count} buttons without TabIndex: {treeOrder.Ms:F3} ms, {treeOrder.Bytes} B");
        }
        var (scene, _, buttons) = Create((button, i) => button.TabIndex = Count - i);
        using (scene)
        {
            buttons[^1].Focus();
            var tab = Measure(() => { for (var i = 0; i < 50; i++) scene.OnKeyDown(new KeyEventArgs(Key.Tab)); });
            Console.WriteLine($"50 Tab moves across {Count} TabIndex-ordered buttons: {tab.Ms:F3} ms, {tab.Bytes} B");
            Assert.IsLessThan(16L * 1024 * 1024, tab.Bytes);
        }
        var clicks = 0;
        var (defaults, _, defaultButtons) = Create((button, i) => { button.IsDefault = i == Count - 1; button.Click += (_, _) => clicks++; });
        using (defaults)
        {
            defaults.Children.OfType<DrawingStack>().Single().Children.Insert(0, new DrawingTextBox { Width = 100, Height = 24 });
            ((DrawingTextBox)defaults.Children.OfType<DrawingStack>().Single().Children[0]).Focus();
            var enter = Measure(() => { for (var i = 0; i < 100; i++) defaults.OnKeyDown(new KeyEventArgs(Key.Return)); });
            Console.WriteLine($"100 unhandled Enter dispatches with one IsDefault among {Count} buttons: {enter.Ms:F3} ms, {enter.Bytes} B");
            Assert.AreEqual(200, clicks, "Warm-up and measured runs each click the default button 100 times.");
            Assert.IsLessThan(4L * 1024 * 1024, enter.Bytes, "Dispatch scans only registered default/cancel buttons, not the tree.");
        }
    }
}
