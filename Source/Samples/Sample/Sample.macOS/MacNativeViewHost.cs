using MicroSugar.Mxui;
using MicroSugar.Mxui.Hosting;

namespace Sample.macOS;

/// <summary>
/// macOS 平台的 NativeViewHost 演示（标准 NativeControlHost 用法）：
/// 子类化宿主并覆写工厂钩子，托管一个系统 <c>NSDatePicker</c> ——
/// 一个 mxui 没有包装、但应用想嵌进布局的原生控件。
/// </summary>
public class MacNativeViewHost : NativeViewHost
{
    protected override object? CreateNativeViewCore() =>
        new AppKit.NSDatePicker(new CoreGraphics.CGRect(0, 0, 240, 120))
        {
            DatePickerStyle = AppKit.NSDatePickerStyle.ClockAndCalendar,
        };
}
