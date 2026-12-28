using MicroSugar.Mxui.GallerySample.Navigation;

namespace MicroSugar.Mxui.GallerySample.ViewModels.Pages;

/// <summary>
/// 尚未落地的组件页占位。导航进入规划中的控件时不至于出现空白页，
/// 而是先看到这个控件负责什么、有哪些变体等待补齐。
/// </summary>
public sealed class PlaceholderPageViewModel : PageViewModelBase
{
    public PlaceholderPageViewModel(GalleryComponent component)
        : base(component.Title, component.Summary)
    {
        VariantsText = component.Variants is { Length: > 0 } variants
            ? "规划中的变体：" + variants
            : "该控件暂无变体说明。";
        StatusText = "这个组件的示例页还在建设中，先按 antd 的分组与卡片结构占位。";
    }

    public string VariantsText { get; }

    public string StatusText { get; }
}
