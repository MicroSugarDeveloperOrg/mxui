namespace MicroSugar.Mxui.DrawControls;

/// <summary>Resources and drawing styles declared by a native container; never styles its native chrome.</summary>
public sealed class DrawingStyleScope : IDrawingDataTemplateHost
{
    public DrawingResourceDictionary Resources { get; } = new();
    public DrawingStyleCollection Styles { get; } = new();
    public DrawingDataTemplateCollection DataTemplates { get; } = new();
    private ThemeVariant _requested = ThemeVariant.Default;
    public event EventHandler? ThemeChanged;
    // The view that owns this scope: its native part follows the same request.
    internal View? Owner { get; set; }
    public ThemeVariant RequestedThemeVariant
    {
        get => _requested;
        set
        {
            if (value is null) throw new ArgumentNullException(nameof(value));
            if (_requested.Equals(value)) return;
            _requested = value;
            Owner?.RefreshNativeThemeScope();
            ThemeChanged?.Invoke(this, EventArgs.Empty);
        }
    }
}
