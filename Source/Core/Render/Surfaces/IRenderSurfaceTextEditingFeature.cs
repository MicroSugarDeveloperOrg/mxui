using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.Rendering;

/// <summary>Optional, separate text-service state channel. Platforms that query surrounding
/// text or move selection can opt in without requiring all rendering hosts to mirror an editor.</summary>
public interface IRenderSurfaceTextEditingFeature : IRenderSurfaceFeature
{
    IDisposable BindSelection(Action<int, int> select);
    IDisposable BindCompositionRegion(Func<int, int, bool> mark);
    void SetEditingState(TextEditingState? state);
}
