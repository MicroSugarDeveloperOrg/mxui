namespace MicroSugar.Mxui;

public abstract partial class MxuiApplication : IDrawingVisualPolicyHost
{
    private bool _drawingRoundedCornersEnabled = true;
    private bool _drawingEffectsEnabled = true;
    public event EventHandler? DrawingVisualPolicyChanged;
    public bool DrawingRoundedCornersEnabled
    {
        get => _drawingRoundedCornersEnabled;
        set { if (_drawingRoundedCornersEnabled == value) return; _drawingRoundedCornersEnabled = value; DrawingVisualPolicyChanged?.Invoke(this, EventArgs.Empty); }
    }
    public bool DrawingEffectsEnabled
    {
        get => _drawingEffectsEnabled;
        set { if (_drawingEffectsEnabled == value) return; _drawingEffectsEnabled = value; DrawingVisualPolicyChanged?.Invoke(this, EventArgs.Empty); }
    }
}
