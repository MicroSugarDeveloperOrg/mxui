using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingLookupScopeOptimizationTests
{
    private static DrawingControlTheme Theme(Brush ink) => new(typeof(DrawingButton),
        new DrawingStyleSheet([new DrawingStyleRule(DrawingStyleSelector.Any,
            [new DrawingStyleSetter(DrawingElement.BackgroundProperty, ink)])]),
        new DrawingControlTemplate(_ => new DrawingPanel { Theme = null }));

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void UnchangedAncestryReusesBothPositiveAndNegativeThemeLookups(bool hasTheme)
    {
        using var root = new DrawingPanel { Theme = null };
        if (hasTheme) root.Resources[typeof(DrawingButton)] = Theme(Brushes.Blue);
        using var button = new DrawingButton(); root.Children.Add(button); button.OnAncestryChanged();
        var saved = RenderPerformanceDiagnostics.Sink; var lookups = 0;
        RenderPerformanceDiagnostics.Sink = (stage, _, _) => { if (stage == "Styles.Theme.Lookup") lookups++; };
        try
        {
            var old = button.TemplateRoot;
            for (var i = 0; i < 20; i++) button.OnAncestryChanged();
            Assert.AreEqual(0, lookups, "A stable known logical scope must not search its implicit theme again.");
            Assert.AreSame(old, button.TemplateRoot);
            root.Resources[typeof(DrawingButton)] = Theme(Brushes.Green);
            Assert.IsTrue(lookups > 0); Assert.AreEqual(Brushes.Green, button.Background);
            root.Resources.Remove(typeof(DrawingButton)); Assert.IsNull(button.Background);
        }
        finally { RenderPerformanceDiagnostics.Sink = saved; }
    }

    private sealed class LiveMatch : IDrawingTypedDataTemplate
    {
        public bool Enabled = true;
        public int Matches;
        public Type? DataType => typeof(string);
        public bool Match(object? item) { Matches++; return Enabled && item is string; }
        public IDrawingElement Create(object? item) => new DrawingTextBlock { Text = "matched", Theme = null };
    }

    [TestMethod]
    public void StableTemplateSubscriptionsDoNotFreezeLiveMatchOrPresentation()
    {
        using var root = new DrawingPanel { Theme = null };
        var template = new LiveMatch(); root.DataTemplates.Add(template);
        using var presenter = new DrawingContentPresenter { Content = "caption", Theme = null }; root.Children.Add(presenter);
        var old = presenter.PresentedContent; var matches = template.Matches;
        var saved = RenderPerformanceDiagnostics.Sink; var rewires = 0;
        RenderPerformanceDiagnostics.Sink = (stage, _, _) => { if (stage == "Styles.DataTemplate.Rewire") rewires++; };
        try
        {
            for (var i = 0; i < 20; i++) presenter.OnAncestryChanged();
            Assert.AreEqual(0, rewires, "Common scope subscriptions must be reused without rebuilding the host list.");
            Assert.IsTrue(template.Matches >= matches + 20, "Ancestry callbacks still perform live template matching.");
            Assert.AreSame(old, presenter.PresentedContent);
            template.Enabled = false; presenter.OnAncestryChanged();
            Assert.AreEqual("caption", ((DrawingTextBlock)presenter.PresentedContent!).Text);
            Assert.IsTrue(old!.IsDisposed);
            template.Enabled = true; presenter.OnAncestryChanged();
            Assert.AreEqual("matched", ((DrawingTextBlock)presenter.PresentedContent!).Text);
        }
        finally { RenderPerformanceDiagnostics.Sink = saved; }
    }

    [TestMethod]
    public void MovingOuterScopeRefreshesDescendantsAndReleasesDepartedSubscriptions()
    {
        using var first = new DrawingPanel { Theme = null };
        using var second = new DrawingPanel { Theme = null };
        using var inner = new DrawingPanel { Theme = null };
        using var button = new DrawingButton();
        using var presenter = new DrawingContentPresenter { Theme = null, Content = "item" };
        first.Resources[typeof(DrawingButton)] = Theme(Brushes.Blue);
        second.Resources[typeof(DrawingButton)] = Theme(Brushes.Green);
        first.DataTemplates.Add(TextTemplate("first")); second.DataTemplates.Add(TextTemplate("second"));
        inner.Children.Add(button); inner.Children.Add(presenter); first.Children.Add(inner);
        var old = button.TemplateRoot; var oldContent = presenter.PresentedContent;
        first.Children.Remove(inner); second.Children.Add(inner);
        Assert.AreSame(inner, button.LogicalParent);
        Assert.AreEqual(Brushes.Green, button.Background);
        Assert.IsTrue(old!.IsDisposed); Assert.IsTrue(oldContent!.IsDisposed);
        Assert.AreEqual("second", ((DrawingTextBlock)presenter.PresentedContent!).Text);
        var current = button.TemplateRoot; var currentContent = presenter.PresentedContent;
        first.Resources[typeof(DrawingButton)] = Theme(Brushes.Red); first.DataTemplates.Clear();
        Assert.AreSame(current, button.TemplateRoot); Assert.AreSame(currentContent, presenter.PresentedContent);
        second.DataTemplates.Clear(); Assert.AreEqual("item", ((DrawingTextBlock)presenter.PresentedContent!).Text);
        second.Resources[typeof(DrawingButton)] = Theme(Brushes.Gold); Assert.AreEqual(Brushes.Gold, button.Background);
    }

    [TestMethod]
    public void NegativeAndPositiveThemeCacheInvalidateForVariantsMergedResourcesAndExplicitNull()
    {
        using var root = new DrawingPanel { Theme = null };
        using var button = new DrawingButton(); root.Children.Add(button); button.OnAncestryChanged();
        var merged = new DrawingResourceDictionary(); root.Resources.MergedDictionaries.Add(merged);
        merged[typeof(DrawingButton)] = Theme(Brushes.Blue); Assert.AreEqual(Brushes.Blue, button.Background);
        root.Resources.ThemeDictionaries["dark"] = new DrawingResourceDictionary { [typeof(DrawingButton)] = Theme(Brushes.Green) };
        root.RequestedThemeVariant = ThemeVariant.Dark; Assert.AreEqual(Brushes.Green, button.Background);
        root.Resources.ThemeDictionaries["dark"][typeof(DrawingButton)] = Theme(Brushes.Gold);
        Assert.AreEqual(Brushes.Gold, button.Background);
        button.Resources[typeof(DrawingButton)] = null; Assert.IsNull(button.TemplateRoot);
        button.Resources.Remove(typeof(DrawingButton)); Assert.AreEqual(Brushes.Gold, button.Background);
        button.Theme = null; Assert.IsNull(button.TemplateRoot);
        root.Resources.ThemeDictionaries["dark"][typeof(DrawingButton)] = Theme(Brushes.Red);
        button.ClearValue(DrawingControl.ThemeProperty); Assert.AreEqual(Brushes.Red, button.Background);
        root.RequestedThemeVariant = ThemeVariant.Light; Assert.AreEqual(Brushes.Blue, button.Background);
        root.Resources.MergedDictionaries.Clear(); Assert.IsNull(button.TemplateRoot);
        merged[typeof(DrawingButton)] = Theme(Brushes.Green); Assert.IsNull(button.TemplateRoot);
    }

    [TestMethod]
    public void FailedImplicitThemeStillRetriesAndPreservesCommittedTemplate()
    {
        using var root = new DrawingPanel { Theme = null };
        using var button = new DrawingButton(); root.Children.Add(button);
        root.Resources[typeof(DrawingButton)] = Theme(Brushes.Blue);
        var old = button.TemplateRoot; var oldTemplate = button.Template; var attempts = 0;
        var bad = new DrawingControlTheme(typeof(DrawingButton), template: new DrawingControlTemplate(_ =>
        { attempts++; throw new InvalidOperationException("factory"); }));
        Assert.ThrowsExactly<InvalidOperationException>(() => root.Resources[typeof(DrawingButton)] = bad);
        Assert.AreSame(old, button.TemplateRoot, "A failed first attachment retains the committed visual.");
        Assert.AreSame(oldTemplate, button.Template);
        var previous = attempts;
        Assert.ThrowsExactly<InvalidOperationException>(button.OnAncestryChanged);
        Assert.IsTrue(attempts > previous); Assert.AreSame(old, button.TemplateRoot); Assert.IsFalse(old!.IsDisposed);
        root.Resources[typeof(DrawingButton)] = Theme(Brushes.Green);
        Assert.IsTrue(old.IsDisposed); Assert.AreEqual(Brushes.Green, button.Background);
        var current = button.TemplateRoot;
        Assert.ThrowsExactly<InvalidOperationException>(() => root.Resources[typeof(DrawingButton)] = "wrong type");
        Assert.ThrowsExactly<InvalidOperationException>(button.OnAncestryChanged);
        Assert.AreSame(current, button.TemplateRoot);
        root.Resources[typeof(DrawingButton)] = Theme(Brushes.Red); Assert.AreEqual(Brushes.Red, button.Background);
    }

    [TestMethod]
    public void ReentrantThemeFactoryResourceUpdateSettlesOnLatestTheme()
    {
        using var root = new DrawingPanel { Theme = null };
        using var button = new DrawingButton(); root.Children.Add(button);
        IDrawingElement? intermediate = null;
        var final = Theme(Brushes.Green);
        root.Resources[typeof(DrawingButton)] = new DrawingControlTheme(typeof(DrawingButton), template: new DrawingControlTemplate(_ =>
        {
            root.Resources[typeof(DrawingButton)] = final;
            return intermediate = new DrawingPanel { Theme = null };
        }));
        Assert.AreEqual(Brushes.Green, button.Background); Assert.IsTrue(intermediate!.IsDisposed);
        var current = button.TemplateRoot; button.OnAncestryChanged(); Assert.AreSame(current, button.TemplateRoot);
    }

    private static DrawingDataTemplate TextTemplate(string text) =>
        new(_ => new DrawingTextBlock { Theme = null, Text = text }, typeof(string));

    private sealed class App : MxuiApplication
    {
        protected override Task<bool> OnStarting() => Task.FromResult(true);
        protected override Task<IVirtualView?> OnCreating() => Task.FromResult<IVirtualView?>(null);
        protected override Task<bool> OnStopping() => Task.FromResult(true);
        protected override Task<bool> OnStopped() => Task.FromResult(true);
    }

    [TestMethod]
    public void SceneFallbackSnapshotPreservesOrderAndLiveCollectionsAndReleasesOldPages()
    {
        TestAppContext.EnsureInitialized();
        var app = new App(); app.DataTemplates.Add(TextTemplate("app"));
        using var scene = new DrawingScene(app);
        using var first = new UserControl(); using var second = new UserControl();
        first.DataTemplates.Add(TextTemplate("first")); second.DataTemplates.Add(TextTemplate("second"));
        using var presenter = new DrawingContentPresenter { Theme = null, Content = "item" }; scene.Children.Add(presenter);
        scene.SetNativeStyleScopes(new[] { first.DrawingStyleScope, second.DrawingStyleScope });
        var hosts = scene.DataTemplateFallbackHosts;
        Assert.AreSame(second.DrawingStyleScope, hosts[0]); Assert.AreSame(first.DrawingStyleScope, hosts[1]); Assert.AreSame(app, hosts[2]);
        Assert.AreEqual("second", ((DrawingTextBlock)presenter.PresentedContent!).Text);
        presenter.OnAncestryChanged(); scene.SetNativeStyleScopes(new[] { first.DrawingStyleScope, second.DrawingStyleScope });
        Assert.AreSame(hosts, scene.DataTemplateFallbackHosts);
        second.DataTemplates.Clear(); Assert.AreEqual("first", ((DrawingTextBlock)presenter.PresentedContent!).Text);
        scene.SetNativeStyleScopes(Array.Empty<DrawingStyleScope>());
        Assert.AreEqual("app", ((DrawingTextBlock)presenter.PresentedContent!).Text);
        var current = presenter.PresentedContent;
        first.DataTemplates.Clear(); second.DataTemplates.Add(TextTemplate("departed")); Assert.AreSame(current, presenter.PresentedContent);
        app.DataTemplates.Clear(); Assert.AreEqual("item", ((DrawingTextBlock)presenter.PresentedContent!).Text);
        scene.Dispose(); Assert.AreEqual(0, scene.DataTemplateFallbackHosts.Count);
        current = presenter.PresentedContent;
        app.DataTemplates.Add(TextTemplate("released")); Assert.AreSame(current, presenter.PresentedContent);
        Assert.IsFalse(presenter.IsDisposed, "Disposing the scene must preserve borrowed child ownership.");
    }

    [TestMethod]
    public void OffscreenRecyclingRefreshesThemeAndDataInsteadOfKeepingOldScopeAlive()
    {
        using var root = new DrawingPanel { Theme = null };
        root.Resources[typeof(DrawingButton)] = Theme(Brushes.Blue);
        using var items = new DrawingSpatialItemsControl { Theme = null, ItemsSource = new[] { 0, 1, 2, 3 }, ContainerRecycleLimit = 2,
            ItemTemplate = new DrawingRecyclingDataTemplate(
                item => new DrawingButton { Content = "Cell " + item },
                (element, item) => ((DrawingButton)element).Content = "Cell " + item,
                element => ((DrawingButton)element).Content = "") };
        root.Children.Add(items); items.SetRealizationIndexes(new[] { 0 });
        var firstContainer = items.ItemContainers[0]; var first = (DrawingButton)firstContainer.TemplateRoot!;
        Assert.AreEqual(Brushes.Blue, first.Background);
        items.SetRealizationIndexes(new[] { 1 });
        Assert.IsFalse(first.IsDisposed); Assert.IsNull(first.Background); Assert.IsNull(first.TemplateRoot);
        root.Resources[typeof(DrawingButton)] = Theme(Brushes.Green);
        Assert.IsNull(first.Background, "Detached pooled trees must not keep observing old outer resources.");
        items.SetRealizationIndexes(new[] { 2 });
        Assert.AreSame(firstContainer, items.ItemContainers[0]); Assert.AreEqual("Cell 2", first.Content);
        Assert.AreEqual(Brushes.Green, first.Background); Assert.IsNotNull(first.TemplateRoot);
        items.Dispose(); Assert.IsTrue(first.IsDisposed); Assert.AreEqual(0, items.RecycledContainerCount);
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static (DrawingButton Button, DrawingContentPresenter Presenter, WeakReference Departed) DetachedControls()
    {
        var root = new DrawingPanel { Theme = null };
        var button = new DrawingButton(); var presenter = new DrawingContentPresenter { Theme = null, Content = "item" };
        root.Resources[typeof(DrawingButton)] = Theme(Brushes.Blue); root.DataTemplates.Add(TextTemplate("old"));
        root.Children.Add(button); root.Children.Add(presenter); button.OnAncestryChanged(); presenter.OnAncestryChanged();
        root.Children.Remove(button); root.Children.Remove(presenter);
        // Leave the former host undisposed to catch retained scope references.
        return (button, presenter, new WeakReference(root));
    }

    [TestMethod]
    public void LookupCachesDoNotRetainDetachedParent()
    {
        var detached = DetachedControls(); using var button = detached.Button; using var presenter = detached.Presenter;
        for (var i = 0; i < 3 && detached.Departed.IsAlive; i++)
        { GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect(); }
        Assert.IsFalse(detached.Departed.IsAlive);
        Assert.IsNull(button.TemplateRoot); Assert.AreEqual("item", ((DrawingTextBlock)presenter.PresentedContent!).Text);
        GC.KeepAlive(button); GC.KeepAlive(presenter);
    }

    private sealed class KeyButton : DrawingButton
    {
        public Type Key = typeof(DrawingButton);
        public override Type StyleKey => Key;
    }

    [TestMethod]
    public void ChangingVirtualStyleKeyInvalidatesOtherwiseStableScope()
    {
        using var root = new DrawingPanel { Theme = null };
        using var button = new KeyButton(); root.Children.Add(button);
        root.Resources[typeof(DrawingButton)] = Theme(Brushes.Blue);
        root.Resources[typeof(DrawingTextBlock)] = new DrawingControlTheme(typeof(DrawingTextBlock),
            new DrawingStyleSheet([new DrawingStyleRule(DrawingStyleSelector.Any,
                [new DrawingStyleSetter(DrawingElement.BackgroundProperty, Brushes.Green)])]));
        button.OnAncestryChanged(); Assert.AreEqual(Brushes.Blue, button.Background);
        button.Key = typeof(DrawingTextBlock); button.OnAncestryChanged(); Assert.AreEqual(Brushes.Green, button.Background);
        button.Key = typeof(DrawingButton); button.OnAncestryChanged(); Assert.AreEqual(Brushes.Blue, button.Background);
    }

    private sealed class CustomLookupParent : DrawingPanel, IDrawingElement
    {
        public DrawingControlTheme? Resolved;
        bool IDrawingElement.TryFindResource(object key, object? variant, out object? resource)
        {
            if (Equals(key, typeof(DrawingButton))) { resource = Resolved; return true; }
            return TryFindResource(key, variant, out resource);
        }
    }

    [TestMethod]
    public void CustomAncestorLookupRemainsLiveWithoutDictionaryMutation()
    {
        using var root = new CustomLookupParent { Theme = null, Resolved = Theme(Brushes.Blue) };
        using var button = new DrawingButton(); root.Children.Add(button);
        Assert.AreEqual(Brushes.Blue, button.Background);
        root.Resolved = Theme(Brushes.Green); button.OnAncestryChanged();
        Assert.AreEqual(Brushes.Green, button.Background);
        root.Resolved = null; button.OnAncestryChanged(); Assert.IsNull(button.TemplateRoot);
    }

    [TestMethod]
    public void StandardParentStillCachesDictionaryWalkThroughCustomPageAncestor()
    {
        using var page = new CustomLookupParent { Theme = null, Resolved = Theme(Brushes.Red) };
        using var inner = new DrawingPanel { Theme = null }; page.Children.Add(inner);
        using var button = new DrawingButton(); inner.Children.Add(button);
        page.Resources[typeof(DrawingButton)] = Theme(Brushes.Blue);
        Assert.AreEqual(Brushes.Blue, button.Background, "The existing standard parent walks dictionaries, not outer lookup overrides.");
        var saved = RenderPerformanceDiagnostics.Sink; var lookups = 0;
        RenderPerformanceDiagnostics.Sink = (stage, _, _) => { if (stage == "Styles.Theme.Lookup") lookups++; };
        try
        {
            for (var i = 0; i < 20; i++) button.OnAncestryChanged();
            Assert.AreEqual(0, lookups, "A normal shared custom page must not disable all descendant optimization.");
            page.Resources[typeof(DrawingButton)] = Theme(Brushes.Green);
            Assert.IsTrue(lookups > 0); Assert.AreEqual(Brushes.Green, button.Background);
        }
        finally { RenderPerformanceDiagnostics.Sink = saved; }
    }
}
