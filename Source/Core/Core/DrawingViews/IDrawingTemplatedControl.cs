namespace MicroSugar.Mxui.DrawControls;

/// <summary>A drawing control with a replaceable, owned visual template.</summary>
public interface IDrawingTemplatedControl : IDrawingControl, IDrawingContainer, IContentAlignment
{
    IDrawingTemplate? Template { get; set; }
    IDrawingElement? TemplateRoot { get; }
    DrawingNameScope? TemplateNameScope { get; }
    /// <summary>Static effective contract; derived controls explicitly replace base requirements.</summary>
    IReadOnlyList<DrawingTemplatePart> TemplateParts { get; }
    event EventHandler? TemplateApplied;
    bool ApplyTemplate();
    /// <summary>Own a part subscription or lease until the applied template instance is removed.</summary>
    void RegisterTemplateCleanup(IDisposable cleanup);
    /// <summary>Transfer a fresh, detached element to the applied template before attaching it to a collection.</summary>
    void OwnTemplateElement(IDrawingElement element);
}
