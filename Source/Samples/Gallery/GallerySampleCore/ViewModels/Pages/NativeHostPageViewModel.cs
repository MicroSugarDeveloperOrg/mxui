using System.Windows.Input;

namespace MicroSugar.Mxui.GallerySample.ViewModels.Pages;

/// <summary>DrawingNativeViewHost sample: native controls inside a scrolling drawing layout.</summary>
public sealed class NativeHostPageViewModel : PageViewModelBase
{
    private int _selectedOption = 1;
    private string _nativeText = "原生输入框中的文字";
    private int _clicks;

    public NativeHostPageViewModel() : base("NativeViewHost 原生嵌入",
        "自绘布局中承载平台原生控件：原生区域随滚动移动并被视口裁剪；打开上方下拉框时，弹层自动改用原生承载以覆盖原生区域。")
    {
        CountCommand = new RelayCommand(() => { _clicks++; OnPropertyChanged(nameof(Status)); });
    }

    public string[] Options { get; } = ["Alpha", "Beta", "Gamma", "Delta", "Epsilon", "Zeta", "Eta", "Theta"];
    public int SelectedOption { get => _selectedOption; set => SetProperty(ref _selectedOption, value); }

    public string NativeText
    {
        get => _nativeText;
        set { if (SetProperty(ref _nativeText, value)) OnPropertyChanged(nameof(Status)); }
    }

    public string Status => $"原生输入：{NativeText} · 原生按钮点击 {_clicks} 次";

    public ICommand CountCommand { get; }
}
