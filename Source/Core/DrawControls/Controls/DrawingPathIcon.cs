using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Standard XAML PathIcon: path data scaled to fit (Stretch Uniform), filled with Foreground unless Fill is set.</summary>
public class DrawingPathIcon : DrawingPathShape
{
    public static readonly BindableProperty<DrawingPathIcon, Brush?> ForegroundProperty =
        BindableProperty<DrawingPathIcon, Brush?>.Create(nameof(Foreground), null,
            options: BindablePropertyOptions.AffectsRender, propertyChanged: static (icon, _, _) => icon.ApplyForegroundFill());
    /// <summary>The icon color; used as Fill unless Fill is set explicitly.</summary>
    public Brush? Foreground { get => GetValue(ForegroundProperty); set => SetValue(ForegroundProperty, value); }
    private readonly object _foregroundFill = new();
    static DrawingPathIcon() => StretchProperty.OverrideMetadata<DrawingPathIcon, ImageStretch>(ImageStretch.Uniform);
    private void ApplyForegroundFill()
    {
        if (Foreground is { } brush) SetValueFromProvider(FillProperty, brush, BindableValuePriority.ThemeTrigger, _foregroundFill);
        else ClearValueFromProvider(FillProperty, _foregroundFill);
    }
}
