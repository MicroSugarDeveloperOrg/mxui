using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.GallerySample.ViewModels;
using MicroSugar.Mxui.GallerySample.ViewModels.Pages;

namespace MicroSugar.Mxui.GallerySample.Navigation;

/// <summary>
/// 导航目录 + VM→View 的唯一登记处。
///
/// 说明：这里用代码装配页面，而不是 <c>Application.DataTemplates</c>。
/// 原因是自绘控件树里 <c>ContentControl</c> 通过模板创建的页面拿不到 DataContext
/// （实测页面 <c>Loaded</c> 时 DataContext 仍为 null），而页面必须在
/// <c>InitializeModule()</c> 之前拿到 VM，绑定才会生效。
/// 所以统一走「先 DataContext、后 InitializeModule」的装配顺序。
/// </summary>
public static class GalleryRoutes
{
    /// <summary>按当前页 VM 创建对应视图；未登记的 VM 返回 null。</summary>
    public static DrawingElement? Create(PageViewModelBase viewModel) => viewModel.ViewFactory?.Invoke(viewModel) ?? viewModel switch
    {
        OverviewPageViewModel overview => new OverviewPage(overview),
        ButtonPageViewModel button => new ButtonPage(button),
        PopupPageViewModel popup => new PopupPage(popup),
        NativeHostPageViewModel nativeHost => new NativeHostPage(nativeHost),
        CompositionPageViewModel composition => new CompositionPage(composition),
        SoundWavePageViewModel soundWave => new SoundWavePage(soundWave),
        ThinkingOrbsPageViewModel orbs => new ThinkingOrbsPage(orbs),
        EffectsPageViewModel => MicroSugar.Mxui.RenderSample.RenderSampleGalleryPage.CreateEffectsExample(),
        ShaderEffectsPageViewModel => Views.ShaderEffectsPage.Create(),
        DesignVerificationPageViewModel => new MicroSugar.Mxui.SampleDesignVerification.DesignVerificationView(includeComponents: true),
        CssColorPageViewModel colors => new CssColorPage(colors),
        FrozenTablePageViewModel table => new FrozenTablePage(table),
        BindingPathsPageViewModel paths => new BindingPathsPage(paths),
        BusinessWorkflowPageViewModel workflow => new MicroSugar.Mxui.RenderSample.RenderSampleBusinessWorkflow(workflow.Model),
        MobileFormPageViewModel form => new MicroSugar.Mxui.RenderSample.RenderSampleGalleryPage(74, static _ => { }, null, form.Model),
        ComponentSamplePageViewModel sample => new MicroSugar.Mxui.RenderSample.RenderSampleGalleryPage(sample.Category, static _ => { }),
        FeedbackPageViewModel feedback => new FeedbackPage(feedback.Kind),
        PlaceholderPageViewModel placeholder => new PlaceholderPage(placeholder),
        _ => null
    };
}
