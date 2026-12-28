using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.DrawControls;
public partial class DrawingTreeDataGridRow : IDrawingDragCaptureElement
{
    private int? _dragPointer;
    private Point _pressPoint;
    public bool IsPointerDragging { get; private set; }

    public DrawingTreeDataGridRow()
    {
        DrawingTree.AddHandler(this, DrawingInputRoutedEvents.PointerPressed, (_, args) =>
        {
            if (Owner is not { } owner || !owner.CanStartRowDrag || args.Pointer.Device != PointerDeviceType.Mouse || args.Pointer.Button != MouseButton.Left || !DrawingInputOwnership.BelongsTo(args.OriginalSource, this) || args.GetPosition(owner)is not Point point)
                return;
            _dragPointer = args.Pointer.PointerId ?? 0;
            _pressPoint = point;
        }, handledEventsToo: true);
        DrawingTree.AddHandler(this, DrawingInputRoutedEvents.PointerMoved, (_, args) =>
        {
            if (_dragPointer != (args.Pointer.PointerId ?? 0) || Owner is not { } owner || RowModel is null || args.GetPosition(owner)is not Point point)
                return;
            if (!IsPointerDragging && Math.Abs(point.X - _pressPoint.X) + Math.Abs(point.Y - _pressPoint.Y) >= 8)
                IsPointerDragging = owner.StartRowDrag(RowModel.ModelIndexPath);
            if (IsPointerDragging)
            {
                owner.UpdateRowDrag(point, false);
                args.Handled = true;
            }
        }, handledEventsToo: true);
        DrawingTree.AddHandler(this, DrawingInputRoutedEvents.PointerReleased, (_, args) =>
        {
            if (_dragPointer != (args.Pointer.PointerId ?? 0))
                return;
            var dragging = IsPointerDragging;
            _dragPointer = null;
            IsPointerDragging = false;
            try
            {
                if (dragging && Owner is { } owner && args.GetPosition(owner)is Point point)
                {
                    owner.UpdateRowDrag(point, true);
                    args.Handled = true;
                }
            }
            finally
            {
                Owner?.CancelRowDrag();
            }
        }, handledEventsToo: true);
        DrawingTree.AddHandler(this, DrawingInputRoutedEvents.PointerCancelled, (_, _) => CancelPointerDrag(), handledEventsToo: true);
        Unloaded += (_, _) => CancelPointerDrag();
    }

    private void CancelPointerDrag()
    {
        _dragPointer = null;
        IsPointerDragging = false;
        Owner?.CancelRowDrag();
    }
}

public partial class DrawingTreeDataGridColumnHeader : IDrawingDragCaptureElement
{
    private int? _dragPointer;
    private Point _pressPoint;
    private bool _suppressClick;
    public bool IsPointerDragging { get; private set; }

    private void InitializeHeaderDrag()
    {
        DrawingTree.AddHandler(this, DrawingInputRoutedEvents.PointerPressed, (_, args) =>
        {
            if (!CanUserReorder || _owner is null || args.Pointer.Device != PointerDeviceType.Mouse || args.Pointer.Button != MouseButton.Left || !DrawingInputOwnership.BelongsTo(args.OriginalSource, this) || args.GetPosition(_owner)is not Point point)
                return;
            _dragPointer = args.Pointer.PointerId ?? 0;
            _pressPoint = point;
        }, handledEventsToo: true);
        DrawingTree.AddHandler(this, DrawingInputRoutedEvents.PointerMoved, (_, args) =>
        {
            if (_dragPointer != (args.Pointer.PointerId ?? 0) || _owner is null || args.GetPosition(_owner)is not Point point)
                return;
            if (Math.Abs(point.X - _pressPoint.X) >= 8)
            {
                IsPointerDragging = true;
                _suppressClick = true;
                _owner.UpdateHeaderAutoScroll(this, point);
                args.Handled = true;
            }
        }, handledEventsToo: true);
        DrawingTree.AddHandler(this, DrawingInputRoutedEvents.PointerReleased, (_, args) =>
        {
            if (_dragPointer != (args.Pointer.PointerId ?? 0))
                return;
            var dragging = IsPointerDragging;
            _dragPointer = null;
            IsPointerDragging = false;
            _owner?.StopHeaderAutoScroll();
            if (!dragging || _owner is not { } owner || args.GetPosition(owner)is not Point point)
                return;
            var target = owner.ColumnHeadersPresenter?.GetRealizedElements().OfType<DrawingTreeDataGridColumnHeader>().FirstOrDefault(header => DrawingVisualGeometry.GetBounds(owner, header)is { } bounds && bounds.Contains(point.X, point.Y));
            if (target is not null)
                owner.MoveColumn(ColumnIndex, target.ColumnIndex);
            args.Handled = true;
        }, handledEventsToo: true);
        DrawingTree.AddHandler(this, DrawingInputRoutedEvents.PointerCancelled, (_, _) => CancelHeaderDrag(), handledEventsToo: true);
        Unloaded += (_, _) => CancelHeaderDrag();
    }

    internal void CancelHeaderDrag()
    {
        _owner?.StopHeaderAutoScroll();
        _dragPointer = null;
        IsPointerDragging = false;
        _suppressClick = false;
    }

    public override void OnClick(ClickEventArgs? args = null)
    {
        if (_suppressClick)
        {
            _suppressClick = false;
            return;
        }

        base.OnClick(args);
    }
}
