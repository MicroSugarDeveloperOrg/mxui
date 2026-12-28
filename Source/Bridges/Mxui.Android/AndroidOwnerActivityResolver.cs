using Android.App;

namespace MicroSugar.Mxui.Android;

/// <summary>
/// 把契约里的宿主（<b>一个代表平台宿主的虚拟视图</b>）解析成 <c>Activity</c>。
///
/// <para>
/// <b>三步，按精度从高到低</b>：
/// </para>
/// <list type="number">
/// <item><b>owner 的平台对象本身就是 <c>Activity</c></b> —— 直接命中。</item>
/// <item><b>owner 是窗口包装</b>（本桥的 <see cref="AndroidWindow"/>）：主窗口模式下它包着 Activity。</item>
/// <item><b>退到 <c>AndroidContext.CurrentActivity</c></b>（由宿主的
/// <c>MainActivity.OnCreate</c> 设置）。⚠️ 这一步<b>只为满足"必须有 Activity"这条硬要求</b>，
/// 不是用它去决定"这次模态归属谁"（Android 只有一个 Activity，本来也没有第二个候选）。</item>
/// </list>
///
/// <para>
/// 都拿不到就返回 <c>null</c>，由调用方按"这次呈现起不来"收场。
/// </para>
///
/// <para>
/// <b>★ 为什么抽成一个类型</b>：它是<b>逐字搬迁</b> —— 这段逻辑原本是
/// <c>FileDialogHandler.ResolveActivity</c> 的私有方法（2026-09-21 写消息框桥时抽出），
/// 因为文件对话框与消息框<b>要的是同一个东西</b>（一个 <c>Activity</c>），
/// 而且理由也同一份（"没有 Activity 就没有可依附的界面"）。
/// 与本工程的 <c>GtkDialogError</c>、<c>IOSPresenterResolver</c>、<c>MacOwnerWindowResolver</c>
/// 是同一个动作：<b>姊妹篇里有现成的正确逻辑，就搬过来，别抄一遍</b>。
/// </para>
///
/// <para>
/// ⚠️ <b>它刻意不跨桥共用</b>：各平台要的宿主类型根本不是同一种东西
/// （WinUI 要 <c>XamlRoot</c>、iOS 要 <c>UIViewController</c>、macOS 要 <c>NSWindow</c>、
/// WinForms 要 <c>IWin32Window</c>），而解析路径也不一样
/// （iOS 是四步、还带谓词）。把八种塞进一个"通用解析器"只会得到一个
/// 充满 <c>if (平台)</c> 的东西 —— 那是把分层换成了分叉。
/// </para>
/// </summary>
internal static class AndroidOwnerActivityResolver
{
    /// <summary>
    /// 解析宿主 Activity。三步见类型注释；<b>绝不抛</b>，取不到就是 <c>null</c>。
    /// </summary>
    internal static Activity? Resolve(IVirtualView? owner)
    {
        var platformView = owner?.Handler?.PlatformView?.View;

        if (platformView is Activity activity) return activity;

        if (platformView is AndroidWindow window && window.Activity is { } ownerActivity)
            return ownerActivity;

        return AndroidContext.CurrentActivity;
    }
}
