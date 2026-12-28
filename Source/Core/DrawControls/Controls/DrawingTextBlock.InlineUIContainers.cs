namespace MicroSugar.Mxui.DrawControls;

// Hosting for DrawingInlineUIContainer children. The text block is the children's visual and logical parent (so they
// draw over the text, receive input and inherit its DataContext); they are measured before the text request is built
// (their desired sizes become the placeholders' sizes) and arranged where the text engine drew each placeholder. A
// placeholder's position is known after the text is drawn, so a moved child is arranged on the next layout pass.
public partial class DrawingTextBlock : IDrawingInlineChildHost
{
    private DrawingElementCollection? _hostedInlines;
    private List<DrawingInlineUIContainer>? _inlineContainers;
    private DrawingElementCollection HostedInlines => _hostedInlines ??= new DrawingElementCollection(this);
    IDrawingElementCollection IDrawingContainer.Children => HostedInlines;

    /// <summary>Finds the inline containers (including nested spans) and makes their children this block's children.</summary>
    private void SyncInlineContainers()
    {
        var containers = new List<DrawingInlineUIContainer>();
        void Collect(IEnumerable<DrawingInline> inlines)
        {
            foreach (var inline in inlines)
                if (inline is DrawingInlineUIContainer container) containers.Add(container);
                else if (inline is DrawingSpan span) Collect(span.Inlines);
        }
        if (_inlines is not null) Collect(_inlines);
        _inlineContainers = containers.Count == 0 ? null : containers;
        if (_hostedInlines is null && containers.Count == 0) return;
        var wanted = containers.Select(container => container.Child).OfType<DrawingElement>().ToList();
        foreach (var existing in HostedInlines.ToArray())
            if (!wanted.Any(child => ReferenceEquals(child, existing))) HostedInlines.Remove(existing);
        foreach (var child in wanted)
            if (!HostedInlines.Contains(child)) HostedInlines.Add(child);
    }

    /// <summary>Measures the hosted children; a changed size re-flattens the text with the new placeholder size.</summary>
    private void MeasureInlineContainers(Size constraint)
    {
        if (_inlineContainers is not { } containers) return;
        var changed = false;
        foreach (var container in containers)
        {
            if (container.Child is not { } child || !HostedInlines.Contains(child)) continue;
            child.Measure(constraint.Width, double.PositiveInfinity);
            if (!container.ReservedSize.Equals(child.DesiredSize)) { container.ReservedSize = child.DesiredSize; changed = true; }
        }
        if (changed) RebuildInlineText();
    }

    protected override void ArrangeOverride(Size size)
    {
        base.ArrangeOverride(size);
        if (_inlineContainers is not { } containers) return;
        foreach (var container in containers)
            if (container.Child is { } child && HostedInlines.Contains(child))
                child.Arrange(container.DrawnAt is { } at ? new Rect(at.X, at.Y, container.ReservedSize.Width, container.ReservedSize.Height) : new Rect(0, 0, 0, 0));
    }

    private void BeginInlineFrame()
    {
        if (_inlineContainers is { } containers) foreach (var container in containers) container.BeginFrame();
    }

    /// <summary>After drawing: a placeholder that moved (or appeared / disappeared) re-arranges its child.</summary>
    private void EndInlineFrame()
    {
        if (_inlineContainers is not { } containers) return;
        var moved = false;
        foreach (var container in containers)
        {
            container.EndFrame();
            if (container.Child is not { } child) continue;
            var target = container.DrawnAt is { } at ? new Rect(at.X, at.Y, container.ReservedSize.Width, container.ReservedSize.Height) : new Rect(0, 0, 0, 0);
            if (!child.LayoutRect.Equals(target)) moved = true;
        }
        if (moved) InvalidateArrange();
    }
}
