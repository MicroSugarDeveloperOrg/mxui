using MicroSugar.Mxui.Rendering.Direct3D11;

namespace MicroSugar.Mxui.Rendering.Direct2D;

internal sealed unsafe partial class Direct2DDrawingSession : IShaderEffectLayerDrawingContext
{
    public bool SupportsShaderEffects => true;

    public IDrawingState PushShaderEffect(DrawingShaderEffect effect, Rect elementBounds, Rect? layerBounds, long budgetBytes)
    {
        CheckAccess();
        ArgumentNullException.ThrowIfNull(effect);
        var m = _current.Drawing.Transform;
        if (elementBounds.IsEmpty || m.GetDeterminant() == 0) return Save();
        var bounds = layerBounds is Rect ink
            ? DrawingEffectLayerBounds.Map(ink, m.M11, m.M12, m.M21, m.M22, m.M31, m.M32, _current.Width, _current.Height)
            : new DrawingEffectLayerBounds(0, 0, _current.Width, _current.Height);
        int bytesPerPixel = _device.ExtendedColor ? 32 : layerBounds == null ? 8 : 12;
        if (bounds.Width <= 0 || bounds.Height <= 0 || (long)bounds.Width * bounds.Height * bytesPerPixel > budgetBytes
            || D2DShaderProgram.Get(effect) is not { } program) return Save();

        var data = new float[DrawingShaderLayout.ValueOffset + ((effect.Values.Length + 3) & ~3)];
        DrawingShaderLayout.Write(data, effect, elementBounds, new DrawingTransform(m.M11, m.M12, m.M21, m.M22, m.M31, m.M32), bounds.X, bounds.Y);
        return ClippedLayer.Push(this, layerBounds, () => PushEffect(budgetBytes, source =>
        {
            // Shader inputs and output use premultiplied sRGB. Keep both conversions on the GPU.
            D2DBitmap input = (D2DBitmap)source;
            if (_device.ExtendedColor)
            {
                var encoded = (D2DBitmap)Track(_device.CreateBitmap(bounds.Width, bounds.Height,
                    format: Composition.GpuPixelFormat.Bgra8, colorSpace: Composition.GpuColorSpace.Srgb));
                using var encoder = encoded.CreateDrawingSession();
                encoder.Clear(new MicroSugar.Mxui.Media.Color(0, 0, 0, 0));
                encoder.DrawImage(Track(Transfer(input, EncodeTable, EncodeTable, EncodeTable, null)), 0, 0);
                input = encoded;
            }
            var result = _device.CreateBitmap(bounds.Width, bounds.Height);
            try
            {
                using var drawing = result.CreateDrawingSession();
                drawing.Clear(new MicroSugar.Mxui.Media.Color(0, 0, 0, 0));
                Span<nint> inputs = stackalloc nint[effect.Images.Length + 1];
                inputs[0] = (nint)input.Bitmap;
                for (int i = 1; i < inputs.Length; i++)
                    inputs[i] = (nint)GetImage(effect.Images[i - 1] ?? D2DShaderProgram.Transparent).Bitmap;
                D2DShaderEffect.Draw(drawing.Native, program, inputs, data);
            }
            catch { result.Dispose(); throw; }
            return _device.ExtendedColor ? Transfer(Track(result), DecodeTable, DecodeTable, DecodeTable, null) : result;
        }, sourceBounds: layerBounds, bitmap: true));
    }
}
