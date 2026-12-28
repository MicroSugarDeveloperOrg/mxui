namespace MicroSugar.Mxui.WinForms.Rendering;

/// <summary>Optional GPU-only desktop composition. The host supplies window state;
/// implementations must not read back pixels or select a software presenter.</summary>
public interface IWinFormsGpuWindowAlphaFeature
{
    IWinFormsWindowAlphaHost? AlphaHost { get; set; }
    void UpdateCompositionLayout(System.Windows.Forms.Control surface) { }
}
