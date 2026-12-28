namespace MicroSugar.Mxui.DrawControls.Styles;

/// <summary>Keeps the TreeSelect disclosure and label in the current row's width budget.</summary>
public sealed class AntDesignTreeRowBorder : DrawingBorder
{
    private protected override Thickness GetLayoutPadding(double availableWidth)
    {
        var padding = base.GetLayoutPadding(availableWidth);
        if (TemplatedParent is not DrawingTreeViewRow { IsTreeSelectRow: true }) return padding;

        // The remaining width is shared by the disclosure target and header.
        // The content presenter mirrors this logical start inset during arrange.
        var indent = Math.Min(padding.Left, availableWidth / 3);
        return new Thickness(indent, padding.Top, padding.Right, padding.Bottom);
    }
}
