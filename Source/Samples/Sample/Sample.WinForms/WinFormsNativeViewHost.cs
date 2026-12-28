using MicroSugar.Mxui;
using MicroSugar.Mxui.Hosting;

namespace Sample.WinForms;

/// <summary>
/// WinForms 平台的 NativeViewHost 演示（标准 NativeControlHost 用法）：
/// 子类化宿主并覆写工厂钩子，托管一个系统 <c>ListBox</c> ——
/// 一个 mxui 没有包装、但应用想嵌进布局的原生控件。
/// </summary>
public class WinFormsNativeViewHost : NativeViewHost
{
    protected override object? CreateNativeViewCore()
    {
        var listBox = new System.Windows.Forms.ListBox
        {
            BorderStyle = System.Windows.Forms.BorderStyle.FixedSingle,
        };
        for (var i = 1; i <= 12; i++)
            listBox.Items.Add($"WinForms 原生项 {i}");
        return listBox;
    }
}
