using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingMembershipDeltaTests
{
    private sealed class Presenter : DrawingControl, IDrawingContainer
    {
        public DrawingElementCollection Children { get; }
        IDrawingElementCollection IDrawingContainer.Children => Children;
        public Presenter() => Children = new(this, DrawingChildRelationship.Visual);
    }

    private static DrawingStyleSheet Sheet(BindableProperty property) => new([
        new DrawingStyleRule(DrawingStyleSelector.ForType<DrawingButton>(), [new DrawingStyleSetter(property, 31d)])
    ]);

    [TestMethod]
    public void RandomMutationsMatchAFreshTraversalAfterEveryStep()
    {
        using var root = new DrawingPanel();
        using var left = new DrawingPanel();
        using var right = new DrawingPanel();
        root.Children.Add(left);
        root.Children.Add(right);
        var buttons = Enumerable.Range(0, 24).Select(_ => new DrawingButton { Theme = null }).ToArray();
        using var live = Sheet(DrawingElement.WidthProperty).AttachScope(root);
        var reference = Sheet(DrawingElement.HeightProperty);
        var random = new Random(426);
        for (int step = 0; step < 500; step++)
        {
            var source = random.Next(2) == 0 ? left.Children : right.Children;
            var other = source == left.Children ? right.Children : left.Children;
            var free = buttons.FirstOrDefault(b => b.VisualParent is null);
            int index = random.Next(source.Count);
            switch (random.Next(7))
            {
                case 0 when free != null: source.Add(free); break;
                case 1 when free != null: source.Insert(index, free); break;
                case 2 when free != null && source.Count > 0: source[index] = free; break;
                case 3 when source.Count > 0: source.RemoveAt(index); break;
                case 4: source.Clear(); break;
                case 5 when source.Count > 0: DrawingTree.MoveVisual(source[index], other, other.Count); break;
                case 6 when source.Count > 1: DrawingTree.MoveVisual(source[index], source, 0); break;
                default: if (free != null) source.Add(free); break;
            }
            using var fresh = reference.AttachScope(root);
            foreach (var button in buttons)
            {
                Assert.AreEqual(button.VisualParent != null, button.Width == 31d, $"Membership at step {step}");
                Assert.AreEqual(button.Height, button.Width, $"Style at step {step}");
            }
        }
        foreach (var button in buttons) button.Dispose();
    }

    [TestMethod]
    public void ReentrantNotificationsOutOfOrderReadTheCommittedTree()
    {
        using var root = new DrawingPanel();
        using var first = new DrawingButton { Theme = null };
        using var last = new DrawingButton { Theme = null };
        root.Children.ContentsChanged += (_, _) =>
        {
            if (root.Children.Count == 1 && root.Children[0] == first) root.Children[0] = last;
        };
        using var live = Sheet(DrawingElement.WidthProperty).AttachScope(root);
        root.Children.Add(first);
        Assert.IsTrue(double.IsNaN(first.Width));
        Assert.AreEqual(31d, last.Width);
        root.Children.Clear();
        Assert.IsTrue(double.IsNaN(last.Width));
    }

    [TestMethod]
    public void NestedScopesFollowNetLogicalAndVisualOwnership()
    {
        using var root = new DrawingPanel();
        using var inner = new DrawingPanel();
        using var presenter = new Presenter();
        using var child = new DrawingButton { Theme = null };
        using var temporary = new DrawingButton { Theme = null };
        root.Children.Add(inner);
        inner.Children.Add(presenter);
        using var outer = Sheet(DrawingElement.WidthProperty).AttachScope(root);
        using var nested = Sheet(DrawingElement.HeightProperty).AttachScope(inner);
        using (DrawingStyles.BeginUpdate())
        {
            inner.Children.Add(temporary);
            inner.Children.Remove(temporary);
            inner.LogicalOnlyChildren.Add(child);
            presenter.Children.Add(child);
        }
        Assert.IsTrue(double.IsNaN(temporary.Width) && double.IsNaN(temporary.Height));
        Assert.AreEqual(31d, child.Height);
        Assert.AreEqual(31d, child.Width);
        // Both edges are live, but selector scope follows the logical parent.
        DrawingTree.MoveLogical(child, root.LogicalOnlyChildren, 0);
        Assert.IsTrue(double.IsNaN(child.Height));
        Assert.AreEqual(31d, child.Width);
        DrawingTree.MoveLogical(child, inner.LogicalOnlyChildren, 0);
        Assert.AreEqual(31d, child.Height);
        using (DrawingStyles.BeginUpdate())
        {
            DrawingTree.MoveLogical(child, root.LogicalOnlyChildren, 0);
            presenter.Children.Clear();
        }
        Assert.IsTrue(double.IsNaN(child.Height));
        Assert.AreEqual(31d, child.Width);
        root.LogicalOnlyChildren.Clear();
        Assert.IsTrue(double.IsNaN(child.Width));
    }

    [TestMethod]
    public void ReorderStillUpdatesFirstLastAndNthSelectors()
    {
        using var root = new DrawingPanel();
        using var a = new DrawingButton { Theme = null };
        using var b = new DrawingButton { Theme = null };
        using var c = new DrawingButton { Theme = null };
        root.Children.Add(a);
        root.Children.Add(b);
        root.Children.Add(c);
        static DrawingStyleRule Rule(DrawingStyleSelector position, double width) =>
            new(DrawingStyleSelector.ForType<DrawingButton>().And(position),
                [new DrawingStyleSetter(DrawingElement.WidthProperty, width)]);
        using var live = new DrawingStyleSheet([
            Rule(DrawingStyleSelector.NthChild(0, 1), 11),
            Rule(DrawingStyleSelector.NthChild(0, 2), 22),
            Rule(DrawingStyleSelector.NthLastChild(0, 1), 33)
        ]).AttachScope(root);
        Assert.AreEqual((11d, 22d, 33d), (a.Width, b.Width, c.Width));
        DrawingTree.MoveVisual(c, root.Children, 0);
        Assert.AreEqual((11d, 22d, 33d), (c.Width, a.Width, b.Width));
    }
}
