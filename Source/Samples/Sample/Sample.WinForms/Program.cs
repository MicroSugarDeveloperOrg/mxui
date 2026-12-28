using MicroSugar.Mxui;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.WinForms;
using SampleCore;
using Sample.WinForms;

Thread.CurrentThread.SetApartmentState(ApartmentState.Unknown);
Thread.CurrentThread.SetApartmentState(ApartmentState.STA);

// WinForms 实机测试（2026-09-18）：给样例浮层开"色键透明" —— 背景透明、内容保留。
// 这是本平台唯一能做到"表面透明"的机制，且是有损 opt-in（同色像素一起挖掉、
// 透明边界有键色色边、系统阴影被关），损失边界见 PopupExtensions.SetTransparencyKey。
// 键色选了样例内容绝不会出现的"近品红"（色键只认 RGB，alpha 无意义）。
PopupWindow.PlatformPopupTweaks = static popup =>
    popup.SetTransparencyKey(System.Drawing.Color.FromArgb(255, 254, 0, 254));

// 窗口级色键透明（窗口侧扩展早已有之，见 WindowExtensions.SetTransparencyKey）：
// 窗口底色画成键色 → 客户区透出桌面/后面的窗口，控件浮在上面。
// 显式填充（键色）会压过 ctor 里的默认值，材质同时关掉 —— DWM 材质与分层窗口
// 色键是两套机制，混用没有意义。损失边界与浮层色键相同（同色像素挖掉、键色边）。
PopupWindow.PlatformWindowTweaks = static window =>
{
    var key = System.Drawing.Color.FromArgb(255, 254, 0, 254);
    window.SetTransparencyKey(key);
    window.Backdrop = WindowBackdropKind.None;
    window.Background = new MicroSugar.Mxui.Media.SolidColorBrush(
        MicroSugar.Mxui.Media.Color.FromArgb(255, 254, 0, 254));
};

// NativeViewHost（① 同进程原生视图托管）演示：把 WinForms 原生 ListBox 托管进 mxui 布局。
NativeViewHostWindow.ViewHostFactory = static () => new WinFormsNativeViewHost();

await ApplicationBuilder.UseMxuiApp<MxuiApp>()
                        .UseWinForms()
                        .Build()
                        .RunAsync();

//namespace Sample;

//internal class Program
//{
//    [STAThread]
//    static void Main(string[] args)
//    {
//        ApplicationBuilder.UseMxuiApp<MxuiApp>().Use(() => (new ApplicationLifeCycle(), new ViewHandlerProvider())).Build()?.Run();
//    }
//}
