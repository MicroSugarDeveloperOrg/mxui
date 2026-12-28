using global::Android.Views;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.Android.Rendering;

/// <summary>
/// Borrowed Android surface holder. Do not release its Surface, dispose the holder, change its
/// size/format, or retain generation-specific resources after Detach. The renderer owns its
/// EGL/Vulkan resources (or Canvas locking) and is the only producer/presenter for this surface.
/// Access is restricted to the Android main thread. A Java Surface handle is not an ANativeWindow*.
/// </summary>
public interface IAndroidSurfaceFeature : IRenderSurfaceFeature
{
    ISurfaceHolder Holder { get; }
}
