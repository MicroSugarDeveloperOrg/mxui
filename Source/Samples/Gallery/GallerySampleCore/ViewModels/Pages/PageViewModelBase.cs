namespace MicroSugar.Mxui.GallerySample.ViewModels.Pages;

/// <summary>
/// 组件页 VM 基类。页面标题/描述/示例状态都在 VM 里，
/// View (mxaml) 只做绑定，不写文案。
/// </summary>
public abstract class PageViewModelBase : ObservableObject
{
    internal Func<PageViewModelBase, DrawControls.DrawingElement>? ViewFactory { get; set; }

    private string _title = string.Empty;
    private string _description = string.Empty;

    protected PageViewModelBase(string title, string description)
    {
        _title = title;
        _description = description;
    }

    public string Title { get => _title; protected set => SetProperty(ref _title, value); }

    public string Description { get => _description; protected set => SetProperty(ref _description, value); }
}
