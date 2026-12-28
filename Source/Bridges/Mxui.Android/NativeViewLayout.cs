using AView = global::Android.Views.View;

namespace MicroSugar.Mxui.Android;

/// <summary>Lays out an Android view inside Mxui. For handlers that wrap a view of an application or a library.</summary>
public static class NativeViewLayout
{
    /// <summary>Places the view inside its Mxui parent. The frame is in device-independent pixels. Call on the UI thread.</summary>
    public static void SetFrame(AView view, Rect frame) => MxuiPlatformCommands.ApplyFrame(view, frame);

    /// <summary>Pixels for one device-independent pixel on the display of the view.</summary>
    public static double GetScale(AView view) => Dpi.Of(view ?? throw new ArgumentNullException(nameof(view)));
}
