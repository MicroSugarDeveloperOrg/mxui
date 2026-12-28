namespace MicroSugar.Mxui.GallerySample.ViewModels.Pages;

/// <summary>Window-owned business data survives navigation; views are recreated normally.</summary>
public sealed class BusinessWorkflowPageViewModel() : PageViewModelBase("订单查询与编辑", "查询、分页、校验、异步保存与取消；导航往返保留业务数据")
{
    public RenderSample.BusinessWorkflowModel Model { get; } = new();
}
