using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

public enum ResultStatus { Info, Success, Warning, Error, Forbidden, NotFound, InternalError }

/// <summary>Lookless operation result. Header/Content are the title/detail, Cover is
/// an optional replacement illustration and Footer contains application commands.</summary>
public class DrawingResult : DrawingHeaderContentControl
{
    public static readonly BindableProperty<DrawingResult, ResultStatus> StatusProperty = BindableProperty<DrawingResult, ResultStatus>.Create(nameof(Status), ResultStatus.Info,
        validateValue: static (_, value) => value is >= ResultStatus.Info and <= ResultStatus.InternalError, options: BindablePropertyOptions.AffectsRender);
    public ResultStatus Status { get => GetValue(StatusProperty); set => SetValue(StatusProperty, value); }
}
