using MicroSugar.Mxui.Data;
namespace MicroSugar.Mxui.DrawControls.Styles;
/// <summary>Dropdown rows use the compact action-menu rhythm; ownership/input remain in the Core presenter.</summary>
public sealed class AntDesignDropdownMenuPresenter : DrawingMenuPresenter
{
    private readonly HashSet<DrawingMenuItem> _rows = new(); private readonly object _appearance = new(); private bool _unloaded;
    public AntDesignDropdownMenuPresenter() { Loaded += (_, _) => { _unloaded = false; Apply(); }; Unloaded += (_, _) => { _unloaded = true; Clear(); }; }
    public override void PresentItems(IReadOnlyList<IDrawingElement> items)
    {
        foreach (var row in _rows.ToArray()) if (!items.Contains(row)) { Clear(row); _rows.Remove(row); }
        base.PresentItems(items); Apply();
    }
    private void Apply()
    {
        if (_unloaded || IsDisposed) return;
        foreach (var row in Children.OfType<DrawingMenuItem>().Where(row => !row.IsDisposed))
        {
            _rows.Add(row);
            row.SetValueFromProvider(MinHeightProperty, 32d, BindableValuePriority.StyleTrigger, _appearance);
            row.SetValueFromProvider(DrawingButton.PaddingProperty, row.IsGroupHeader ? new Thickness(12,8,12,4) : new Thickness(12,5), BindableValuePriority.StyleTrigger, _appearance);
            row.SetValueFromProvider(CornerRadiusProperty, new CornerRadius(4), BindableValuePriority.StyleTrigger, _appearance);
            row.SetValueFromProvider(MarginProperty, Thickness.Zero, BindableValuePriority.StyleTrigger, _appearance);
        }
    }
    protected override Size MeasureOverride(Size constraint) { Apply(); return base.MeasureOverride(constraint); }
    private void Clear(DrawingMenuItem row)
    { if (row.IsDisposed) return; foreach (var property in new BindableProperty[] { MinHeightProperty, DrawingButton.PaddingProperty, CornerRadiusProperty, MarginProperty }) row.ClearValueFromProvider(property, _appearance); }
    private void Clear() { foreach (var row in _rows) Clear(row); _rows.Clear(); }
    protected override void OnDispose() { Clear(); base.OnDispose(); }
}
