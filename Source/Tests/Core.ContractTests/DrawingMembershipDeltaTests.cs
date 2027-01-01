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

    [TestMethod]
    public void BatchedMultiCollectionAndRepeatedSameCollectionMutationsMatchFreshTraversal()
    {
        using var root = new DrawingPanel();
        var panels = Enumerable.Range(0, 6).Select(_ => new DrawingPanel()).ToArray();
        foreach (var p in panels) root.Children.Add(p);
        var buttons = Enumerable.Range(0, 12).Select(_ => new DrawingButton { Theme = null }).ToArray();
        panels[0].Children.Add(buttons[0]);
        panels[0].Children.Add(buttons[1]);
        panels[1].Children.Add(buttons[2]);

        using var live = Sheet(DrawingElement.WidthProperty).AttachScope(root);
        using (DrawingStyles.BeginUpdate())
        {
            // Touch multiple distinct collections in one batch and mutate the same
            // collections repeatedly before the batch flushes.
            panels[0].Children.Remove(buttons[0]);
            panels[0].Children.Add(buttons[0]); // remove then re-add
            panels[0].Children.Clear();
            panels[0].Children.Add(buttons[3]);
            panels[0].Children.Remove(buttons[3]); // add then remove
            panels[0].Children.Add(buttons[4]);

            DrawingTree.MoveVisual(buttons[2], panels[1].Children, 0); // reorder then add
            panels[1].Children.Add(buttons[5]);

            panels[2].Children.Add(buttons[6]);
            panels[3].Children.Add(buttons[7]);
            panels[4].Children.Add(buttons[8]);
            panels[5].Children.Add(buttons[9]);
            panels[5].Children.Remove(buttons[9]);
        }

        using var reference = Sheet(DrawingElement.HeightProperty).AttachScope(root);
        foreach (var button in buttons)
        {
            Assert.AreEqual(button.VisualParent != null, button.Width == 31d);
            Assert.AreEqual(button.Height, button.Width);
        }

        // Disposing a scope while a batch has pending changes must remain clean.
        using (DrawingStyles.BeginUpdate())
        {
            panels[2].Children.Add(buttons[10]);
            live.Dispose();
        }
        using var afterDispose = Sheet(DrawingElement.WidthProperty).AttachScope(root);
        panels[2].Children.Add(buttons[11]);
        Assert.AreEqual(31d, buttons[11].Width);

        foreach (var button in buttons) button.Dispose();
        foreach (var p in panels) p.Dispose();
    }

    private sealed class DelegatingContainer(IDrawingElementCollection forwarded) : DrawingControl, IDrawingContainer
    {
        public IDrawingElementCollection Children => forwarded;
    }

    [TestMethod]
    public void ContainerReturningAnotherContainersCollectionKeepsStylesCorrectAfterAddAndRemove()
    {
        using var root = new DrawingPanel();
        using var owner = new DrawingPanel();
        using var proxy = new DelegatingContainer(owner.Children);
        using var initial = new DrawingButton { Theme = null };
        using var added = new DrawingButton { Theme = null };
        owner.Children.Add(initial);
        root.Children.Add(owner);
        root.Children.Add(proxy);

        using var live = Sheet(DrawingElement.WidthProperty).AttachScope(root);
        Assert.AreEqual(31d, initial.Width);

        proxy.Children.Add(added);
        Assert.AreEqual(31d, added.Width);

        proxy.Children.Remove(added);
        Assert.IsTrue(double.IsNaN(added.Width));
        Assert.AreEqual(31d, initial.Width);

        owner.Children.Remove(initial);
        Assert.IsTrue(double.IsNaN(initial.Width));
    }
}
