using MicroSugar.Mxui.GallerySample.ViewModels.Pages;

namespace MicroSugar.Mxui.GallerySample;

/// <summary>组件总览页：只做绑定，分组与卡片数据都来自 ViewModel。</summary>
public partial class OverviewPage
{
    public OverviewPage(OverviewPageViewModel viewModel)
    {
        // 自绘绑定的求值发生在 InitializeModule 构建视觉树时，所以必须先给 DataContext。
        DataContext = viewModel;
        InitializeModule();
    }
}
