using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

public partial class DrawingTextBox
{
    public static readonly BindableProperty<DrawingTextBox, IDrawingTextSelectionHandlePresenter?> SelectionHandlePresenterProperty =
        BindableProperty<DrawingTextBox, IDrawingTextSelectionHandlePresenter?>.Create(nameof(SelectionHandlePresenter), null,
            options: BindablePropertyOptions.AffectsRender);
    /// <summary>Null uses the shared circular presenter. The control borrows this stateless instance.</summary>
    public IDrawingTextSelectionHandlePresenter? SelectionHandlePresenter { get => GetValue(SelectionHandlePresenterProperty); set => SetValue(SelectionHandlePresenterProperty, value); }
}
