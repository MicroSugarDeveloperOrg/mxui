using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Composition;

namespace MicroSugar.Mxui.ContractTests;

public partial class DrawingSceneContractTests
{
    private sealed class CompositionPolicyPanel : DrawingPanel, IDrawingCompositionParticipant
    {
        internal int CachePolicyReads;
        CompositionContainerVisual? IDrawingCompositionParticipant.CompositionVisual { get; set; }
        bool IDrawingCompositionParticipant.CacheDrawingCommands { get { CachePolicyReads++; return true; } }
    }

    [TestMethod]
    public void Ordinary2DSceneDoesNotQueryUnusedCompositionAncestorPolicies()
    {
        using var scene = Scene(); using var parent = new CompositionPolicyPanel(); using var child = new PaintProbe(Colors.Red);
        scene.Children.Add(parent); parent.Children.Add(child);
        var surface = new Surface(); var renderer = scene.CreateRenderer(); renderer.Attach(surface); renderer.Resize(surface.Info);
        parent.Arrange(new(0, 0, 200, 100)); child.Arrange(new(0, 0, 20, 20)); parent.CachePolicyReads = 0;
        try
        {
            renderer.Render(new(1, TimeSpan.Zero, TimeSpan.Zero)); renderer.Render(new(2, TimeSpan.Zero, TimeSpan.Zero));
            Assert.AreEqual(0, parent.CachePolicyReads);
            CollectionAssert.AreEqual(new[] { Colors.Red, Colors.Red }, surface.Context.FillColors);
        }
        finally { renderer.Detach(); }
    }
    private sealed class TonePanel : DrawingPanel
    {
        internal static readonly BindableProperty Tone = BindableProperty.Create<TonePanel, Color>(
            "PaintStateTone", Colors.Black, inherits: true);
        internal Action? AfterDraw;
        protected override void OnDraw(IDrawingContext context)
        {
            context.FillRectangle(new(0, 0, 10, 10), (Color)GetValue(Tone)!);
            AfterDraw?.Invoke();
        }
    }

    [TestMethod]
    public void PaintReadsObserveInheritedChangesLocalOverridesAndFreshFollowingFrames()
    {
        using var scene = Scene(); using var parent = new TonePanel();
        using var first = new TonePanel(); using var second = new TonePanel();
        scene.Children.Add(parent); parent.Children.Add(first); parent.Children.Add(second);
        parent.SetValue(TonePanel.Tone, Colors.Blue);
        var surface = new Surface(); var renderer = scene.CreateRenderer(); renderer.Attach(surface); renderer.Resize(surface.Info);
        parent.Arrange(new(0, 0, 200, 100)); first.Arrange(new(0, 0, 20, 20)); second.Arrange(new(30, 0, 20, 20));
        try
        {
            first.AfterDraw = () => parent.SetValue(TonePanel.Tone, Colors.Red);
            renderer.Render(new(1, TimeSpan.Zero, TimeSpan.Zero));
            CollectionAssert.AreEqual(new[] { Colors.Blue, Colors.Blue, Colors.Red }, surface.Context.FillColors);
            Assert.IsNull(BindableInheritedReadScope.Current);
            first.AfterDraw = null; first.SetValue(TonePanel.Tone, Colors.Blue); parent.SetValue(TonePanel.Tone, Colors.Green);
            surface.Context.FillColors.Clear(); renderer.Render(new(2, TimeSpan.Zero, TimeSpan.Zero));
            CollectionAssert.AreEqual(new[] { Colors.Green, Colors.Blue, Colors.Green }, surface.Context.FillColors);
            Assert.IsNull(BindableInheritedReadScope.Current);
        }
        finally { renderer.Detach(); }
    }

    [TestMethod]
    public void FailedPaintReleasesInheritedReferencesAndAllowsTheNextFrame()
    {
        using var scene = Scene(); using var child = new TonePanel(); scene.Children.Add(child);
        var surface = new Surface(); var renderer = scene.CreateRenderer(); renderer.Attach(surface); renderer.Resize(surface.Info);
        child.Arrange(new(0, 0, 20, 20)); child.SetValue(TonePanel.Tone, Colors.Blue);
        try
        {
            child.AfterDraw = () => throw new InvalidOperationException("custom paint failed");
            Assert.ThrowsExactly<InvalidOperationException>(() => renderer.Render(new(1, TimeSpan.Zero, TimeSpan.Zero)));
            Assert.IsNull(BindableInheritedReadScope.Current); Assert.AreEqual(0, surface.Context.Depth);
            child.AfterDraw = null; child.SetValue(TonePanel.Tone, Colors.Red); surface.Context.FillColors.Clear();
            renderer.Render(new(2, TimeSpan.Zero, TimeSpan.Zero));
            CollectionAssert.AreEqual(new[] { Colors.Red }, surface.Context.FillColors);
            Assert.IsNull(BindableInheritedReadScope.Current);
        }
        finally { renderer.Detach(); }
    }
}
