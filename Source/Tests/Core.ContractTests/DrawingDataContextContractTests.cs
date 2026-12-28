using System.ComponentModel;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingDataContextContractTests
{
    [TestMethod]
    public void LogicalSubtree_InheritsContextAndRaisesNormalPropertyNotification()
    {
        using var root = new DrawingPanel();
        using var child = new DrawingPanel();
        using var leaf = new DrawingButton();
        root.Children.Add(child);
        child.Children.Add(leaf);
        var context = new object();
        var changes = new List<string?>();
        ((INotifyPropertyChanged)leaf).PropertyChanged += (_, e) => changes.Add(e.PropertyName);

        root.DataContext = context;

        Assert.AreSame(context, child.DataContext);
        Assert.AreSame(context, leaf.DataContext);
        Assert.AreEqual(ValueSource.Inherited, leaf.GetValueSource(DrawingElement.DataContextProperty));
        CollectionAssert.Contains(changes, nameof(DrawingElement.DataContext));
    }

    [TestMethod]
    public void LocalNull_BlocksInheritanceUntilLocalValueIsCleared()
    {
        using var root = new DrawingPanel { DataContext = new object() };
        using var child = new DrawingButton { DataContext = null };
        root.Children.Add(child);

        Assert.IsNull(child.DataContext);
        Assert.AreEqual(ValueSource.Local, child.GetValueSource(DrawingElement.DataContextProperty));

        child.ClearValue(DrawingElement.DataContextProperty);

        Assert.AreSame(root.DataContext, child.DataContext);
        Assert.AreEqual(ValueSource.Inherited, child.GetValueSource(DrawingElement.DataContextProperty));
    }

    [TestMethod]
    public void LogicalParent_WinsOverTemplatedParentAndFallbackReturnsAfterDetach()
    {
        var logicalContext = new object();
        var templateContext = new object();
        using var logical = new DrawingPanel { DataContext = logicalContext };
        using var template = new DrawingPanel { DataContext = templateContext };
        using var child = new DrawingButton();

        DrawingTree.SetTemplatedParent(child, template);
        Assert.AreSame(templateContext, child.DataContext);

        logical.Children.Add(child);
        Assert.AreSame(logicalContext, child.DataContext);

        template.DataContext = new object();
        Assert.AreSame(logicalContext, child.DataContext);

        logical.Children.Remove(child);
        Assert.AreSame(template.DataContext, child.DataContext);
    }

    [TestMethod]
    public void LogicalOnlyChildren_InheritAndReparentToCommittedContext()
    {
        var firstContext = new object();
        var secondContext = new object();
        using var first = new DrawingPanel { DataContext = firstContext };
        using var second = new DrawingPanel { DataContext = secondContext };
        using var child = new DrawingButton();

        first.LogicalOnlyChildren.Add(child);
        Assert.AreSame(firstContext, child.DataContext);
        Assert.IsNull(child.VisualParent);

        DrawingTree.MoveLogical(child, second.LogicalOnlyChildren, 0);

        Assert.AreSame(secondContext, child.DataContext);
        Assert.AreSame(second, child.LogicalParent);
    }

    [TestMethod]
    public void DataContext_IsPartOfTheDrawingElementContractAndStaticRegistry()
    {
        using IDrawingElement element = new DrawingButton();
        var context = new object();
        element.DataContext = context;

        Assert.AreSame(context, element.DataContext);
        Assert.AreSame(
            DrawingElement.DataContextProperty,
            BindableProperty.FindRegistered(typeof(DrawingButton), nameof(DrawingElement.DataContext)));
    }
}
