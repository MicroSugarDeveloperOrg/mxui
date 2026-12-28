namespace MicroSugar.Mxui.DrawControls;

/// <summary>Optional bridge for drawing content inside native resource/style scopes, ordered outermost first.</summary>
public interface IDrawingStyleScopeTarget
{
    void SetNativeStyleScopes(IReadOnlyList<DrawingStyleScope> scopes);
}
