using System.Windows.Input;
using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.GallerySample.ViewModels.Pages;

/// <summary>
/// Button 页。变体本身是纯静态展示（写在 mxaml 里，样式类来自 antd 主题）；
/// 交互状态一律回到 VM，View 里不出现事件处理器。
/// </summary>
public sealed class ButtonPageViewModel : PageViewModelBase
{
    private int _clickCount;
    private string _status = "点击任意可用按钮，状态会在这里更新。";

    public ButtonPageViewModel()
        : base("Button 按钮", "按钮用于触发一个即时动作。主按钮表示最主要的操作，一个区域通常只放一个；次级操作使用默认或文字按钮。")
    {
        ClickCommand = new RelayCommand(parameter => Click(parameter as string));
        ToggleTemplateCommand = new RelayCommand(() =>
        {
            _expandedTemplate = !_expandedTemplate;
            TemplateCaption = _expandedTemplate ? "浏览器布局" : "原生模板";
            TemplatePadding = new(_expandedTemplate ? 12 : 8);
            TemplateFontSize = _expandedTemplate ? 18 : 14;
            TemplateFlowDirection = _expandedTemplate ? DrawingFlowDirection.RightToLeft : DrawingFlowDirection.LeftToRight;
        });
        ToggleFadeCommand = new RelayCommand(() => FadeOpacity = FadeOpacity < 1 ? 1 : 0.25);
    }

    private bool _expandedTemplate;
    private string _templateCaption = "原生模板";
    private Thickness _templatePadding = new(8);
    private double _templateFontSize = 14;
    private DrawingFlowDirection _templateFlowDirection;
    public string TemplateCaption { get => _templateCaption; private set => SetProperty(ref _templateCaption, value); }
    public Thickness TemplatePadding { get => _templatePadding; private set => SetProperty(ref _templatePadding, value); }
    public double TemplateFontSize { get => _templateFontSize; private set => SetProperty(ref _templateFontSize, value); }
    public DrawingFlowDirection TemplateFlowDirection { get => _templateFlowDirection; private set => SetProperty(ref _templateFlowDirection, value); }
    public ICommand ToggleTemplateCommand { get; }
    public ICommand ClickCommand { get; }

    /// <summary>XAML-compatible transition demo (DoubleTransition + BounceEaseOut).</summary>
    public ICommand ToggleFadeCommand { get; }
    private double _fadeOpacity = 1;
    public double FadeOpacity { get => _fadeOpacity; private set => SetProperty(ref _fadeOpacity, value); }

    public int ClickCount { get => _clickCount; private set => SetProperty(ref _clickCount, value); }

    public string Status { get => _status; private set => SetProperty(ref _status, value); }

    private void Click(string? label)
    {
        ClickCount++;
        Status = $"已点击「{label}」（第 {ClickCount} 次）";
    }
}
