using System.Diagnostics;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.GallerySample;
using MicroSugar.Mxui.GallerySample.ViewModels;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.WinForms;

namespace MicroSugar.Mxui.WinForms.Render.Tests;

public partial class AntDesignInputTests
{
    [TestMethod, TestCategory("Performance")]
    public void FullGalleryPickerKeyboardAndClosedValueQueriesStayBounded()
    {
        var saved = MxuiApplication.SharedApplication;
        try
        {
            var app = new GallerySampleApp(); ApplicationBuilder.UseMxuiApp(() => app).Use(() => new ApplicationLifeCycle()).Build();
            using var frame = new InputRasterFixture(); frame.Scene.IsReducedMotionPreferred = false;
            frame.Scene.Resources.MergedDictionaries.Add(app.Resources);
            using var css = GalleryAppearance.Create().AttachScope(frame.Scene);
            var model = new GalleryWindowViewModel(); var shell = new GalleryShell(); shell.Attach(model); frame.Scene.Content = shell; frame.Paint();
            model.SelectedKey = "tree-select"; frame.Paint();
            var tree = SelectWalk(shell).OfType<DrawingTreeSelect>().First(item => item is not DrawingCascader);
            var stages = new List<(string Stage, double Ms, long Bytes)>();
            void Measure(string stage, Action action)
            {
                var allocated = GC.GetAllocatedBytesForCurrentThread(); var watch = Stopwatch.StartNew(); action(); watch.Stop();
                stages.Add((stage, watch.Elapsed.TotalMilliseconds, GC.GetAllocatedBytesForCurrentThread() - allocated));
            }
            Measure("first-open", () => { tree.Focus(); frame.Scene.OnKeyDown(new(Key.F4)); frame.Paint(); });
            Measure("parent-commit", () => { frame.Scene.OnKeyDown(new(Key.Down)); frame.Scene.OnKeyDown(new(Key.Enter)); frame.Paint(); });
            Assert.IsNotNull(tree.SelectedItem); Assert.IsFalse(tree.IsDropDownOpen); Assert.AreEqual(1, tree.SelectedPath.Count);
            var calls = 0; tree.LoadChildrenAsync = (_, _) => { calls++; throw new InvalidOperationException("A value query must not load children."); };
            using var semantics = new DrawingSemanticBridge(() => { }); semantics.SetRoot(frame.Scene);
            Measure("closed-value-200-queries", () =>
            {
                var node = semantics.Snapshot().Single(item => item.Role == DrawingSemanticRole.ComboBox && item.Name == tree.AutomationName);
                for (var i = 0; i < 200; i++)
                { Assert.IsTrue(semantics.TryGetValueState(node.Id, out var state)); Assert.IsFalse(string.IsNullOrEmpty(state.Value)); }
            });
            Assert.AreEqual(0, calls); Assert.IsFalse(tree.IsDropDownOpen);
            foreach (var stage in stages)
            {
                Console.WriteLine($"Picker GDI full Gallery 1100x1400 DIP @125%, default effects, 30 lazy roots x 2000 children: {stage.Stage} {stage.Ms:F3} ms, {stage.Bytes} B.");
                Assert.IsLessThan(5000d, stage.Ms, stage.Stage); Assert.IsLessThan(100L * 1024 * 1024, stage.Bytes, stage.Stage);
            }
        }
        finally { MxuiApplication.SharedApplication = saved; }
    }
}
