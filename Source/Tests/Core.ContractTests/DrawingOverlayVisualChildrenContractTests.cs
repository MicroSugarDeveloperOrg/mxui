using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class DrawingOverlayVisualChildrenContractTests
{
    private sealed class OverlayTemplatedButton : DrawingButton
    {
        public DrawingElement? Overlay { get; private set; }

        public void AttachOverlay(DrawingElement overlay)
        {
            Overlay = overlay;
            LogicalOnlyChildren.Add(overlay);
            Children.Add(overlay);
            InvalidateMeasure();
        }

        public void DetachOverlay()
        {
            if (Overlay is null) return;
            var old = Overlay;
            Overlay = null;
            Children.Remove(old);
            LogicalOnlyChildren.Remove(old);
        }

        protected override Size MeasureOverride(Size constraint)
        {
            var size = base.MeasureOverride(constraint);
            Overlay?.Measure(constraint.Width, constraint.Height);
            return size;
        }

        protected override void ArrangeOverride(Size size)
        {
            base.ArrangeOverride(size);
            Overlay?.Arrange(new Rect(0, 0, size.Width, size.Height));
        }
    }

    private sealed class CustomVisualChildrenControl : DrawingControl, IDrawingContainer
    {
        private readonly DrawingElementCollection _visualChildren;
        public DrawingElementCollection VisualChildren => _visualChildren;
        IDrawingElementCollection IDrawingContainer.Children => _visualChildren;

        public CustomVisualChildrenControl()
            => _visualChildren = new DrawingElementCollection(this, DrawingChildRelationship.Visual);

        protected override Size MeasureOverride(Size constraint)
        {
            foreach (var child in _visualChildren)
                child.Measure(constraint.Width, constraint.Height);
            return new Size(Math.Min(constraint.Width, 120), Math.Min(constraint.Height, 40));
        }

        protected override void ArrangeOverride(Size size)
        {
            foreach (var child in _visualChildren)
                child.Arrange(new Rect(0, 0, size.Width, size.Height));
        }
    }

    [TestMethod]
    public void TemplatedControlOverlayChildIsDeduplicatedInLogicalChildrenAndStaysAboveTemplateOnReapply()
    {
        using var scene = new DrawingScene(null) { Width = 200, Height = 80 };
        scene.OnLoaded();

        var button = new OverlayTemplatedButton
        {
            Width = 120,
            Height = 40,
            Template = new DrawingControlTemplate(_ => new DrawingBorder { Background = new SolidColorBrush(Color.FromArgb(255, 30, 30, 30)) })
        };
        scene.Content = button;
        scene.Measure(200, 80);
        scene.Arrange(new Rect(0, 0, 200, 80));
        scene.UpdateLayout();

        var overlay = new DrawingBorder { Width = 16, Height = 16, Background = new SolidColorBrush(Color.FromArgb(255, 255, 255, 255)) };
        button.AttachOverlay(overlay);
        scene.UpdateLayout();

        // Deduplicated in LogicalChildren even when present in both Visual Children and LogicalOnlyChildren
        Assert.AreEqual(1, button.LogicalChildren.Count(c => ReferenceEquals(c, overlay)));
        Assert.AreSame(button, overlay.VisualParent);
        Assert.AreSame(button, overlay.LogicalParent);
        Assert.AreSame(scene, overlay.VisualRoot);
        Assert.AreEqual(2, button.Children.Count);
        Assert.AreSame(button.TemplateRoot, button.Children[0]);
        Assert.AreSame(overlay, button.Children[1]);

        // Reapplying the template keeps the new template root at index 0 and overlay above it at index 1
        Assert.IsTrue(button.ReapplyTemplate());
        scene.UpdateLayout();
        Assert.AreEqual(2, button.Children.Count);
        Assert.AreSame(button.TemplateRoot, button.Children[0]);
        Assert.AreSame(overlay, button.Children[1]);
        Assert.AreEqual(1, button.LogicalChildren.Count(c => ReferenceEquals(c, overlay)));

        // Detaching clears both trees cleanly
        button.DetachOverlay();
        Assert.IsNull(overlay.VisualParent);
        Assert.IsNull(overlay.LogicalParent);
        Assert.AreEqual(0, button.LogicalChildren.Count(c => ReferenceEquals(c, overlay)));
    }

    [TestMethod]
    public void CustomDrawingControlWithVisualChildrenParticipatesInTreeLayoutAndLogicalDeduplication()
    {
        using var scene = new DrawingScene(null) { Width = 200, Height = 80 };
        scene.OnLoaded();

        var host = new CustomVisualChildrenControl();
        var a = new DrawingBorder { Width = 50, Height = 20 };
        var b = new DrawingBorder { Width = 60, Height = 30 };
        host.LogicalOnlyChildren.Add(a);
        host.VisualChildren.Add(a);
        host.LogicalOnlyChildren.Add(b);
        host.VisualChildren.Add(b);

        scene.Content = host;
        scene.Measure(200, 80);
        scene.Arrange(new Rect(0, 0, 200, 80));
        scene.UpdateLayout();

        Assert.AreSame(scene, a.VisualRoot);
        Assert.AreSame(scene, b.VisualRoot);
        Assert.AreEqual(2, host.LogicalChildren.Count);
        Assert.AreEqual(1, host.LogicalChildren.Count(c => ReferenceEquals(c, a)));
        Assert.AreEqual(1, host.LogicalChildren.Count(c => ReferenceEquals(c, b)));
        Assert.AreEqual(50d, a.LayoutRect.Width, 0.01);
        Assert.AreEqual(30d, b.LayoutRect.Height, 0.01);
    }
}
