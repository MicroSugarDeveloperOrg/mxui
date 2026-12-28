using System.Collections;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.RenderSample;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class DrawingNormalUsageLifetimeTests
{
    private sealed class Model : INotifyPropertyChanged, INotifyDataErrorInfo
    {
        public string Text { get; set; } = "保留业务状态";
        public ObservableCollection<string> Items { get; } = new() { "first", "second" };
        public ObservableCollection<Model> Nodes { get; } = new();
        public Command Command { get; } = new(() => { });
        public event PropertyChangedEventHandler? PropertyChanged;
        public event EventHandler<DataErrorsChangedEventArgs>? ErrorsChanged;
        public bool HasErrors => false;
        public IEnumerable GetErrors(string? propertyName) => Array.Empty<string>();
        public void Change()
        { PropertyChanged?.Invoke(this, new(nameof(Text))); ErrorsChanged?.Invoke(this, new(nameof(Text))); }
    }
    private sealed class App : MxuiApplication
    {
        protected override Task<bool> OnStarting() => Task.FromResult(true);
        protected override Task<IVirtualView?> OnCreating() => Task.FromResult<IVirtualView?>(null);
        protected override Task<bool> OnStopping() => Task.FromResult(true);
        protected override Task<bool> OnStopped() => Task.FromResult(true);
    }

    [TestMethod]
    public void SceneContentUsesSurfaceLayoutAndDetachedContentCanBeReused()
    {
        using var scene = new DrawingScene(null);
        var page = new DrawingStack { Spacing = 8 };
        var editor = new DrawingTextBox { Text = "输入仍然保留", Height = 32 };
        page.Children.Add(editor); scene.Content = page;
        scene.OnLoaded(); scene.Arrange(new Rect(0, 0, 640, 480));
        Assert.AreEqual(640d, page.LayoutRect.Width); Assert.AreEqual(480d, page.LayoutRect.Height);
        Assert.AreSame(scene, page.VisualRoot);
        scene.Content = null;
        Assert.IsFalse(page.IsDisposed); Assert.IsFalse(editor.IsDisposed); Assert.IsNull(page.VisualRoot);
        scene.Content = page; scene.Arrange(new Rect(0, 0, 320, 240));
        Assert.AreEqual(320d, page.LayoutRect.Width); Assert.AreEqual("输入仍然保留", editor.Text);
        Assert.AreSame(scene, editor.VisualRoot);
    }

    [TestMethod]
    public void ReplacedPageIsCollectibleWithLongLivedModelsCommandsCollectionsAndResources()
    {
        var model = new Model(); var resources = new DrawingResourceDictionary { ["ink"] = Brushes.Blue };
        model.Nodes.Add(new Model());
        using var scene = new DrawingScene(null);
        var retired = ReplacePage(scene, model, resources);
        Collect(retired);
        model.Change(); model.Items.Add("third"); resources["ink"] = Brushes.Red;
        GC.KeepAlive(model); GC.KeepAlive(resources); GC.KeepAlive(scene);
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference[] ReplacePage(DrawingScene scene, Model model, DrawingResourceDictionary resources)
    {
        var page = new DrawingStack(); page.Resources.MergedDictionaries.Add(resources);
        var editor = new DrawingTextBox();
        editor.SetBinding(DrawingTextBox.TextProperty, new TypedBinding<Model, string>(model, static m => m.Text, nameof(Model.Text)));
        editor.SetDynamicResource(DrawingTextBox.ForegroundProperty, "ink");
        var button = new DrawingButton { Command = model.Command };
        var list = new DrawingListBox { ItemsSource = model.Items };
        var menu = new DrawingMenu { ItemsSource = model.Items };
        var toolbar = new DrawingToolBar { ItemsSource = model.Items };
        var tree = new DrawingTreeView { ItemsSource = model.Nodes };
        var steps = new DrawingSteps { ItemsSource = model.Nodes, NavigateCommand = model.Command };
        var timeline = new DrawingTimeline { ItemsSource = model.Nodes };
        var carousel = new DrawingCarousel { ItemsSource = model.Items, NavigateCommand = model.Command };
        page.Children.Add(editor); page.Children.Add(button); page.Children.Add(list); page.Children.Add(menu); page.Children.Add(toolbar);
        page.Children.Add(tree); page.Children.Add(steps); page.Children.Add(timeline); page.Children.Add(carousel);
        scene.Content = page; scene.OnLoaded(); scene.Arrange(new Rect(0, 0, 640, 480));
        scene.Content = new DrawingTextBlock { Text = "下一页" };
        return new IDrawingElement[] { page, editor, button, list, menu, toolbar, tree, steps, timeline, carousel }.Select(element => new WeakReference(element)).ToArray();
    }

    [TestMethod]
    public void ApplicationAppearanceDoesNotKeepAnAbandonedSceneAlive()
    {
        var app = new App(); app.Styles.Add(new AntDesignTheme());
        var styles = new DrawingStyles(); app.Styles.Add(styles);
        var abandoned = CreateScene(app);
        Collect(abandoned);
        app.Resources["antd.primary"] = Brushes.Red; app.RequestedThemeVariant = ThemeVariant.Dark;
        GC.KeepAlive(app);
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference[] CreateScene(App app)
    {
        var scene = new DrawingScene(app);
        var page = new DrawingStack();
        var button = new DrawingButton { Content = "普通用法" };
        var combo = new DrawingComboBox { ItemsSource = new[] { "first", "second" } };
        page.Children.Add(button); page.Children.Add(combo); scene.Content = page;
        // Native hosts perform this automatically. No explicit element disposal.
        scene.OnLoaded(); scene.Arrange(new Rect(0, 0, 640, 480)); scene.OnUnloaded();
        return new IDrawingElement[] { scene, page, button, combo }.Select(element => new WeakReference(element)).ToArray();
    }
    [TestMethod]
    public void GalleryPagesRetireByContentReplacementWithoutExplicitDisposal()
    {
        var app = new App(); app.Styles.Add(new AntDesignTheme());
        using var scene = new DrawingScene(app) { ImageSourceLoader = RenderSampleImageResource.Loader };
        var viewport = new DrawingScrollViewer(); scene.Content = viewport;
        scene.OnLoaded(); scene.Arrange(new Rect(0, 0, 1100, 760));
        foreach (var category in new[] { 1, 5, 7, 27, 28, 32, 33, 40, 61, 62, 63, 64, 65, 66, 67 })
            Collect(ReplaceGalleryPage(viewport, scene, category));
        GC.KeepAlive(app); GC.KeepAlive(viewport);
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference[] ReplaceGalleryPage(DrawingScrollViewer viewport, DrawingScene scene, int category)
    {
        var page = new RenderSampleGalleryPage(category, _ => { });
        viewport.Content = page; scene.UpdateLayout();
        viewport.Content = null;
        Assert.IsFalse(page.IsDisposed);
        return new[] { new WeakReference(page) };
    }
    [TestMethod]
    public void DecoratorChildSwapPreservesTheUnmountedTemplateWithoutSuppressingLifecycle()
    {
        using var scene = new DrawingScene(null);
        var creations = 0;
        scene.Resources[typeof(DrawingButton)] = new DrawingControlTheme(typeof(DrawingButton),
            template: new DrawingControlTemplate(_ => { creations++; return new DrawingTextBlock(); }));
        var content = new DrawingDecorator();
        var first = new DrawingButton(); var second = new DrawingButton();
        scene.Content = content; scene.OnLoaded(); content.Child = first;
        var template = first.TemplateRoot;
        Assert.IsNotNull(template);
        var loaded = 0; var unloaded = 0;
        first.Loaded += (_, _) => loaded++;
        first.Unloaded += (_, _) => unloaded++;
        content.Child = second;
        Assert.AreSame(template, first.TemplateRoot);
        Assert.IsFalse(template.IsDisposed);
        Assert.IsNull(first.VisualParent); Assert.IsNull(first.LogicalParent);
        content.Child = first;
        Assert.AreSame(template, first.TemplateRoot);
        Assert.AreEqual(2, creations, "Each button needs only its first template instance.");
        Assert.AreEqual(1, loaded); Assert.AreEqual(1, unloaded);
    }

    [TestMethod]
    public void UnmountRetainsImplicitTemplateAndRemountResolvesCurrentTheme()
    {
        using var first = new DrawingScene(null); using var second = new DrawingScene(null);
        first.Resources[typeof(DrawingButton)] = new DrawingControlTheme(typeof(DrawingButton), template: new DrawingControlTemplate(_ => new DrawingTextBlock { Text = "first" }));
        second.Resources[typeof(DrawingButton)] = new DrawingControlTheme(typeof(DrawingButton), template: new DrawingControlTemplate(_ => new DrawingTextBlock { Text = "second" }));
        first.OnLoaded(); second.OnLoaded();
        var button = new DrawingButton { Content = "保留业务状态" };
        first.Content = button; var initial = button.TemplateRoot;
        Assert.IsNotNull(initial);
        first.Content = null;
        Assert.AreSame(initial, button.TemplateRoot); Assert.IsFalse(initial.IsDisposed);
        second.Content = button;
        Assert.AreEqual("second", ((DrawingTextBlock)button.TemplateRoot!).Text);
        Assert.IsTrue(initial.IsDisposed); Assert.AreEqual("保留业务状态", button.Content);
        var current = button.TemplateRoot; second.Content = null; second.Content = button;
        Assert.AreSame(current, button.TemplateRoot);
        second.Content = null; button.Theme = null;
        Assert.IsNull(button.TemplateRoot); Assert.IsTrue(current!.IsDisposed);
    }
    private static void Collect(WeakReference[] references)
    {
        for (var attempt = 0; attempt < 6; attempt++)
        { GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect(); }
        Assert.AreEqual(0, references.Count(reference => reference.IsAlive), "Ordinary UI must be collectible without Dispose.");
    }
}
