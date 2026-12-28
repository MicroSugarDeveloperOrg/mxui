using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls.Styles;

/// <summary>Immutable appearance inputs. Defaults retain the existing accepted appearance.</summary>
public sealed class AntDesignMetrics
{
    public static AntDesignMetrics Default { get; } = new();
    public AntDesignMetrics(double fontSize = 14, double spacing = 8, double radius = 6, double controlHeight = 32,
        Thickness? controlPadding = null, DrawingBoxShadowCollection? boxShadow = null, TimeSpan? motionDuration = null)
    {
        var padding = controlPadding ?? new Thickness(15, 0); var motion = motionDuration ?? TimeSpan.FromMilliseconds(150);
        if (!Positive(fontSize) || !Positive(controlHeight) || !Nonnegative(spacing) || !Nonnegative(radius) ||
            !Nonnegative(padding.Left) || !Nonnegative(padding.Right) || !Nonnegative(padding.Top) || !Nonnegative(padding.Bottom) || motion < TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(fontSize), "Theme metrics must be finite with positive font/control sizes and nonnegative spacing, corners, padding and duration.");
        FontSize = fontSize; Spacing = spacing; CornerRadius = new(radius); ControlHeight = controlHeight;
        ControlPadding = padding; BoxShadow = boxShadow ?? DrawingBoxShadowCollection.Empty; MotionDuration = motion;
    }
    public double FontSize { get; }
    public double Spacing { get; }
    public CornerRadius CornerRadius { get; }
    public double ControlHeight { get; }
    public Thickness ControlPadding { get; }
    public DrawingBoxShadowCollection BoxShadow { get; }
    public TimeSpan MotionDuration { get; }
    public AntDesignComponentMetrics Components { get; private set; } = AntDesignComponentMetrics.Default;
    public AntDesignMetrics WithComponents(AntDesignComponentMetrics components) => new(FontSize, Spacing, CornerRadius.TopLeft, ControlHeight,
        ControlPadding, BoxShadow, MotionDuration) { Components = components ?? throw new ArgumentNullException(nameof(components)) };
    private static bool Nonnegative(double value) => !double.IsNaN(value) && !double.IsInfinity(value) && value >= 0;
    private static bool Positive(double value) => Nonnegative(value) && value > 0;
    internal ThemeTokenSnapshot Tokens() => new ThemeTokenBuilder().Set(AntDesignTokens.FontSize, FontSize)
        .Set(AntDesignTokens.Spacing, Spacing).Set(AntDesignTokens.CornerRadius, CornerRadius).Set(AntDesignTokens.ControlHeight, ControlHeight)
        .Set(AntDesignTokens.ControlPadding, ControlPadding).Set(AntDesignTokens.BoxShadow, BoxShadow).Set(AntDesignTokens.MotionDuration, MotionDuration).Merge(Components.Tokens).Build();
}
