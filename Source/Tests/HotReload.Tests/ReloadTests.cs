using System.Collections.Concurrent;
using System.Diagnostics;
using MicroSugar.Mxui;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.HotReload;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace HotReloadTests;

[TestClass]
public sealed partial class ReloadTests
{
    private sealed class Dispatcher : IMxuiDispatcher, IDisposable
    {
        private readonly BlockingCollection<Action> _queue = new();
        private readonly Thread _thread;
        internal Dispatcher()
        {
            _thread = new(() => { foreach (var action in _queue.GetConsumingEnumerable()) action(); }) { IsBackground = true };
            _thread.Start();
        }
        public bool IsInvokeRequired => Environment.CurrentManagedThreadId != _thread.ManagedThreadId;
        public void Invoke(Action action) { if (!IsInvokeRequired) action(); else _queue.Add(action); }
        public Task InvokeAsync(Action action, CancellationToken token = default) => InvokeAsync(() => { action(); return true; }, token);
        public Task<T> InvokeAsync<T>(Func<T> action, CancellationToken token = default)
        {
            var completion = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
            Invoke(() => { try { token.ThrowIfCancellationRequested(); completion.SetResult(action()); } catch (Exception error) { completion.SetException(error); } });
            return completion.Task;
        }
        public Task<T> InvokeAsync<T>(Func<Task<T>> action, CancellationToken token = default)
        {
            var completion = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
            Invoke(async () => { try { token.ThrowIfCancellationRequested(); completion.SetResult(await action()); } catch (Exception error) { completion.SetException(error); } });
            return completion.Task;
        }
        public void Dispose() { _queue.CompleteAdding(); _thread.Join(); _queue.Dispose(); }
    }

    private static DrawingPanel Page(string text, out DrawingTextBox editor, out DrawingScrollViewer scroll)
    {
        editor = new() { StyleId = "editor", Text = text, Height = 40 };
        var content = new DrawingStack();
        content.Children.Add(editor);
        content.Children.Add(new DrawingBorder { Height = 3000 });
        scroll = new() { StyleId = "scroll", Content = content, Height = 200 };
        var root = new DrawingStack(); root.Children.Add(scroll); return root;
    }
    private static HotReloadResult Refresh(HotReloadService service)
    {
        var result = service.ReloadAsync().GetAwaiter().GetResult();
        Assert.IsTrue(result.Succeeded, string.Join("\n", result.Failures.Select(failure => failure.Error.ToString())));
        return result;
    }

    [TestMethod]
    public async Task ReplacementPreservesEditedTextReverseSelectionFocusAndScrollWithoutNativeActivation()
    {
        using var dispatcher = new Dispatcher();
        await dispatcher.InvokeAsync(() =>
        {
            using var scene = new DrawingScene(null);
            using var service = new HotReloadService(dispatcher);
            var host = new DrawingDecorator(); scene.Children.Add(host);
            DrawingTextBox editor = null!; DrawingScrollViewer scroll = null!;
            using var view = service.RegisterView("page", host, () => Page("initial", out editor, out scroll));
            using var tracked = service.TrackScene(scene);
            scene.Arrange(new Rect(0, 0, 500, 300)); host.Measure(500, 300); host.Arrange(new Rect(0, 0, 500, 300)); scene.UpdateLayout();
            editor.Text = "user edited"; Assert.IsTrue(editor.SetSemanticSelection(9, 2));
            Assert.IsTrue(scene.RestoreLogicalFocus(editor));
            var nativeFocusRequests = 0; scene.FocusRequested += (_, _) => nativeFocusRequests++;
            scroll.ScrollTo(500); var offset = scroll.VerticalOffset;
            var old = host.Child; var oldEditor = editor;
            Refresh(service);
            Assert.IsTrue(old!.IsDisposed); Assert.IsTrue(oldEditor.IsDisposed);
            Assert.AreEqual("user edited", editor.Text); Assert.AreEqual(2, editor.SemanticTextState.Caret);
            Assert.AreEqual(9, editor.Selection.End); Assert.AreSame(editor, scene.FocusedElement);
            Assert.AreEqual(offset, scroll.VerticalOffset); Assert.IsTrue(offset > 0);
            Assert.AreEqual(0, nativeFocusRequests);
            // A second reload must retain the original factory default baseline, not the restored edit.
            Refresh(service); Assert.AreEqual("user edited", editor.Text);
        });
    }

    [TestMethod]
    public async Task UneditedMarkupDefaultsUpdateAndFactoryFailureKeepsLastGoodView()
    {
        using var dispatcher = new Dispatcher();
        await dispatcher.InvokeAsync(() =>
        {
            using var scene = new DrawingScene(null);
            using var service = new HotReloadService(dispatcher);
            var host = new DrawingDecorator(); scene.Children.Add(host);
            var value = "old"; var fail = false;
            DrawingTextBox editor = null!;
            using var view = service.RegisterView("page", host, () => fail ? throw new InvalidOperationException("bad factory") : Page(value, out editor, out _));
            using var tracked = service.TrackScene(scene);
            value = "new"; Refresh(service); Assert.AreEqual("new", editor.Text);
            var good = host.Child; fail = true;
            var failed = service.ReloadAsync().GetAwaiter().GetResult();
            Assert.IsFalse(failed.Succeeded); Assert.AreSame(good, host.Child); Assert.IsFalse(good!.IsDisposed);
            fail = false; value = "recovered"; Refresh(service); Assert.AreEqual("recovered", editor.Text);
        });
    }

    [TestMethod]
    public async Task ReusedCurrentViewIsRejectedWithoutDisposal()
    {
        using var dispatcher = new Dispatcher();
        await dispatcher.InvokeAsync(() =>
        {
            using var scene = new DrawingScene(null); using var service = new HotReloadService(dispatcher);
            var root = new DrawingTextBlock(); var host = new DrawingDecorator { Child = root }; scene.Children.Add(host);
            using var registration = service.RegisterView("page", host, () => root);
            using var tracked = service.TrackScene(scene);
            Assert.IsFalse(service.ReloadAsync().GetAwaiter().GetResult().Succeeded);
            Assert.AreSame(root, host.Child); Assert.IsFalse(root.IsDisposed);
        });
    }

    [TestMethod]
    public async Task ReadOnlySelectionAndRichTextFormattingSurviveReplacementButPasswordsDoNotTransfer()
    {
        using var dispatcher = new Dispatcher();
        await dispatcher.InvokeAsync(() =>
        {
            using var scene = new DrawingScene(null); using var service = new HotReloadService(dispatcher);
            var host = new DrawingDecorator(); scene.Children.Add(host);
            DrawingTextBlock label = null!; DrawingTextBox password = null!; DrawingTextBox rich = null!;
            using var view = service.RegisterView("page", host, () =>
            {
                var root = new DrawingStack();
                label = new() { StyleId = "label", Text = "read only text", IsSelectable = true };
                password = new() { StyleId = "password", IsPassword = true, Text = "" };
                rich = new() { StyleId = "rich", RichText = RichTextDocument.FromText("rich") };
                root.Children.Add(label); root.Children.Add(password); root.Children.Add(rich); return root;
            });
            using var tracked = service.TrackScene(scene);
            Assert.IsTrue(label.SetSemanticSelection(2, 7)); password.Text = "secret";
            rich.SetSemanticSelection(0, 4); rich.ApplySelectionStyle(new(Color: new Color(255, 0, 0, 255)));
            var document = rich.RichText;
            Refresh(service);
            Assert.AreEqual(2, label.Selection.Start); Assert.AreEqual(7, label.Selection.End);
            Assert.AreEqual("", password.Text); Assert.AreSame(document, rich.RichText);
        });
    }

    private sealed class Style(int version) : IDrawingStyle
    {
        internal int Version => version;
        public DrawingResourceDictionary? Resources => null;
        public IDisposable Attach(IDrawingElement root, bool applicationScope = false, int scopeDepth = 0) => new Noop();
    }
    private sealed class Noop : IDisposable { public void Dispose() { } }

    [TestMethod]
    public async Task StylesAndMergedResourcesReplaceOnlyRegisteredSlotsAndRespectLocalOverrides()
    {
        using var dispatcher = new Dispatcher();
        await dispatcher.InvokeAsync(() =>
        {
            using var service = new HotReloadService(dispatcher);
            var styles = new DrawingStyleCollection { new Style(-1) };
            var resources = new DrawingResourceDictionary { ["accent"] = "user" };
            var version = 0;
            using var style = service.RegisterStyles("style", styles, () => new Style(version));
            using var resource = service.RegisterResources("resources", resources, () => new DrawingResourceDictionary { ["accent"] = version });
            version++; Refresh(service);
            Assert.AreEqual(-1, ((Style)styles[0]).Version); Assert.AreEqual(1, ((Style)styles[1]).Version);
            Assert.AreEqual("user", resources["accent"]); Assert.AreEqual(1, resources.MergedDictionaries[0]["accent"]);
            Assert.ThrowsExactly<InvalidOperationException>(() => service.RegisterStyles("style", styles, () => new Style(99)));
            Assert.HasCount(2, styles);
        });
    }

    [TestMethod]
    public async Task SameTemplateFactoryRebuildsAndRetiresOldOwnedParts()
    {
        using var dispatcher = new Dispatcher();
        await dispatcher.InvokeAsync(() =>
        {
            using var scene = new DrawingScene(null); using var service = new HotReloadService(dispatcher);
            var text = "old";
            var control = new DrawingTemplatedControl { Template = new DrawingControlTemplate(_ => new DrawingTextBlock { Text = text }) };
            scene.Children.Add(control); using var tracked = service.TrackScene(scene);
            var old = control.TemplateRoot; text = "new";
            Refresh(service); Assert.IsTrue(old!.IsDisposed);
            Assert.AreEqual("new", ((DrawingTextBlock)control.TemplateRoot!).Text);
        });
    }

    private sealed class ComposingLabel : DrawingTextBlock, ITextEditingStateSource
    {
        internal bool Composing = true;
        public TextEditingState EditingState => new("abc", new(0, 0), 0, Composing ? new TextSelection(0, 1) : null);
    }

    [TestMethod]
    public async Task ActiveCompositionDefersUpdatesAndCancellationOrDisposeStopsWaiting()
    {
        using var dispatcher = new Dispatcher();
        HotReloadService service = null!; DrawingScene scene = null!; ComposingLabel editor = null!;
        var updates = 0;
        await dispatcher.InvokeAsync(() =>
        {
            scene = new(null); editor = new(); scene.Children.Add(editor);
            service = new(dispatcher); service.TrackScene(scene); service.RegisterUpdate("count", () => updates++);
        });
        try
        {
            using var cancellation = new CancellationTokenSource();
            var pending = service.ReloadAsync(cancellation.Token); await Task.Delay(160);
            Assert.AreEqual(0, updates); Assert.IsFalse(pending.IsCompleted);
            await dispatcher.InvokeAsync(() => editor.Composing = false);
            Assert.IsTrue((await pending.WaitAsync(TimeSpan.FromSeconds(5))).Succeeded); Assert.AreEqual(1, updates);
            await dispatcher.InvokeAsync(() => editor.Composing = true);
            var cancelled = service.ReloadAsync(cancellation.Token); cancellation.Cancel();
            await Assert.ThrowsAsync<OperationCanceledException>(async () => await cancelled);
            var disposed = service.ReloadAsync(); await dispatcher.InvokeAsync(service.Dispose);
            await Assert.ThrowsAsync<OperationCanceledException>(async () => await disposed);
        }
        finally { await dispatcher.InvokeAsync(() => { service.Dispose(); scene.Dispose(); }); }
    }

    [TestMethod]
    public async Task BurstMetadataUpdatesCoalesceAndOwnerDisposalUnregisters()
    {
        using var dispatcher = new Dispatcher();
        HotReloadService service = null!; DrawingDecorator host = null!;
        var updates = 0;
        await dispatcher.InvokeAsync(() =>
        {
            service = new(dispatcher, new() { Debounce = TimeSpan.FromMilliseconds(50) });
            host = new(); service.RegisterView("owned", host, () => { updates++; return new DrawingBorder(); });
        });
        try
        {
            for (var i = 0; i < 20; i++) HotReloadMetadataUpdateHandler.UpdateApplication(null);
            await Task.Delay(250);
            await dispatcher.InvokeAsync(() =>
            {
                Assert.AreEqual(2, updates); host.Dispose();
                Refresh(service); Assert.AreEqual(2, updates);
            });
        }
        finally { await dispatcher.InvokeAsync(service.Dispose); }
    }

    [TestMethod]
    public async Task MetadataChangesDuringCompositionProduceOnlyOneLatestRebuild()
    {
        using var dispatcher = new Dispatcher();
        HotReloadService service = null!; DrawingScene scene = null!; ComposingLabel composing = null!;
        var updates = 0;
        var applied = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await dispatcher.InvokeAsync(() =>
        {
            service = new(dispatcher, new() { Debounce = TimeSpan.FromMilliseconds(5) });
            scene = new(null); composing = new(); scene.Children.Add(composing);
            service.TrackScene(scene); service.RegisterUpdate("count", () => updates++);
            service.Reloaded += (_, _) => applied.TrySetResult();
        });
        try
        {
            for (var index = 0; index < 8; index++)
            {
                HotReloadMetadataUpdateHandler.UpdateApplication(null);
                await Task.Delay(25);
            }
            Assert.AreEqual(0, updates);
            await dispatcher.InvokeAsync(() => composing.Composing = false);
            await applied.Task.WaitAsync(TimeSpan.FromSeconds(5));
            await Task.Delay(150);
            Assert.AreEqual(1, updates);
        }
        finally { await dispatcher.InvokeAsync(() => { service.Dispose(); scene.Dispose(); }); }
    }

    private sealed class NotificationFailureHost : DrawingDecorator
    {
        internal bool Fail;
        protected override void OnChildChanged()
        {
            base.OnChildChanged();
            if (Fail) throw new InvalidOperationException("user notification after commit");
        }
    }

    [TestMethod]
    public async Task CommittedReplacementStillRetiresPredecessorWhenUserNotificationFails()
    {
        using var dispatcher = new Dispatcher();
        await dispatcher.InvokeAsync(() =>
        {
            using var scene = new DrawingScene(null); using var service = new HotReloadService(dispatcher);
            var host = new NotificationFailureHost(); scene.Children.Add(host);
            using var registration = service.RegisterView("view", host, () => new DrawingBorder());
            using var tracked = service.TrackScene(scene);
            var old = host.Child!; host.Fail = true;
            Assert.IsFalse(service.ReloadAsync().GetAwaiter().GetResult().Succeeded);
            Assert.IsTrue(old.IsDisposed); Assert.IsFalse(host.Child!.IsDisposed);
            var failed = host.Child; host.Fail = false; Refresh(service);
            Assert.IsTrue(failed.IsDisposed); Assert.IsFalse(host.Child!.IsDisposed);
        });
    }

    private sealed class TextModel { public string Text { get; set; } = "new bound value"; }

    [TestMethod]
    public async Task NewBindingsWinOverUnboundEditorSnapshot()
    {
        using var dispatcher = new Dispatcher();
        await dispatcher.InvokeAsync(() =>
        {
            using var scene = new DrawingScene(null); using var service = new HotReloadService(dispatcher);
            var host = new DrawingDecorator(); scene.Children.Add(host);
            var model = new TextModel(); var bind = false;
            using var registration = service.RegisterView("editor", host, () =>
            {
                var box = new DrawingTextBox { StyleId = "editor", Text = "initial" };
                if (bind) box.SetBinding(DrawingTextBox.TextProperty,
                    new MicroSugar.Mxui.Data.TypedBinding<TextModel, string>(model, static source => source.Text, nameof(TextModel.Text)));
                return box;
            });
            using var tracked = service.TrackScene(scene);
            ((DrawingTextBox)host.Child!).Text = "unbound user edit"; bind = true;
            Refresh(service);
            Assert.AreEqual(model.Text, ((DrawingTextBox)host.Child!).Text);
            Assert.IsNotNull(((DrawingTextBox)host.Child!).GetBindingInfo(DrawingTextBox.TextProperty));
        });
    }

    [TestMethod]
    public async Task DuplicateStateKeysNeverMoveAnEditToTheWrongControl()
    {
        using var dispatcher = new Dispatcher();
        await dispatcher.InvokeAsync(() =>
        {
            using var scene = new DrawingScene(null); using var service = new HotReloadService(dispatcher);
            var host = new DrawingDecorator(); scene.Children.Add(host);
            using var registration = service.RegisterView("page", host, () =>
            {
                var root = new DrawingStack();
                root.Children.Add(new DrawingTextBox { StyleId = "duplicate", Text = "first default" });
                root.Children.Add(new DrawingTextBox { StyleId = "duplicate", Text = "second default" });
                return root;
            });
            using var tracked = service.TrackScene(scene);
            var first = (DrawingTextBox)((IDrawingContainer)host.Child!).Children[0];
            first.Text = "private edit"; scene.RestoreLogicalFocus(first);
            Refresh(service);
            Assert.AreEqual("first default", ((DrawingTextBox)((IDrawingContainer)host.Child!).Children[0]).Text);
            Assert.AreEqual("second default", ((DrawingTextBox)((IDrawingContainer)host.Child!).Children[1]).Text);
        });
    }

    [TestMethod]
    public async Task MountedDeferredScrollRestoreRespectsNewUserScrollBeforeNextFrame()
    {
        using var dispatcher = new Dispatcher();
        await dispatcher.InvokeAsync(() =>
        {
            using var scene = new DrawingScene(null); using var service = new HotReloadService(dispatcher);
            var host = new DrawingDecorator(); scene.Children.Add(host);
            DrawingScrollViewer scroll = null!;
            using var registration = service.RegisterView("page", host, () => Page("initial", out _, out scroll));
            using var tracked = service.TrackScene(scene);
            scene.OnLoaded(); scene.Arrange(new Rect(0, 0, 500, 300));
            host.Measure(500, 300); host.Arrange(new Rect(0, 0, 500, 300)); scene.UpdateLayout();
            scroll.ScrollTo(500); Refresh(service); Assert.AreEqual(500d, scroll.VerticalOffset);
            scroll.ScrollTo(900);
            scene.HitTest(new Point(0, 0)); // Flush the post-layout registry without selecting a control.
            Assert.AreEqual(900d, scroll.VerticalOffset);
        });
    }

    private sealed class ResourceProbe : DrawingBorder
    {
        internal int Releases;
        public override void ReleaseDrawingResources() { Releases++; base.ReleaseDrawingResources(); }
    }

    private sealed class RetirementProbe : DrawingBorder
    {
        internal Action? Retiring;
        protected override void OnDispose() { Retiring?.Invoke(); base.OnDispose(); }
    }

    [TestMethod]
    public async Task OwnedPageEndsRootSubscriptionsBeforeChildrenAndContinuesAfterCleanupFailure()
    {
        using var dispatcher = new Dispatcher();
        await dispatcher.InvokeAsync(() =>
        {
            using var scene = new DrawingScene(null); using var service = new HotReloadService(dispatcher);
            var host = new DrawingDecorator(); scene.Children.Add(host);
            using var registration = service.RegisterView("retirement", host, () =>
            {
                var root = new DrawingStack(); root.Children.Add(new RetirementProbe()); root.Children.Add(new RetirementProbe()); return root;
            });
            using var tracked = service.TrackScene(scene);
            var old = (DrawingStack)host.Child!;
            var first = (RetirementProbe)old.Children[0]; var last = (RetirementProbe)old.Children[1];
            var completed = false;
            first.Retiring = () => { Assert.IsTrue(old.IsDisposed, "Old root observers must be disconnected before child teardown."); throw new InvalidOperationException("cleanup probe"); };
            last.Retiring = () => { Assert.IsTrue(old.IsDisposed); completed = true; };
            var result = service.ReloadAsync().GetAwaiter().GetResult();
            Assert.IsFalse(result.Succeeded); Assert.IsTrue(completed);
            Assert.IsTrue(first.IsDisposed); Assert.IsTrue(last.IsDisposed);
            Assert.AreNotSame(old, host.Child); Assert.IsFalse(host.Child!.IsDisposed);
            Refresh(service); // A failed retirement must not poison the next transaction.
        });
    }

    [TestMethod]
    public async Task RefreshDoesNotForceReleaseOfLiveBackendResources()
    {
        using var dispatcher = new Dispatcher();
        await dispatcher.InvokeAsync(() =>
        {
            using var scene = new DrawingScene(null); using var service = new HotReloadService(dispatcher);
            var probe = new ResourceProbe(); scene.Children.Add(probe);
            using var tracked = service.TrackScene(scene);
            var before = probe.Releases;
            Refresh(service); Refresh(service);
            Assert.AreEqual(before, probe.Releases);
            Assert.IsFalse(probe.IsDisposed);
        });
    }

    [TestMethod]
    public async Task TargetedPerformanceThousandElementStateRefreshBudget()
    {
        using var dispatcher = new Dispatcher();
        await dispatcher.InvokeAsync(() =>
        {
            using var scene = new DrawingScene(null); using var service = new HotReloadService(dispatcher);
            var panel = new DrawingPanel();
            for (var i = 0; i < 1000; i++) panel.Children.Add(new DrawingTextBlock { StyleId = "text" + i, Text = "layout", IsSelectable = true });
            scene.Children.Add(panel); using var tracked = service.TrackScene(scene);
            var clock = Stopwatch.StartNew();
            for (var i = 0; i < 20; i++) Refresh(service);
            Console.WriteLine($"20 refreshes / 1000 elements: {clock.Elapsed.TotalMilliseconds:F1} ms; budget 2500 ms");
            Assert.IsTrue(clock.Elapsed < TimeSpan.FromMilliseconds(2500));
        });
    }
}
