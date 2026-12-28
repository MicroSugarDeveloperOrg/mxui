using System.Diagnostics;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
#if MXUI_TEST_GTK4
using MicroSugar.Mxui.GTK4;
#else
using MicroSugar.Mxui.GTK;
#endif

namespace MicroSugar.Mxui.ContractTests;

[TestClass, DoNotParallelize]
public class GtkGridBackgroundTests
{
    [TestMethod, TestCategory("GtkDisplay")]
    public void NormalWorkOvertakesTheNextDistinctIndexSlice()
    {
#if MXUI_TEST_GTK4
        Gtk.Module.Initialize();
        if (!Gtk.Functions.InitCheck()) Assert.Inconclusive("A GTK4 display is required.");
        var context = GLib.MainContext.Default();
        void Iterate() => context.Iteration(false);
#else
        Gtk.Application.Init();
        void Iterate() => Gtk.Application.RunIteration(false);
#endif
        var dispatcher = new MxuiDispatcher();
        using var scene = new DrawingScene(null) { CompositionDispatcher = dispatcher };
        using var styles = AntDesignStyles.Attach(scene);
        using var grid = new DrawingDataGrid { Width = 420, Height = 260, CanUserFilterColumns = true };
        int labels = 0;
        grid.Columns.Add(new DrawingDataGridTextColumn
        {
            Header = "Number", Width = GridLength.Pixels(120),
            Binding = new DrawingDataGridValueAccessor<string, string>(s => s),
            DistinctLabel = key => { labels++; return (string)key!; }
        });
        grid.ItemsSource = Enumerable.Range(0, 1024).Select(i => i.ToString()).ToArray();
        DrawingDataGridDistinctFilterSession? draft = null;
        grid.DistinctEditorTemplate = new DrawingDataTemplate(value =>
        {
            draft = (DrawingDataGridDistinctFilterSession)value!;
            return new DrawingTextBlock { Text = "values" };
        });
        scene.Children.Add(grid);
        scene.Arrange(new Rect(0, 0, 700, 500));
        scene.OnLoaded();
        scene.OnGotFocus(EventArgs.Empty);
        grid.Arrange(new Rect(0, 0, 420, 260));
        var previous = SynchronizationContext.Current;
        try
        {
            SynchronizationContext.SetSynchronizationContext(null);
            using var scope = dispatcher.EnterSynchronizationContext();
            FindHeader(grid).ToggleFilterEditor();
            Assert.IsNotNull(draft);
            Assert.IsTrue(draft.IsBusy);
            int first = labels, observed = -1;
            SynchronizationContext.Current!.Post(_ => observed = labels, null);
            var watch = Stopwatch.StartNew();
            while ((draft.IsBusy || observed < 0) && watch.Elapsed < TimeSpan.FromSeconds(5)) Iterate();
            Console.WriteLine($"first={first} normal={observed} final={labels}");
            Assert.AreEqual(first, observed);
            Assert.AreEqual(1024, labels);
            Assert.IsFalse(draft.IsBusy);
            draft.Cancel.Execute(null);
        }
        finally { SynchronizationContext.SetSynchronizationContext(previous); }
    }

    private static DrawingDataGridColumnHeader FindHeader(IDrawingElement root)
    {
        var queue = new Queue<IDrawingElement>();
        var seen = new HashSet<IDrawingElement>();
        queue.Enqueue(root);
        while (queue.TryDequeue(out var element))
        {
            if (!seen.Add(element)) continue;
            if (element is DrawingDataGridColumnHeader header) return header;
            if (element is DrawingTemplatedControl { TemplateRoot: { } template }) queue.Enqueue(template);
            if (element is IDrawingContainer container)
                foreach (var child in container.Children) queue.Enqueue(child);
            foreach (var child in element.LogicalChildren) queue.Enqueue(child);
        }
        throw new AssertFailedException("No column header");
    }
}
