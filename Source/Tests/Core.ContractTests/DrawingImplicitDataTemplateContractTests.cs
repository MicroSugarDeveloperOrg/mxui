using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingImplicitDataTemplateContractTests
{
    private interface ICaption { }
    private class Caption : ICaption { }
    private sealed class FeaturedCaption : Caption { }
    private sealed class App : MxuiApplication
    {
        protected override Task<bool> OnStarting() => Task.FromResult(true);
        protected override Task<IVirtualView?> OnCreating() => Task.FromResult<IVirtualView?>(null);
        protected override Task<bool> OnStopping() => Task.FromResult(true);
        protected override Task<bool> OnStopped() => Task.FromResult(true);
    }
    private static DrawingDataTemplate Template(string text, Type? dataType = null)
        => new(_ => new DrawingTextBlock { Text = text, Theme = null }, dataType);

    [TestMethod]
    public void NearestHostAndDeclarationOrderWinWithoutMostSpecificTypeSorting()
    {
        using var parent = new DrawingStack();
        using var presenter = new DrawingContentPresenter();
        parent.Children.Add(presenter);
        var general = Template("interface", typeof(ICaption));
        var specific = Template("derived", typeof(FeaturedCaption));
        parent.DataTemplates.Add(general);
        parent.DataTemplates.Add(specific);
        var item = new FeaturedCaption();
        Assert.AreSame(general, DrawingTree.FindDataTemplate(presenter, item));
        parent.DataTemplates.Move(1, 0);
        Assert.AreSame(specific, DrawingTree.FindDataTemplate(presenter, item));
        presenter.DataTemplates.Add(general);
        Assert.AreSame(general, DrawingTree.FindDataTemplate(presenter, item));
        Assert.AreSame(specific, DrawingTree.FindDataTemplate(presenter, item, specific));
        Assert.AreSame(general, DrawingTree.FindDataTemplate(presenter, item, Template("mismatch", typeof(string))));
        var legacy = Template("untyped");
        Assert.AreSame(legacy, DrawingTree.FindDataTemplate(presenter, item, legacy));
    }

    [TestMethod]
    public void PresenterRefreshesAfterCollectionChangesAndReparentingAndReleasesOldTrees()
    {
        using var first = new DrawingStack();
        using var second = new DrawingStack();
        using var presenter = new DrawingContentPresenter { Content = new Caption() };
        first.DataTemplates.Add(Template("first", typeof(ICaption)));
        second.DataTemplates.Add(Template("second", typeof(ICaption)));
        first.Children.Add(presenter);
        var original = presenter.PresentedContent!;
        Assert.AreEqual("first", ((DrawingTextBlock)original).Text);
        var local = Template("local", typeof(Caption));
        presenter.DataTemplates.Add(local);
        Assert.IsTrue(original.IsDisposed);
        Assert.AreEqual("local", ((DrawingTextBlock)presenter.PresentedContent!).Text);
        presenter.DataTemplates.Clear();
        first.Children.Remove(presenter);
        second.Children.Add(presenter);
        Assert.AreEqual("second", ((DrawingTextBlock)presenter.PresentedContent!).Text);
        presenter.Dispose();
        second.DataTemplates.Clear(); // No update reaches the released presenter.
    }

    [TestMethod]
    public void ItemsWithoutExplicitTemplateUseImplicitScopeAndThenTextFallback()
    {
        using var parent = new DrawingStack();
        using var items = new DrawingItemsControl { ItemsSource = new object[] { new Caption(), "plain" } };
        parent.DataTemplates.Add(Template("caption", typeof(ICaption)));
        parent.Children.Add(items);
        Assert.AreEqual(2, items.ItemContainers.Count);
        Assert.AreEqual("caption", ((DrawingTextBlock)items.ItemContainers[0].TemplateRoot!).Text);
        Assert.AreEqual("plain", ((DrawingTextBlock)items.ItemContainers[1].TemplateRoot!).Text);
        var oldRoot = items.ItemContainers[0].TemplateRoot!;
        parent.DataTemplates.Clear();
        Assert.IsTrue(oldRoot.IsDisposed);
        Assert.AreEqual(2, items.ItemContainers.Count);
    }

    [TestMethod]
    public void NativeViewDeclaresDrawingTemplatesWithoutImplementingDrawingHost()
    {
        TestAppContext.EnsureInitialized();
        var app = new App();
        var global = Template("application", typeof(ICaption));
        app.DataTemplates.Add(global);
        using var scene = new DrawingScene(app);
        using var presenter = new DrawingContentPresenter { Content = new Caption() };
        scene.Children.Add(presenter);
        using var native = new UserControl();
        Assert.IsFalse((object)native is IDrawingDataTemplateHost);
        Assert.AreSame(native.DrawingStyleScope.DataTemplates, native.DataTemplates);
        var page = Template("page", typeof(ICaption));
        native.DataTemplates.Add(page);
        scene.SetNativeStyleScopes(new[] { native.DrawingStyleScope });
        Assert.AreSame(page, DrawingTree.FindDataTemplate(presenter, presenter.Content));
        native.DataTemplates.Clear();
        Assert.AreSame(global, DrawingTree.FindDataTemplate(presenter, presenter.Content));
        scene.SetNativeStyleScopes(Array.Empty<DrawingStyleScope>());
        Assert.AreEqual("application", ((DrawingTextBlock)presenter.PresentedContent!).Text);
    }

    [TestMethod]
    public void BorrowedDeclarationResourcesIgnoreConsumerShadowAndFollowDeclarationAncestry()
    {
        using var first = new DrawingStack();
        using var second = new DrawingStack();
        using var declaration = new DrawingStack();
        using var consumer = new DrawingContentPresenter();
        first.Resources["ink"] = Brushes.Blue;
        second.Resources["ink"] = Brushes.Green;
        consumer.Resources["ink"] = Brushes.Red;
        first.Children.Add(declaration);
        declaration.Children.Add(consumer);
        using var generated = DrawingTemplateResources.Build(declaration, resources =>
        {
            var root = new DrawingTextBlock();
            root.Resources.MergedDictionaries.Add(resources);
            root.SetStaticResource(DrawingTextBlock.ForegroundProperty, "ink");
            root.SetDynamicResource(DrawingElement.BackgroundProperty, "ink");
            return root;
        });
        Assert.AreSame(Brushes.Blue, generated.Foreground);
        Assert.AreSame(Brushes.Blue, generated.Background);
        first.Children.Remove(declaration);
        second.Children.Add(declaration);
        Assert.AreSame(Brushes.Blue, generated.Foreground); // StaticResource remains a snapshot.
        Assert.AreSame(Brushes.Green, generated.Background);
        generated.Dispose();
        Assert.AreEqual(0, generated.Resources.MergedDictionaries.Count);
        Assert.AreSame(Brushes.Green, second.Resources["ink"]);
    }

    [TestMethod]
    public void BorrowedScopeSkipsUnchangedAncestryButKeepsLiveValuesAndReparenting()
    {
        using var first = new DrawingPanel { Theme = null }; using var second = new DrawingPanel { Theme = null };
        using var declaration = new DrawingPanel { Theme = null };
        first.Resources["ink"] = Brushes.Blue; second.Resources["ink"] = Brushes.Green;
        first.Children.Add(declaration);
        using var generated = DrawingTemplateResources.Build(declaration, resources =>
        {
            var root = new DrawingBorder { Theme = null };
            root.Resources.MergedDictionaries.Add(resources);
            root.SetDynamicResource(DrawingElement.BackgroundProperty, "ink"); return root;
        });
        var rebuilds = 0; var thread = Environment.CurrentManagedThreadId;
        using var timing = MicroSugar.Mxui.Rendering.RenderPerformanceDiagnostics.Subscribe(sample =>
        { if (sample.ThreadId == thread && sample.Stage == "Template.Resources.Rebuild") rebuilds++; });
        for (var index = 0; index < 20; index++) declaration.OnAncestryChanged();
        Assert.AreEqual(0, rebuilds); Assert.AreSame(Brushes.Blue, generated.Background);
        first.Resources["ink"] = Brushes.Red; Assert.AreSame(Brushes.Red, generated.Background);
        first.Children.Remove(declaration); second.Children.Add(declaration);
        Assert.AreSame(Brushes.Green, generated.Background); Assert.IsTrue(rebuilds > 0);
        generated.Dispose(); first.Resources["ink"] = Brushes.Black; second.Resources["ink"] = Brushes.Black;
        Assert.AreEqual(0, generated.Resources.MergedDictionaries.Count);
    }

    [TestMethod]
    public void BorrowedScopeConvergesAfterReentrantMoveAndRetirement()
    {
        using var first = new DrawingPanel { Theme = null }; using var final = new DrawingPanel { Theme = null };
        using var declaration = new DrawingPanel { Theme = null };
        first.Resources["ink"] = Brushes.Blue; final.Resources["ink"] = Brushes.Gold; first.Children.Add(declaration);
        DrawingResourceDictionary scope = null!;
        using var generated = DrawingTemplateResources.Build(declaration, resources =>
        {
            scope = resources; var root = new DrawingBorder { Theme = null };
            root.Resources.MergedDictionaries.Add(resources); root.SetDynamicResource(DrawingElement.BackgroundProperty, "ink"); return root;
        });
        var move = true;
        EventHandler<DrawingResourceChangedEventArgs> moved = (_, _) =>
        { if (move) { move = false; final.Children.Add(declaration); } };
        scope.Changed += moved;
        first.Children.Remove(declaration);
        scope.Changed -= moved;
        Assert.AreSame(final, declaration.LogicalParent, "Reentrant move reached final parent.");
        Assert.AreSame(final.Resources, scope.MergedDictionaries[0], "Final resource dictionary was replayed.");
        Assert.AreSame(Brushes.Gold, generated.Background, "Live borrowed value converged.");
        scope.Changed += (_, _) => generated.Dispose();
        final.Children.Remove(declaration);
        Assert.IsTrue(generated.IsDisposed); Assert.AreEqual(0, scope.MergedDictionaries.Count);
    }

    [TestCategory("Performance")]
    [TestMethod]
    public void MovingDeepTemplateScopesPublishesNoIntermediateResourceValue()
    {
        using var first = new DrawingPanel { Theme = null };
        using var second = new DrawingPanel { Theme = null };
        first.Resources["ink"] = Brushes.Blue; second.Resources["ink"] = Brushes.Green;
        DrawingPanel Branch(DrawingPanel root)
        {
            for (var depth = 0; depth < 8; depth++)
            { var child = new DrawingPanel { Theme = null }; root.Children.Add(child); root = child; }
            return root;
        }
        var firstBranch = Branch(first); var secondBranch = Branch(second);
        using var declaration = new DrawingPanel { Theme = null }; firstBranch.Children.Add(declaration);
        var generated = new List<DrawingBorder>(); var notifications = 0;
        for (var index = 0; index < 100; index++)
        {
            var root = DrawingTemplateResources.Build(declaration, resources =>
            {
                var border = new DrawingBorder { Theme = null };
                border.Resources.MergedDictionaries.Add(resources);
                border.SetDynamicResource(DrawingElement.BackgroundProperty, "ink"); return border;
            });
            root.PropertyChanged += (_, args) =>
            {
                if (args.PropertyName != nameof(DrawingElement.Background)) return;
                notifications++;
                Assert.IsTrue(ReferenceEquals(root.Background, Brushes.Green) || ReferenceEquals(root.Background, Brushes.Blue),
                    "An ancestry replacement must not publish a temporary missing resource.");
            };
            generated.Add(root);
        }
        try
        {
            var allocated = GC.GetAllocatedBytesForCurrentThread();
            var watch = System.Diagnostics.Stopwatch.StartNew();
            DrawingTree.MoveVisual(declaration, secondBranch.Children, 0);
            allocated = GC.GetAllocatedBytesForCurrentThread() - allocated;
            Console.WriteLine($"Move 100 borrowed scopes, depth 8: {watch.Elapsed.TotalMilliseconds:F3} ms, {allocated} B.");
            Assert.AreEqual(100, notifications);
            Assert.IsTrue(generated.All(root => ReferenceEquals(root.Background, Brushes.Green)));
            Assert.IsLessThan(8L * 1024 * 1024, allocated);
            Assert.IsLessThan(500d, watch.Elapsed.TotalMilliseconds);
            notifications = 0; first.Resources["ink"] = Brushes.Red; Assert.AreEqual(0, notifications);
            second.Resources["ink"] = Brushes.Blue; Assert.AreEqual(100, notifications);
        }
        finally { foreach (var root in generated) root.Dispose(); }
    }

    [TestMethod]
    public void BorrowedScopeCanObserveRetiredDeclarationWithoutRetryingForever()
    {
        using var declaration = new DrawingPanel { Theme = null };
        DrawingResourceDictionary scope = null!;
        using var generated = DrawingTemplateResources.Build(declaration, resources =>
        {
            scope = resources;
            var root = new DrawingBorder { Theme = null };
            root.Resources.MergedDictionaries.Add(resources); return root;
        });
        declaration.Dispose();
        declaration.OnAncestryChanged(); declaration.OnAncestryChanged();
        Assert.AreEqual(0, scope.MergedDictionaries.Count);
        Assert.IsFalse(generated.IsDisposed);
    }

    [TestMethod]
    public void ResourceScopeCannotClaimItsBorrowedDeclarationAsGeneratedContent()
    {
        using var declaration = new DrawingStack();
        Assert.ThrowsExactly<InvalidOperationException>(() =>
            DrawingTemplateResources.Build(declaration, _ => declaration));
        Assert.IsFalse(declaration.IsDisposed);
    }
}
