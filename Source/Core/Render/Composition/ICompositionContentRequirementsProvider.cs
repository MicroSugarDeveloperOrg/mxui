namespace MicroSugar.Mxui.Rendering.Composition;

/// <summary>Optional content constraint for fixed-pixel publication. Frame-dependent/custom
/// producers declare PerFramePainting rather than being frozen or drawn outside their frame.
/// Changes in these requirements must invalidate the owning drawing content.</summary>
public interface ICompositionContentRequirementsProvider
{
    CompositionContentRequirements CompositionRequirements { get; }
}
