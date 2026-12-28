using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Markups;

namespace MicroSugar.Mxui.ContractTests;

[TestClass, DoNotParallelize]
public sealed class AdaptiveResourceContractTests
{
    private IMxuiApplication? _previous;
    [TestInitialize] public void Save() { _previous = MxuiApplication.SharedApplication; MxuiApplication.SharedApplication = null!; }
    [TestCleanup] public void Restore() => MxuiApplication.SharedApplication = _previous!;
    private sealed class App : MxuiApplication
    {
        protected override Task<bool> OnStarting() => Task.FromResult(true);
        protected override Task<IVirtualView?> OnCreating() => Task.FromResult<IVirtualView?>(null);
        protected override Task<bool> OnStopping() => Task.FromResult(true);
        protected override Task<bool> OnStopped() => Task.FromResult(true);
    }
    private sealed class Field : BindableObject
    {
        internal static readonly BindableProperty<Field, string?> TextProperty =
            BindableProperty<Field, string?>.Create("Text", null);
        internal string? Text => GetValue(TextProperty);
    }
    private sealed class ResourceScope(object key, object? resource) : IServiceProvider, IResourceResolver
    {
        public object? GetService(Type type) => type == typeof(IResourceResolver) ? this : null;
        public bool TryFindResource(object candidate, out object? value)
        { value = resource; return Equals(key, candidate); }
    }
    private static MarkupValueFactory Resource(object key, bool dynamic = false)
        => new(_ => new ResourceExtension("unused-string-key") { ResourceKey = key, IsDynamic = dynamic });

    [TestMethod]
    public void AntDesignButtonUsesPlatformAndTouchMetricsWithoutResettingLocalValues()
    {
        using var scene = new DrawingScene();
        using var theme = AntDesignStyles.Attach(scene);
        var button = new DrawingButton { Content = "Save" };
        scene.Content = button;
        scene.Measure(500, 400);
        scene.Arrange(new Rect(0, 0, 500, 400));

        Adaptive.SetPlatform(scene, AdaptivePlatform.Android);
        Assert.AreEqual(48d, button.MinWidth);
        Assert.AreEqual(48d, button.MinHeight);
        Adaptive.SetPlatform(scene, AdaptivePlatform.IOS);
        Assert.AreEqual(44d, button.MinHeight);
        scene.Resources["antd.touch-target.ios"] = 50d;
        Assert.AreEqual(50d, button.MinHeight);
        button.MinHeight = 60;
        Assert.AreEqual(60d, button.MinHeight);
        button.ClearValue(DrawingElement.MinHeightProperty);

        Adaptive.SetPlatform(scene, AdaptivePlatform.Browser);
        Adaptive.SetInteraction(scene, AdaptiveInteraction.Touch);
        scene.Measure(500, 400);
        scene.Arrange(new Rect(0, 0, 500, 400));
        Assert.AreEqual(44d, button.MinHeight);
        Assert.AreEqual(44d, button.LayoutRect.Height);
        Adaptive.SetInteraction(scene, AdaptiveInteraction.Pointer);
        scene.Measure(500, 400);
        scene.Arrange(new Rect(0, 0, 500, 400));
        Assert.AreEqual(32d, button.MinHeight);
        Assert.AreEqual(32d, button.LayoutRect.Height);
        Assert.IsTrue(double.IsNaN(button.Height));
    }

    [TestMethod]
    public void CompactControlsMeasureInTheirExistingTemplatesAndRespectLocalExtents()
    {
        using var scene = new DrawingScene();
        using var theme = AntDesignStyles.Attach(scene);
        var toolbar = new DrawingToolBar();
        var tab = new DrawingTabHeader();
        var list = new DrawingListBox();
        var tree = new DrawingTreeView();
        var grid = new DrawingDataGrid();
        foreach (var control in new DrawingControl[] { toolbar, tab, list, tree, grid }) scene.Children.Add(control);
        scene.Measure(1024, 760);
        scene.Arrange(new Rect(0, 0, 1024, 760));

        var template = toolbar.Template;
        Adaptive.SetViewportWidth(scene, 390);
        Assert.AreEqual(48d, toolbar.OverflowButtonExtent);
        Assert.IsTrue(DrawingPopup.GetDockToViewportBottom(toolbar));
        Assert.AreSame(template, toolbar.Template);
        Assert.AreEqual(48d, tab.MinHeight);
        Assert.AreEqual(48d, list.ItemExtent);
        Assert.AreEqual(48d, tree.ItemExtent);
        Assert.AreEqual(48d, grid.RowHeight);
        Assert.AreEqual(48d, grid.MinColumnHeaderHeight);

        list.ItemExtent = 52;
        Adaptive.SetViewportWidth(scene, 900);
        Assert.AreEqual(52d, list.ItemExtent);
        Assert.AreEqual(36d, grid.RowHeight);
        Assert.AreEqual(32d, toolbar.OverflowButtonExtent);
        Assert.IsFalse(DrawingPopup.GetDockToViewportBottom(toolbar));
    }

    [TestMethod]
    public void TypedDynamicKeysPreserveNullAndWithdrawWhenRemoved()
    {
        var key = typeof(Field);
        using var root = new DrawingPanel { Theme = null };
        using var field = new DrawingTextBlock { Theme = null };
        root.Children.Add(field); root.Resources[key] = "typed";
        root.Resources["unused-string-key"] = "wrong key";
        field.SetStyleValue(DrawingTextBlock.TextProperty, "fallback");
        using var lease = BindableValueSubscription.Attach(field, DrawingTextBlock.TextProperty,
            Resource(key, dynamic: true), BindableValuePriority.Template);
        Assert.AreEqual("typed", field.Text);
        root.Resources[key] = null; Assert.IsNull(field.Text, "A present null resource must not select the string shorthand or lower layer.");
        root.Resources.Remove(key); Assert.AreEqual("fallback", field.Text);
        root.Resources[key] = "restored"; Assert.AreEqual("restored", field.Text);
        lease.Dispose(); root.Resources[key] = "late"; Assert.AreEqual("fallback", field.Text);
    }

    [TestMethod]
    public void UnmountedTargetsUseApplicationFallbackAfterExplicitResolver()
    {
        var key = typeof(Field); var app = new App(); var field = new Field();
        app.Resources[key] = "application"; MxuiApplication.SharedApplication = app;
        var factory = Resource(key);
        Assert.AreEqual("application", factory.Evaluate(field, Field.TextProperty));
        Assert.AreEqual("scope", factory.WithRoot(new ResourceScope(key, "scope")).Evaluate(field, Field.TextProperty));
        Assert.IsNull(factory.WithRoot(new ResourceScope(key, null)).Evaluate(field, Field.TextProperty));
        app.Resources[key] = null; Assert.IsNull(factory.Evaluate(field, Field.TextProperty));
        app.Resources.Remove(key);
        Assert.ThrowsExactly<KeyNotFoundException>(() => factory.Evaluate(field, Field.TextProperty));
    }

    [TestMethod]
    public void NativeResourceLookupPreservesLocalNullAndAncestorPrecedence()
    {
        var key = typeof(Field); var app = TestAppContext.EnsureInitialized();
        app.Resources[key] = "application";
        using var root = new Panel(); using var child = new Button();
        root.Children.Add(child); root.Resources[key] = "ancestor";
        var factory = Resource(key);
        Assert.AreEqual("ancestor", factory.Evaluate(child, Button.ContentProperty));
        child.Resources[key] = null; Assert.IsNull(factory.Evaluate(child, Button.ContentProperty));
        child.Resources.Remove(key); Assert.AreEqual("ancestor", factory.Evaluate(child, Button.ContentProperty));
        root.Resources.Remove(key); Assert.AreEqual("application", factory.Evaluate(child, Button.ContentProperty));
    }

    [TestMethod]
    public void AdaptiveResourceBranchesResolveTypedApplicationKeysOnlyWhenSelected()
    {
        var key = typeof(Field); var app = new App(); var field = new Field();
        app.Resources[key] = "phone resource"; MxuiApplication.SharedApplication = app;
        var source = new AdaptiveEnvironment(); Adaptive.SetEnvironment(field, source);
        var creates = 0;
        var resource = new MarkupValueFactory(_ => { creates++; return new ResourceExtension { ResourceKey = key }; });
        var choice = new AdaptiveValue<string>(() => "default",
            new AdaptiveCase<string>(new AdaptiveCondition(idiom: AdaptiveIdiom.Phone), resource));
        BindableValueSubscription.ApplyLocal(field, Field.TextProperty, choice);
        Assert.AreEqual("default", field.Text); Assert.AreEqual(0, creates);
        source.Update(new(idiom: AdaptiveIdiom.Phone)); Assert.AreEqual("phone resource", field.Text); Assert.AreEqual(1, creates);
        source.Update(new(idiom: AdaptiveIdiom.Desktop)); Assert.AreEqual("default", field.Text);
        app.Resources[key] = "new resource";
        source.Update(new(idiom: AdaptiveIdiom.Phone)); Assert.AreEqual("new resource", field.Text); Assert.AreEqual(2, creates);
        field.ClearBinding(Field.TextProperty); source.Update(default); Assert.IsNull(field.Text);
    }
}
