using System.Runtime.InteropServices.JavaScript;
using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.Wasm.Rendering.Dom;

internal sealed partial class WasmDrawingSession
{
    private IDrawingNativeChildLayoutScope? TryBeginCalendarGrid(DrawingCalendarPresenter presenter)
    {
        if (ContentIdentities is not { } identities || DomNativeControlPolicy.StandaloneCalendarOwner(presenter) is not { } calendar ||
            presenter.LayoutRect is not { Width: > 0, Height: > 0 } bounds) return null;

        var columns = presenter.Columns;
        var rows = presenter.Rows;
        if (rows <= 0 || columns <= 0 || rows > 7 || columns > 7) return null;
        var indices = new Dictionary<IDrawingElement, int>(ReferenceEqualityComparer.Instance);
        var cells = new List<double>(rows * columns * 9);
        var states = new List<double>(rows * columns);
        var headers = new List<string>(columns);
        var widths = new double[columns];
        var heights = new double[rows];
        var month = calendar.DisplayMode == CalendarMode.Month;
        var rightToLeft = DrawingFlowLayout.IsRightToLeft(presenter);

        foreach (var child in presenter.Children)
        {
            if (child.IsDisposed || !child.IsVisible || !ReferenceEquals(child.VisualParent, presenter)) continue;
            var index = indices.Count;
            var row = index / columns;
            var column = index % columns;
            if (row >= rows || child is not DrawingElement element || element.ZIndex != 0 ||
                !element.TryGetArrangedSlot(out var logicalSlot)) return null;

            int state;
            if (month && row == 0 && child is DrawingTextBlock header)
            {
                headers.Add(header.Text ?? "");
                state = 16;
            }
            else if (presenter.OwnsCell(child) && child is DrawingCalendarDayButton day)
                state = (day.IsSelected ? 1 : 0) | (day.IsToday ? 2 : 0) |
                    (!day.IsInputEnabled ? 4 : 0) | (!day.IsCurrentMonth ? 8 : 0);
            else if (presenter.OwnsCell(child) && child is DrawingCalendarPeriodButton period)
            {
                var selected = period.Date is { } date && date.Year == calendar.DisplayDate.Year &&
                    (calendar.DisplayMode != CalendarMode.Year || date.Month == calendar.DisplayDate.Month);
                state = (selected ? 1 : 0) | (!period.IsInputEnabled ? 4 : 0);
            }
            else return null;

            if (row == 0) widths[column] = logicalSlot.Width;
            if (column == 0) heights[row] = logicalSlot.Height;
            if (Math.Abs(widths[column] - logicalSlot.Width) > .001 ||
                Math.Abs(heights[row] - logicalSlot.Height) > .001) return null;
            var expectedX = column * presenter.ColumnSpacing;
            for (var track = 0; track < column; track++) expectedX += widths[track];
            var expectedY = row * presenter.RowSpacing;
            for (var track = 0; track < row; track++) expectedY += heights[track];
            if (Math.Abs(logicalSlot.X - expectedX) > .001 || Math.Abs(logicalSlot.Y - expectedY) > .001) return null;
            var slot = DrawingFlowLayout.ConvertSlot(presenter, logicalSlot);
            var rect = child.LayoutRect;
            indices.Add(child, index);
            cells.Add(identities.GetId(child)); cells.Add(column + 1); cells.Add(row + 1);
            cells.Add(1); cells.Add(1);
            cells.Add(rect.X - slot.X); cells.Add(rect.Y - slot.Y); cells.Add(rect.Width); cells.Add(rect.Height);
            states.Add(state);
        }

        if (indices.Count != rows * columns) return null;
        var cellData = cells.ToArray();
        var cellStates = states.ToArray();
        var name = calendar.MonthText;
        var mode = calendar.DisplayMode.ToString().ToLowerInvariant();
        var headerText = string.Join('\t', headers);
        var multiple = calendar.SelectionMode is CalendarSelectionMode.SingleRange or CalendarSelectionMode.MultipleRange;
        return new PageLayoutScope(this, indices, () => DomInterop.BeginCalendarGrid(ImmediateSession,
            bounds.Width, bounds.Height, presenter.ColumnSpacing, presenter.RowSpacing, rightToLeft, widths, heights,
            cellData, cellStates, headerText, name, mode, multiple));
    }
}

internal static partial class DomInterop
{
    [JSImport("beginCalendarGrid", WasmDrawingInterop.Module)]
    internal static partial bool BeginCalendarGrid(JSObject session, double width, double height, double columnGap, double rowGap,
        bool rightToLeft, double[] columns, double[] rows, double[] cells, double[] states, string headers, string name, string mode, bool multiple);
}
