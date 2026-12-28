using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class DrawingStyleQualifierCandidateTests
{
    private sealed class DisposingQualifier(bool matches) : DrawingBorder, IStyleable
    {
        ICollection<string> IStyleable.StyleClasses
        { get { Dispose(); return matches ? new[] { "cell" } : Array.Empty<string>(); } }
    }
    private sealed class ReentrantQualifier : DrawingBorder, IStyleable
    {
        private bool _changed;
        private readonly ICollection<string> _classes = new[] { "cell" };
        ICollection<string> IStyleable.StyleClasses
        { get { if (!_changed) { _changed = true; NotifyStyleChanged(); return Array.Empty<string>(); } return _classes; } }
    }
    private static DrawingStyleSheet Width(DrawingStyleSelector selector, double width = 30)
        => new([new(selector, [new(DrawingElement.WidthProperty, width)])]);

    [TestMethod, DataRow(false), DataRow(true)]
    public void QualifierMayDisposeItsTargetWithoutInstallingAnObserverAfterwards(bool matches)
    {
        using var root = new DrawingPanel { Theme = null };
        var target = new DisposingQualifier(matches) { Theme = null };
        root.Children.Add(target);
        using var scope = Width(DrawingStyleSelector.ForClass("cell")).AttachScope(root);
        Assert.IsTrue(target.IsDisposed);
        Assert.AreEqual(0, root.Children.Count);
    }

    [TestMethod]
    public void QualificationRechecksAClassChangedBeforeItsObservationWasInstalled()
    {
        using var root = new DrawingPanel { Theme = null };
        using var target = new ReentrantQualifier { Theme = null };
        root.Children.Add(target);
        using var scope = Width(DrawingStyleSelector.ForClass("cell")
            .And(DrawingStyleSelector.ForType<DrawingBorder>())).AttachScope(root);
        Assert.AreEqual(30d, target.Width);
    }

    [TestMethod]
    public void LaterClassAndIdChangesActivateWithoutChangingSourceOrderOrLocalPriority()
    {
        using var root = new DrawingPanel { Theme = null };
        using var target = new DrawingBorder { Theme = null };
        root.Children.Add(target);
        using var classes = Width(DrawingStyleSelector.ForClass("cell")).AttachScope(root);
        using var later = Width(DrawingStyleSelector.ForClass("cell"), 40).AttachScope(root);
        target.StyleClasses.Add("cell");
        Assert.AreEqual(40d, target.Width);
        later.Dispose(); Assert.AreEqual(30d, target.Width);
        target.StyleClasses.Remove("cell"); Assert.IsTrue(double.IsNaN(target.Width));
        using var id = Width(DrawingStyleSelector.ForId("selected"), 50).AttachScope(root);
        target.StyleId = "selected"; Assert.AreEqual(50d, target.Width);
        target.Width = 60; target.StyleId = null;
        Assert.AreEqual(60d, target.Width);
        target.ClearValue(DrawingElement.WidthProperty); Assert.IsTrue(double.IsNaN(target.Width));
        target.StyleId = "selected"; Assert.AreEqual(50d, target.Width);
    }

    [TestMethod]
    public void EligibleTargetStillObservesChangingAncestorsAndPositions()
    {
        using var root = new DrawingPanel { Theme = null };
        using var target = new DrawingBorder { Theme = null };
        root.Children.Add(target);
        using var scope = Width(DrawingStyleSelector.ForClass("cell")
            .DescendantOf(DrawingStyleSelector.ForClass("active"))).AttachScope(root);
        root.StyleClasses.Add("active"); Assert.IsTrue(double.IsNaN(target.Width));
        target.StyleClasses.Add("cell"); Assert.AreEqual(30d, target.Width);
        root.StyleClasses.Remove("active"); Assert.IsTrue(double.IsNaN(target.Width));
        root.StyleClasses.Add("active"); Assert.AreEqual(30d, target.Width);
        target.StyleClasses.Clear(); Assert.IsTrue(double.IsNaN(target.Width));
    }

    [TestMethod]
    public void DisjunctionAndNegationRemainConservative()
    {
        using var root = new DrawingPanel { Theme = null };
        using var target = new DrawingBorder { Theme = null };
        root.Children.Add(target);
        using var scope = Width(DrawingStyleSelector.ForClass("cell")
            .Or(DrawingStyleSelector.ForType<DrawingBorder>())).AttachScope(root);
        Assert.AreEqual(30d, target.Width);
        using var negated = Width(DrawingStyleSelector.Not(DrawingStyleSelector.ForClass("blocked")), 40).AttachScope(root);
        Assert.AreEqual(40d, target.Width);
        target.StyleClasses.Add("blocked"); Assert.AreEqual(30d, target.Width);
    }

    [TestMethod]
    public void DeclarationVariablesStillReachConsumersWithoutTheDeclarationClass()
    {
        using var root = new DrawingPanel { Theme = null };
        using var target = new DrawingBorder { Theme = null };
        root.Children.Add(target);
        using var declarations = new DrawingStyleSheet([
            new(DrawingStyleSelector.ForClass("active"), [], variables: [new DrawingStyleVariable("--size", 30d)])]).AttachScope(root);
        using var consumer = new DrawingStyleSheet([new(DrawingStyleSelector.Any,
            [new(DrawingElement.WidthProperty, new DrawingStyleVariableReference("--size", 10d))])]).Attach(target);
        Assert.AreEqual(10d, target.Width);
        root.StyleClasses.Add("active"); Assert.AreEqual(30d, target.Width);
        root.StyleClasses.Clear(); Assert.AreEqual(10d, target.Width);
    }

    [TestMethod]
    public void RemovalAndReattachmentKeepQualificationLive()
    {
        using var root = new DrawingPanel { Theme = null };
        using var target = new DrawingBorder { Theme = null };
        root.Children.Add(target);
        using var scope = Width(DrawingStyleSelector.ForClass("cell")).AttachScope(root);
        root.Children.Remove(target); target.StyleClasses.Add("cell");
        Assert.IsTrue(double.IsNaN(target.Width));
        root.Children.Add(target); Assert.AreEqual(30d, target.Width);
        scope.Dispose(); target.StyleClasses.Clear(); target.StyleClasses.Add("cell");
        Assert.IsTrue(double.IsNaN(target.Width));
    }

    [TestMethod]
    public void FailedClassActivationCanRecoverWhenItsResourceIsCorrected()
    {
        using var root = new DrawingPanel { Theme = null };
        using var target = new DrawingBorder { Theme = null };
        root.Children.Add(target); root.Resources["width"] = "invalid value";
        using var scope = new DrawingStyleSheet([new(DrawingStyleSelector.ForClass("cell"),
            [new(DrawingElement.WidthProperty, new DrawingStyleResourceReference("width"))])]).AttachScope(root);
        Assert.Throws<Exception>(() => target.StyleClasses.Add("cell"));
        root.Resources["width"] = 30d;
        Assert.AreEqual(30d, target.Width);
        target.StyleClasses.Clear(); Assert.IsTrue(double.IsNaN(target.Width));
    }

    [TestMethod]
    public void UnmatchedTargetsAvoidFullSessionsButActivateInsideTheExistingBatch()
    {
        using var root = new DrawingPanel { Theme = null };
        for (var index = 0; index < 500; index++) root.Children.Add(new DrawingBorder { Theme = null });
        var registered = 0; var thread = Environment.CurrentManagedThreadId;
        using var trace = RenderPerformanceDiagnostics.Subscribe(sample =>
        { if (sample.ThreadId == thread && sample.Stage == "Styles.Input.Register") registered++; });
        using var scope = Width(DrawingStyleSelector.ForClass("cell")).AttachScope(root);
        Assert.AreEqual(0, registered, "Unrelated terminal classes need only their target's existing style-input observation.");
        var target = (DrawingBorder)root.Children[250];
        using (DrawingStyles.BeginUpdate())
        { target.StyleClasses.Add("cell"); Assert.IsTrue(double.IsNaN(target.Width)); }
        Assert.AreEqual(30d, target.Width); Assert.AreEqual(1, registered);
        Console.WriteLine("500 unrelated targets: 0 full sessions; one live class change: 1 full session.");
    }
}
