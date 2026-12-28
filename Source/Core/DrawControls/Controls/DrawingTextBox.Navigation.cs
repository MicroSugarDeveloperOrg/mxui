using MicroSugar.Mxui.Input;
namespace MicroSugar.Mxui.DrawControls;
public partial class DrawingTextBox : IDrawingDocumentNavigator
{
    public bool NavigateTo(DocumentNavigationTarget target)
    {
        if(target is null)throw new ArgumentNullException(nameof(target));
        if(target.Kind!=DocumentNavigationTarget.TextKind||IsPassword||target.SourceRange.End>Text.Length)return false;
        var start=SnapVisualBoundary(Text,target.SourceRange.Start);var end=target.SourceRange.Length==0?start:SnapVisualBoundaryForward(Text,target.SourceRange.End);
        if(!SetSemanticSelection(start,end))return false;
        _ensureCaretVisible=true;InvalidateVisual();Focus();return true;
    }
}
