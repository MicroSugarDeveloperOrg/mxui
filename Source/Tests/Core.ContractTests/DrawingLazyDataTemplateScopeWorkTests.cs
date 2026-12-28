using System.Diagnostics;
using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class DrawingLazyDataTemplateScopeWorkTests
{
    private sealed class ForeignHost : DrawingPanel, IDrawingDataTemplateHost
    {
        internal readonly DrawingDataTemplateCollection Declarations = new();
        DrawingDataTemplateCollection IDrawingDataTemplateHost.DataTemplates => Declarations;
    }

    [TestMethod]
    public void FirstAccessKeepsCollectionIdentityAndObservableMutation()
    {
        using var target = new DrawingPanel { Theme = null };
        var collection = target.DataTemplates;
        Assert.AreSame(collection, ((IDrawingDataTemplateHost)target).DataTemplates);
        var changes = 0;
        collection.CollectionChanged += (_, _) => changes++;
        var template = TextTemplate("caption");
        target.DataTemplates.Add(template);
        Assert.AreEqual(1, changes);
        Assert.AreSame(template, DrawingTree.FindDataTemplate(target, "item"));
        target.DataTemplates.Clear();
        Assert.AreEqual(2, changes);
        Assert.AreSame(collection, target.DataTemplates);
        Assert.IsNull(DrawingTree.FindDataTemplate(target, "item"));
    }

    [TestMethod]
    public void FirstDeclarationAddedAfterPresentationStillReplacesTheFallback()
    {
        using var root = new DrawingPanel { Theme = null };
        using var presenter = new DrawingContentPresenter { Theme = null, Content = "item" };
        root.Children.Add(presenter);
        Assert.AreEqual("item", ((DrawingTextBlock)presenter.PresentedContent!).Text);
        root.DataTemplates.Add(TextTemplate("late declaration"));
        Assert.AreEqual("late declaration", ((DrawingTextBlock)presenter.PresentedContent!).Text);
        root.DataTemplates.Clear();
        Assert.AreEqual("item", ((DrawingTextBlock)presenter.PresentedContent!).Text);
        root.Children.Remove(presenter);
        root.DataTemplates.Add(TextTemplate("departed"));
        Assert.AreEqual("item", ((DrawingTextBlock)presenter.PresentedContent!).Text);
    }

    [TestMethod]
    public void ExplicitThirdPartyHostKeepsItsOwnCollectionAndLateNotifications()
    {
        using var root = new ForeignHost { Theme = null };
        using var presenter = new DrawingContentPresenter { Theme = null, Content = "item" };
        root.Children.Add(presenter);
        root.DataTemplates.Add(TextTemplate("base is not the custom interface"));
        Assert.AreEqual("item", ((DrawingTextBlock)presenter.PresentedContent!).Text);
        root.Declarations.Add(TextTemplate("custom host"));
        Assert.AreEqual("custom host", ((DrawingTextBlock)presenter.PresentedContent!).Text);
        root.Declarations.Clear();
        Assert.AreEqual("item", ((DrawingTextBlock)presenter.PresentedContent!).Text);
    }

    [TestCategory("Performance")]
    [TestMethod]
    public void ColdCardNodesAvoidAllocatingUnusedTemplateCollections()
    {
        // Match the Overview's 95 cards × 13 layout/text nodes. This measures
        // construction only, without themes, browser layout or painting; it is
        // not an end-to-end Gallery performance result.
        const int count = 95 * 13;
        using (var warm = new DrawingBorder { Theme = null }) _ = warm.DataTemplates;
        var nodes = new DrawingBorder[count];
        var allocated = GC.GetAllocatedBytesForCurrentThread();
        var clock = Stopwatch.StartNew();
        for (var index = 0; index < nodes.Length; index++) nodes[index] = new() { Theme = null };
        clock.Stop();
        var nodeBytes = GC.GetAllocatedBytesForCurrentThread() - allocated;
        allocated = GC.GetAllocatedBytesForCurrentThread();
        foreach (var node in nodes) _ = node.DataTemplates;
        var declarationBytes = GC.GetAllocatedBytesForCurrentThread() - allocated;
        Console.WriteLine($"95 × 13 cold border nodes: {clock.Elapsed.TotalMilliseconds:F3} ms, {nodeBytes} B; first declaration access: {declarationBytes} B.");
        Assert.IsTrue(declarationBytes >= count * 64L,
            $"Unused template collections must remain unallocated until first access: {declarationBytes} B.");
        foreach (var node in nodes) node.Dispose();
    }

    private static DrawingDataTemplate TextTemplate(string text)
        => new(_ => new DrawingTextBlock { Theme = null, Text = text }, typeof(string));
}
