using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Hosting;

namespace MicroSugar.Mxui.ContractTests;

internal sealed class FirstMeasureContract : MxuiApplication
{
    protected override Task<bool> OnStarting() => Task.FromResult(true);
    protected override Task<bool> OnStopping() => Task.FromResult(true);
    protected override Task<bool> OnStopped() => Task.FromResult(true);

    protected override Task<IVirtualView?> OnCreating()
    {
        var label = new FirstDrawLabel { Text = "First line\nSecond line", Foreground = Brushes.Blue, LineHeight = 32 };
        var scene = new DrawingScene(this) { Content = label };
        var view = new DrawingContentView(scene);
        var column = new StackPanel();
        column.Children.Add(view);
        var scroll = new ScrollViewer();
        scroll.Children.Add(column);
        _ = VerifyAsync(view, label);
        return Task.FromResult<IVirtualView?>(new Window { Content = scroll });
    }

    private static async Task VerifyAsync(DrawingContentView view, FirstDrawLabel label)
    {
        try
        {
            var height = await label.First.Task.WaitAsync(TimeSpan.FromSeconds(10));
            if (height != 64 || view.DesiredSize.Height != 64 || view.LayoutRect.Height != 64)
                throw new InvalidOperationException($"First text height {height}, expected two 32 DIP lines.");
            Console.WriteLine($"C276 PASS first={height} desired={view.DesiredSize.Height} arranged={view.LayoutRect.Height}");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"C276 FAIL desired={view.DesiredSize.Height} arranged={view.LayoutRect.Height} {view.LastRenderError ?? ex}");
        }
    }

    private sealed class FirstDrawLabel : DrawingTextBlock
    {
        internal readonly TaskCompletionSource<double> First = new(TaskCreationOptions.RunContinuationsAsynchronously);

        protected override void OnDraw(IDrawingContext context)
        {
            base.OnDraw(context);
            First.TrySetResult(DesiredSize.Height);
        }
    }
}
