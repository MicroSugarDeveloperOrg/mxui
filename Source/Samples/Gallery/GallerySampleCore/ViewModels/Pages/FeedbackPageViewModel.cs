namespace MicroSugar.Mxui.GallerySample.ViewModels.Pages;

public sealed class FeedbackPageViewModel : PageViewModelBase
{
    public FeedbackPageViewModel(bool alerts) : this(alerts ? "alert" : "empty") { }
    internal static string TitleFor(string kind) => kind switch { "drag-preview" => "DragPreview 拖拽预览", "breadcrumb" => "Breadcrumb 面包屑", "result" => "Result 结果页", "alert" => "Alert 页面内提示", _ => "Empty 空状态" };
    public FeedbackPageViewModel(string kind) : base(TitleFor(kind), "模板、内容槽位和 MVVM 业务状态") => Kind = kind;
    public string Kind { get; }
}
