using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class DrawingRetirementPerformanceTests
{
    [TestMethod]
    public void ImplicitThemeVisualMovesKeepLogicalScopeButLiveResourceReplacementStillApplies()
    {
        using var root = new DrawingStack(); var first = new DrawingContentPresenter(); var second = new DrawingContentPresenter();
        root.Children.Add(first); root.Children.Add(second);
        var theme = new DrawingControlTheme(typeof(DrawingButton), template: new DrawingControlTemplate(_ => new DrawingBorder { Theme = null }));
        root.Resources[typeof(DrawingButton)] = theme;
        var button = new DrawingButton(); root.LogicalOnlyChildren.Add(button); first.Children.Add(button);
        var template = button.TemplateRoot; Assert.IsNotNull(template); var queued = 0;
        using (RenderPerformanceDiagnostics.Subscribe(sample => { if (sample.Stage == "Styles.Batch.Callback" && sample.Subject == "DrawingControlThemeSession") queued++; }))
        using (DrawingStyles.BeginUpdate()) { first.Children.Remove(button); second.Children.Add(button); }
        Assert.AreSame(template, button.TemplateRoot); Assert.AreEqual(0, queued);
        root.Resources[typeof(DrawingButton)] = new DrawingControlTheme(typeof(DrawingButton), template: new DrawingControlTemplate(_ => new DrawingTextBlock { Theme = null, Text = "new" }));
        Assert.IsInstanceOfType<DrawingTextBlock>(button.TemplateRoot);
    }
    [TestMethod]
    public void GeneratedCleanupSeesTheWholeOwnerSubtreeAlreadyUnrooted()
    {
        using var scene = new DrawingScene(); var owner = new DrawingStack(); var child = new CleanupProbe();
        owner.Children.Add(child); DrawingTree.AttachGeneratedElementOwnership(owner, child);
        scene.Content = owner; scene.OnLoaded(); Assert.AreSame(scene, child.VisualRoot);
        var transitions = 0; child.VisualRootChanged += (_, _) => transitions++;
        child.Check = () => { Assert.IsNull(owner.VisualRoot); Assert.IsNull(child.VisualRoot); Assert.IsNull(child.LogicalRoot); };
        owner.Dispose(); Assert.IsTrue(child.IsDisposed); Assert.AreEqual(1, transitions);
    }

    [TestMethod]
    [DataRow(false)] [DataRow(true)]
    public void ExplicitThemeMovesAvoidImplicitRefreshButClearingStillFindsTheNewScope(bool hasTheme)
    {
        using var first = new DrawingStack(); using var second = new DrawingStack();
        var explicitTheme = hasTheme ? new DrawingControlTheme(typeof(DrawingButton), template: new DrawingControlTemplate(_ => new DrawingBorder { Theme = null })) : null;
        var implicitTheme = new DrawingControlTheme(typeof(DrawingButton), template: new DrawingControlTemplate(_ => new DrawingTextBlock { Theme = null, Text = "new scope" }));
        second.Resources.Add(typeof(DrawingButton), implicitTheme);
        var child = new DrawingButton { Theme = explicitTheme }; first.Children.Add(child); var template = child.TemplateRoot;
        var queued = 0;
        using (RenderPerformanceDiagnostics.Subscribe(sample => { if (sample.Stage == "Styles.Batch.Callback" && sample.Subject == "DrawingControlThemeSession") queued++; }))
        using (DrawingStyles.BeginUpdate()) { first.Children.Remove(child); second.Children.Add(child); }
        Assert.AreEqual(0, queued); Assert.AreSame(template, child.TemplateRoot);
        child.ClearValue(DrawingControl.ThemeProperty);
        Assert.IsInstanceOfType<DrawingTextBlock>(child.TemplateRoot); Assert.AreEqual("new scope", ((DrawingTextBlock)child.TemplateRoot!).Text);
    }

    private sealed class CleanupProbe : DrawingBorder
    {
        internal Action? Check;
        protected override void OnDispose() { Check?.Invoke(); base.OnDispose(); }
    }

}
