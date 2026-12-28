using global::Android.Opengl;
using global::Android.Views;
using MicroSugar.Mxui.Android.Rendering.OpenGLES;

namespace MicroSugar.Mxui.ContractTests;

[TestClass, DoNotParallelize]
public class AndroidEglWindowSurfaceTests
{
    [TestMethod]
    [DataRow(1080, 2213, false)]
    [DataRow(2076, 2213, true)]
    [DataRow(1080, 1938, true)]
    [DataRow(2076, 1938, true)]
    public void SameNativeSurfaceResizesOnlyForPixelSizeChanges(int width, int height, bool mustResize)
    {
        EGL14.Reset();
        var window = new Surface();
        using var egl = new AndroidEglContext(window);
        var original = EGL14.CreatedWindows.Single();
        EGLContext? context;
        using (egl.MakeCurrent())
            context = EGL14.EglGetCurrentContext();
        Assert.IsNotNull(context);

        egl.ResizeWindowSurfaceIfNeeded(window, hdr: false, (1080, 2213), (width, height));

        Assert.HasCount(mustResize ? 2 : 1, EGL14.CreatedWindows);
        Assert.HasCount(mustResize ? 1 : 0, EGL14.DestroyedSurfaces);
        Assert.AreEqual(1, EGL14.ContextCreations);
        Assert.AreEqual(0, EGL14.ContextDestructions);
        var presented = EGL14.CreatedWindows[^1];
        Assert.AreSame(window, presented.Window);
        Assert.AreSame(original.Config, presented.Config);
        if (mustResize)
        {
            Assert.AreSame(original.Surface, EGL14.DestroyedSurfaces.Single());
            Assert.IsTrue(original.Surface.IsDisposed);
            Assert.AreNotSame(original.Surface, presented.Surface);
        }

        using (egl.MakeCurrent())
        {
            Assert.AreSame(context, EGL14.EglGetCurrentContext());
            Assert.AreSame(presented.Surface, EGL14.EglGetCurrentSurface(EGL14.EglDraw));
            egl.Swap();
        }
        Assert.AreSame(presented.Surface, EGL14.LastPresentedSurface);
    }

    [TestMethod]
    public void HdrChecksScRgbOnTheReplacementWindow()
    {
        EGL14.Reset();
        var window = new Surface();
        using var egl = new AndroidEglContext(window, hdr: true);
        EGL14.ReportScRgb = false;

        Assert.ThrowsExactly<NotSupportedException>(() =>
            egl.ResizeWindowSurfaceIfNeeded(window, hdr: true, (1080, 2213), (2076, 1938)));

        Assert.HasCount(2, EGL14.CreatedWindows);
        Assert.AreEqual(1, EGL14.ContextCreations);
        Assert.AreEqual(0, EGL14.ContextDestructions);
    }
}
