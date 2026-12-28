namespace MicroSugar.Mxui.Rendering.Composition;

/// <summary>Retained immutable drawing commands. Ownership of referenced images/text layouts stays with their creator.</summary>
public sealed class CompositionDrawingSurface : CompositionObject
{
    public CompositionCommandList? Content { get; private set; }
    public long ContentVersion { get; private set; }
    internal CompositionDrawingSurface(MxuiCompositor compositor) : base(compositor) { }
    public void SetContent(CompositionCommandList? content)
    {
        CheckAccess(); if (ReferenceEquals(Content, content)) return;
        if (content is not null && !content.IsValid) throw new ArgumentException("Drawing content contains a released layout resource.", nameof(content));
        Compositor.ReplaceContent(Content, content); Content = content; ContentVersion++; Changed();
    }
    protected override void DisposeCore() { Compositor.ReplaceContent(Content, null); Content = null; }
}

public sealed class CompositionSurfaceVisual : CompositionVisual
{
    private CompositionDrawingSurface? _surface;
    public CompositionDrawingSurface? Surface
    {
        get { CheckAccess(); return _surface; }
        set
        {
            CheckAccess(); value?.CheckAccess();
            if (value is not null && !ReferenceEquals(value.Compositor, Compositor)) throw new InvalidOperationException("Drawing surface belongs to another compositor.");
            if (ReferenceEquals(_surface, value)) return; _surface = value; Changed();
        }
    }
    internal CompositionSurfaceVisual(MxuiCompositor compositor) : base(compositor) { }
}
