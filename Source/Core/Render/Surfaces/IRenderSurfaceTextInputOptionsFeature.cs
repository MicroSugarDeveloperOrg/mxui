namespace MicroSugar.Mxui.Rendering;

/// <summary>Optional keyboard/privacy hints. This channel never mirrors surrounding document text.</summary>
public interface IRenderSurfaceTextInputOptionsFeature : IRenderSurfaceFeature
{
    void SetTextInputOptions(bool isPassword, bool acceptsReturn);
}
