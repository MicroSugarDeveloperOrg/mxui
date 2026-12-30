using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.GallerySample.ViewModels.Pages;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.GallerySample;

internal sealed class FrozenTablePage : DrawingStack
{
    public FrozenTablePage(FrozenTablePageViewModel model)
    {
        Spacing = 8;
        var view = new DrawingFrozenViewport(new DrawingAxisLayout(1000000, 44), new DrawingAxisLayout(3, 96))
        {
            FrozenRows = 1, FrozenColumns = 1, ViewportSize = new Size(288, 264)
        };
        var table = new DrawingCanvas { Width = 288, Height = 264, Focusable = true, ClipToBounds = true };
        var editor = new DrawingInlineTextEditor(table);
        var cells = new List<DrawingButton>();
        (int Row, int Column) active = default;
        void Refresh()
        {
            for (int i = 0; i < cells.Count; i++)
            {
                var row = i / 3;
                if (row != 0) row += (int)(view.ScrollOffset.Y / 44);
                cells[i].Content = model.Label(row, i % 3);
            }
            if (editor.IsActive) editor.UpdateBounds(view.GetCellBounds(active.Row, active.Column));
        }
        void Move(int rows)
        {
            var target = Math.Max(0, view.ScrollOffset.Y + 44 * rows);
            if (editor.IsActive && (active.Row * 44 <= target || active.Row * 44 >= target + 264) && !editor.Commit()) return;
            view.ScrollOffset = new Point(0, target);
            Refresh();
        }
        DrawingTree.AddHandler(table, DrawingInputRoutedEvents.PointerWheelChanged, (_, e) =>
        {
            if (e.Pointer.DeltaY is not { } delta || delta == 0) return;
            Move(-Math.Sign(delta));
            e.Handled = true;
        });
        editor.Committing += (_, e) =>
        {
            if (string.IsNullOrWhiteSpace(e.Text)) { e.Cancel = true; return; }
            model.Values[active] = e.Text;
            Refresh();
        };
        Children.Add(new DrawingTextBlock { Text = model.Description });
        Children.Add(table);
        for (int i = 0; i < 18; i++)
        {
            var rect = view.GetCellBounds(i / 3, i % 3);
            var cell = new DrawingButton { Width = rect.Width, Height = rect.Height };
            DrawingCanvas.SetLeft(cell, rect.X);
            DrawingCanvas.SetTop(cell, rect.Y);
            if (i >= 3 && i % 3 != 0)
                cell.Command = new Command(() =>
                {
                    if (editor.IsActive && !editor.Commit()) return;
                    if (!view.TryGetCell(new Point(rect.X, rect.Y), out var row, out var column)) return;
                    active = (row, column);
                    editor.Begin(rect, model.Label(row, column));
                });
            cells.Add(cell);
            table.Children.Add(cell);
        }
        Children.Add(new DrawingButton { Content = "上一行", Focusable = false, Command = new Command(() => Move(-1)) });
        Children.Add(new DrawingButton { Content = "下一行", Focusable = false, Command = new Command(() => Move(1)) });
        Children.Add(new DrawingButton { Content = "取消编辑", Focusable = false, Command = new Command(editor.Cancel) });
        Refresh();
    }
}
