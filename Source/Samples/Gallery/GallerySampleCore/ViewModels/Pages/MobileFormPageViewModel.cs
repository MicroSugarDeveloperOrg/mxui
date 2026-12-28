using MicroSugar.Mxui.RenderSample;

namespace MicroSugar.Mxui.GallerySample.ViewModels.Pages;

public sealed class MobileFormPageViewModel() : PageViewModelBase("移动端表单", "调整可用宽度，检查输入值、焦点与提交状态。")
{
    public MobileFormModel Model { get; } = new();
}
