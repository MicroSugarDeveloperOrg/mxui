using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace MicroSugar.Mxui.RenderSample;

public partial class RenderSampleMobileForm
{
    public RenderSampleMobileForm() : this(new MobileFormModel()) { }
    public RenderSampleMobileForm(MobileFormModel model)
    {
        DataContext = model ?? throw new ArgumentNullException(nameof(model));
        InitializeModule();
    }
}

public partial class MobileFormModel : ObservableObject
{
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    private string _contact = "";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    private string _email = "";

    [ObservableProperty]
    private bool? _notifications = false;

    [ObservableProperty]
    private string _status = "";

    private bool CanSave() => !string.IsNullOrWhiteSpace(Contact) && Email.Contains('@');

    [RelayCommand(CanExecute = nameof(CanSave))]
    private void Save() => Status = $"已保存 {Contact}，通知{(Notifications == true ? "开启" : "关闭")}。";
}
