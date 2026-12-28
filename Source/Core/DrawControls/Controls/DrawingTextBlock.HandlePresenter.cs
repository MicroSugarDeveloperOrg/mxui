using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

public partial class DrawingTextBlock
{
    public static readonly BindableProperty<DrawingTextBlock, IDrawingTextSelectionHandlePresenter?> SelectionHandlePresenterProperty =
        BindableProperty<DrawingTextBlock, IDrawingTextSelectionHandlePresenter?>.Create(nameof(SelectionHandlePresenter), null,
            options: BindablePropertyOptions.AffectsRender);
    /// <summary>Null uses the shared circular presenter. The control borrows this stateless instance.</summary>
    public IDrawingTextSelectionHandlePresenter? SelectionHandlePresenter { get => GetValue(SelectionHandlePresenterProperty); set => SetValue(SelectionHandlePresenterProperty, value); }
}
