using MicroSugar.Mxui;
using MicroSugar.Mxui.Hosting;

namespace Sample.GTK;

/// <summary>
/// GTK3 平台的 NativeViewHost 演示（标准 NativeControlHost 用法）：
/// 子类化宿主并覆写工厂钩子，托管一个系统 <c>Gtk.Calendar</c> ——
/// 一个 mxui 没有包装、但应用想嵌进布局的原生控件。
/// </summary>
public class GtkNativeViewHost : NativeViewHost
{
    protected override object? CreateNativeViewCore() => new MicroSugar.Mxui.GTK.Native.Gtk.Calendar();
}
