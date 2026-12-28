using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.WinForms;
using Forms = System.Windows.Forms;

namespace MicroSugar.Mxui.WinForms.Render.Tests;

// Application.Idle is raised only by a WinForms message loop. A native host may pump the UI
// thread itself (EnterSynchronizationContext); background work must still complete there.
[TestClass, DoNotParallelize]
public sealed partial class WinFormsGridBackgroundTests
{
    [TestMethod]
    public void BackgroundChainCompletesUnderANativeMessagePump()
        => OnStaThread(() =>
        {
            using var marshaller = new Forms.Control();
            _ = marshaller.Handle;
            var dispatcher = new MxuiDispatcher(marshaller);
            Assert.IsFalse(Forms.Application.MessageLoop);
            int runs = 0;
            void Next()
            {
                if (++runs < 200) dispatcher.PostBackground(Next);
            }
            dispatcher.PostBackground(Next);
            Pump(() => runs >= 200);
            Assert.AreEqual(200, runs);
        });

    [TestMethod]
    public void BackgroundWorkPendingWhenTheMessageLoopEndsRunsOnTheNextPump()
        => OnStaThread(() =>
        {
            using var marshaller = new Forms.Control();
            _ = marshaller.Handle;
            var dispatcher = new MxuiDispatcher(marshaller);
            var order = new List<string>();
            using var window = new InactiveForm { ShowInTaskbar = false, Width = 160, Height = 100 };
            window.Shown += (_, _) =>
            {
                dispatcher.PostBackground(() => order.Add("background"));
                // Ends the loop after the queue is hooked on Idle but before Idle runs it.
                marshaller.BeginInvoke(new Action(() =>
                {
                    order.Add("exit");
                    Forms.Application.ExitThread();
                }));
            };
            Forms.Application.Run(window);
            Assert.IsFalse(Forms.Application.MessageLoop);
            Pump(() => order.Contains("background"));
            CollectionAssert.AreEqual(new[] { "exit", "background" }, order);
        });

    [TestMethod]
    public void DistinctIndexAndLiveRefreshCompleteUnderANativeMessagePump()
        => OnStaThread(() =>
        {
            using var marshaller = new Forms.Control();
            _ = marshaller.Handle;
            var dispatcher = new MxuiDispatcher(marshaller);
            using var scene = new DrawingScene(null) { CompositionDispatcher = dispatcher };
            using var styles = AntDesignStyles.Attach(scene);
            using var grid = new DrawingDataGrid { Width = 420, Height = 260, CanUserFilterColumns = true };
            int labels = 0;
            grid.Columns.Add(new DrawingDataGridTextColumn
            {
                Header = "Name", Width = GridLength.Pixels(120),
                Binding = new DrawingDataGridValueAccessor<Row, string>(r => r.Name),
                DistinctLabel = key => { labels++; return (string)key!; }
            });
            var rows = Enumerable.Range(0, 4096).Select(i => new Row { Name = i.ToString("D5") }).ToArray();
            grid.ItemsSource = rows;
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
                using var scope = MxuiDispatcherBase.EnterSynchronizationContext(dispatcher);
                Assert.IsFalse(Forms.Application.MessageLoop);

                FindHeader(grid).ToggleFilterEditor();
                Assert.IsNotNull(draft);
                Assert.IsTrue(draft.IsBusy, "4096 rows must be indexed in more than one slice.");
                Pump(() => !draft.IsBusy);
                Assert.IsFalse(draft.IsBusy, "The distinct index did not complete without Application.Idle.");
                Assert.AreEqual(4096, labels);
                Assert.AreEqual(100, draft.Values.Count);
                draft.Cancel.Execute(null);

                grid.SetFilter(item => ((Row)item!).Name != "hidden");
                grid.IsLiveFiltering = true;
                Assert.AreEqual(4096, grid.VisibleRowCount);
                for (int i = 0; i < 100; i++) rows[i].Name = "hidden";
                Assert.AreEqual(4096, grid.VisibleRowCount, "Live refresh is queued, not run inline.");
                Pump(() => grid.VisibleRowCount != 4096);
                Assert.AreEqual(3996, grid.VisibleRowCount);
            }
            finally { SynchronizationContext.SetSynchronizationContext(previous); }
        });

    private static void OnStaThread(Action body)
    {
        Exception? failure = null;
        var ui = new Thread(() =>
        {
            try { body(); }
            catch (Exception error) { failure = error; }
        }) { IsBackground = true };
        ui.SetApartmentState(ApartmentState.STA);
        ui.Start();
        Assert.IsTrue(ui.Join(TimeSpan.FromSeconds(30)), "The UI thread did not finish.");
        if (failure is not null) ExceptionDispatchInfo.Capture(failure).Throw();
    }

    // A native host loop: no WinForms ThreadContext loop, so Application.Idle never fires.
    private static void Pump(Func<bool> done)
    {
        var watch = Stopwatch.StartNew();
        while (!done() && watch.Elapsed < TimeSpan.FromSeconds(10))
        {
            if (PeekMessage(out var message, IntPtr.Zero, 0, 0, 1))
            {
                TranslateMessage(ref message);
                DispatchMessage(ref message);
            }
            else Thread.Sleep(1);
        }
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

    private sealed class Row : INotifyPropertyChanged
    {
        private string _name = "";
        public string Name
        {
            get => _name;
            set { _name = value; PropertyChanged?.Invoke(this, new(nameof(Name))); }
        }
        public event PropertyChangedEventHandler? PropertyChanged;
    }

    private sealed class InactiveForm : Forms.Form
    {
        protected override bool ShowWithoutActivation => true;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Msg
    {
        public IntPtr Hwnd;
        public uint Message;
        public IntPtr WParam;
        public IntPtr LParam;
        public uint Time;
        public int X;
        public int Y;
    }

    [LibraryImport("user32.dll", EntryPoint = "PeekMessageW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool PeekMessage(out Msg message, IntPtr hwnd, uint min, uint max, uint remove);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool TranslateMessage(ref Msg message);

    [LibraryImport("user32.dll", EntryPoint = "DispatchMessageW")]
    private static partial IntPtr DispatchMessage(ref Msg message);
}
