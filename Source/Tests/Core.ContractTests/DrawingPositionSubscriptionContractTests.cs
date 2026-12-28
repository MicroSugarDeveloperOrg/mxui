using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingPositionSubscriptionContractTests
{
    private sealed class CountingButton : DrawingButton, IStyleable
    {
        public int Reads;
        Type IStyleable.StyleKey { get { Reads++; return typeof(DrawingButton); } }
    }

    private sealed class StateStyleKeyButton : DrawingButton
    {
        public override Type StyleKey => IsEnabled ? typeof(DrawingButton) : typeof(DrawingTextBlock);
    }

    [TestMethod]
    public void TypeOnlyRulesStillRefreshWhenStateChangesTheVirtualStyleKey()
    {
        using var target = new StateStyleKeyButton { Theme = null };
        using var lease = new DrawingStyleSheet([new DrawingStyleRule(DrawingStyleSelector.ForType<DrawingButton>(),
            [new DrawingStyleSetter(DrawingElement.WidthProperty, 31d)])]).Attach(target);
        Assert.AreEqual(31d, target.Width);
        target.IsEnabled = false; Assert.IsTrue(double.IsNaN(target.Width));
        target.IsEnabled = true; Assert.AreEqual(31d, target.Width);
    }

    [TestMethod]
    public void AncestorTypeRuleKeepsCustomStateDependentStyleKeyLive()
    {
        using var row = new StateStyleKeyButton { Theme = null };
        using var target = new DrawingBorder { Theme = null }; row.Content = target;
        using var lease = new DrawingStyleSheet([new(DrawingStyleSelector.Any
            .DescendantOf(DrawingStyleSelector.ForType<DrawingButton>()),
            [new DrawingStyleSetter(DrawingElement.WidthProperty, 47d)])]).Attach(target);
        Assert.AreEqual(47d, target.Width);
        row.IsEnabled = false; Assert.IsTrue(double.IsNaN(target.Width));
        row.IsEnabled = true; Assert.AreEqual(47d, target.Width);
    }

    [TestMethod]
    [DoNotParallelize]
    public void StableCustomTypeInputsDoNotExpandUnrelatedHoverIntoACascade()
    {
        using var row = new CountingButton { Theme = null };
        using var target = new CountingButton { Theme = null }; row.Content = target;
        using var lease = new DrawingStyleSheet([new(DrawingStyleSelector.ForType<DrawingButton>()
            .DescendantOf(DrawingStyleSelector.ForType<DrawingButton>()),
            [new DrawingStyleSetter(DrawingElement.WidthProperty, 47d)])]).Attach(target);
        var previous = MicroSugar.Mxui.Rendering.RenderPerformanceDiagnostics.Sink;
        var refreshes = 0;
        MicroSugar.Mxui.Rendering.RenderPerformanceDiagnostics.Sink = (stage, _, _) =>
        { if (stage == "Styles.Cascade.Refresh") refreshes++; };
        try
        {
            row.SetPointerOverStyle(true); row.RefreshPointerStyleStates();
            target.SetPointerOverStyle(true); target.RefreshPointerStyleStates();
            Assert.AreEqual(0, refreshes, "Unchanged custom type keys and unrelated hover must not restyle the subtree.");
            Assert.AreEqual(47d, target.Width);
            target.StyleClasses.Add("refresh"); Assert.AreEqual(1, refreshes);
        }
        finally { MicroSugar.Mxui.Rendering.RenderPerformanceDiagnostics.Sink = previous; }
    }

    [TestMethod]
    public void TargetNotificationRefreshesTheCombinedCascadeOnceNotOncePerSheet()
    {
        using var target = new CountingButton { Theme = null };
        var sheet = new DrawingStyleSheet([new DrawingStyleRule(DrawingStyleSelector.ForType<DrawingButton>(),
            [new DrawingStyleSetter(DrawingElement.WidthProperty, 31d)])]);
        using var first = sheet.Attach(target);
        using var second = sheet.Attach(target);
        using var third = sheet.Attach(target);
        target.Reads = 0;
        target.StyleClasses.Add("changed");
        Assert.AreEqual(1, target.Reads, "All three sessions share one live StyleKey sample for this cascade pass.");
        Assert.AreEqual(31d, target.Width);
        target.Reads = 0;
        target.OnAncestryChanged();
        Assert.AreEqual(1, target.Reads, "Rewired sessions still share the single ancestry cascade sample.");
        Assert.AreEqual(31d, target.Width);
        first.Dispose(); second.Dispose(); third.Dispose(); target.Reads = 0;
        target.StyleClasses.Add("after-disposal");
        Assert.AreEqual(0, target.Reads);
    }

    [TestMethod]
    public void SharedAncestorNotificationRefreshesTheCombinedCascadeOnce()
    {
        using var row = new DrawingPanel { Theme = null };
        // Content keeps the button's state set empty from the start (a content-less button is :empty, which
        // is published once on its first refresh); this test counts only cascade refreshes.
        using var target = new CountingButton { Theme = null, Content = "Row" };
        row.Children.Add(target);
        var sheet = new DrawingStyleSheet([new DrawingStyleRule(DrawingStyleSelector.ForType<DrawingButton>()
            .DescendantOf(DrawingStyleSelector.ForClass("row")), [new DrawingStyleSetter(DrawingElement.WidthProperty, 31d)])]);
        using var first = sheet.Attach(target);
        using var second = sheet.Attach(target);
        using var third = sheet.Attach(target);
        target.Reads = 0; row.StyleClasses.Add("row");
        Assert.AreEqual(1, target.Reads); Assert.AreEqual(31d, target.Width);
        first.Dispose(); target.Reads = 0; row.StyleClasses.Remove("row");
        Assert.AreEqual(1, target.Reads); Assert.IsTrue(double.IsNaN(target.Width));
        second.Dispose(); third.Dispose(); target.Reads = 0;
        row.StyleClasses.Add("row"); Assert.AreEqual(0, target.Reads);
    }

    [TestMethod]
    public void CombinedNotificationRewiresAllLocalPositionGatesBeforeApplyingStyles()
    {
        using var row = new DrawingPanel { Theme = null };
        using var sibling = new DrawingButton { Theme = null };
        using var target = new DrawingButton { Theme = null };
        row.Children.Add(sibling); row.Children.Add(target);
        var selector = DrawingStyleSelector.ForClass("positioned").And(DrawingStyleSelector.NthChild(2, 0));
        using var first = new DrawingStyleSheet([new DrawingStyleRule(selector,
            [new DrawingStyleSetter(DrawingElement.WidthProperty, 31d)])]).Attach(target);
        using var second = new DrawingStyleSheet([new DrawingStyleRule(selector,
            [new DrawingStyleSetter(DrawingElement.HeightProperty, 32d)])]).Attach(target);
        target.StyleClasses.Add("positioned");
        Assert.AreEqual(31d, target.Width); Assert.AreEqual(32d, target.Height);
        row.Children.Remove(sibling);
        Assert.IsTrue(double.IsNaN(target.Width)); Assert.IsTrue(double.IsNaN(target.Height));
    }

    [TestCategory("Performance")]
    [TestMethod]
    public void WideUnmatchedSheetDoesNotEagerlyAllocateThousandsOfProviderSlots()
    {
        using var target = new CountingButton { Theme = null };
        var selector = DrawingStyleSelector.ForType<DrawingButton>().And(DrawingStyleSelector.ForClass("later"));
        var setters = new[] { new DrawingStyleSetter(DrawingElement.WidthProperty, 31d),
            new DrawingStyleSetter(DrawingElement.HeightProperty, 32d),
            new DrawingStyleSetter(DrawingElement.MinWidthProperty, 10d),
            new DrawingStyleSetter(DrawingElement.MinHeightProperty, 11d) };
        var sheet = new DrawingStyleSheet(Enumerable.Range(0, 1000).Select(_ => new DrawingStyleRule(selector, setters)));
        var before = GC.GetAllocatedBytesForCurrentThread();
        using var lease = sheet.Attach(target);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.IsLessThan(150_000L, allocated, "Unmatched rules must not create 4,000 provider tokens and their inner slot arrays.");
        target.StyleClasses.Add("later");
        Assert.AreEqual(31d, target.Width); Assert.AreEqual(32d, target.Height);
        target.StyleClasses.Remove("later");
        Assert.IsTrue(double.IsNaN(target.Width)); Assert.IsTrue(double.IsNaN(target.Height));
    }

    [TestMethod]
    public void NegatedAndAlternativePositionBranchesRemainObserved()
    {
        using var row = new DrawingPanel { Theme = null };
        using var target = new DrawingButton { Theme = null };
        row.Children.Add(target);
        var even = DrawingStyleSelector.NthChild(2, 0);
        var selector = DrawingStyleSelector.ForType<DrawingButton>().And(
            DrawingStyleSelector.ForClass("bypass").Or(DrawingStyleSelector.Not(even)));
        using var lease = new DrawingStyleSheet([new DrawingStyleRule(selector,
            [new DrawingStyleSetter(DrawingElement.WidthProperty, 31d)])]).Attach(target);
        Assert.AreEqual(31d, target.Width);
        using var sibling = new DrawingButton { Theme = null };
        row.Children.Insert(0, sibling); Assert.IsTrue(double.IsNaN(target.Width));
        target.StyleClasses.Add("bypass"); Assert.AreEqual(31d, target.Width);
        target.StyleClasses.Remove("bypass"); Assert.IsTrue(double.IsNaN(target.Width));
        row.Children.Remove(sibling); Assert.AreEqual(31d, target.Width);
    }

    [TestMethod]
    public void TerminalPositionObservesOnlyItsLogicalSiblings()
    {
        using var root = new DrawingPanel { Theme = null };
        using var row = new DrawingPanel { Theme = null };
        using var target = new CountingButton { Theme = null };
        root.Children.Add(row); row.Children.Add(target);
        var selector = DrawingStyleSelector.ForType<DrawingButton>().And(DrawingStyleSelector.NthChild(2, 0));
        using var styles = new DrawingStyleSheet([new DrawingStyleRule(selector,
            [new DrawingStyleSetter(DrawingElement.WidthProperty, 31d)])]).Attach(target);
        target.Reads = 0;
        using var unrelated = new DrawingPanel { Theme = null };
        root.Children.Add(unrelated);
        Assert.AreEqual(0, target.Reads, "An ancestor's siblings do not change the target's own ordinal.");
        using var sibling = new DrawingButton { Theme = null };
        row.Children.Insert(0, sibling);
        Assert.AreEqual(31d, target.Width);
        row.Children.Remove(sibling);
        Assert.IsTrue(double.IsNaN(target.Width));
    }

    [TestMethod]
    public void ClassAndIdChangesEnableAndReleasePositionObservation()
    {
        using var row = new DrawingPanel { Theme = null };
        using var target = new CountingButton { Theme = null };
        row.Children.Add(target);
        var selector = DrawingStyleSelector.ForType<DrawingButton>().And(DrawingStyleSelector.ForClass("positioned"))
            .And(DrawingStyleSelector.ForId("chosen")).And(DrawingStyleSelector.NthChild(2, 0));
        using var styles = new DrawingStyleSheet([new DrawingStyleRule(selector,
            [new DrawingStyleSetter(DrawingElement.WidthProperty, 31d)])]).Attach(target);
        target.Reads = 0;
        using var sibling = new DrawingButton { Theme = null };
        row.Children.Insert(0, sibling);
        Assert.AreEqual(0, target.Reads, "A missing local qualifier must not observe unrelated item updates.");
        target.StyleClasses.Add("positioned"); target.StyleId = "chosen";
        Assert.AreEqual(31d, target.Width);
        row.Children.Remove(sibling); Assert.IsTrue(double.IsNaN(target.Width));
        target.StyleClasses.Remove("positioned"); target.Reads = 0;
        row.Children.Insert(0, sibling);
        Assert.AreEqual(0, target.Reads);
        target.StyleClasses.Add("positioned"); Assert.AreEqual(31d, target.Width);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void RelationshipsObserveTheAncestorsActualPosition(bool descendant)
    {
        using var root = new DrawingPanel { Theme = null };
        using var row = new DrawingPanel { Theme = null };
        using var target = new CountingButton { Theme = null };
        row.StyleClasses.Add("row"); root.Children.Add(row); row.Children.Add(target);
        var ancestor = DrawingStyleSelector.ForClass("row").And(DrawingStyleSelector.NthChild(2, 0));
        var selector = descendant ? DrawingStyleSelector.ForType<DrawingButton>().DescendantOf(ancestor) :
            DrawingStyleSelector.ForType<DrawingButton>().ChildOf(ancestor);
        using var styles = new DrawingStyleSheet([new DrawingStyleRule(selector,
            [new DrawingStyleSetter(DrawingElement.WidthProperty, 31d)])]).Attach(target);
        using var sibling = new DrawingPanel { Theme = null };
        root.Children.Insert(0, sibling); Assert.AreEqual(31d, target.Width);
        root.Children.Remove(sibling); Assert.IsTrue(double.IsNaN(target.Width));
        target.Reads = 0;
        using var unrelated = new DrawingTextBlock { Theme = null };
        row.Children.Add(unrelated);
        Assert.AreEqual(0, target.Reads, "The ancestor predicate doesn't use the target's sibling position.");
    }

    [TestMethod]
    public void TemplateRelationshipObservesOwnerSiblings()
    {
        using var root = new DrawingPanel { Theme = null };
        using var owner = new DrawingButton { Theme = null,
            Template = new DrawingControlTemplate(_ => new DrawingTextBlock { Theme = null }) };
        root.Children.Add(owner);
        var part = (DrawingTextBlock)owner.TemplateRoot!;
        var selector = DrawingStyleSelector.ForType<DrawingTextBlock>().TemplateOf(
            DrawingStyleSelector.ForType<DrawingButton>().And(DrawingStyleSelector.NthChild(2, 0)));
        using var styles = new DrawingStyleSheet([new DrawingStyleRule(selector,
            [new DrawingStyleSetter(DrawingElement.FontSizeProperty, 22d)])]).Attach(part);
        using var sibling = new DrawingButton { Theme = null };
        root.Children.Insert(0, sibling); Assert.AreEqual(22d, part.FontSize);
        root.Children.Remove(sibling); Assert.AreEqual(14d, part.FontSize);
    }

    [TestMethod]
    public void PositionalVariablesObserveAncestorDeclarationsEvenWhenTargetLacksTheClass()
    {
        using var root = new DrawingPanel { Theme = null };
        using var row = new DrawingPanel { Theme = null };
        using var target = new DrawingButton { Theme = null };
        row.StyleClasses.Add("group"); root.Children.Add(row); row.Children.Add(target);
        var sheet = new DrawingStyleSheet([
            new DrawingStyleRule(DrawingStyleSelector.ForClass("group").And(DrawingStyleSelector.NthChild(2, 0)), [],
                variables: [new DrawingStyleVariable("--size", 31d)]),
            new DrawingStyleRule(DrawingStyleSelector.ForType<DrawingButton>(),
                [new DrawingStyleSetter(DrawingElement.WidthProperty, new DrawingStyleVariableReference("--size", 10d))])]);
        using var styles = sheet.Attach(target);
        Assert.AreEqual(10d, target.Width);
        using var sibling = new DrawingPanel { Theme = null };
        root.Children.Insert(0, sibling); Assert.AreEqual(31d, target.Width);
        root.Children.Remove(sibling); Assert.AreEqual(10d, target.Width);
    }

    [TestMethod]
    public void ReparentingReleasesOldSiblingCollectionsAndDisposalReleasesNewOnes()
    {
        using var first = new DrawingPanel { Theme = null };
        using var second = new DrawingPanel { Theme = null };
        using var target = new CountingButton { Theme = null };
        first.Children.Add(target);
        var sheet = new DrawingStyleSheet([new DrawingStyleRule(DrawingStyleSelector.ForType<DrawingButton>()
            .And(DrawingStyleSelector.NthChild(2, 0)), [new DrawingStyleSetter(DrawingElement.WidthProperty, 31d)])]);
        using var styles = sheet.Attach(target);
        first.Children.Remove(target); second.Children.Add(target); target.Reads = 0;
        using var sibling = new DrawingButton { Theme = null };
        first.Children.Add(sibling); Assert.AreEqual(0, target.Reads);
        first.Children.Remove(sibling); second.Children.Insert(0, sibling); Assert.AreEqual(31d, target.Width);
        styles.Dispose(); target.Reads = 0;
        second.Children.Remove(sibling); Assert.AreEqual(0, target.Reads);
    }
}
