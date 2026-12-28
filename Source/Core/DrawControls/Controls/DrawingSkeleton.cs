using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Lookless loading/content switch. Placeholder geometry and motion belong to the template.</summary>
public class DrawingSkeleton : DrawingContentControl
{
    public static readonly BindableProperty<DrawingSkeleton, bool> IsLoadingProperty =
        BindableProperty<DrawingSkeleton, bool>.Create(nameof(IsLoading), true, options: BindablePropertyOptions.AffectsMeasure);
    public bool IsLoading { get => GetValue(IsLoadingProperty); set => SetValue(IsLoadingProperty, value); }
    public override bool IsInputEnabled => !IsLoading && base.IsInputEnabled;
}
