using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingTemplateBuildBatchTests
{
    [TestMethod]
    public void ColdChromeUsesFinalThemePolicyWithoutTransientImplicitObservers()
    {
        var rewires = 0; var queued = 0; var thread = Environment.CurrentManagedThreadId;
        using var timing = MicroSugar.Mxui.Rendering.RenderPerformanceDiagnostics.Subscribe(sample =>
        {
            if (sample.ThreadId != thread) return;
            if (sample.Stage == "Resources.Subscribe.Theme") rewires++;
            if (sample.Stage == "Styles.Batch.Callback" && sample.Subject == "DrawingControlThemeSession") queued++;
        });
        DrawingButton button;
        using (DrawingStyles.BeginUpdate()) button = new DrawingButton { Theme = null };
        using (button)
        {
            Assert.AreEqual(1, rewires, "Only the final explicit-null policy needs processing.");
            Assert.AreEqual(0, queued, "Explicit-null chrome withdraws its obsolete constructor lookup.");
            button.Resources[typeof(DrawingButton)] = new DrawingControlTheme(typeof(DrawingButton),
                new DrawingStyleSheet([new(DrawingStyleSelector.Scope, [new(DrawingElement.WidthProperty, 37d)])]));
            Assert.IsTrue(double.IsNaN(button.Width));
            button.ClearValue(DrawingControl.ThemeProperty); Assert.AreEqual(37d, button.Width);
        }
    }

    [TestMethod]
    public void RetiredThemeWorkIsRemovedFromNestedBatchesAndLiveWorkStillRuns()
    {
        var themes = 0; var thread = Environment.CurrentManagedThreadId;
        using var timing = MicroSugar.Mxui.Rendering.RenderPerformanceDiagnostics.Subscribe(sample =>
        { if (sample.ThreadId == thread && sample.Stage == "Styles.Batch.Callback" && sample.Subject == "DrawingControlThemeSession") themes++; });
        DrawingButton live;
        using (DrawingStyles.BeginUpdate())
        {
            var retired = new DrawingButton { Theme = null };
            using (DrawingStyles.BeginUpdate()) retired.Dispose();
            live = new DrawingButton();
        }
        using (live) Assert.AreEqual(1, themes, "A retired key must not execute, and must not suppress another control's work.");
    }

    [TestMethod]
    public void RetirementDuringFlushSkipsSeededWorkWithoutLosingTheNextCallback()
    {
        var retired = new object(); var liveCalls = 0;
        using (DrawingStyles.BeginUpdate())
        {
            DrawingStyleUpdateBatch.Defer(new object(), () => DrawingStyleUpdateBatch.Forget(retired));
            DrawingStyleUpdateBatch.Defer(retired, () => Assert.Fail("Retired work was executed."));
            DrawingStyleUpdateBatch.Defer(new object(), () => liveCalls++);
        }
        Assert.AreEqual(1, liveCalls);
    }

    private sealed class FaultyBorder : DrawingBorder
    {
        internal static readonly BindableProperty<FaultyBorder, bool> FaultProperty =
            BindableProperty<FaultyBorder, bool>.Create("Fault", false,
                propertyChanged: static (_, _, value) => { if (value) throw new InvalidOperationException("factory style"); });
    }

    [TestMethod]
    public void DeferredFactoryStyleFailureRetiresItsFreshRootAndResourceScope()
    {
        using var declaration = new DrawingPanel();
        FaultyBorder? candidate = null; DrawingResourceDictionary? borrowedScope = null;
        Assert.ThrowsExactly<InvalidOperationException>(() => DrawingTemplateResources.Build(declaration, resources =>
        {
            borrowedScope = resources;
            candidate = new FaultyBorder();
            candidate.Resources.MergedDictionaries.Add(resources);
            candidate.Styles.Add(new DrawingStyleSheet(new[] { new DrawingStyleRule(DrawingStyleSelector.Scope,
                new[] { new DrawingStyleSetter(FaultyBorder.FaultProperty, true) }) }));
            return candidate;
        }));
        Assert.IsTrue(candidate!.IsDisposed);
        Assert.AreEqual(0, borrowedScope!.MergedDictionaries.Count);
        Assert.IsFalse(declaration.IsDisposed);
    }

    [TestMethod]
    public void InvalidFactoryResultDoesNotClaimOrDisposeBorrowedContent()
    {
        using var declaration = new DrawingPanel(); using var parent = new DrawingPanel(); using var borrowed = new DrawingBorder();
        parent.Children.Add(borrowed);
        Assert.ThrowsExactly<InvalidOperationException>(() => DrawingTemplateResources.Build(declaration, _ => borrowed));
        Assert.IsFalse(borrowed.IsDisposed); Assert.AreSame(parent, borrowed.VisualParent);
    }
}
