namespace MicroSugar.Mxui.GallerySample.ViewModels.Pages;

public sealed class SoundWavePageViewModel : PageViewModelBase
{
    private bool _playing = true, _glow = true;
    private double _amplitude = .7, _speed = 1;
    public bool IsPlaying { get => _playing; set => SetProperty(ref _playing, value); }
    public bool HasGlow { get => _glow; set => SetProperty(ref _glow, value); }
    public double Amplitude { get => _amplitude; set => SetProperty(ref _amplitude, value); }
    public double Speed { get => _speed; set => SetProperty(ref _speed, value); }
    public SoundWavePageViewModel() : base("SoundWave 声波装饰动画", "独立装饰控件：多层波形、脉冲线与环形；不采集音频，不表示真实测量结果。") { }
}
