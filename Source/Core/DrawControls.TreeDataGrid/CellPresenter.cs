using System.ComponentModel;

namespace MicroSugar.Mxui.DrawControls;
/// <summary>Template-local display/edit switch. Both branches are application-supplied data templates.
/// It has no drawing logic and creates an editor only while editing.</summary>
public class DrawingTreeDataGridCellPresenter : DrawingContentPresenter
{
    private DrawingTreeDataGridCell? _cell;
    public DrawingTreeDataGridCellPresenter()
    {
        Loaded += (_, _) => AttachOwner();
        Unloaded += (_, _) => DetachOwner();
    }

    public override void OnAncestryChanged()
    {
        base.OnAncestryChanged();
        AttachOwner();
    }

    private void AttachOwner()
    {
        DrawingTreeDataGridCell? owner = null;
        for (IDrawingElement? node = this; node is not null; node = node.VisualParent)
        {
            if (node.TemplatedParent is DrawingTreeDataGridCell cell)
            {
                owner = cell;
                break;
            }

            if (node is DrawingTreeDataGridCell ancestor)
            {
                owner = ancestor;
                break;
            }
        }

        if (ReferenceEquals(owner, _cell))
            return;
        DetachOwner();
        _cell = owner;
        if (owner is not null)
        {
            owner.PropertyChanged += Changed;
            if (owner is DrawingTreeDataGridTemplateCell templateCell)
                templateCell.DisplayUpdated += RefreshDisplay;
            Refresh();
        }
    }

    private void DetachOwner()
    {
        if (_cell is { } cell)
        {
            cell.PropertyChanged -= Changed;
            if (cell is DrawingTreeDataGridTemplateCell templateCell)
                templateCell.DisplayUpdated -= RefreshDisplay;
        }
        _cell = null;
        Content = null;
        ContentTemplate = null;
    }

    private void Changed(object? sender, PropertyChangedEventArgs e)
    {
        if (_cell is DrawingTreeDataGridTemplateCell { IsUpdatingDisplay: true } &&
            e.PropertyName is nameof(DrawingTreeDataGridCell.Content) or nameof(DrawingTreeDataGridCell.ContentTemplate))
            return;
        if (e.PropertyName is nameof(DrawingTreeDataGridCell.IsEditing) or nameof(DrawingTreeDataGridCell.ContentTemplate) or nameof(DrawingTreeDataGridCell.DisplayTemplate) or nameof(DrawingTreeDataGridCell.EditingTemplate) or nameof(DrawingTreeDataGridCell.Content) or nameof(DrawingTreeDataGridCell.EditingControl))
            Refresh();
    }

    private void Refresh() => RefreshDisplay(false);

    private void RefreshDisplay(bool rebindGeneratedDataContext)
    {
        if (_cell is not { } cell)
            return;
        using var presentation = DeferContentRefresh(rebindGeneratedDataContext && !cell.IsEditing);
        if (cell.IsEditing && cell.EditingControl is { } custom)
        {
            ContentTemplate = null;
            Content = custom;
            return;
        }

        ContentTemplate = cell.IsEditing ? cell.EditingTemplate : cell is DrawingTreeDataGridTemplateCell ? cell.ContentTemplate : cell.DisplayTemplate;
        Content = cell is DrawingTreeDataGridTemplateCell ? cell.Content : cell.PresentationContext;
    }

    protected override void OnDispose()
    {
        try
        {
            DetachOwner();
        }
        finally
        {
            base.OnDispose();
        }
    }
}
