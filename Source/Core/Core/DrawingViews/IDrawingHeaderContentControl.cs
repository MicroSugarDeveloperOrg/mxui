namespace MicroSugar.Mxui.DrawControls;
public enum HeaderContentSlot { Header, HeaderExtra, Cover, Footer }
/// <summary>General header/body container. No Card-specific appearance or native handler.</summary>
public interface IDrawingHeaderContentControl : IDrawingContentControl
{
    object? Header { get; set; }
    IDrawingDataTemplate? HeaderTemplate { get; set; }
    object? HeaderExtra { get; set; }
    IDrawingDataTemplate? HeaderExtraTemplate { get; set; }
    object? Cover { get; set; }
    IDrawingDataTemplate? CoverTemplate { get; set; }
    object? Footer { get; set; }
    IDrawingDataTemplate? FooterTemplate { get; set; }
    bool HasHeader { get; }
    bool HasHeaderExtra { get; }
    bool HasHeaderArea { get; }
    bool HasCover { get; }
    bool HasFooter { get; }
}
public interface IDrawingHeaderContentPresenter : IDrawingElement
{
    IDisposable Attach(IDrawingHeaderContentPresentationContext context);
    /// <summary>Release outgoing projection before its borrowed visual loses logical ancestry.</summary>
    void Clear();
    void Synchronize();
}
/// <summary>Template-scoped, atomic slot data/template access; a retired context loses its owner.</summary>
public interface IDrawingHeaderContentPresentationContext
{
    bool IsActive { get; }
    IDrawingHeaderContentControl Owner { get; }
    HeaderContentSlot Slot { get; }
    object? Content { get; }
    IDrawingDataTemplate? ContentTemplate { get; }
}
