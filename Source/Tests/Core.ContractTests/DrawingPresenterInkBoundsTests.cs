using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingPresenterInkBoundsTests
{
    [TestMethod]
    public void BuiltInTextClipUsesLivePartTransformAndKeepsExplicitApplicationBounds()
    {
        var part = new DrawingTextBoxPresenter { ClipToBounds = false, RenderTransform = DrawingTransform.Scaling(2, 2), RenderTransformOrigin = new RelativePoint(0, 0) };
        using var editor = new DrawingTextBox { Padding = new Thickness(10), BorderThickness = 0,
            Template = new DrawingControlTemplate(_ => part) };
        editor.Arrange(new Rect(20, 20, 200, 80)); part.Arrange(new Rect(5, 7, 80, 30));
        Assert.AreEqual(new Rect(0, 0, 92.5, 31.5), part.LocalInkBounds,
            "Owner-local text clip is mapped through the same inverse transform as painting, plus the part's own background.");
        editor.Padding = new Thickness(20);
        Assert.AreEqual(new Rect(0, 0, 87.5, 30), part.LocalInkBounds, "Do not cache stale owner geometry.");
        part.LocalInkBounds = new Rect(-10, -10, 200, 100);
        Assert.AreEqual(new Rect(-10, -10, 200, 100), part.LocalInkBounds);
        part.LocalInkBounds = null;
        Assert.AreEqual(new Rect(0, 0, 87.5, 30), part.LocalInkBounds);
        editor.Template = new DrawingControlTemplate(_ => new DrawingPanel());
        Assert.IsTrue(part.IsDisposed); Assert.IsNull(part.LocalInkBounds, "Retiring the template releases the presentation context.");
    }

    [TestMethod]
    public void ThirdPartyPresentationRemainsUnknownUnlessItDeclaresBounds()
    {
        using var part = new DrawingTextBoxPresenter { ClipToBounds = false };
        part.Arrange(new Rect(0, 0, 80, 30));
        using (part.Attach(new ForeignContext())) Assert.IsNull(part.LocalInkBounds);
        using (part.Attach(new BoundedContext()))
            Assert.AreEqual(new Rect(-4, -3, 88, 36), part.LocalInkBounds);
        Assert.IsNull(part.LocalInkBounds);
    }

    private class ForeignContext : IDrawingTextBoxPresentationContext
    {
        public bool IsActive => true;
        public void Present(IDrawingElement part, IDrawingContext drawing, Action<IDrawingTextBoxPresentationFrame> paint) { }
    }
    private sealed class BoundedContext : ForeignContext, IDrawingPresentationInkBounds
    {
        public Rect? GetLocalInkBounds(IDrawingElement part) => new Rect(-4, -3, 88, 36);
    }
}
