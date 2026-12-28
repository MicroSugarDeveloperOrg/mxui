using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>Scene message service: timing, keys, limits, focus, theme parts and ownership.</summary>
[TestClass]
public sealed class DrawingMessagesContractTests
{
    private static ThemedSceneHarness Create(MicroSugar.Mxui.Rendering.IDrawingContext drawing)
    {
        var host = new ThemedSceneHarness(drawing, 800, 600);
        host.Scene.IsReducedMotionPreferred = true;
        return host;
    }

    [TestMethod]
    public void TimedMessageIsCenteredPausesOnHoverAndNeverTakesFocus()
    {
        TestSnapshots.Capture(800, 600, drawing =>
        {
            using var host = Create(drawing);
            using var anchor = new DrawingButton { Content = "Background action", Width = 180, Height = 40, Margin = new Thickness(24, 400, 0, 0) };
            host.Scene.Children.Add(anchor);
            host.Render();
            anchor.Focus();
            var api = host.Scene.Messages;
            Assert.AreSame(api, DrawingMessages.For(anchor));

            var message = api.Success("Saved", TimeSpan.FromMilliseconds(100));
            host.Render(50);
            Assert.IsTrue(message.IsOpen);
            Assert.AreSame(anchor, host.Scene.FocusedElement);
            Assert.IsTrue(message.LayoutRect.Width is > 40 and < 400, "The message keeps its natural width.");
            Assert.AreEqual(800, message.LayoutRect.X * 2 + message.LayoutRect.Width, .1, "The message is centered.");

            host.Move(ThemedSceneHarness.Center(message));
            host.Render(200);
            Assert.IsTrue(message.IsOpen, "Hover pauses the timeout.");
            host.Move(new Point(790, 590));
            host.Render(60);
            Assert.IsFalse(message.IsOpen);
            Assert.IsTrue(message.IsDisposed && message.Completion.IsCompleted);
            Assert.AreSame(anchor, host.Scene.FocusedElement);
        });
    }

    [TestMethod]
    public void UpdatingAKeyKeepsTheMessageAndRestartsItsLifetime()
    {
        TestSnapshots.Capture(800, 600, drawing =>
        {
            using var host = Create(drawing);
            var api = host.Scene.Messages;
            var loading = api.Loading("Working…", TimeSpan.Zero, "job");
            var completion = loading.Completion;
            host.Render(10000);
            Assert.IsTrue(loading.IsOpen && !completion.IsCompleted, "Zero duration persists.");
            var root = loading.TemplateRoot;

            var updated = api.Success("Finished", TimeSpan.FromMilliseconds(100), "job");
            Assert.AreSame(loading, updated);
            Assert.AreSame(root, updated.TemplateRoot);
            Assert.AreSame(completion, updated.Completion);
            host.Render(110);
            Assert.IsTrue(completion.IsCompleted && updated.IsDisposed);
            Assert.AreEqual(0, api.Messages.Count);
        });
    }

    [TestMethod]
    public void CountLimitEvictsTheOldestAndKeysCanBeDestroyed()
    {
        TestSnapshots.Capture(800, 600, drawing =>
        {
            using var host = Create(drawing);
            var api = host.Scene.Messages;
            api.MaxCount = 2;
            var first = api.Information("One", TimeSpan.Zero, "one");
            api.Warning("Two", TimeSpan.Zero, "two");
            api.Error("Three", TimeSpan.Zero, "three");
            Assert.IsTrue(first.IsDisposed && first.Completion.IsCompleted);
            Assert.AreEqual(2, api.Messages.Count);
            Assert.IsTrue(api.Destroy("two"));
            Assert.IsFalse(api.Destroy("missing"));
            api.DestroyAll();
            Assert.AreEqual(0, api.Messages.Count);
        });
    }

    [TestMethod]
    public void LoadingIndicatorFollowsReducedMotionAndTemplateReplacement()
    {
        TestSnapshots.Capture(800, 600, drawing =>
        {
            using var host = Create(drawing);
            host.Scene.IsReducedMotionPreferred = false;
            var message = host.Scene.Messages.Loading("Loading", TimeSpan.Zero);
            var spinner = message.TemplateNameScope!.Get<DrawingMessageIndicator>("PART_Icon");
            host.Render();
            Assert.IsTrue(spinner.IsAnimationActive);
            host.Scene.IsReducedMotionPreferred = true;
            Assert.IsFalse(spinner.IsAnimationActive);
            message.Template = new DrawingControlTemplate(_ => new DrawingContentPresenter(), context => context.PresentContent((DrawingContentPresenter)context.Root));
            Assert.IsTrue(spinner.IsDisposed && !spinner.IsAnimationActive);
            Assert.IsTrue(message.IsOpen, "Replacing the template does not close the message.");
        });
    }

    [TestMethod]
    public void ScenesAreIsolatedAndDisposalCompletesPendingMessages()
    {
        TestSnapshots.Capture(800, 600, drawing =>
        {
            using var host = Create(drawing);
            host.Scene.Messages.Success("Other scene", TimeSpan.Zero);
            var scene = new DrawingScene();
            scene.Arrange(new Rect(0, 0, 800, 600));
            scene.OnLoaded();
            scene.Resources[typeof(DrawingMessage)] = new DrawingControlTheme(typeof(DrawingMessage), template: new DrawingControlTemplate(
                _ => new DrawingContentPresenter { Height = 30, Width = 120 }, context => context.PresentContent((DrawingContentPresenter)context.Root)));
            var custom = scene.Messages.Success("Custom template", TimeSpan.Zero);
            Assert.IsInstanceOfType<DrawingContentPresenter>(custom.TemplateRoot, "A third-party template works without Ant Design.");
            host.Scene.Messages.DestroyAll();
            Assert.IsTrue(custom.IsOpen);
            var completion = custom.Completion;
            scene.Dispose();
            Assert.IsTrue(custom.IsDisposed && completion.IsCompleted);
        });
    }

    [TestMethod]
    public void MessagesStackWithoutOverlapAndWrapInANarrowViewport()
    {
        TestSnapshots.Capture(800, 600, drawing =>
        {
            using var host = Create(drawing);
            var api = host.Scene.Messages;
            DrawingMessage[] messages =
            [
                api.Success("操作成功 / Success", TimeSpan.Zero), api.Information("信息提示 / Information", TimeSpan.Zero),
                api.Warning("请检查输入 / Warning", TimeSpan.Zero), api.Error("操作失败 / Error", TimeSpan.Zero), api.Loading("处理中 / Loading", TimeSpan.Zero),
            ];
            foreach (var variant in new[] { ThemeVariant.Light, ThemeVariant.Dark })
            {
                host.Scene.RequestedThemeVariant = variant;
                host.Render();
                host.Render();
                for (var index = 1; index < messages.Length; index++)
                    Assert.IsTrue(messages[index].LayoutRect.Y >= messages[index - 1].LayoutRect.Bottom,
                        $"{variant}: {messages[index - 1].LayoutRect} overlaps {messages[index].LayoutRect}");
            }
            api.DestroyAll();

            var wrapped = api.Information(string.Join(" ", Enumerable.Repeat("A longer message that wraps.", 30)), TimeSpan.Zero);
            host.Resize(240, 500);
            host.Render();
            host.Render();
            Assert.IsTrue(wrapped.LayoutRect.Width <= 208 && wrapped.LayoutRect.Height > 40 && wrapped.LayoutRect.X >= 0, wrapped.LayoutRect.ToString());
        });
    }
}
