using Android.Views;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.Android;

internal static class AndroidPointerDevice
{
    internal static PointerDeviceType Resolve(MotionEvent e, int index, bool isHover)
    {
        if (isHover)
            return PointerDeviceType.Mouse;

        return e.GetToolType(index) switch
        {
            MotionEventToolType.Finger => PointerDeviceType.Touch,
            MotionEventToolType.Stylus or MotionEventToolType.Eraser => PointerDeviceType.Pen,
            MotionEventToolType.Mouse => PointerDeviceType.Mouse,
            MotionEventToolType.Unknown => FromSource(e.Source),
            _ => PointerDeviceType.Unknown,
        };
    }

    // Android 7 的 input swipe 只设置来源。触屏和鼠标共享指针类别位，要匹配完整掩码。
    private static PointerDeviceType FromSource(InputSourceType source)
    {
        if ((source & InputSourceType.Touchscreen) == InputSourceType.Touchscreen)
            return PointerDeviceType.Touch;
        if ((source & InputSourceType.Mouse) == InputSourceType.Mouse)
            return PointerDeviceType.Mouse;
        return PointerDeviceType.Unknown;
    }
}
