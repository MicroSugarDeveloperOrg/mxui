namespace MicroSugar.Mxui.Rendering;

/// <summary>Base of immutable effects generated from .mxshader files. Unsupported targets draw the original content.</summary>
public abstract class DrawingShaderEffect : DrawingEffect
{
    private readonly float[] _values;
    private readonly DrawingImage?[] _images;
    private readonly Thickness _padding;

    /// <summary>Copies the parameters and image references in declaration order.</summary>
    protected DrawingShaderEffect(DrawingShader shader, ReadOnlySpan<float> values, params DrawingImage?[] images)
    {
        Shader = shader ?? throw new ArgumentNullException(nameof(shader));
        if (values.Length != shader.ValueCount) throw new ArgumentException("Incorrect value count.", nameof(values));
        if (images is null) throw new ArgumentNullException(nameof(images));
        if (images.Length != shader.ImageCount) throw new ArgumentException("Incorrect image count.", nameof(images));
        foreach (var value in values)
            if (float.IsNaN(value) || float.IsInfinity(value)) throw new ArgumentOutOfRangeException(nameof(values));
        _values = values.ToArray();
        _images = (DrawingImage?[])images.Clone();
    }

    /// <summary>Extra logical space available outside the element, subject to clipping.</summary>
    public Thickness Padding
    {
        get => _padding;
        init
        {
            if (!(value.Left >= 0 && value.Top >= 0 && value.Right >= 0 && value.Bottom >= 0) ||
                double.IsInfinity(value.Left + value.Right + value.Top + value.Bottom))
                throw new ArgumentOutOfRangeException(nameof(value));
            _padding = value;
        }
    }

    /// <summary>Creates an instance with interpolated numeric inputs, retaining images and padding.</summary>
    protected abstract DrawingShaderEffect WithValues(ReadOnlySpan<float> values);

    internal sealed override Type HandlerFamily => typeof(DrawingShaderEffect);

    /// <summary>Gets the shared shader description used by the rendering backend.</summary>
    public DrawingShader Shader { get; }

    /// <summary>Gets numeric components in declaration order, without padding.</summary>
    public ReadOnlySpan<float> Values => _values;

    /// <summary>Gets image inputs in declaration order, with null for unbound images.</summary>
    public ReadOnlySpan<DrawingImage?> Images => _images;
    internal IReadOnlyDictionary<string, string> Sources => Shader.Sources;

    internal DrawingShaderEffect Interpolate(DrawingShaderEffect other, double progress)
    {
        if (progress == 1) return other;
        if (progress == 0) return this;
        Span<float> values = stackalloc float[_values.Length];
        for (int i = 0; i < values.Length; i++)
            values[i] = (float)(_values[i] * (1 - progress) + other._values[i] * progress);
        return WithValues(values);
    }
}

/// <summary>A drawing context that supports generated shader layers.</summary>
public interface IShaderEffectLayerDrawingContext : IDrawingContext
{
    /// <summary>Whether this target can execute shaders.</summary>
    bool SupportsShaderEffects { get; }

    /// <summary>Captures the subtree and composites it on disposal. Element bounds define UVs.
    /// Layer bounds include padding and may be unknown. The budget is in bytes.</summary>
    IDrawingState PushShaderEffect(DrawingShaderEffect effect, Rect elementBounds, Rect? layerBounds, long budgetBytes);
}

// The current frame uses the original content. A scene must invalidate that
// content again so a static control can pick up a completed driver program.
internal sealed class PendingShaderState(IDrawingState original) : IDrawingState
{
    public void Dispose() => original.Dispose();
}
