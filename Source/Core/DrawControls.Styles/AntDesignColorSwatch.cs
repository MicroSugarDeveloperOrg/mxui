using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
namespace MicroSugar.Mxui.DrawControls.Styles;

/// <summary>Shared checkerboard-backed swatch and gradient preview; empty is a separate visual state.</summary>
public sealed class AntDesignColorSwatch : DrawingControl
{
    public static readonly BindableProperty<AntDesignColorSwatch, Brush?> FillProperty = BindableProperty<AntDesignColorSwatch, Brush?>.Create(nameof(Fill), null, options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<AntDesignColorSwatch, Brush?> CheckerLightProperty = BindableProperty<AntDesignColorSwatch, Brush?>.Create(nameof(CheckerLight), Brushes.White, options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<AntDesignColorSwatch, Brush?> CheckerDarkProperty = BindableProperty<AntDesignColorSwatch, Brush?>.Create(nameof(CheckerDark), new SolidColorBrush(Color.FromHtml("#D9D9D9")), options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<AntDesignColorSwatch, bool> IsClearedProperty = BindableProperty<AntDesignColorSwatch, bool>.Create(nameof(IsCleared), false, options: BindablePropertyOptions.AffectsRender);
    public Brush? Fill { get => GetValue(FillProperty); set => SetValue(FillProperty, value); }
    public Brush? CheckerLight { get => GetValue(CheckerLightProperty); set => SetValue(CheckerLightProperty, value); }
    public Brush? CheckerDark { get => GetValue(CheckerDarkProperty); set => SetValue(CheckerDarkProperty, value); }
    public bool IsCleared { get => GetValue(IsClearedProperty); set => SetValue(IsClearedProperty, value); }
    public AntDesignColorSwatch() { IsHitTestVisible = false; ClipToBounds = true; CornerRadius = new CornerRadius(4); }
    protected override void OnDraw(IDrawingContext context)
    {
        var bounds = new Rect(0, 0, LayoutRect.Width, LayoutRect.Height); if (bounds.Width <= 0 || bounds.Height <= 0) return;
        if (CheckerLight is { } light) AntDesignBrushPainter.FillRoundedRectangle(context, bounds, CornerRadius, light);
        var tile = Math.Max(4, Math.Max(bounds.Width, bounds.Height) / 128);
        if (CheckerDark is { } dark)
            for (var row = 0; row * tile < bounds.Height; row++)
                for (var column = (row + 1) % 2; column * tile < bounds.Width; column += 2)
                {
                    var rect = new Rect(column * tile, row * tile, Math.Min(tile, bounds.Width - column * tile), Math.Min(tile, bounds.Height - row * tile));
                    AntDesignBrushPainter.FillRoundedRectangle(context, rect, new CornerRadius(0), dark);
                }
        if (!IsCleared && Fill is { } fill) AntDesignBrushPainter.FillRoundedRectangle(context, bounds, CornerRadius, fill);
        if (IsCleared) context.DrawLine(new Point(2, bounds.Height - 2), new Point(bounds.Width - 2, 2), Color.FromHtml("#FF4D4F"), 2);
    }
}
