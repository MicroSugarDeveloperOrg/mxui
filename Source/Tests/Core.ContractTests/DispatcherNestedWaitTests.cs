using System.Collections.Concurrent;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>A callback that waits, for example for a dialog, does not hold back what the window shows meanwhile.</summary>
[TestClass]
[DoNotParallelize]
public class DispatcherNestedWaitTests
{
    private sealed class LoopDispatcher : MxuiDispatcherBase
    {
        private readonly BlockingCollection<Action> _queue = new();
        public override bool IsInvokeRequired => false;
        protected override void Post(Action action) => _queue.Add(action);
        protected internal override bool CanPushFrame => true;
        protected override void RunFrame(DispatcherFrame frame) { while (frame.Continue) _queue.Take()(); }
    }

    private readonly LoopDispatcher _dispatcher = new();

    /// <summary>Waits like a dialog; <paramref name="meanwhile"/> runs as a message inside the wait.</summary>
    private void Wait(Action meanwhile)
    {
        IMxuiDispatcher dispatcher = _dispatcher; var frame = new DispatcherFrame(); Exception? error = null;
        dispatcher.Post(() => { try { meanwhile(); } catch (Exception caught) { error = caught; } finally { frame.Continue = false; } });
        dispatcher.PushFrame(frame);
        if (error is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(error).Throw();
    }

    private static void Click(DrawingScene scene, DrawingElement target)
    {
        var at = ThemedSceneHarness.Center(target);
        scene.OnPointerPressed(new(PointerPhase.Pressed, PointerDeviceType.Mouse) { X = at.X, Y = at.Y, Button = MouseButton.Left });
        scene.OnPointerReleased(new(PointerPhase.Released, PointerDeviceType.Mouse) { X = at.X, Y = at.Y, Button = MouseButton.Left });
    }

    [TestMethod]
    [Timeout(60000)]
    public void AClickHandlerThatWaitsLetsTheWindowShowChanges()
    {
        TestSnapshots.Capture(400, 300, drawing =>
        {
            using var harness = new ThemedSceneHarness(drawing, 400, 300); var scene = harness.Scene;
            var button = new DrawingButton { Content = "Open", Width = 120, Height = 32 };
            var status = new DrawingTextBlock { Text = "idle", Width = 200, Height = 20 };
            var page = new DrawingStack(); page.Children.Add(button); page.Children.Add(status); scene.Content = page;
            harness.Paint(); harness.Paint(1000);
            var published = 0; scene.Invalidated += (_, _) => published++;
            var before = -1; var during = -1; var after = -1; var painted = false;
            button.Click += (_, _) =>
            {
                published = 0; status.Text = "waiting"; before = published;
                Wait(() =>
                {
                    Assert.IsGreaterThan(0, published, "What the handler changed is published when it starts to wait.");
                    harness.Render(16); painted = true;
                    published = 0; status.Text = "from the wait"; during = published;
                    harness.Render(16);
                });
                published = 0; status.Text = "done"; status.Text = "closed"; after = published;
            };
            Click(scene, button);
            Assert.IsTrue(painted);
            Assert.AreEqual(0, before, "A handler's changes are still collected.");
            Assert.IsGreaterThan(0, during, "A change made during the wait is published at once.");
            Assert.AreEqual(0, after, "The handler collects again after the wait.");
            Assert.AreEqual(1, published, "The end of the handler publishes once.");
            using var plain = scene.BeginUpdate(); published = 0; status.Text = "last"; Assert.AreEqual(0, published);
        });
    }

    [TestMethod]
    [Timeout(60000)]
    public void AWaitInsideAStyleUpdateAppliesStyles()
    {
        TestSnapshots.Capture(400, 300, drawing =>
        {
            using var harness = new ThemedSceneHarness(drawing, 400, 300); var scene = harness.Scene;
            var sheet = new DrawingStyleSheet([new DrawingStyleRule(DrawingStyleSelector.ForClass("wide"), [new DrawingStyleSetter(DrawingElement.WidthProperty, 77d)])]);
            var element = new DrawingButton { Height = 20 }; using var attached = sheet.Attach(element); scene.Content = element; harness.Paint();
            using (DrawingStyles.BeginUpdate())
            {
                element.StyleClasses.Add("wide");
                Assert.AreNotEqual(77d, element.Width);
                Wait(() =>
                {
                    Assert.AreEqual(77d, element.Width, "The styles collected before the wait apply.");
                    element.StyleClasses.Remove("wide"); Assert.AreNotEqual(77d, element.Width, "Styles changed during the wait apply at once.");
                });
                element.StyleClasses.Add("wide");
                Assert.AreNotEqual(77d, element.Width, "The update around the wait collects again.");
            }
            Assert.AreEqual(77d, element.Width);
        });
    }

    [TestMethod]
    [Timeout(60000)]
    public void AWaitInsideASubtreeUpdateRecordsWhatChanged()
    {
        TestSnapshots.Capture(400, 300, drawing =>
        {
            using var harness = new ThemedSceneHarness(drawing, 400, 300); var scene = harness.Scene;
            var item = new DrawingBorder { Width = 40, Height = 20 }; var list = new DrawingStack(); list.Children.Add(item); scene.Content = list;
            harness.Paint(); harness.Paint(1000); Assert.IsFalse(scene.HasPendingDamage);
            using (DrawingUpdates.Begin(list))
            {
                item.Background = Brushes.Red;
                Assert.IsFalse(scene.HasPendingDamage, "Collected for the subtree.");
                Wait(() =>
                {
                    Assert.IsTrue(scene.HasPendingDamage); harness.Render(16); Assert.IsFalse(scene.HasPendingDamage);
                    item.Background = Brushes.Green; Assert.IsTrue(scene.HasPendingDamage); harness.Render(16);
                });
                item.Background = Brushes.Blue; Assert.IsFalse(scene.HasPendingDamage);
            }
            Assert.IsTrue(scene.HasPendingDamage);
        });
    }

    [TestMethod]
    [Timeout(60000)]
    public void AWaitInLoadedOrSizeChangedLeavesTheSceneUsable()
    {
        TestSnapshots.Capture(400, 300, drawing =>
        {
            using var harness = new ThemedSceneHarness(drawing, 400, 300); var scene = harness.Scene; var waits = new List<string>();
            var text = new DrawingTextBlock { Text = "page" }; var page = new DrawingBorder { Child = text };
            page.Loaded += (_, _) => Wait(() => { harness.Render(16); waits.Add("loaded"); });
            scene.Content = page; harness.Render(16);
            CollectionAssert.AreEqual(new[] { "loaded" }, waits);
            page.SizeChanged += (_, _) => Wait(() => { text.Text += "."; waits.Add("size"); });
            harness.Resize(300, 200); harness.Render(16);
            CollectionAssert.AreEqual(new[] { "loaded", "size" }, waits);
            Assert.AreEqual(300d, page.LayoutRect.Width);
            var published = 0; scene.Invalidated += (_, _) => published++; text.Text = "after"; Assert.IsGreaterThan(0, published, "No update stays open.");
        });
    }

    [TestMethod]
    [Timeout(60000)]
    public void AWaitWhileAFrameIsDrawnExplainsWhatToDo()
    {
        TestSnapshots.Capture(400, 300, drawing =>
        {
            using var harness = new ThemedSceneHarness(drawing, 400, 300); var scene = harness.Scene; Exception? error = null;
            var item = new DrawingBorder { Width = 40, Height = 20 }; var list = new DrawingStack(); list.Children.Add(item); scene.Content = list; harness.Paint();
            item.SizeChanged += (_, _) => { try { Wait(() => { }); } catch (Exception caught) { error = caught; } };
            item.Height = 30; harness.Render(16);
            Assert.IsInstanceOfType<InvalidOperationException>(error); StringAssert.Contains(error!.Message, "Post");
            Assert.AreEqual(30d, item.LayoutRect.Height, "The frame completes.");
        });
    }

    [TestMethod]
    [Timeout(60000)]
    public void AnimatedPositionsAreSampledAgainDuringAndAfterAWait()
    {
        var owner = new object(); var value = 1;
        using (DrawingPresentationScope.Enter())
        {
            Assert.AreEqual(1, DrawingPresentationScope.SampleValue(owner, () => value)); value = 2;
            Assert.AreEqual(1, DrawingPresentationScope.SampleValue(owner, () => value));
            using (new DrawingScene((IMxuiApplication?)null)) { }
            Wait(() => Assert.AreEqual(2, DrawingPresentationScope.SampleValue(owner, () => value))); value = 3;
            Assert.AreEqual(3, DrawingPresentationScope.SampleValue(owner, () => value));
        }
    }
}
