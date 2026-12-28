using MicroSugar.Mxui.RenderSample.ViewModels;

namespace MicroSugar.Mxui.RenderSample.Views.Pages;

public partial class RenderSampleCursors
{
    public RenderSampleCursors()
    {
        InitializeModule();
        var model = new CursorViewModel(); DataContext = model;
        DragHandle.DragStarted += (_, _) => model.Report("开始拖动");
        DragHandle.DragDelta += (_, e) => model.Report($"拖动增量：{e.HorizontalChange:0.0}, {e.VerticalChange:0.0} DIP");
        DragHandle.DragCompleted += (_, e) => model.Report(e.Canceled ? "拖动已取消" : "拖动完成");
    }
}
