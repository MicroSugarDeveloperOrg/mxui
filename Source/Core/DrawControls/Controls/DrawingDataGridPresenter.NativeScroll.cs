namespace MicroSugar.Mxui.DrawControls;

public partial class DrawingDataGridPresenter
{
    internal bool TryGetNativeScrollState(out DataGridNativeScrollState state)
    {
        state = default;
        if (GetType() != typeof(DrawingDataGridPresenter) || IsDisposed ||
            _owner is not { IsDisposed: false, IsVisible: true, IsInputEnabled: true } owner ||
            !ReferenceEquals(owner.Presenter, this) ||
            _presentationContext is not { IsActive: true } attachment || BodyHeight <= 0)
            return false;

        state = new(attachment, attachment.Revision, owner.RowLayoutVersion, _columnsVersion,
            _scrollRequestVersion, MaximumHorizontalOffset, MaximumVerticalOffset(owner),
            !owner.IsEditing && !_refreshing && !_columnsDirty && !_panning && !_selectionDrag && _dragColumn is null);
        return true;
    }

    internal readonly record struct DataGridNativeScrollState(object Attachment, long DataRevision,
        int RowLayoutVersion, int ColumnLayoutVersion, long RequestVersion,
        double MaximumX, double MaximumY, bool AllowsInput);
}
