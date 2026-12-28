using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

public partial class DrawingTextBox : IDrawingTextEditorValidationPart
{
    public IDisposable ObserveValidation(object? source, string? property)
    {
        var observer = new DataValidationObserver(this, TextProperty);
        try { observer.Observe(source, property); return observer; }
        catch { observer.Dispose(); throw; }
    }
    public void PresentValidation(object source, string? error)
    {
        if (IsDisposed) return;
        if (error is null) ClearValidationErrors(TextProperty, source);
        else SetValidationErrors(TextProperty, source, [new(error)]);
    }
}
