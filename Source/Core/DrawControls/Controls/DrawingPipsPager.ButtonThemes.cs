using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

// Standard PipsPager.PreviousButtonTheme / NextButtonTheme: control themes for PART_PreviousButton / PART_NextButton,
// applied when the template is applied and when the property changes (a theme set on the part in the template is
// replaced only when one of these is set).
public partial class DrawingPipsPager
{
    public static readonly BindableProperty<DrawingPipsPager, DrawingControlTheme?> PreviousButtonThemeProperty =
        BindableProperty<DrawingPipsPager, DrawingControlTheme?>.Create(nameof(PreviousButtonTheme), null, propertyChanged: static (pager, _, _) => pager.ApplyButtonThemes());
    public static readonly BindableProperty<DrawingPipsPager, DrawingControlTheme?> NextButtonThemeProperty =
        BindableProperty<DrawingPipsPager, DrawingControlTheme?>.Create(nameof(NextButtonTheme), null, propertyChanged: static (pager, _, _) => pager.ApplyButtonThemes());
    /// <summary>Control theme of the previous-page button.</summary>
    public DrawingControlTheme? PreviousButtonTheme { get => GetValue(PreviousButtonThemeProperty); set => SetValue(PreviousButtonThemeProperty, value); }
    /// <summary>Control theme of the next-page button.</summary>
    public DrawingControlTheme? NextButtonTheme { get => GetValue(NextButtonThemeProperty); set => SetValue(NextButtonThemeProperty, value); }

    private void ApplyButtonThemes()
    {
        if (_previous is { IsDisposed: false } previous && PreviousButtonTheme is { } previousTheme) previous.Theme = previousTheme;
        if (_next is { IsDisposed: false } next && NextButtonTheme is { } nextTheme) next.Theme = nextTheme;
    }
}
