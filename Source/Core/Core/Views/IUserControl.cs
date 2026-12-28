namespace MicroSugar.Mxui;

/// <summary>A reusable native composition root with one native child or a DrawingContentView.</summary>
public interface IUserControl : IPanel
{
    IVirtualView? Content { get; set; }
}
