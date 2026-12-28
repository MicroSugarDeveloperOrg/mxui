namespace MicroSugar.Mxui.DrawControls;

// Standard StyledElement lifecycle / appearance events. Mxui's compiled XAML has no BeginInit / EndInit phase, so an
// element counts as initialized when it first joins a logical tree (the standard fallback for that case).
public abstract partial class DrawingElement
{
    /// <summary>True once the element has joined a logical tree for the first time.</summary>
    public bool IsInitialized { get; private set; }
    /// <summary>Raised once, when the element first joins a logical tree.</summary>
    public event EventHandler? Initialized;
    /// <summary>The effective theme variant changed (set locally or inherited).</summary>
    public event EventHandler? ActualThemeVariantChanged;
    /// <summary>The element's own resources changed, or it joined a logical tree (a new resource scope).</summary>
    public event EventHandler? ResourcesChanged;

    private void MarkInitialized()
    {
        if (IsInitialized || IsDisposed) return;
        IsInitialized = true;
        Initialized?.Invoke(this, EventArgs.Empty);
    }
    private void RaiseActualThemeVariantChanged()
    {
        if (IsDisposed) return;
        RaisePropertyChanged(nameof(ActualThemeVariant));
        ActualThemeVariantChanged?.Invoke(this, EventArgs.Empty);
    }
    private void RaiseResourcesChanged() { if (!IsDisposed) ResourcesChanged?.Invoke(this, EventArgs.Empty); }
}
