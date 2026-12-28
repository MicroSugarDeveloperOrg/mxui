using System.Windows.Input;
using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.GallerySample.ViewModels.Pages;

public sealed class PopupPageViewModel : PageViewModelBase
{
    private bool _nativeOpen;
    private string _text = "跨窗口输入仍使用同一个 ViewModel";
    private int _count;
    private bool _useNativePopups = true;
    private bool _enableTransparent = true;
    private int _selectedOption = 1;
    private string _suggestionText = "";
    private string _lastAction = "尚未执行菜单命令";
    private bool _editorPopupOpen, _passDismissClick;
    private string _outsideEditorText = "外部输入：保留光标与选区";
    private string _popupEditorText = "弹层内输入";
    public PopupPageViewModel() : base("Popup 跨窗口弹出层","场景内默认模式与 Native 独立表面对照；可将窗口移到屏幕边缘观察定位。")
    {
        CountCommand = new ViewModels.RelayCommand(Count);
        MenuCountCommand = new ViewModels.RelayCommand(() => { Count(); LastAction = $"已执行菜单命令（{_count}）"; });
        CloseCommand = new ViewModels.RelayCommand(() => NativeOpen = false);
        ExportCommand = new ViewModels.RelayCommand(() => { Count(); LastAction = $"已执行三级菜单：导出 PNG（{_count}）"; });
    }
    public bool UseNativePopups
    { get => _useNativePopups; set { if (SetProperty(ref _useNativePopups,value)) OnPropertyChanged(nameof(PopupMode)); } }
    public DrawingPopupPresentationMode PopupMode => UseNativePopups ? DrawingPopupPresentationMode.Native : DrawingPopupPresentationMode.Scene;
    public bool EnableTransparent { get => _enableTransparent; set => SetProperty(ref _enableTransparent,value); }
    public string[] Options { get; } = ["Alpha", "Alpine", "Beta", "Gamma", "Delta"];
    public int SelectedOption { get => _selectedOption; set => SetProperty(ref _selectedOption,value); }
    public string SuggestionText { get => _suggestionText; set => SetProperty(ref _suggestionText,value); }
    public string LastAction { get => _lastAction; private set => SetProperty(ref _lastAction,value); }
    public ICommand ExportCommand { get; }
    public bool NativeOpen { get => _nativeOpen; set => SetProperty(ref _nativeOpen,value); }
    public string Text { get => _text; set => SetProperty(ref _text,value); }
    public string Status => "弹层按钮计数：" + _count;
    public ICommand CountCommand { get; }
    public ICommand MenuCountCommand { get; }
    public ICommand CloseCommand { get; }
    private void Count()
    {
        _count++;
        OnPropertyChanged(nameof(Status));
    }
    public bool EditorPopupOpen
    { get => _editorPopupOpen; set { if (SetProperty(ref _editorPopupOpen, value)) OnPropertyChanged(nameof(EditorPopupStatus)); } }
    public bool PassDismissClick
    { get => _passDismissClick; set { if (SetProperty(ref _passDismissClick, value)) OnPropertyChanged(nameof(EditorPopupStatus)); } }
    public string OutsideEditorText
    { get => _outsideEditorText; set { if (SetProperty(ref _outsideEditorText, value)) OnPropertyChanged(nameof(EditorPopupStatus)); } }
    public string PopupEditorText { get => _popupEditorText; set => SetProperty(ref _popupEditorText, value); }
    public string EditorPopupStatus => $"打开 = {EditorPopupOpen}，关闭点击继续编辑 = {PassDismissClick}，外部文本 = {OutsideEditorText}";
}
