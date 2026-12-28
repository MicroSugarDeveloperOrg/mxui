using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingTemplateSelectionContractTests
{
    [TestMethod]
    public void ExplicitTemplateContainersSurviveReparentingAndUnrelatedDeclarations()
    {
        using var first = new DrawingPanel { Theme = null };
        using var second = new DrawingPanel { Theme = null, RequestedThemeVariant = ThemeVariant.Dark };
        var creations = 0;
        using var items = new DrawingItemsControl { Theme = null,
            ItemTemplate = new DrawingDataTemplate(data =>
            { creations++; return new DrawingTextBlock { Theme = null, Text = data?.ToString() }; }),
            ItemsSource = new[] { "first", "second" } };
        var original = items.ItemContainers.ToArray();
        var firstRoot = (DrawingTextBlock)original[0].TemplateRoot!;
        firstRoot.Text = "retained state";
        first.Children.Add(items);
        first.DataTemplates.Add(new DrawingDataTemplate(_ => new DrawingTextBlock(), typeof(string)));
        first.Children.Remove(items);
        second.Children.Add(items);
        items.OnAncestryChanged();
        CollectionAssert.AreEqual(original, items.ItemContainers.ToArray());
        Assert.AreEqual(2, creations);
        Assert.AreEqual("retained state", firstRoot.Text);
        Assert.AreEqual(ThemeVariant.Dark, firstRoot.ActualThemeVariant,
            "Keeping generated objects must not suppress inherited appearance updates.");
        items.RefreshItems();
        Assert.AreEqual(4, creations, "Explicit RefreshItems still requests reconstruction.");
        Assert.IsTrue(original.All(container => container.IsDisposed));
    }

    [TestMethod]
    public void ImplicitSelectionRebuildsOnlyWhenWinningTemplateChanges()
    {
        using var parent = new DrawingPanel { Theme = null };
        using var items = new DrawingItemsControl { Theme = null, ItemsSource = new[] { "item" } };
        parent.Children.Add(items);
        var fallback = items.ItemContainers[0];
        parent.DataTemplates.Add(new DrawingDataTemplate(_ => new DrawingTextBlock(), typeof(int)));
        Assert.AreSame(fallback, items.ItemContainers[0]);
        var first = new DrawingDataTemplate(_ => new DrawingTextBlock { Theme = null, Text = "first" }, typeof(string));
        var second = new DrawingDataTemplate(_ => new DrawingTextBlock { Theme = null, Text = "second" }, typeof(string));
        parent.DataTemplates.Add(first);
        Assert.IsTrue(fallback.IsDisposed);
        var firstContainer = items.ItemContainers[0];
        parent.DataTemplates.Add(second);
        Assert.AreSame(firstContainer, items.ItemContainers[0], "The earlier matching declaration still wins.");
        parent.DataTemplates.Move(2, 0);
        Assert.IsTrue(firstContainer.IsDisposed);
        Assert.AreEqual("second", ((DrawingTextBlock)items.ItemContainers[0].TemplateRoot!).Text);
        var secondContainer = items.ItemContainers[0];
        parent.DataTemplates.Remove(second);
        Assert.IsTrue(secondContainer.IsDisposed);
        Assert.AreEqual("first", ((DrawingTextBlock)items.ItemContainers[0].TemplateRoot!).Text);
        parent.DataTemplates.Clear();
        Assert.AreEqual("item", ((DrawingTextBlock)items.ItemContainers[0].TemplateRoot!).Text);
    }

    [TestMethod]
    public void NonMatchingExplicitTemplateStillUsesAndTracksImplicitFallback()
    {
        using var parent = new DrawingPanel { Theme = null };
        using var items = new DrawingItemsControl { Theme = null,
            ItemTemplate = new DrawingDataTemplate(_ => new DrawingTextBlock(), typeof(int)),
            ItemsSource = new[] { "item" } };
        parent.Children.Add(items);
        var original = items.ItemContainers[0];
        parent.DataTemplates.Add(new DrawingDataTemplate(_ => new DrawingTextBlock { Theme = null, Text = "implicit" }, typeof(string)));
        Assert.IsTrue(original.IsDisposed);
        Assert.AreEqual("implicit", ((DrawingTextBlock)items.ItemContainers[0].TemplateRoot!).Text);
    }

    private sealed class ScopedItems : DrawingItemsControl
    {
        private IDrawingElement? _scope;
        protected override IDrawingElement DataTemplateScope => _scope ?? this;
        internal void SetScope(IDrawingElement scope) { _scope = scope; OnAncestryChanged(); }
    }

    [TestMethod]
    public void SameContextualTemplateWithDifferentFactoryScopeRebuilds()
    {
        using var first = new DrawingPanel { Theme = null, StyleId = "first" };
        using var second = new DrawingPanel { Theme = null, StyleId = "second" };
        using var items = new ScopedItems { Theme = null };
        items.SetScope(first);
        items.ItemTemplate = new DrawingDataTemplate((_, host) =>
            new DrawingTextBlock { Theme = null, Text = ((DrawingControl)host!).StyleId }, typeof(string));
        items.ItemsSource = new[] { "item" };
        var original = items.ItemContainers[0];
        Assert.AreEqual("first", ((DrawingTextBlock)original.TemplateRoot!).Text);
        items.SetScope(second);
        Assert.IsTrue(original.IsDisposed);
        Assert.AreEqual("second", ((DrawingTextBlock)items.ItemContainers[0].TemplateRoot!).Text);
    }

    private sealed class CallbackTemplate(Func<object?, bool> match) : IDrawingTypedDataTemplate
    {
        public Type? DataType => null;
        public bool Match(object? item) => match(item);
        public IDrawingElement Create(object? item) => new DrawingTextBlock { Theme = null, Text = item?.ToString() };
    }

    [TestMethod]
    public void ReentrantMatchSourceChangeIsProcessedAfterSelectionCheck()
    {
        using var items = new DrawingItemsControl { Theme = null };
        var armed = false;
        items.ItemTemplate = new CallbackTemplate(_ =>
        {
            if (armed) { armed = false; items.ItemsSource = new[] { "new" }; }
            return true;
        });
        items.ItemsSource = new[] { "old" };
        var original = items.ItemContainers[0];
        armed = true;
        items.OnAncestryChanged();
        Assert.IsTrue(original.IsDisposed);
        Assert.AreEqual("new", items.ItemContainers[0].Item);
        Assert.AreEqual("new", ((DrawingTextBlock)items.ItemContainers[0].TemplateRoot!).Text);
    }

    [TestMethod]
    public void ObserverKeepsCommonHostSubscriptionOrderAndReleasesDepartedHosts()
    {
        using var root = new DrawingPanel { Theme = null };
        using var first = new DrawingPanel { Theme = null };
        using var second = new DrawingPanel { Theme = null };
        using var target = new DrawingTextBlock { Theme = null };
        root.Children.Add(first); root.Children.Add(second); first.Children.Add(target);
        var calls = new List<string>();
        using var observer = new DrawingDataTemplateObserver(target, () => calls.Add("observer"));
        root.DataTemplates.CollectionChanged += (_, _) => calls.Add("external");
        target.OnAncestryChanged();
        calls.Clear();
        root.DataTemplates.Add(new DrawingDataTemplate(_ => new DrawingTextBlock()));
        CollectionAssert.AreEqual(new[] { "observer", "external" }, calls);
        first.Children.Remove(target); second.Children.Add(target);
        calls.Clear();
        first.DataTemplates.Add(new DrawingDataTemplate(_ => new DrawingTextBlock()));
        Assert.AreEqual(0, calls.Count);
        second.DataTemplates.Add(new DrawingDataTemplate(_ => new DrawingTextBlock()));
        CollectionAssert.AreEqual(new[] { "observer" }, calls);
        observer.Dispose(); calls.Clear();
        second.DataTemplates.Clear();
        Assert.AreEqual(0, calls.Count);
    }
}
