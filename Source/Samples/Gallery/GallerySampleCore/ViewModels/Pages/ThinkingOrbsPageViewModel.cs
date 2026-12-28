namespace MicroSugar.Mxui.GallerySample.ViewModels.Pages;

public sealed class ThinkingOrbsPageViewModel() : PageViewModelBase("ThinkingOrbs 思考粒子", "九种粒子状态动画")
{
    private bool _isPlaying = true;
    private bool _useSmallSize;

    public bool IsPlaying { get => _isPlaying; set => SetProperty(ref _isPlaying, value); }
    public bool UseSmallSize { get => _useSmallSize; set => SetProperty(ref _useSmallSize, value); }
}
