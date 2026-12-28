using System.Runtime.InteropServices;

namespace MicroSugar.Mxui.WinForms;

/// <summary>
/// Win32 DwmSetWindowAttribute 的极简封装。
/// 仅提供与窗口材质（DWMWA_SYSTEMBACKDROP_TYPE = 38）相关的能力，
/// 用于把 WindowBackdropKind 翻译为 Win11 DWM 的系统背景材质。
/// 要求 Windows 11 10.0.22000+。
/// </summary>
internal static class DwmApiInterop
{
    const string __dwmApi = "dwmapi.dll";

    public enum SystemBackdropType : int
    {
        Auto = 0,
        None = 1,
        Mica = 2,
        MicaAlt = 3,
        Acrylic = 4
    }

    /// <summary>
    /// DWM 窗口圆角档位（DWMWA_WINDOW_CORNER_PREFERENCE 的取值）。
    /// DWM 只提供系统定义的圆角半径，<b>不接受任意像素值</b> ——
    /// Round 约 8px，RoundSmall 是小控件那种小圆角。Core 侧任意大于 0 的
    /// CornerRadius 在本平台都被量化为 Round，这是系统能力的上限，不是丢弃参数。
    /// </summary>
    public enum WindowCornerPreference : int
    {
        Default = 0,       // 交给系统（Win11 对带边框窗口默认圆角）
        DoNotRound = 1,    // 明确方角（Win11 对无边框窗口默认就是不圆）
        Round = 2,         // 系统标准圆角
        RoundSmall = 3,    // 系统小圆角
    }

    private enum DWMWINDOWATTRIBUTE : uint
    {
        DWMWA_WINDOW_CORNER_PREFERENCE = 33, // 用于设置窗口圆角
        DWMWA_SYSTEMBACKDROP_TYPE = 38,                   // 用于启用 Mica 材质 (Windows 11)
        DWMWA_USE_IMMERSIVE_DARK_MODE = 20, // 用于启用深色模式
    }


    // PreserveSig = true：拿原始 HRESULT，自己判成败。
    //
    // 原先写的是 PreserveSig = false —— 那种模式下 CLR 会把失败 HRESULT 直接翻译成
    // COMException 抛出来，声明的那个 int 返回值根本拿不到 HRESULT（恒为 0）。
    // 后果是 SetSystemBackdropType 的 bool 返回值<b>永远为 true</b>，
    // 而 MapBackdrop 又是无条件调用的、没有 try/catch —— 一旦调用失败就是整个映射链崩掉。
    // 本类的契约是"能力查询 + 设不进去就返回 false"，所以必须自己拿 HRESULT。
    [DllImport(__dwmApi, CharSet = CharSet.Unicode, PreserveSig = true)]
    private static extern int DwmSetWindowAttribute(nint hwnd, DWMWINDOWATTRIBUTE dwAttribute, ref int pvAttribute, int cbAttribute);

    /// <summary>
    /// 把系统背景材质下发到 DWM。
    ///
    /// <para>
    /// <b>2026-09 修：这里曾经硬编码 <c>int micaEnable = 4</c>（Acrylic）</b>，
    /// 完全忽略 <paramref name="type"/> 参数 —— 无论 Mica / MicaAlt / None / Auto，
    /// 一律写 4。于是 <c>Backdrop = Solid</c>（明确不要材质）也会被刷成 Acrylic，
    /// 而 <c>Mica</c> 之所以"看起来对"只是因为 Acrylic 也有类似观感。
    /// 材质参数形同虚设，属于参数被静默丢弃。
    /// </para>
    /// </summary>
    public static bool SetSystemBackdropType(nint hwnd, SystemBackdropType type)
    {
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000)) return false;

        int backdrop = (int)type;
        int hr = DwmSetWindowAttribute(hwnd, DWMWINDOWATTRIBUTE.DWMWA_SYSTEMBACKDROP_TYPE, ref backdrop, Marshal.SizeOf(backdrop));
        if (hr < 0) return false;   // 材质没设进去就不要往下走，让调用方知道失败

        int darkEnable = 1;
        hr = DwmSetWindowAttribute(hwnd, DWMWINDOWATTRIBUTE.DWMWA_USE_IMMERSIVE_DARK_MODE, ref darkEnable, Marshal.SizeOf(darkEnable));
        return hr >= 0;
    }

    public static bool IsBackdropSupportedOnSystem(WindowBackdropKind kind)
    {
        switch (kind)
        {
            case WindowBackdropKind.None:
            case WindowBackdropKind.Solid:
            case WindowBackdropKind.Transparent:
                return true;
            case WindowBackdropKind.Mica:
            case WindowBackdropKind.MicaAlt:
            case WindowBackdropKind.Acrylic:
            case WindowBackdropKind.AcrylicThin:
                return OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000);
            default:
                return false;
        }
    }

    /// <summary>
    /// 下发窗口圆角档位（DWMWA_WINDOW_CORNER_PREFERENCE）。
    ///
    /// <para>
    /// 与 <see cref="SetSystemBackdropType"/> 同一条契约：能力查询 + 设不进去就返回
    /// false，绝不抛异常 —— Win10 上该属性会返回 E_INVALIDARG，这里按版本号先拦一道，
    /// 让调用方拿到 false 走降级（内容级圆角），而不是崩在映射链上。
    /// </para>
    ///
    /// <para>
    /// <b>为什么圆角要打在 DWM 而不是 SetWindowRgn / 内容自绘</b>：DWM 圆角是
    /// 合成阶段的裁剪，命中区域、阴影、窗口动画、Alt+Tab 缩略图全部跟随；
    /// region 是硬边且要自己管输入形状，内容自绘则缺"透明窗口表面"这个前提
    /// （见 WinForms WindowHandler.ApplyClientAreaFill 的能力缺口注释）。
    /// </para>
    /// </summary>
    public static bool SetWindowCornerPreference(nint hwnd, WindowCornerPreference preference)
    {
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000)) return false;

        int pref = (int)preference;
        int hr = DwmSetWindowAttribute(hwnd, DWMWINDOWATTRIBUTE.DWMWA_WINDOW_CORNER_PREFERENCE, ref pref, Marshal.SizeOf(pref));
        return hr >= 0;
    }
}