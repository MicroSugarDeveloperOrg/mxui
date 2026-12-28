namespace MicroSugar.Mxui.DrawControls;

public interface IDrawingPagination : IDrawingTemplatedControl, IPagination
{
    bool IsSimple { get; set; }
    bool ShowSizeChanger { get; set; }
    bool ShowQuickJumper { get; set; }
    bool ShowTotal { get; set; }
}
