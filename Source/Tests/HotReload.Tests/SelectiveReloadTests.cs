using MicroSugar.Mxui;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.HotReload;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace HotReloadTests;

public sealed partial class ReloadTests
{
    private static async Task<HotReloadResult> MetadataRefresh(HotReloadService service, params Type[] types)
    {
        var done = new TaskCompletionSource<HotReloadResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        void Applied(object? _, HotReloadResult result) => done.TrySetResult(result);
        service.Reloaded += Applied;
        try
        {
            HotReloadMetadataUpdateHandler.UpdateApplication(types);
            var result = await done.Task.WaitAsync(TimeSpan.FromSeconds(5));
            Assert.IsTrue(result.Succeeded, string.Join("\n", result.Failures));
            return result;
        }
        finally { service.Reloaded -= Applied; }
    }

    [TestMethod]
    public async Task MetadataRefreshSkipsUnrelatedTemplatesButKeepsUnknownDependencyFallback()
    {
        using var dispatcher = new Dispatcher();
        HotReloadService reload = null!; DrawingScene scene = null!;
        DrawingTemplatedControl known = null!, unknown = null!;
        IDrawingElement original = null!, fallback = null!;
        await dispatcher.InvokeAsync(() =>
        {
            scene = new(null); reload = new(dispatcher);
            known = new() { Template = new DrawingControlTemplate(_ => new DrawingBorder(), null,
                typeof(ReloadTests), [typeof(DrawingScene).Assembly.GetName().Name!]) };
            unknown = new() { Template = new DrawingControlTemplate(_ => new DrawingBorder()) };
            scene.Children.Add(known); scene.Children.Add(unknown); reload.TrackScene(scene);
            original = known.TemplateRoot!; fallback = unknown.TemplateRoot!;
        });
        try
        {
            await MetadataRefresh(reload, typeof(HotReloadService));
            await dispatcher.InvokeAsync(() =>
            {
                Assert.AreSame(original, known.TemplateRoot); Assert.IsFalse(original.IsDisposed);
                Assert.AreNotSame(fallback, unknown.TemplateRoot); Assert.IsTrue(fallback.IsDisposed);
            });
            await MetadataRefresh(reload, typeof(DrawingScene)); // A referenced assembly changed.
            await dispatcher.InvokeAsync(() =>
            {
                Assert.AreNotSame(original, known.TemplateRoot); Assert.IsTrue(original.IsDisposed);
                original = known.TemplateRoot!;
            });
            await MetadataRefresh(reload, typeof(ReloadTests)); // The factory owner changed.
            await dispatcher.InvokeAsync(() =>
            {
                Assert.AreNotSame(original, known.TemplateRoot); original = known.TemplateRoot!;
                Refresh(reload); // Manual/script full refresh stays conservative.
                Assert.AreNotSame(original, known.TemplateRoot);
            });
        }
        finally { await dispatcher.InvokeAsync(() => { reload.Dispose(); scene.Dispose(); }); }
    }

    private sealed class LayoutCounter : DrawingBorder
    {
        internal int Measures;
        protected override Size MeasureOverride(Size constraint) { Measures++; return new(100, 80); }
    }

    [TestMethod]
    public async Task HelperAndChangedBaseClassLayoutFallbackPreservesEditorState()
    {
        using var dispatcher = new Dispatcher();
        HotReloadService reload = null!; DrawingScene scene = null!;
        LayoutCounter counter = null!; DrawingTextBox editor = null!;
        DrawingScrollViewer scroll = null!; int before = 0;
        await dispatcher.InvokeAsync(() =>
        {
            scene = new(null); reload = new(dispatcher);
            var page = Page("edited", out editor, out scroll);
            counter = new(); page.Children.Add(counter); scene.Content = page;
            scene.Measure(500, 300); scene.Arrange(new(0, 0, 500, 300)); scene.UpdateLayout();
            reload.TrackScene(scene); editor.SetSemanticSelection(5, 1); scene.RestoreLogicalFocus(editor);
            scroll.ScrollTo(500); before = counter.Measures;
        });
        try
        {
            await MetadataRefresh(reload, typeof(HotReloadService));
            await dispatcher.InvokeAsync(() =>
            {
                Assert.IsGreaterThan(before, counter.Measures);
                before = counter.Measures;
                Assert.AreSame(editor, scene.FocusedElement); Assert.AreEqual(1, editor.SemanticTextState.Caret);
                Assert.AreEqual(500d, scroll.VerticalOffset);
            });
            await MetadataRefresh(reload, typeof(ReloadTests));
            await dispatcher.InvokeAsync(() => Assert.IsGreaterThan(before, counter.Measures));
        }
        finally { await dispatcher.InvokeAsync(() => { reload.Dispose(); scene.Dispose(); }); }
    }

    [TestMethod]
    [DataRow(true)] [DataRow(false)]
    public void GeneratedTemplateDependenciesAreDebugOnlyAndUseActualFactoryOwner(bool debug)
    {
        var assembly = CompileGeneratedPage(debug, """
            <ControlTemplate xmlns="urn:mxui:drawing-template" xmlns:d="urn:mxui:drawing"
                TargetType="DrawingTemplatedControl"><d:DrawingBorder /></ControlTemplate>
            """);
        var factory = assembly.GetType("Example.Page")!.GetMethod("Create")!.CreateDelegate<Func<DrawingControlTemplate>>();
        var dependencies = factory().CodeDependencyAssemblies;
        if (!debug) { Assert.IsNull(dependencies); return; }
        Assert.IsNotNull(dependencies);
        CollectionAssert.Contains(dependencies.ToArray(), assembly.GetName().Name!);
        CollectionAssert.Contains(dependencies.ToArray(), typeof(DrawingBorder).Assembly.GetName().Name!);
        CollectionAssert.Contains(dependencies.ToArray(), typeof(HotReloadService).Assembly.GetName().Name!);
    }

    [TestMethod]
    [DataRow(false)] [DataRow(true)]
    public async Task KnownMetadataReplacementPreservesEditedTextSelectionFocusAndScroll(bool deactivated)
    {
        using var dispatcher = new Dispatcher();
        HotReloadService reload = null!; DrawingScene scene = null!;
        DrawingTextBox editor = null!; DrawingScrollViewer scroll = null!;
        var nativeFocusRequests = 0;
        await dispatcher.InvokeAsync(() =>
        {
            scene = new(null); reload = new(dispatcher); var host = new DrawingDecorator(); scene.Content = host;
            reload.RegisterView("page", host, () => Page("initial", out editor, out scroll)); reload.TrackScene(scene);
            scene.Measure(500, 300); scene.Arrange(new(0, 0, 500, 300)); scene.UpdateLayout();
            scene.OnGotFocus(EventArgs.Empty);
            editor.Text = "user edited"; editor.SetSemanticSelection(9, 2); scene.RestoreLogicalFocus(editor); scroll.ScrollTo(500);
            if (deactivated) { scene.OnLostFocus(EventArgs.Empty); Assert.IsNull(scene.FocusedElement); }
            scene.FocusRequested += (_, _) => nativeFocusRequests++;
        });
        try
        {
            await MetadataRefresh(reload, typeof(ReloadTests));
            await dispatcher.InvokeAsync(() =>
            {
                Assert.AreEqual("user edited", editor.Text); Assert.AreEqual(2, editor.SemanticTextState.Caret);
                Assert.AreEqual(9, editor.Selection.End); Assert.AreSame(editor, scene.FocusedElement);
                Assert.AreEqual(500d, scroll.VerticalOffset);
                Assert.AreEqual(0, nativeFocusRequests);
                if (deactivated) { Assert.IsFalse(scene.IsFocused); scene.OnGotFocus(EventArgs.Empty); Assert.IsTrue(editor.IsFocused); }
            });
        }
        finally { await dispatcher.InvokeAsync(() => { reload.Dispose(); scene.Dispose(); }); }
    }

    [TestMethod]
    public async Task MetadataAssemblyUnionSurvivesImeDeferral()
    {
        using var dispatcher = new Dispatcher();
        HotReloadService reload = null!; DrawingScene scene = null!; ComposingLabel composing = null!;
        DrawingTemplatedControl first = null!, second = null!; IDrawingElement oldFirst = null!, oldSecond = null!;
        var applied = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await dispatcher.InvokeAsync(() =>
        {
            scene = new(null); reload = new(dispatcher, new() { Debounce = TimeSpan.FromMilliseconds(5) }); composing = new();
            DrawingTemplatedControl Make(Type dependency) => new() { Template = new DrawingControlTemplate(_ => new DrawingBorder(),
                null, typeof(ReloadTests), [dependency.Assembly.GetName().Name!]) };
            first = Make(typeof(HotReloadService)); second = Make(typeof(DrawingScene));
            scene.Children.Add(first); scene.Children.Add(second); scene.Children.Add(composing); reload.TrackScene(scene);
            oldFirst = first.TemplateRoot!; oldSecond = second.TemplateRoot!;
            reload.Reloaded += (_, _) => applied.TrySetResult();
        });
        try
        {
            HotReloadMetadataUpdateHandler.UpdateApplication([typeof(HotReloadService)]); await Task.Delay(40);
            HotReloadMetadataUpdateHandler.UpdateApplication([typeof(DrawingScene)]); await Task.Delay(40);
            Assert.IsFalse(applied.Task.IsCompleted);
            await dispatcher.InvokeAsync(() => composing.Composing = false);
            await applied.Task.WaitAsync(TimeSpan.FromSeconds(5));
            await dispatcher.InvokeAsync(() =>
            {
                Assert.IsTrue(oldFirst.IsDisposed); Assert.IsTrue(oldSecond.IsDisposed);
                Assert.AreNotSame(oldFirst, first.TemplateRoot); Assert.AreNotSame(oldSecond, second.TemplateRoot);
            });
        }
        finally { await dispatcher.InvokeAsync(() => { reload.Dispose(); scene.Dispose(); }); }
    }
}
