using System.Runtime.CompilerServices;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class DrawingStyleTypeCandidateTests
{
    private sealed class MutableButton : DrawingButton
    {
        private Type _key = typeof(DrawingTextBlock);
        public override Type StyleKey => _key;
        internal void SetKey(Type key) { _key = key; NotifyStyleChanged(); }
    }
    private sealed class InterfaceButton : DrawingButton, IStyleable
    {
        private Type _key = typeof(DrawingTextBlock);
        Type IStyleable.StyleKey => _key;
        internal void SetKey(Type key) { _key = key; NotifyStyleChanged(); }
    }
    private sealed class ParentKeyButton : DrawingButton
    {
        public override Type StyleKey => LogicalParent is DrawingControl { StyleId: "active" }
            ? typeof(DrawingButton) : typeof(DrawingTextBlock);
    }
    private static DrawingStyleSheet ButtonWidth(double width) => new([
        new(DrawingStyleSelector.ForType<DrawingButton>(), [new(DrawingElement.WidthProperty, width)],
            useSelectorSpecificity: false)]);

    [TestMethod]
    public void ImpossibleTypesDoNotAllocateRuleSessions()
    {
        using var root = new DrawingPanel { Theme = null };
        using var button = new DrawingButton { Theme = null };
        root.Children.Add(button);
        var registrations = 0;
        var thread = Environment.CurrentManagedThreadId;
        using var trace = RenderPerformanceDiagnostics.Subscribe(sample =>
        { if (sample.ThreadId == thread && sample.Stage == "Styles.Input.Register") registrations++; });
        using var scope = new DrawingStyleSheet([
            new(DrawingStyleSelector.ForType<DrawingTextBox>(), [new(DrawingElement.WidthProperty, 20d)])]).AttachScope(root);
        Assert.AreEqual(0, registrations, "A type-incompatible target only needs to observe possible StyleKey changes.");
        Assert.IsTrue(double.IsNaN(button.Width));
    }

    [TestMethod]
    public void LateActivationPreservesStyleAttachmentOrderAndWithdrawal()
    {
        using var root = new DrawingPanel { Theme = null };
        using var target = new MutableButton { Theme = null };
        root.Children.Add(target);
        using var earlier = ButtonWidth(30).AttachScope(root);
        using var later = new DrawingStyleSheet([
            new(DrawingStyleSelector.Any, [new(DrawingElement.WidthProperty, 40d)], useSelectorSpecificity: false)]).Attach(target, root);
        Assert.AreEqual(40d, target.Width);
        target.SetKey(typeof(DrawingButton));
        Assert.AreEqual(40d, target.Width, "Activation time must not replace the original sheet attachment order.");
        later.Dispose();
        Assert.AreEqual(30d, target.Width);
        target.SetKey(typeof(DrawingTextBlock));
        Assert.IsTrue(double.IsNaN(target.Width));
        target.SetKey(typeof(DrawingButton));
        Assert.AreEqual(30d, target.Width);
    }

    [TestMethod]
    public void ExplicitInterfaceStyleKeyCanActivateAnInitiallyIncompatibleSheet()
    {
        using var root = new DrawingPanel { Theme = null };
        using var target = new InterfaceButton { Theme = null };
        root.Children.Add(target);
        var registrations = 0;
        var thread = Environment.CurrentManagedThreadId;
        using var trace = RenderPerformanceDiagnostics.Subscribe(sample =>
        { if (sample.ThreadId == thread && sample.Stage == "Styles.Input.Register") registrations++; });
        using var scope = ButtonWidth(30).AttachScope(root);
        Assert.AreEqual(0, registrations);
        target.SetKey(typeof(DrawingButton));
        Assert.AreEqual(30d, target.Width);
        Assert.AreEqual(1, registrations);
    }

    [TestMethod]
    public void AncestryKeyChangesActivateAndLeavingTheScopeWithdrawsObservers()
    {
        using var first = new DrawingPanel { Theme = null };
        using var second = new DrawingPanel { Theme = null, StyleId = "active" };
        using var target = new ParentKeyButton { Theme = null };
        first.Children.Add(target);
        using var root = new DrawingPanel { Theme = null };
        root.Children.Add(first); root.Children.Add(second);
        using var scope = ButtonWidth(30).AttachScope(root);
        Assert.IsTrue(double.IsNaN(target.Width));
        DrawingTree.MoveVisual(target, second.Children, 0);
        Assert.AreEqual(30d, target.Width);
        second.Children.Remove(target);
        Assert.IsTrue(double.IsNaN(target.Width));
        second.Children.Add(target);
        Assert.AreEqual(30d, target.Width);
        scope.Dispose();
        Assert.IsTrue(double.IsNaN(target.Width));
    }

    [TestMethod]
    public void VariableDeclarationSheetsStillReachTypeIncompatibleConsumers()
    {
        using var root = new DrawingPanel { Theme = null };
        using var target = new DrawingButton { Theme = null };
        root.Children.Add(target);
        using var declarations = new DrawingStyleSheet([
            new(DrawingStyleSelector.ForType<DrawingPanel>().And(DrawingStyleSelector.ForClass("active")), [],
                variables: [new DrawingStyleVariable("--width", 30d)])]).AttachScope(root);
        using var consumer = new DrawingStyleSheet([
            new(DrawingStyleSelector.Any, [new(DrawingElement.WidthProperty, new DrawingStyleVariableReference("--width", 10d))])]).Attach(target);
        Assert.AreEqual(10d, target.Width);
        root.StyleClasses.Add("active");
        Assert.AreEqual(30d, target.Width);
        root.StyleClasses.Remove("active");
        Assert.AreEqual(10d, target.Width);
    }

    [TestMethod]
    public void DetachedCandidateDoesNotKeepItsFormerScopeAlive()
    {
        var (target, root) = MakeDetachedCandidate();
        using (target)
        {
            for (var index = 0; index < 3; index++)
            { GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect(); }
            Assert.IsFalse(root.IsAlive, "A retained target must not keep its previous style host subscribed after removal.");
            target.SetKey(typeof(DrawingButton));
            Assert.IsTrue(double.IsNaN(target.Width));
        }
    }

    [TestMethod]
    public void FailedActivationRetainsItsResourceSubscriptionForCorrection()
    {
        using var root = new DrawingPanel { Theme = null };
        using var target = new MutableButton { Theme = null };
        root.Children.Add(target); root.Resources["width"] = "invalid value";
        using var scope = new DrawingStyleSheet([
            new(DrawingStyleSelector.ForType<DrawingButton>(),
                [new(DrawingElement.WidthProperty, new DrawingStyleResourceReference("width"))])]).AttachScope(root);
        Assert.Throws<Exception>(() => target.SetKey(typeof(DrawingButton)));
        root.Resources["width"] = 30d;
        Assert.AreEqual(30d, target.Width);
    }

    [TestMethod]
    public void ASetterCanChangeTheKeyAgainWhileOtherSheetsAreStillCandidates()
    {
        using var root = new DrawingPanel { Theme = null };
        using var target = new MutableButton { Theme = null };
        root.Children.Add(target);
        using var first = ButtonWidth(30).AttachScope(root);
        using var second = new DrawingStyleSheet([
            new(DrawingStyleSelector.ForType<DrawingTextBox>(), [new(DrawingElement.WidthProperty, 40d)])]).AttachScope(root);
        target.PropertyChanged += (_, args) =>
        { if (args.PropertyName == nameof(DrawingElement.Width) && target.Width == 30d) target.SetKey(typeof(DrawingTextBox)); };
        target.SetKey(typeof(DrawingButton));
        Assert.AreEqual(40d, target.Width);
    }

    [TestMethod]
    public void CandidateDisposedBeforeFlushDoesNotCreateAStyleSession()
    {
        using var root = new DrawingPanel { Theme = null };
        var target = new MutableButton { Theme = null };
        root.Children.Add(target);
        using var scope = ButtonWidth(30).AttachScope(root);
        var registrations = 0; var thread = Environment.CurrentManagedThreadId;
        using var trace = RenderPerformanceDiagnostics.Subscribe(sample =>
        { if (sample.ThreadId == thread && sample.Stage == "Styles.Input.Register") registrations++; });
        using (DrawingStyles.BeginUpdate()) { target.SetKey(typeof(DrawingButton)); target.Dispose(); }
        Assert.AreEqual(0, registrations);
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static (MutableButton Target, WeakReference Root) MakeDetachedCandidate()
    {
        var root = new DrawingPanel { Theme = null };
        var target = new MutableButton { Theme = null };
        root.Children.Add(target);
        _ = ButtonWidth(30).AttachScope(root);
        root.Children.Remove(target);
        return (target, new WeakReference(root));
    }
}
