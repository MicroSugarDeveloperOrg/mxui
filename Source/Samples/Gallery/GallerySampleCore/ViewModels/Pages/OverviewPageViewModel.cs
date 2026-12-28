using MicroSugar.Mxui.GallerySample.Navigation;

namespace MicroSugar.Mxui.GallerySample.ViewModels.Pages;

/// <summary>
/// 组件总览页：与 antd 的「组件总览」一致——每组一个标题 + 数量角标，
/// 组内是等宽卡片网格，卡片标题形如 <c>Button 按钮</c>。
/// </summary>
public sealed class OverviewPageViewModel : PageViewModelBase
{
    public OverviewPageViewModel()
        : base(
            "组件总览",
            "Mxui 的自绘控件按 antd 的分组方式组织：每组一个标题与卡片网格，卡片列出控件的英文名、中文名与主要变体。点击左侧导航进入具体组件页。")
    {
        Groups = GalleryCatalog.FilterGroups(null);
    }

    /// <summary>分组数据直接来自目录，视图只负责绑定。</summary>
    public IReadOnlyList<GalleryComponentGroup> Groups { get; }
}
