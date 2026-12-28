using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.GallerySample;
using MicroSugar.Mxui.GallerySample.Navigation;
using MicroSugar.Mxui.GallerySample.ViewModels;
using MicroSugar.Mxui.HotReload;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.WinForms.Render.Tests;

public partial class AntDesignInputTests
{
    [TestMethod]
    [DataRow(SecondEngine.On)]
    public void FullGalleryHotReloadRetainsNavigationAndModelAtNormalViewport(bool skia)
        => CheckGalleryReload(skia, false);

    [TestMethod]
    [DataRow(SecondEngine.On)]
    public void FullGalleryMetadataRefreshKeepsUnrelatedTemplatesAtNormalViewport(bool skia)
        => CheckGalleryReload(skia, true);

    [TestMethod]
    [DataRow(SecondEngine.On)]
    public void FullGalleryChangedStylesStillPublishAtNormalViewport(bool skia)
        => CheckGalleryReload(skia, true, true);

    [TestMethod]
    public void FullOverviewMetadataRefreshAtNormalViewport()
        => CheckGalleryReload(false, true, false, "overview");

    private void CheckGalleryReload(bool skia, bool metadata, bool changeStyles = false, string pageKey = "button")
    {
        var app = new GallerySampleApp();
        using var f = new InputRasterFixture(skia);
        f.Scene.Resources.MergedDictionaries.Add(app.Resources);
        var model = new GalleryWindowViewModel { SelectedKey = pageKey };
        var shell = new GalleryShell(); shell.Attach(model); f.Scene.Content = shell;
        var dispatcher = new ReloadDispatcher();
        using var reload = new HotReloadService(dispatcher);
        var titleColor = Colors.Blue;
        DrawingStyleSheet Appearance() => !changeStyles ? GalleryAppearance.Create() : new([
            .. GalleryAppearance.Create().Rules,
            new(DrawingStyleSelector.ForType<DrawingTextBlock>().And(DrawingStyleSelector.ForClass("page-title")),
                [new(DrawingTextBlock.ForegroundProperty, new SolidColorBrush(titleColor))])]);
        // Known background adapters are comparable declaration data. Unknown
        // executable factories must retain their conservative replacement path.
        var replaceAppearance = changeStyles || Appearance().Rules.SelectMany(rule => rule.Setters)
            .Any(setter => setter.Value is IBindableValueFactory and not DrawingCssBackgroundPart and not DrawingCssBackground);
        using var styles = reload.RegisterStyles("Gallery.Appearance", f.Scene.Styles, Appearance);
        using var page = reload.RegisterView("Gallery.CurrentPage", shell.PageHost, () => GalleryRoutes.Create(model.CurrentPage!)!);
        using var scene = reload.TrackScene(f.Scene);
        f.Paint();
        var currentModel = model.CurrentPage;
        var pageNodes = SelectWalk(shell.PageHost).ToHashSet();
        var shellControls = SelectWalk(shell).Where(node => !pageNodes.Contains(node))
            .OfType<DrawingTemplatedControl>().ToArray();
        var unchanged = shellControls
            .Where(control => control.Template is DrawingControlTemplate { CodeDependencyAssemblies: not null })
            .Select(control => (Control: control, Root: control.TemplateRoot)).ToArray();
#if DEBUG
        // Generated ControlTemplate factories carry their reference sets in Debug.
        if (metadata) Assert.IsGreaterThan(10, unchanged.Length);
#else
        DrawingMenu? conservativeMenu = null;
        if (metadata)
        {
            // Release omits generated dependency tables. The two hand-written
            // ScrollViewer templates still declare their dependencies.
            Assert.AreEqual(2, unchanged.Count(item => item.Control is DrawingScrollViewer));
            conservativeMenu = shellControls.OfType<DrawingMenu>().Single();
            var template = conservativeMenu.Template as DrawingControlTemplate;
            Assert.IsNotNull(template);
            Assert.IsNull(template.CodeDependencyAssemblies);
            Assert.IsNotNull(conservativeMenu.TemplateRoot);
        }
#endif
        var appearanceChanges = 0;
        f.Scene.Styles.CollectionChanged += (_, _) => appearanceChanges++;
        for (var i = 0; i < 3; i++)
        {
            var stages = new Dictionary<string, (int Calls, double Milliseconds)>();
            var callbacks = new Dictionary<string, (int Calls, double Milliseconds)>();
            var thread = Environment.CurrentManagedThreadId;
            using var diagnostics = pageKey != "overview" ? null : RenderPerformanceDiagnostics.Subscribe(sample =>
            {
                if (sample.ThreadId != thread) return;
                stages.TryGetValue(sample.Stage, out var total);
                stages[sample.Stage] = (total.Calls + 1, total.Milliseconds + sample.Elapsed.TotalMilliseconds);
                if (sample.Stage == "Styles.Batch.Callback")
                {
                    callbacks.TryGetValue(sample.Subject, out var callback);
                    callbacks[sample.Subject] = (callback.Calls + 1, callback.Milliseconds + sample.Elapsed.TotalMilliseconds);
                }
            });
            var previousAppearance = f.Scene.Styles[0];
            titleColor = i % 2 == 0 ? Colors.Red : Colors.Blue;
            var allocated = GC.GetAllocatedBytesForCurrentThread();
            HotReloadResult result;
            if (metadata)
            {
#if !DEBUG
                var menu = conservativeMenu!;
                var previousMenuRoot = menu.TemplateRoot;
                var templatesBeforeReload = CaptureGalleryTemplateRoots(f.Scene);
#endif
                var completion = new TaskCompletionSource<HotReloadResult>(TaskCreationOptions.RunContinuationsAsynchronously);
                void Applied(object? _, HotReloadResult value) => completion.TrySetResult(value);
                reload.Reloaded += Applied;
                try
                {
                    HotReloadMetadataUpdateHandler.UpdateApplication([pageKey == "overview" ? typeof(OverviewPage) : typeof(ButtonPage)]);
                    dispatcher.Pump(completion.Task); result = completion.Task.GetAwaiter().GetResult();
                }
                finally { reload.Reloaded -= Applied; }
                foreach (var (control, root) in unchanged) Assert.AreSame(root, control.TemplateRoot);
#if !DEBUG
                Assert.IsNotNull(menu.TemplateRoot);
                Assert.AreNotSame(previousMenuRoot, menu.TemplateRoot);
#endif
#if DEBUG
                Assert.AreEqual(replaceAppearance ? 2 : 1, result.UpdatedTargets);
#else
                // The service counts successful template reapplications alongside
                // the registered page and style targets. A closed Drawer also
                // participates through the logical tree.
                var rebuiltTemplates = templatesBeforeReload.Count(item =>
                    !item.Control.IsDisposed && !ReferenceEquals(item.Root, item.Control.TemplateRoot));
                Assert.AreEqual((replaceAppearance ? 2 : 1) + rebuiltTemplates, result.UpdatedTargets);
#endif
                if (replaceAppearance) Assert.AreNotSame(previousAppearance, f.Scene.Styles[0]);
                else Assert.AreSame(previousAppearance, f.Scene.Styles[0]);
            }
            else result = reload.ReloadAsync().GetAwaiter().GetResult();
            Console.WriteLine($"Full Gallery reload {i}: {result.Elapsed.TotalMilliseconds:F1}ms, {result.UpdatedTargets} targets");
            Console.WriteLine($"Full Gallery reload allocation {i}: {(GC.GetAllocatedBytesForCurrentThread() - allocated) / 1048576d:F2} MiB on UI thread");
            Assert.IsTrue(result.Succeeded, string.Join("\n", result.Failures));
            f.Paint();
            Assert.AreSame(currentModel, model.CurrentPage);
            Assert.AreEqual(pageKey, model.SelectedKey);
            Assert.IsGreaterThan(400d, shell.LayoutRect.Width);
            if (pageKey == "button") Assert.IsTrue(SelectWalk(shell.PageHost).OfType<DrawingButton>().Any());
            else Assert.IsTrue(SelectWalk(shell.PageHost).OfType<DrawingItemsControl>().Any(items => items.ItemContainers.Count > 4));
            if (changeStyles)
            {
                var title = SelectWalk(shell.PageHost).OfType<DrawingTextBlock>().Single(text => text.StyleClasses.Contains("page-title"));
                Assert.AreEqual(new SolidColorBrush(titleColor), title.Foreground);
            }
            foreach (var stage in stages.OrderByDescending(entry => entry.Value.Milliseconds).Take(50))
                Console.WriteLine($"Overview inclusive stage {i}: {stage.Key}: {stage.Value.Calls} calls, {stage.Value.Milliseconds:F1}ms");
            foreach (var callback in callbacks.OrderByDescending(entry => entry.Value.Milliseconds))
                Console.WriteLine($"Overview callback {i}: {callback.Key}: {callback.Value.Calls} calls, {callback.Value.Milliseconds:F1}ms");
        }
        if (metadata) Assert.AreEqual(replaceAppearance ? 3 : 0, appearanceChanges);
    }

#if !DEBUG
    private static List<(DrawingTemplatedControl Control, IDrawingElement? Root)> CaptureGalleryTemplateRoots(IDrawingElement scene)
    {
        var templates = new List<(DrawingTemplatedControl, IDrawingElement?)>();
        var seen = new HashSet<IDrawingElement>(ReferenceEqualityComparer.Instance);
        Capture(scene);
        return templates;

        void Capture(IDrawingElement node)
        {
            if (node.IsDisposed || !seen.Add(node)) return;
            if (node is DrawingTemplatedControl control) templates.Add((control, control.TemplateRoot));
            if (node is IDrawingContainer container)
                foreach (var child in container.Children) Capture(child);
            foreach (var child in node.LogicalChildren) Capture(child);
        }
    }
#endif

    private sealed class ReloadDispatcher : IMxuiDispatcher
    {
        private readonly int _owner = Environment.CurrentManagedThreadId;
        private readonly System.Collections.Concurrent.ConcurrentQueue<Action> _queue = new();
        public bool IsInvokeRequired => Environment.CurrentManagedThreadId != _owner;
        public void Invoke(Action action) { if (IsInvokeRequired) _queue.Enqueue(action); else action(); }
        public Task InvokeAsync(Action action, CancellationToken token = default)
            => InvokeAsync(() => { action(); return true; }, token);
        public Task<T> InvokeAsync<T>(Func<T> action, CancellationToken token = default)
        {
            var done = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
            Invoke(() => { try { token.ThrowIfCancellationRequested(); done.SetResult(action()); } catch (Exception error) { done.SetException(error); } });
            return done.Task;
        }
        public Task<T> InvokeAsync<T>(Func<Task<T>> action, CancellationToken token = default)
            => InvokeAsync<Task<T>>(action, token).Unwrap();
        internal void Pump(Task task)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            while (!task.IsCompleted)
            {
                if (_queue.TryDequeue(out var work)) work(); else Thread.Sleep(1);
                if (clock.Elapsed > TimeSpan.FromSeconds(30)) Assert.Fail("Gallery metadata refresh timed out.");
            }
            task.GetAwaiter().GetResult();
        }
    }
}
