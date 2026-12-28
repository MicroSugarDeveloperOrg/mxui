namespace MicroSugar.Mxui.DrawControls;

/// <summary>Copy/drag snapshot of the current logical selection. Does not start a gesture.</summary>
public interface IDrawingDataTransferSource : IDrawingElement
{
    DataTransferPackage CreateTransferData();
}
/// <summary>A composite editor can export its logical selection instead of a private child's display buffer.</summary>
public interface IDrawingDataTransferSourceBoundary : IDrawingDataTransferSource
{
    bool OwnsDataExport(IDrawingElement source);
}

/// <summary>Optional export permission independent of whether the selection is empty.
/// Used to validate a touch-down snapshot after native long-press recognition.</summary>
public interface IDrawingDataExportPolicy
{
    bool IsDataExportAllowed { get; }
}

/// <summary>Optional self-drawn data drop target. Coordinates are local logical
/// pixels, including render transforms. No platform handles or renderer resources.</summary>
public interface IDrawingDataTransferTarget : IDrawingElement
{
    bool CanAcceptData(DataTransferPackage data);
    bool DropData(DataTransferPackage data, Point position);
}

/// <summary>Native DrawingContentView can route a system drop into a scene without
/// referencing a concrete control or its template.</summary>
public interface IDrawingDataTransferHost
{
    DataTransferPackage CreateDragData(Point position);
    bool CanDropData(DataTransferPackage data, Point position);
    bool DropData(DataTransferPackage data, Point position);
}

/// <summary>An explicit drag handle, distinct from text-selection export gestures.</summary>
public interface IDrawingSystemDragSource : IDrawingElement, ISystemDragSource { }
/// <summary>Optional drop feedback in local DIP; null data retires the feedback.</summary>
public interface IDrawingDataDropPreview : IDrawingElement
{
    void PreviewDataDrop(DataTransferPackage? data, Point position);
}
public interface IDrawingDataDropPreviewHost
{
    void ClearDataDropPreview();
}

/// <summary>A composite control may reserve its private drag format before nested editors.
/// Owning a format and rejecting it prevents accidental insertion into a child editor.</summary>
public interface IDrawingDataTransferBoundary : IDrawingDataTransferTarget
{
    bool OwnsData(DataTransferPackage data);
}
/// <summary>Restricts a composite transfer boundary to its actual document/editor content.</summary>
public interface IDrawingScopedDataTransferBoundary : IDrawingDataTransferBoundary
{
    bool OwnsDataAt(DataTransferPackage data, IDrawingElement hit);
}
