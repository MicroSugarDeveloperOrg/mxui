using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingStyleIrContractTests
{
    private sealed class CountingStateButton : DrawingButton
    {
        public int StateReads;
        protected override IEnumerable<string> GetStyleStates()
        { StateReads++; return base.GetStyleStates(); }
    }

    private sealed class CyclicStyleTarget : IStyleable
    {
        public string? StyleId { get; set; }
        public Type StyleKey => typeof(CyclicStyleTarget);
        public ICollection<string> StyleClasses { get; } = new HashSet<string>();
        public IReadOnlyCollection<string> StyleStates => Array.Empty<string>();
        public IStyleable? StyleParent { get; set; }
        public event EventHandler? StyleChanged { add { } remove { } }
    }

    [TestMethod]
    public void ImmutableCompoundSelectorsKeepCyclicAncestorWalksBounded()
    {
        var first = new CyclicStyleTarget(); var second = new CyclicStyleTarget();
        first.StyleParent = second; second.StyleParent = first;
        var missing = DrawingStyleSelector.ForClass("missing");
        Assert.IsFalse(DrawingStyleSelector.Any.DescendantOf(missing).Matches(first));
        Assert.IsFalse(DrawingStyleSelector.ForTemplatePart.Matches(first));
        Assert.IsFalse(DrawingStyleSelector.Any.ChildOf(missing.ChildOf(missing)).Matches(first));
        var shared = DrawingStyleSelector.Not(missing);
        Assert.IsTrue(shared.And(shared).Or(missing).Matches(first), "Shared IR branches are not ancestry cycles.");
        first.StyleClasses.Add("missing");
        Assert.IsFalse(shared.And(shared).Matches(first), "No match result survives a state change.");
    }

    [TestMethod]
    public void OneSheetEvaluationReadsStateOnceAndTheNextEvaluationObservesNewState()
    {
        using var button = new CountingStateButton();
        var sheet = new DrawingStyleSheet([
            Rule(DrawingStyleSelector.ForState("hover"), "hover"),
            Rule(DrawingStyleSelector.ForState("pointerover"), "pointerover"),
            Rule(DrawingStyleSelector.Not(DrawingStyleSelector.ForState("pressed")), "idle")]);
        button.StateReads = 0;
        Assert.AreEqual(1, sheet.Match(button).Count);
        Assert.AreEqual(1, button.StateReads);
        button.OnPointerEntered();
        button.StateReads = 0;
        Assert.AreEqual(3, sheet.Match(button).Count);
        Assert.AreEqual(1, button.StateReads);
    }

    private static DrawingStyleRule Rule(DrawingStyleSelector selector, string content)
        => new(selector, new[] { new DrawingStyleSetter(DrawingButton.ContentProperty, content) });

    [TestMethod]
    public void CompoundAndRelationalSelectorsUseLogicalStyleParent()
    {
        using var scene = new DrawingScene();
        using var parent = new DrawingPanel(); parent.StyleClasses.Add("form");
        using var nested = new DrawingPanel();
        using var button = new DrawingButton { StyleId = "save" };
        button.StyleClasses.Add("primary");
        scene.Children.Add(parent); parent.Children.Add(nested); nested.Children.Add(button);

        var leaf = DrawingStyleSelector.ForType<IDrawingButton>()
            .And(DrawingStyleSelector.ForId("save"))
            .And(DrawingStyleSelector.ForClass("primary"));
        var ancestor = DrawingStyleSelector.ForType<DrawingPanel>()
            .And(DrawingStyleSelector.ForClass("form"));
        Assert.IsTrue(leaf.DescendantOf(ancestor).Matches(button));
        Assert.IsTrue(leaf.DescendantOf(ancestor)
            .And(leaf.ChildOf(DrawingStyleSelector.ForType<DrawingPanel>())).Matches(button));
        Assert.IsFalse(leaf.ChildOf(ancestor).Matches(button));
        Assert.IsTrue(leaf.ChildOf(DrawingStyleSelector.ForType<DrawingPanel>()).Matches(button));
        Assert.IsFalse(DrawingStyleSelector.ForId("Save").Matches(button));
        Assert.AreEqual(new DrawingStyleSpecificity(1, 2, 2), leaf.DescendantOf(ancestor).Specificity);
        Assert.IsTrue(new DrawingStyleSpecificity(0, 100, 0).CompareTo(new(1, 0, 0)) < 0);
    }

    [TestMethod]
    public void RelationalSelectorMatchesTemplateVisualWithinOwnerScope()
    {
        using var owner = new DrawingContentControl();
        owner.Template = new DrawingControlTemplate(_ =>
        {
            var root = new DrawingPanel();
            root.Children.Add(new DrawingButton());
            return root;
        });
        var root = (DrawingPanel)owner.TemplateRoot!;
        var button = (DrawingButton)root.Children[0];
        var selector = DrawingStyleSelector.ForType<DrawingButton>()
            .ChildOf(DrawingStyleSelector.ForType<DrawingPanel>())
            .DescendantOf(DrawingStyleSelector.ForType<DrawingContentControl>());
        var sheet = new DrawingStyleSheet(new[] { Rule(selector, "templated") });
        using var scope = sheet.AttachScope(owner);
        Assert.AreEqual("templated", button.Content);
        owner.Template = null;
        Assert.IsTrue(button.IsDisposed);
    }

    [TestMethod]
    public void ScopedRelationalSelectorDoesNotReadAncestorsOutsideScope()
    {
        using var outer = new DrawingPanel();
        outer.StyleClasses.Add("outside");
        using var scope = new DrawingPanel();
        using var button = new DrawingButton();
        outer.Children.Add(scope);
        scope.Children.Add(button);
        var selector = DrawingStyleSelector.ForType<DrawingButton>()
            .DescendantOf(DrawingStyleSelector.ForClass("outside"));
        var sheet = new DrawingStyleSheet(new[] { Rule(selector, "external") });
        Assert.AreEqual(1, sheet.Match(button).Count);
        Assert.AreEqual(0, sheet.Match(button, scope).Count);
        Assert.AreEqual(1, sheet.Match(button, outer).Count);
    }

    [TestMethod]
    public void StyleSheetOrdersBySpecificityThenDeclarationWithinScope()
    {
        using var scene = new DrawingScene();
        using var parent = new DrawingPanel();
        using var other = new DrawingPanel();
        using var target = new DrawingButton { StyleId = "send" };
        target.StyleClasses.Add("primary");
        scene.Children.Add(parent); scene.Children.Add(other); parent.Children.Add(target);
        var type = Rule(DrawingStyleSelector.ForType<DrawingButton>(), "type");
        var laterClass = Rule(DrawingStyleSelector.ForClass("primary"), "later-class");
        var firstClass = Rule(DrawingStyleSelector.ForClass("primary"), "first-class");
        var id = Rule(DrawingStyleSelector.ForId("send"), "id");
        var sheet = new DrawingStyleSheet(new[] { id, type, firstClass, laterClass });

        var matches = sheet.Match(target, parent);
        CollectionAssert.AreEqual(new[] { type, firstClass, laterClass, id }, matches.Select(match => match.Rule).ToArray());
        CollectionAssert.AreEqual(new[] { 1, 2, 3, 0 }, matches.Select(match => match.DeclarationOrder).ToArray());
        Assert.AreEqual(0, sheet.Match(target, other).Count);
        Assert.AreEqual(4, sheet.Match(target).Count);
        Assert.AreEqual(0, sheet.Match(parent).Count);
    }

    [TestMethod]
    public void StateSelectorAndSetterIrAreAotSafeAndValidateInputs()
    {
        using var button = new DrawingButton();
        button.OnGotFocus(EventArgs.Empty);
        Assert.IsTrue(DrawingStyleSelector.ForState("focus-visible").Matches(button));
        button.OnLostFocus(EventArgs.Empty);
        Assert.IsFalse(DrawingStyleSelector.ForState("focus-visible").Matches(button));
        var rule = new DrawingStyleRule(DrawingStyleSelector.Any,
            new[] { new DrawingStyleSetter(DrawingButton.ContentProperty, "generated") },
            BindableValuePriority.StyleTrigger);
        Assert.AreEqual(BindableValuePriority.StyleTrigger, rule.Priority);
        Assert.IsNotNull(new DrawingStyleSetter(DrawingButton.ContentProperty, 3)); // Content is now object-valued.
        Assert.ThrowsExactly<ArgumentException>(() => new DrawingStyleSetter(DrawingTextBlock.TextProperty, 3));
        Assert.ThrowsExactly<ArgumentException>(() => DrawingStyleSelector.ForType(typeof(string)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new DrawingStyleRule(DrawingStyleSelector.Any,
            rule.Setters, BindableValuePriority.Local));
        Assert.ThrowsExactly<ArgumentException>(() => new DrawingStyleRule(DrawingStyleSelector.Any,
            new[] { new DrawingStyleSetter(DrawingButton.ContentProperty, "a"),
                new DrawingStyleSetter(DrawingButton.ContentProperty, "b") }));
    }
}
