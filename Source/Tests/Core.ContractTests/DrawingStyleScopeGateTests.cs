using System.Diagnostics;
using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class DrawingStyleScopeGateTests
{
    private sealed class ForeignBorder : DrawingBorder
    {
        private bool _borderKey;
        public override Type StyleKey => _borderKey ? typeof(DrawingBorder) : typeof(DrawingButton);
        internal void UseBorderKey(bool value) { _borderKey = value; NotifyStyleChanged(); }
    }

    [TestMethod]
    public void LateUnrestrictedRuleKeepsThirdPartyClassesAndStyleKeyLive()
    {
        using var root = new DrawingPanel { Theme = null };
        using var child = new ForeignBorder { Theme = null };
        root.Children.Add(child);
        var rules = Enumerable.Range(0, 128).Select(_ => new DrawingStyleRule(
            DrawingStyleSelector.ForType<DrawingButton>().TemplateOf(DrawingStyleSelector.Scope),
            [new(DrawingElement.OpacityProperty, .5)])).ToList();
        rules.Add(new(DrawingStyleSelector.ForType<DrawingBorder>().And(DrawingStyleSelector.ForClass("enabled")),
            [new(DrawingElement.WidthProperty, 47d)]));
        using var styles = new DrawingStyleSheet(rules).AttachScope(root);
        Assert.IsTrue(double.IsNaN(child.Width));
        child.UseBorderKey(true); Assert.IsTrue(double.IsNaN(child.Width));
        child.StyleClasses.Add("enabled"); Assert.AreEqual(47d, child.Width);
        child.StyleClasses.Remove("enabled"); Assert.IsTrue(double.IsNaN(child.Width));
        child.StyleClasses.Add("enabled"); child.UseBorderKey(false); Assert.IsTrue(double.IsNaN(child.Width));
        child.UseBorderKey(true); Assert.AreEqual(47d, child.Width);
    }

    [TestCategory("Performance")]
    [TestMethod]
    [DataRow(0)] [DataRow(1)] [DataRow(2)]
    public void WideScopeAdmissionHasBoundedFreshTargetAllocation(int form)
    {
        const int count = 600;
        using var root = new DrawingPanel { Theme = null };
        var children = Enumerable.Range(0, count).Select(_ => new DrawingBorder { Theme = null }).ToArray();
        try
        {
            foreach (var child in children) root.Children.Add(child);
            var type = DrawingStyleSelector.ForType<DrawingButton>();
            var terminal = form switch
            {
                0 => type,
                1 => DrawingStyleSelector.Any.And(type),
                _ => type.Or(type.And(DrawingStyleSelector.ForClass("late")))
            };
            var rules = Enumerable.Range(0, 128).Select(_ => new DrawingStyleRule(
                type.TemplateOf(DrawingStyleSelector.Scope), [new(DrawingElement.OpacityProperty, .5)])).ToList();
            rules.Add(new(terminal, [new(DrawingElement.WidthProperty, 37d)]));
            var sheet = new DrawingStyleSheet(rules);
            Console.WriteLine($"Scope admission microbenchmark: {count} ordinary targets, 128 template boundaries plus terminal form {form}; no UI/renderer timing.");
            for (var pass = 0; pass < 5; pass++)
            {
                var allocated = GC.GetAllocatedBytesForCurrentThread(); var clock = Stopwatch.StartNew();
                sheet.AttachScope(root).Dispose();
                clock.Stop(); allocated = GC.GetAllocatedBytesForCurrentThread() - allocated;
                Console.WriteLine($"pass {pass}: {clock.Elapsed.TotalMilliseconds:F3} ms / {allocated} B");
                Assert.IsTrue(allocated < 4 * 1024 * 1024,
                    $"Nonmatching type candidates must not allocate complete rule/setter sessions: {allocated} B.");
                Assert.IsTrue(double.IsNaN(children[count / 2].Width));
            }
        }
        finally { foreach (var child in children) child.Dispose(); }
    }
}
