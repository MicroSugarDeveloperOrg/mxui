using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.GTK4.Rendering;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DeferredStaticResourceTests
{
    [TestMethod]
    public void ConstructedViewFindsAntEditorOnJoiningScene()
    {
        using var grid = new DrawingDataGrid();
        using var view = new DrawingPanel();
        view.Children.Add(grid);
        const string key = "DataGrid.DistinctMatchesEditor";
        grid.SetStaticResource(DrawingDataGrid.DistinctEditorTemplateProperty, key);
        Assert.IsFalse(grid.TryFindResource(key, out _));
        using var scene = new DrawingScene(null);
        scene.OnLoaded();
        using var theme = AntDesignStyles.Attach(scene);
        scene.Children.Add(view);
        Assert.IsTrue(scene.TryFindResource(key, out var expected));
        Assert.AreSame(expected, grid.DistinctEditorTemplate);
    }

    [TestMethod]
    public void TemplateChildCapturesFirstValueAcrossReplacementAndReparenting()
    {
        using var scene = new DrawingScene(null);
        scene.OnLoaded();
        using var first = new DrawingPanel();
        using var second = new DrawingPanel();
        scene.Children.Add(first);
        scene.Children.Add(second);
        first.Resources["size"] = 42d;
        second.Resources["size"] = 55d;
        using var button = new DrawingButton { Template = new DrawingControlTemplate(_ =>
        {
            var part = new DrawingBorder();
            part.SetStaticResource(DrawingElement.WidthProperty, "size");
            return part;
        }) };
        button.ApplyTemplate();
        first.Children.Add(button);
        var child = (DrawingBorder)button.TemplateRoot!;
        Assert.AreEqual(42d, child.Width);
        first.Resources["size"] = 99d;
        first.Children.Remove(button);
        second.Children.Add(button);
        Assert.AreSame(child, button.TemplateRoot);
        Assert.AreEqual(42d, child.Width);
        Assert.AreEqual(ValueSource.Local, child.GetValueSource(DrawingElement.WidthProperty));
    }

    [TestMethod]
    public void LaterAssignmentWinsBeforeAttachment()
    {
        using var child = new DrawingBorder();
        child.SetStaticResource(DrawingElement.WidthProperty, "old");
        child.SetStaticResource(DrawingElement.WidthProperty, "new");
        child.SetStaticResource(DrawingElement.HeightProperty, "height");
        child.Height = 25;
        child.Resources["old"] = 10d;
        child.Resources["new"] = 20d;
        child.Resources["height"] = 30d;
        child.Resources["new"] = 40d;
        Assert.AreEqual(20d, child.Width);
        Assert.AreEqual(25d, child.Height);
    }

    [TestMethod]
    public void MissingKeyThrowsAtSceneAttachment()
    {
        using var scene = new DrawingScene(null);
        scene.OnLoaded();
        using var child = new DrawingBorder();
        child.SetStaticResource(DrawingElement.WidthProperty, "missing-width");
        var error = Assert.ThrowsExactly<KeyNotFoundException>(() => scene.Children.Add(child));
        StringAssert.Contains(error.Message, "missing-width");
    }

    [TestMethod]
    public void AttachedLookupIsImmediateAndMissingKeyLeavesOldValue()
    {
        using var scene = new DrawingScene(null);
        scene.OnLoaded();
        using var child = new DrawingBorder();
        scene.Resources["width"] = 18d;
        scene.Children.Add(child);
        child.SetStaticResource(DrawingElement.WidthProperty, "width");
        Assert.AreEqual(18d, child.Width);
        var error = Assert.ThrowsExactly<KeyNotFoundException>(() => child.SetStaticResource(DrawingElement.WidthProperty, "unknown"));
        StringAssert.Contains(error.Message, "unknown");
        Assert.AreEqual(18d, child.Width);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void MissingKeyDoesNotInterruptMountOfSiblingsAndDescendants(bool multiple)
    {
        using var scene = new DrawingScene(null);
        scene.Resources["valid"] = 48d;
        scene.OnLoaded();
        using var root = new DrawingPanel();
        var missing = new DrawingPanel();
        var descendant = new DrawingBorder();
        var sibling = new DrawingBorder();
        missing.SetStaticResource(DrawingElement.WidthProperty, "missing-first");
        descendant.SetStaticResource(DrawingElement.WidthProperty, "valid");
        sibling.SetStaticResource(DrawingElement.WidthProperty, "valid");
        if (multiple) sibling.SetStaticResource(DrawingElement.HeightProperty, "missing-second");
        missing.Children.Add(descendant);
        root.Children.Add(missing);
        root.Children.Add(sibling);
        var nodes = new DrawingElement[] { root, missing, descendant, sibling };
        var visual = new List<DrawingElement>();
        var logical = new List<DrawingElement>();
        var attachedVisual = new List<DrawingElement>();
        var attachedLogical = new List<DrawingElement>();
        foreach (var node in nodes)
        {
            node.AttachedToVisualTree += (_, _) => attachedVisual.Add(node);
            node.AttachedToLogicalTree += (_, _) => attachedLogical.Add(node);
            node.VisualRootChanged += (_, _) => visual.Add(node);
            node.LogicalRootChanged += (_, _) => logical.Add(node);
        }

        var error = Assert.ThrowsExactly<KeyNotFoundException>(() => scene.Children.Add(root));
        StringAssert.Contains(error.Message, "missing-first");
        CollectionAssert.AreEquivalent(nodes, visual);
        CollectionAssert.AreEquivalent(nodes, logical);
        CollectionAssert.AreEquivalent(nodes, attachedVisual);
        CollectionAssert.AreEquivalent(nodes, attachedLogical);
        foreach (var node in nodes)
        {
            Assert.AreSame(scene, node.VisualRoot);
            Assert.AreSame(scene, node.LogicalRoot);
            object expected = node == root ? scene : node == descendant ? missing : root;
            Assert.AreSame(expected, node.VisualParent);
            Assert.AreSame(expected, node.LogicalParent);
        }
        Assert.AreEqual(48d, descendant.Width);
        Assert.AreEqual(48d, sibling.Width);

        using var extra = new DrawingBorder();
        scene.Children.Add(extra);
        Assert.AreSame(scene, extra.VisualRoot);
        var backend = TestSnapshots.Create();
        var size = new DrawingSnapshotOptions(new Size(100, 100));
        Assert.AreEqual(100, scene.RenderToImage(backend, size).PixelWidth);
        scene.Children.Remove(extra);
        scene.Children.Remove(root);
        Assert.IsNull(extra.VisualRoot);
        Assert.IsNull(descendant.LogicalRoot);
        Assert.AreEqual(100, scene.RenderToImage(backend, size).PixelWidth);
    }
}
