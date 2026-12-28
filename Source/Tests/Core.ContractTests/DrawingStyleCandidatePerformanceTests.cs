using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class DrawingStyleCandidatePerformanceTests
{
    [TestCategory("Performance")]
    [TestMethod]
    public void CompositeSheetConstructionCollectsInputsWithoutAnIteratorTree()
    {
        var selector = DrawingStyleSelector.PropertyEquals(DrawingControl.IsEnabledProperty, true);
        for (var index = 0; index < 16; index++)
            selector = selector.Or(DrawingStyleSelector.Not(DrawingStyleSelector.ForState("state-" + index)));
        var rule = new DrawingStyleRule(selector, [new DrawingStyleSetter(DrawingElement.WidthProperty, 20d)]);
        for (var index = 0; index < 20; index++) _ = new DrawingStyleSheet([rule]);
        var before = GC.GetAllocatedBytesForCurrentThread();
        DrawingStyleSheet? sheet = null;
        for (var index = 0; index < 100; index++) sheet = new DrawingStyleSheet([rule]);
        var bytes = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.IsTrue(bytes < 409600, $"100 small composite sheets exceeded their construction allocation budget: {bytes} bytes.");
        Assert.IsTrue(sheet!.Dependencies.ObservesProperty(nameof(DrawingControl.IsEnabled)));
        for (var index = 0; index < 16; index++)
            Assert.IsTrue(sheet.Dependencies.ObservesStateChange(new DrawingStyleStateChange([], ["state-" + index])));
        Assert.IsFalse(sheet.Dependencies.ObservesStateChange(new DrawingStyleStateChange([], ["unrelated"])));
    }

    private sealed class Target : DrawingButton
    {
        internal Type Key = typeof(DrawingButton);
        internal int Reads;
        public override Type StyleKey { get { Reads++; return Key; } }
        internal void SetKey(Type key) { Key = key; NotifyStyleChanged(); }
    }

    [TestMethod]
    public void BroadSheetKeepsLiveClassesKeysNegationAndDeclarationOrdering()
    {
        var selectors = Enumerable.Range(0, 100).Select(index => (index % 4) switch
        {
            0 => DrawingStyleSelector.ForType<DrawingButton>().And(DrawingStyleSelector.ForClass("active")),
            1 => DrawingStyleSelector.ForType<DrawingTextBox>(),
            2 => DrawingStyleSelector.Not(DrawingStyleSelector.ForType<DrawingButton>()),
            _ => DrawingStyleSelector.ForType<DrawingBorder>().Or(DrawingStyleSelector.ForClass("active"))
        }).ToArray();
        var sheet = new DrawingStyleSheet(selectors.Select(selector => new DrawingStyleRule(selector, new[] { new DrawingStyleSetter(DrawingElement.WidthProperty, 20d) })));
        using var target = new Target { Theme = null };
        foreach (var key in new[] { typeof(DrawingButton), typeof(DrawingTextBox), typeof(DrawingBorder), typeof(DrawingButton) })
        {
            target.Key = key;
            foreach (var active in new[] { true, false })
            {
                if (active) target.StyleClasses.Add("active"); else target.StyleClasses.Remove("active");
                var expected = selectors.Select((selector, index) => (selector, index)).Where(item => item.selector.Matches(target))
                    .OrderBy(item => item.selector.Specificity).ThenBy(item => item.index).Select(item => item.index).ToArray();
                target.Reads = 0;
                CollectionAssert.AreEqual(expected, sheet.Match(target).Select(match => match.DeclarationOrder).ToArray());
                Assert.AreEqual(1, target.Reads, "Read the current StyleKey once per matching pass, never persist mutable target state.");
            }
        }
    }

    [TestMethod]
    public void IndexedCandidatesStillRefreshAnAttachedControlWhenItsStyleKeyChanges()
    {
        using var target = new Target { Theme = null };
        var rules = Enumerable.Range(0, 16).Select(index => new DrawingStyleRule(
            index % 2 == 0 ? DrawingStyleSelector.ForType<DrawingButton>() : DrawingStyleSelector.ForType<DrawingTextBox>(),
            new[] { new DrawingStyleSetter(DrawingElement.WidthProperty, (double)(index + 1)) })).ToArray();
        using var lease = new DrawingStyleSheet(rules).Attach(target);
        Assert.AreEqual(15, target.Width); target.SetKey(typeof(DrawingTextBox)); Assert.AreEqual(16, target.Width);
        target.SetKey(typeof(DrawingButton)); Assert.AreEqual(15, target.Width);
    }

    [TestCategory("Performance")]
    [TestMethod]
    public void DormantCssMotionInABroadSheetDoesNotAllocateEmptyKeyframeMatricesPerTarget()
    {
        var rules = Enumerable.Range(0, 1000).Select(index => new DrawingStyleRule(
            DrawingStyleSelector.ForClass("unused-" + index),
            [new DrawingStyleSetter(DrawingElement.WidthProperty, 20d)])).ToList();
        rules.Add(new(DrawingStyleSelector.ForClass("animated"), [], cssMotion: new DrawingCssMotion(names: [])));
        rules.Add(new(DrawingStyleSelector.Any, [new(DrawingElement.WidthProperty, 11d)]));
        var sheet = new DrawingStyleSheet(rules);
        using (var warm = new Target { Theme = null }) sheet.Attach(warm).Dispose();
        var allocated = GC.GetAllocatedBytesForCurrentThread();
        for (var index = 0; index < 100; index++)
        {
            using var target = new Target { Theme = null };
            using var lease = sheet.Attach(target);
            Assert.AreEqual(11d, target.Width);
        }
        allocated = GC.GetAllocatedBytesForCurrentThread() - allocated;
        Console.WriteLine($"100 targets, 1002 rules with dormant CSS motion: {allocated} B.");
        Assert.IsLessThan(8L * 1024 * 1024, allocated,
            "A CSS-only sheet does not need empty explicit-keyframe arrays for every rule and target.");
    }
}
