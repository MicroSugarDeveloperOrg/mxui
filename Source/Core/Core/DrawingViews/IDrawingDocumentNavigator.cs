namespace MicroSugar.Mxui.DrawControls;
/// <summary>Optional editor navigation capability. Selection and view changes must not modify document content/history.</summary>
public interface IDrawingDocumentNavigator
{
    bool NavigateTo(DocumentNavigationTarget target);
}
