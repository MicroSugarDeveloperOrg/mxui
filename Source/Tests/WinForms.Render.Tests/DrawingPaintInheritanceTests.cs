using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.WinForms.Render.Tests;

public partial class AntDesignInputTests
{
    private sealed class PaintAncestor : DrawingDecorator
    {
        internal int ParentReads;
        protected override BindableObject? GetInheritedParent() { ParentReads++; return base.GetInheritedParent(); }
    }
    private sealed class PaintReader : DrawingElement
    {
        internal static readonly BindableProperty FreshDefault = BindableProperty.Create<PaintReader, int>("PaintFreshDefault", 0,
            inherits: true, defaultValueCreator: owner => owner is PaintReader probe ? ++probe.Defaults : 0);
        internal int Defaults;
        internal Action? Read;
        protected override void OnDraw(IDrawingContext context) => Read?.Invoke();
    }

    [TestMethod]
    public void PaintReusesAncestorContributionsAndReleasesThemAtTheEndOfTheFrame()
    {
        using var fixture = new InputRasterFixture();
        var ancestors = Enumerable.Range(0, 18).Select(_ => new PaintAncestor { Theme = null }).ToArray();
        for (var i = 1; i < ancestors.Length; i++) ancestors[i - 1].Child = ancestors[i];
        var reader = new PaintReader { Width = 200, Height = 20 }; ancestors[^1].Child = reader; fixture.Scene.Content = ancestors[0];
        fixture.Scene.SystemTextScale = 1.25;
        var paints = 0;
        reader.Read = () =>
        {
            paints++;
            var firstDefault = reader.GetValue(PaintReader.FreshDefault);
            Assert.AreEqual((int)firstDefault! + 1, reader.GetValue(PaintReader.FreshDefault), "User default creators must remain live.");
            foreach (var node in ancestors) node.ParentReads = 0;
            for (var i = 0; i < 200; i++) Assert.AreEqual(fixture.Scene.SystemTextScale, reader.SystemTextScale);
            Assert.IsTrue(ancestors.Sum(node => node.ParentReads) <= 18, "A paint pass must not rewalk the whole parent chain for every read.");
        };
        fixture.Paint(); Assert.IsNull(BindableInheritedReadScope.Current);
        fixture.Scene.SystemTextScale = 1.5; fixture.Paint();
        Assert.IsTrue(paints >= 2, "Both frames must reach the real OnDraw callback.");
        Assert.IsNull(BindableInheritedReadScope.Current);
    }

    [TestMethod]
    public void PaintSeesInheritedWritesAndReparentingAndClearsTheScopeAfterFailure()
    {
        using var fixture = new InputRasterFixture();
        var first = new DrawingDecorator { Theme = null, SystemTextScale = 1.25, Height = 40 };
        var second = new DrawingDecorator { Theme = null, SystemTextScale = 2, Height = 40 };
        var page = new DrawingStack { Children = { first, second } };
        var reader = new PaintReader { Width = 200, Height = 20 }; first.Child = reader; fixture.Scene.Content = page;
        var entered = false;
        reader.Read = () =>
        {
            entered = true;
            Assert.AreEqual(1.25, reader.SystemTextScale);
            first.SystemTextScale = 1.5; Assert.AreEqual(1.5, reader.SystemTextScale);
            first.Child = null; second.Child = reader;
            Assert.AreEqual(2d, reader.SystemTextScale);
            throw new InvalidOperationException("paint fixture");
        };
        Assert.ThrowsExactly<InvalidOperationException>(() => fixture.Paint());
        Assert.IsTrue(entered); Assert.IsNull(BindableInheritedReadScope.Current);
        reader.Read = () => Assert.AreEqual(2d, reader.SystemTextScale);
        fixture.Paint(); Assert.IsNull(BindableInheritedReadScope.Current);
    }
}
