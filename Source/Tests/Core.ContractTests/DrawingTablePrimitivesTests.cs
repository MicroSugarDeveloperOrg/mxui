using MicroSugar.Mxui.Input;
using System.Diagnostics;
using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class DrawingTablePrimitivesTests
{
    [TestMethod]
    public void ZeroAndHiddenItemsHaveNoHitArea()
    {
        var axis = new DrawingAxisLayout(0, 10);
        Assert.AreEqual(-1, axis.IndexAt(0));
        Assert.AreEqual(0d, axis.GetSpan(0, 0));
        axis.Insert(0, 3);
        axis.SetSize(1, 23);
        axis.SetSize(1, 0);
        Assert.AreEqual(20d, axis.GetSpan(0, 3));
        Assert.AreEqual(2, axis.IndexAt(10));
        Assert.AreEqual(-1, axis.IndexAt(20));
        Assert.AreEqual(-1, axis.IndexAt(-.1));
        Assert.AreEqual(-1, axis.IndexAt(double.NaN));
        axis.Insert(1, 4);
        axis.Remove(0, 5);
        Assert.IsTrue(axis.IsHidden(0));
        axis.SetHidden(0, false);
        Assert.AreEqual(23d, axis.GetSize(0));
        axis.SetHidden(0, true);
        axis.SetHidden(1, true);
        Assert.AreEqual(-1, axis.IndexAt(0));
        Assert.AreEqual(-1, axis.NextVisible(0, 1));
        Assert.AreEqual(-1, axis.NextVisible(1, -1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => axis.NextVisible(1, 0));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new DrawingAxisLayout(1, 0));
        foreach (double value in new[] { -1, double.NaN, double.PositiveInfinity })
        {
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new DrawingAxisLayout(1, value));
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => axis.SetSize(0, value));
        }
    }

    [TestMethod]
    public void RandomChangesMatchDenseAxis()
    {
        var r = new Random(327);
        var a = new DrawingAxisLayout(0, 13);
        var items = new List<(int Size, bool Hidden)>();
        for (int round = 0; round < 30000; round++)
        {
            int i = r.Next(items.Count);
            var current = items.Count == 0 ? default : items[i];
            switch (items.Count == 0 ? 0 : r.Next(6))
            {
                case 0:
                    int add = r.Next(1, 5);
                    a.Insert(i, add);
                    items.InsertRange(i, Enumerable.Repeat((13, false), add));
                    break;
                case 1:
                    int remove = r.Next(1, Math.Min(8, items.Count - i) + 1);
                    a.Remove(i, remove);
                    items.RemoveRange(i, remove);
                    break;
                case 2:
                    a.ResetSize(i);
                    items[i] = (13, current.Hidden);
                    break;
                case 3:
                    a.SetHidden(i, !current.Hidden);
                    items[i] = (current.Size, !current.Hidden);
                    break;
                default:
                    int size = r.Next(1, 66);
                    a.SetSize(i, size);
                    items[i] = (size, current.Hidden);
                    break;
            }
            Assert.AreEqual(items.Count, a.Count);
            int position = 0;
            for (int j = 0; j < items.Count; j++)
            {
                var entry = items[j];
                Assert.AreEqual((double)position, a.GetOffset(j));
                Assert.AreEqual(entry.Hidden, a.IsHidden(j));
                Assert.AreEqual(entry.Hidden ? 0d : entry.Size, a.GetSize(j));
                if (entry.Hidden) continue;
                Assert.AreEqual(j, a.IndexAt(position));
                position += entry.Size;
                Assert.AreEqual(j, a.IndexAt(position - .25));
            }
            Assert.AreEqual((double)position, a.TotalSize);
            Assert.AreEqual(-1, a.IndexAt(position));
            if (items.Count == 0) continue;
            i = r.Next(items.Count);
            int step = r.Next(1, 6) * (r.Next(2) == 0 ? -1 : 1);
            int expected = i, left = Math.Abs(step);
            while (left != 0)
            {
                expected += Math.Sign(step);
                if (expected < 0 || expected >= items.Count) { expected = -1; break; }
                if (!items[expected].Hidden) left--;
            }
            Assert.AreEqual(expected, a.NextVisible(i, step));
        }
    }

    [TestMethod]
    public void ClippingAndHitTestingAgreeAcrossPanes()
    {
        var rows = new DrawingAxisLayout(10, 10);
        var columns = new DrawingAxisLayout(10, 20);
        var view = new DrawingFrozenViewport(rows, columns)
        {
            ViewportSize = new Size(70, 35), FrozenRows = 1, FrozenColumns = 1, ScrollOffset = new Point(30, 10)
        };
        Assert.AreEqual(new Rect(20, 10, 50, 25), view.GetPaneClip(DrawingTablePane.Body));
        Assert.AreEqual(new DrawingCellRange(2, 2, 3, 3), view.GetVisibleCells(DrawingTablePane.Body));
        Assert.AreEqual(new Rect(10, 10, 20, 10), view.GetCellBounds(2, 2));
        Assert.IsTrue(view.TryGetCell(new Point(20, 10), out int row, out int column));
        Assert.AreEqual(2, row);
        Assert.AreEqual(2, column);
        Assert.AreEqual(new Point(20, 10), view.GetOffsetToShow(2, 2));
        Assert.IsFalse(view.TryGetCell(new Point(70, 0), out _, out _));
        rows.SetHidden(2, true);
        Assert.AreEqual(3, view.GetVisibleCells(DrawingTablePane.Body).Row);
        view.FrozenRows = 10;
        view.FrozenColumns = 10;
        Assert.IsTrue(view.GetVisibleCells(DrawingTablePane.Body).IsEmpty);
        Assert.AreEqual(new Rect(0, 0, 70, 35), view.GetPaneClip(DrawingTablePane.Corner));
        rows.Remove(0, 10);
        Assert.IsTrue(view.GetVisibleCells(DrawingTablePane.Corner).IsEmpty);
    }

    [TestMethod]
    public void MillionRowsUseNoPerFrameAllocations()
    {
        var rows = new DrawingAxisLayout(1000000, 20);
        for (int i = 0; i < 10000; i++) rows.SetSize(i * 100, 25);
        var watch = Stopwatch.StartNew();
        long sum = 0;
        for (int i = 0; i < 100000; i++) sum += rows.IndexAt(i * 200);
        double lookup = watch.Elapsed.TotalMilliseconds;
        watch.Restart();
        for (int i = 0; i < 100000; i++) rows.SetSize(i % 10000 * 100, 26 + i / 10000);
        double change = watch.Elapsed.TotalMilliseconds;
        var view = new DrawingFrozenViewport(rows, new DrawingAxisLayout(100, 60))
        {
            ViewportSize = new Size(950, 680), FrozenColumns = 1, FrozenRows = 1
        };
        _ = view.GetVisibleCells(DrawingTablePane.Body);
        var initial = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 10000; ++i)
        {
            view.ScrollOffset = new Point(i % 500, i * 1500);
            for (var pane = DrawingTablePane.Corner; pane <= DrawingTablePane.Body; ++pane)
                sum += view.GetVisibleCells(pane).RowCount;
        }
        long bytes = GC.GetAllocatedBytesForCurrentThread() - initial;
        Console.WriteLine($"100000 lookups {lookup:F3} ms, updates {change:F3} ms, 10000 frames {bytes} bytes");
        Assert.AreEqual(0L, bytes);
        Assert.IsGreaterThan(0L, sum);
    }

    [TestMethod]
    public void EditorPreservesPreeditAndHandlesReentrantCommit()
    {
        using var scene = new DrawingScene();
        var owner = new DrawingButton();
        scene.Children.Add(owner);
        scene.Arrange(new Rect(0, 0, 450, 120));
        scene.OnGotFocus(EventArgs.Empty);
        using var editor = new DrawingInlineTextEditor(owner);
        var cell = new Rect(10, 5, 200, 40);
        editor.Begin(cell, "first");
        var box = (DrawingTextBox)scene.FocusedElement!;
        box.OnTextComposition(new TextCompositionEventArgs("拼"));
        editor.UpdateBounds(new Rect(32, 8, 200, 40));
        Assert.AreEqual("拼", box.CompositionText);
        box.OnTextComposition(new TextCompositionEventArgs(""));
        box.OnTextInput(new TextInputEventArgs("字"));
        bool veto = true;
        editor.Committing += (_, args) =>
        {
            Assert.AreEqual("字", args.Text);
            args.Cancel = veto;
            if (!veto) editor.Begin(cell, "second");
        };
        Assert.IsFalse(editor.Commit());
        Assert.IsTrue(editor.IsActive);
        veto = false;
        Assert.IsTrue(editor.Commit());
        Assert.AreEqual("second", ((DrawingTextBox)scene.FocusedElement!).Text);
        editor.Cancel();
        Assert.AreSame(owner, scene.FocusedElement);
        editor.Begin(cell, "drop");
        scene.Children.Remove(owner);
        Assert.IsFalse(editor.IsActive);
    }

    [TestMethod]
    public void LeavingCommitsWithoutStealingTheNewFocus()
    {
        using var scene = new DrawingScene();
        var owner = new DrawingButton();
        var next = new DrawingButton();
        scene.Children.Add(owner);
        scene.Children.Add(next);
        scene.Arrange(new Rect(0, 0, 450, 120));
        scene.OnGotFocus(EventArgs.Empty);
        using var editor = new DrawingInlineTextEditor(owner);
        string? committed = null;
        editor.Committing += (_, e) => committed = e.Text;
        editor.Begin(new Rect(0, 0, 180, 42), "original");
        next.Focus();
        Assert.AreEqual("original", committed);
        Assert.IsFalse(editor.IsActive);
        Assert.AreSame(next, scene.FocusedElement);
    }
}
