using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.RenderSample;

public partial class RenderSampleInputPrimitives
{
    public RenderSampleInputPrimitives()
    {
        InitializeModule();
        Thumb.DragDelta += (_, e) =>
        {
            var left = DrawingCanvas.GetLeft(Thumb); var top = DrawingCanvas.GetTop(Thumb);
            if (double.IsNaN(left)) left = Thumb.LayoutRect.X;
            if (double.IsNaN(top)) top = Thumb.LayoutRect.Y;
            DrawingCanvas.SetLeft(Thumb, Math.Max(0, Math.Min(Math.Max(0, DragArea.LayoutRect.Width - Thumb.LayoutRect.Width), left + e.HorizontalChange)));
            DrawingCanvas.SetTop(Thumb, Math.Max(0, Math.Min(Math.Max(0, DragArea.LayoutRect.Height - Thumb.LayoutRect.Height), top + e.VerticalChange)));
        };
        Thumb.DragCompleted += (_, e) => Status.Text = $"Drag delta={e.HorizontalChange:0.0},{e.VerticalChange:0.0}; canceled={e.Canceled}";
        HorizontalBar.ValueChanged += (_, _) => Status.Text = "Horizontal=" + HorizontalBar.Value.ToString("0.0");
        VerticalBar.ValueChanged += (_, _) => Status.Text = "Vertical=" + VerticalBar.Value.ToString("0.0");
    }
}
