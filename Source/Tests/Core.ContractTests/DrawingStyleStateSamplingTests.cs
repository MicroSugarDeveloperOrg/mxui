using System.Windows.Input;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingStyleStateSamplingTests
{
    private sealed class InterfaceStateControl : DrawingPanel, IStyleable
    {
        internal string State = "external";
        IReadOnlyCollection<string> IStyleable.StyleStates => new[] { State };
    }
    [TestMethod]
    public void ApplicationInterfaceStatePolicyRemainsLiveDuringSelectorMatching()
    {
        using var control = new InterfaceStateControl { Theme = null };
        var selector = DrawingStyleSelector.ForState("external");
        Assert.IsTrue(selector.Matches(control, null));
        control.State = "changed";
        Assert.IsFalse(selector.Matches(control, null));
        Assert.IsTrue(DrawingStyleSelector.ForState("changed").Matches(control, null));
    }
    private sealed class Command : ICommand
    {
        internal int Reads;
        internal bool Enabled = true;
        public bool CanExecute(object? parameter) { Reads++; return Enabled; }
        public void Execute(object? parameter) { }
        public event EventHandler? CanExecuteChanged { add { } remove { } }
    }
    private static DrawingStyleSheet PlainStyle() => new([
        new DrawingStyleRule(DrawingStyleSelector.Any, [new(DrawingElement.OpacityProperty, .9)])]);

    [TestMethod]
    public void PlainSelectorsAvoidInputStateQueriesButNewStateSelectorsRemainLive()
    {
        var command = new Command(); using var button = new DrawingButton { Theme = null, Command = command };
        using var plain = PlainStyle().Attach(button);
        command.Reads = 0; button.InvalidateVisual();
        Assert.AreEqual(0, command.Reads, "Paint invalidation need not sample states for a static selector.");
        using var states = new DrawingStyleSheet([
            new DrawingStyleRule(DrawingStyleSelector.ForState("disabled"), [new(DrawingElement.OpacityProperty, .4)])]).Attach(button);
        command.Enabled = false; button.InvalidateVisual();
        Assert.IsTrue(command.Reads > 0); Assert.AreEqual(.4, button.Opacity);
        command.Enabled = true; button.InvalidateVisual();
        Assert.AreEqual(.9, button.Opacity);
    }

    [TestMethod]
    public void PublicStateSubscribersAreSampledAndRemovalRestoresPlainStylePath()
    {
        var command = new Command(); using var button = new DrawingButton { Theme = null, Command = command };
        using var plain = PlainStyle().Attach(button);
        var changes = 0; EventHandler changed = (_, _) => changes++;
        button.StyleChanged += changed;
        command.Reads = 0; command.Enabled = false; button.InvalidateVisual();
        Assert.IsTrue(command.Reads > 0); Assert.IsTrue(changes > 0);
        button.StyleChanged -= changed;
        command.Reads = 0; button.InvalidateVisual();
        Assert.AreEqual(0, command.Reads);
    }

    [TestMethod]
    public void UnrelatedStateRulesStayQuietAndClassChangesActivateThemImmediately()
    {
        var command = new Command { Enabled = false };
        using var button = new DrawingButton { Theme = null, Command = command };
        using var sheet = new DrawingStyleSheet([
            new DrawingStyleRule(DrawingStyleSelector.Any, [new(DrawingElement.OpacityProperty, .9)]),
            new DrawingStyleRule(DrawingStyleSelector.ForClass("warning").And(DrawingStyleSelector.ForState("disabled")),
                [new(DrawingElement.OpacityProperty, .4)])]).Attach(button);
        command.Reads = 0; button.InvalidateVisual(); Assert.AreEqual(0, command.Reads);
        button.StyleClasses.Add("warning"); Assert.AreEqual(.4, button.Opacity);
        command.Enabled = true; button.InvalidateVisual(); Assert.AreEqual(.9, button.Opacity);
        button.StyleClasses.Remove("warning");
        command.Reads = 0; button.InvalidateVisual(); Assert.AreEqual(0, command.Reads);
    }

    private sealed class CustomButton : DrawingButton
    {
        internal int StateReads;
        protected override IEnumerable<string> GetStyleStates()
        { StateReads++; return base.GetStyleStates(); }
    }
    [TestMethod]
    public void CustomStatePoliciesRemainConservativeEvenWithPlainSelectors()
    {
        using var button = new CustomButton { Theme = null }; using var plain = PlainStyle().Attach(button);
        button.StateReads = 0; button.Background = new SolidColorBrush(Colors.Red);
        Assert.IsTrue(button.StateReads > 0);
    }

    [TestMethod]
    public void MetadataObserversKeepNotificationOrderWithoutRequestingStateSampling()
    {
        var command = new Command(); using var button = new DrawingButton { Theme = null, Command = command };
        using var plain = PlainStyle().Attach(button);
        var calls = new List<string>(); EventHandler metadata = (_, args) =>
        { if (args is not DrawingStyleStateChange) calls.Add("metadata"); };
        button.StyleMetadataChanged += metadata;
        command.Reads = 0; button.InvalidateVisual(); Assert.AreEqual(0, command.Reads);
        EventHandler publicObserver = (_, _) => calls.Add("public"); button.StyleChanged += publicObserver;
        button.StyleClasses.Add("new-class"); CollectionAssert.AreEqual(new[] { "metadata", "public" }, calls);
        command.Reads = 0; command.Enabled = false; button.InvalidateVisual(); Assert.IsTrue(command.Reads > 0);
        button.StyleChanged -= publicObserver; command.Reads = 0; button.InvalidateVisual(); Assert.AreEqual(0, command.Reads);
        button.StyleChanged += metadata; command.Reads = 0; button.InvalidateVisual(); Assert.IsTrue(command.Reads > 0);
        button.StyleChanged -= metadata; command.Reads = 0; button.InvalidateVisual(); Assert.AreEqual(0, command.Reads);
        button.StyleMetadataChanged -= metadata;
    }

    [TestMethod]
    public void AncestorClassQualifiersAvoidUnrelatedStateQueriesAndBecomeLiveAfterChange()
    {
        var command = new Command { Enabled = false };
        using var parent = new DrawingButton { Theme = null, Command = command };
        using var child = new DrawingBorder { Theme = null }; parent.Content = child;
        using var styles = new DrawingStyleSheet([
            new DrawingStyleRule(DrawingStyleSelector.ForType<DrawingBorder>(), [new(DrawingElement.OpacityProperty, .9)]),
            new DrawingStyleRule(DrawingStyleSelector.ForType<DrawingBorder>().DescendantOf(
                DrawingStyleSelector.ForClass("relevant").And(DrawingStyleSelector.ForState("disabled"))),
                [new(DrawingElement.OpacityProperty, .4)])]).Attach(child);
        command.Reads = 0; parent.InvalidateVisual(); Assert.AreEqual(0, command.Reads);
        parent.StyleClasses.Add("relevant"); Assert.AreEqual(.4, child.Opacity);
        command.Enabled = true; parent.InvalidateVisual(); Assert.AreEqual(.9, child.Opacity);
        parent.StyleClasses.Remove("relevant"); command.Reads = 0; parent.InvalidateVisual(); Assert.AreEqual(0, command.Reads);
    }

    [TestMethod]
    public void NewConsumerRulesInvalidateTheSharedSourceProofWithoutResubscribing()
    {
        var command = new Command(); using var parent = new DrawingButton { Theme = null, Command = command };
        using var child = new DrawingBorder { Theme = null }; parent.Content = child;
        using var plain = new DrawingStyleSheet([
            new DrawingStyleRule(DrawingStyleSelector.ForType<DrawingBorder>().DescendantOf(DrawingStyleSelector.Any),
                [new(DrawingElement.OpacityProperty, .9)])]).Attach(child);
        command.Reads = 0; parent.InvalidateVisual(); Assert.AreEqual(0, command.Reads);
        using (new DrawingStyleSheet([
            new DrawingStyleRule(DrawingStyleSelector.ForType<DrawingBorder>().DescendantOf(DrawingStyleSelector.ForState("disabled")),
                [new(DrawingElement.OpacityProperty, .4)])]).Attach(child))
        {
            command.Enabled = false; parent.InvalidateVisual(); Assert.AreEqual(.4, child.Opacity);
            Assert.IsTrue(command.Reads > 0);
        }
        Assert.AreEqual(.9, child.Opacity);
        command.Reads = 0; parent.InvalidateVisual(); Assert.AreEqual(0, command.Reads);
    }

    [TestMethod]
    public void CustomAncestorStatePoliciesRemainLiveWithUnrelatedRules()
    {
        using var parent = new CustomButton { Theme = null }; using var child = new DrawingBorder { Theme = null }; parent.Content = child;
        using var styles = new DrawingStyleSheet([
            new DrawingStyleRule(DrawingStyleSelector.ForType<DrawingBorder>().DescendantOf(DrawingStyleSelector.ForClass("not-present")),
                [new(DrawingElement.OpacityProperty, .9)])]).Attach(child);
        parent.StateReads = 0; parent.InvalidateVisual(); Assert.IsTrue(parent.StateReads > 0);
    }

    [TestMethod]
    public void OwnerStateRulesDoNotSampleTheTemplateTargetsOwnInputPolicy()
    {
        var command = new Command(); using var parent = new DrawingPanel { Theme = null };
        using var child = new DrawingButton { Theme = null, Command = command }; parent.Children.Add(child);
        using var styles = new DrawingStyleSheet([
            new DrawingStyleRule(DrawingStyleSelector.ForType<DrawingButton>(), [new(DrawingElement.OpacityProperty, .9)]),
            new DrawingStyleRule(DrawingStyleSelector.ForType<DrawingButton>().ChildOf(
                DrawingStyleSelector.Scope.And(DrawingStyleSelector.ForState("disabled"))),
                [new(DrawingElement.OpacityProperty, .4)])]).Attach(child, parent);
        command.Reads = 0; child.InvalidateVisual(); Assert.AreEqual(0, command.Reads);
        parent.IsEnabled = false; Assert.AreEqual(.4, child.Opacity);
        parent.IsEnabled = true; Assert.AreEqual(.9, child.Opacity);
    }
}
