using System.Runtime.InteropServices;

namespace MicroSugar.Mxui.WinUI;

/// <summary>
/// Win32 DwmSetWindowAttribute 的极简封装 —— WinUI 这一侧为了窗口圆角。
///
/// <para>
/// <b>为什么 WinUI 需要回退到 DWM 互操作</b>：WinUI 3 的托管窗口 API
/// （<c>AppWindow</c> / Presenter）没有"窗口圆角"这个开关 —— Win11 会给带边框的
/// 默认窗口自动圆角，但 <c>WindowStyle.None</c>（无边框 Presenter）拿到的就是方角。
/// 通过 <c>WindowNative.GetWindowHandle</c> 拿到底层 HWND 后直接写
/// <c>DWMWA_WINDOW_CORNER_PREFERENCE</c>，与 WinForms 那条路完全同构。
/// </para>
/// </summary>
internal static class DwmApiInterop
{
    const string __dwmApi = "dwmapi.dll";

    internal static void SetImmersiveDarkMode(nint window, bool dark)
    {
        var value = dark ? 1 : 0;
        DwmSetWindowAttribute(window, 20, ref value, sizeof(int));
    }

    /// <summary>
    /// DWM 窗口圆角档位（DWMWA_WINDOW_CORNER_PREFERENCE 的取值）。
    /// DWM 只提供系统定义的圆角半径，不接受任意像素值 ——
    /// Core 侧任意大于 0 的 CornerRadius 在本平台都被量化为 Round。
    /// </summary>
    public enum WindowCornerPreference : int
    {
        Default = 0,
        DoNotRound = 1,
        Round = 2,
        RoundSmall = 3,
    }

    // PreserveSig = true：拿原始 HRESULT 自己判成败，失败（Win10 等）让调用方
    // 返回 false 走降级，而不是 COMException 打断整条映射链 —— 与 WinForms 侧
    // DwmApiInterop 的契约一致。
    [DllImport(__dwmApi, PreserveSig = true)]
    private static extern int DwmSetWindowAttribute(nint hwnd, int dwAttribute, ref int pvAttribute, int cbAttribute);

    [DllImport(__dwmApi, PreserveSig = true)]
    private static extern int DwmGetWindowAttribute(nint hwnd, int dwAttribute, out RECT pvAttribute, int cbAttribute);

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    /// <summary>
    /// 下发窗口圆角档位。能力查询 + 设不进去就返回 false，绝不抛异常。
    /// Win10 上 DWMWA_WINDOW_CORNER_PREFERENCE 不可用（E_INVALIDARG），
    /// 这里按版本号先拦一道。
    /// </summary>
    public static bool SetWindowCornerPreference(nint hwnd, WindowCornerPreference preference)
    {
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000)) return false;

        int pref = (int)preference;
        int hr = DwmSetWindowAttribute(hwnd, 33 /* DWMWA_WINDOW_CORNER_PREFERENCE */, ref pref, sizeof(int));
        return hr >= 0;
    }

    /// <summary>
    /// 读取标题按钮区（最小化 / 最大化 / 关闭那一排）的矩形。
    ///
    /// <para>
    /// <b>给谁用</b>：自定义标题栏（<c>WindowHandler.MapTitleBarContent</c>）。
    /// DWMWA_CAPTION_BUTTON_BOUNDS 返回的是<b>物理像素、含边框的窗口坐标</b>；
    /// 两个消费方都从它推导几何 —— 标题带高度取按钮区高度（与系统按钮同源，
    /// DPI 变化自动跟随），内容带的右侧让位取客户区右缘与按钮区右缘的差。
    /// </para>
    ///
    /// <para>
    /// <b>查不到返回 false</b>（窗口未 realize / Win10 早版本），调用方退到
    /// 标准标题栏的经验值 —— 绝不抛异常，与 <see cref="SetWindowCornerPreference"/> 同一契约。
    /// </para>
    /// </summary>
    public static bool TryGetCaptionButtonBounds(nint hwnd, out int x, out int y, out int width, out int height)
    {
        x = y = width = height = 0;
        if (hwnd == 0) return false;

        unsafe
        {
            int hr = DwmGetWindowAttribute(hwnd, 5 /* DWMWA_CAPTION_BUTTON_BOUNDS */, out RECT rect, sizeof(RECT));
            if (hr < 0) return false;

            x = rect.Left;
            y = rect.Top;
            width = rect.Right - rect.Left;
            height = rect.Bottom - rect.Top;
            return width > 0 && height > 0;
        }
    }
}
