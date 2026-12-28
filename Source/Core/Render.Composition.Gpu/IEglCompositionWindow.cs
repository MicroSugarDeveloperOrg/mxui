namespace MicroSugar.Mxui.Rendering.IndependentGpu;

/// <summary>Owned by the presentation thread after transfer. Native window/display leases only;
/// no Gtk widgets, Android views, dispatchers or UI-thread drawing sessions.</summary>
public interface IEglCompositionWindow : IDisposable
{
    bool IsAndroid { get; }
    nint OpenDisplay();
    nint CreateWindow(int nativeVisualId, RenderSurfaceInfo info);
    void Resize(RenderSurfaceInfo info);
}

/// <summary>Explicit native platform and ownership for a borrowed EGL display (for example GTK Wayland).</summary>
public interface IEglPlatformCompositionWindow
{
    uint EglPlatform { get; }
    bool OwnsEglDisplay { get; }
    int SwapInterval { get; }
}

/// <summary>Optional visual requirement that EGL attributes cannot express, such as the X11 depth of an alpha window.</summary>
internal interface IEglVisualFilter
{
    /// <summary>Called on the presentation thread after <see cref="IEglCompositionWindow.OpenDisplay"/>.</summary>
    bool AcceptsVisual(int nativeVisualId);
    string VisualRequirement { get; }
}

/// <summary>Optional name of the OpenGL ES library. HarmonyOS keeps the current context of a thread in libEGL; its libGLESv2,
/// opened on its own, does not see it and answers every call with nothing. Its libGLESv3 does.</summary>
internal interface IEglLibraryCompositionWindow
{
    string GlesLibrary { get; }
}

/// <summary>Optional top-left pixel clip. Clearing remains unscissored so old pixels never survive a layout change.</summary>
public interface IEglClippedCompositionWindow
{
    void GetPixelClip(RenderSurfaceInfo info, out int x, out int y, out int width, out int height);
    void BeforePresent();
    void AfterPresent();
}