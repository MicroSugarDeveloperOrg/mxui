namespace MicroSugar.Mxui.DrawControls;

/// <summary>Opt-in, reflection-free reuse of an owned item visual. Rebind must replace
/// all item-dependent state. Reset must release item references, subscriptions and
/// interaction state. Ordinary factory templates never implicitly reuse visuals.</summary>
public interface IDrawingRecyclingDataTemplate : IDrawingDataTemplate
{
    void Rebind(IDrawingElement root, object? item);
    void Reset(IDrawingElement root);
}
