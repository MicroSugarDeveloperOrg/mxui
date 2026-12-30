using MicroSugar.Mxui.Rendering.Direct3D11;
using Microsoft.Graphics.Canvas;
using TerraFX.Interop.DirectX;
using static MicroSugar.Mxui.Rendering.Direct3D11.D3D11Native;
namespace MicroSugar.Mxui.Rendering.Win2D;

internal sealed unsafe partial class Win2DRasterDrawingSession : IShaderEffectLayerDrawingContext
{
    public bool SupportsShaderEffects => true;

    public IDrawingState PushShaderEffect(DrawingShaderEffect effect, Rect elementBounds, Rect? layerBounds, long budgetBytes)
    {
        CheckAccess();
        ArgumentNullException.ThrowIfNull(effect);
        var m = _current.Drawing.Transform;
        if (!SupportsShaderEffects || elementBounds.IsEmpty || m.GetDeterminant() == 0) return Save();
        var bounds = layerBounds is Rect ink
            ? DrawingEffectLayerBounds.Map(ink, m.M11, m.M12, m.M21, m.M22, m.M31, m.M32, _current.Width, _current.Height)
            : new DrawingEffectLayerBounds(0, 0, _current.Width, _current.Height);
        if (bounds.Width <= 0 || bounds.Height <= 0 || (long)bounds.Width * bounds.Height * (layerBounds == null ? 8 : 12) > budgetBytes
            || D2DShaderProgram.Get(effect) is not { } program) return Save();

        var data = new float[DrawingShaderLayout.ValueOffset + ((effect.Values.Length + 3) & ~3)];
        DrawingShaderLayout.Write(data, effect, elementBounds, new DrawingTransform(m.M11, m.M12, m.M21, m.M22, m.M31, m.M32), bounds.X, bounds.Y);
        return ClippedLayer.Push(this, layerBounds, () => PushEffect(budgetBytes, source =>
        {
            var result = new CanvasRenderTarget(_device, bounds.Width, bounds.Height, 96,
                Windows.Graphics.DirectX.DirectXPixelFormat.B8G8R8A8UIntNormalized, CanvasAlphaMode.Premultiplied);
            try
            {
                using var drawing = result.CreateDrawingSession();
                drawing.Clear(Windows.UI.Color.FromArgb(0, 0, 0, 0));
                Span<nint> inputs = stackalloc nint[effect.Images.Length + 1];
                inputs.Clear();
                var context = Native(drawing, typeof(ID2D1DeviceContext).GUID);
                try
                {
                    inputs[0] = Native(source, typeof(ID2D1Bitmap).GUID);
                    for (int i = 1; i < inputs.Length; i++)
                        inputs[i] = Native(GetImage(effect.Images[i - 1] ?? D2DShaderProgram.Transparent), typeof(ID2D1Bitmap).GUID);
                    D2DShaderEffect.Draw((ID2D1DeviceContext*)context, program, inputs, data);
                }
                finally
                {
                    foreach (ref var input in inputs) Release(ref input);
                    Release(ref context);
                }
                return result;
            }
            catch { result.Dispose(); throw; }
        }, sourceBounds: layerBounds, bitmap: true));
    }

    private static nint Native(object resource, Guid iid)
    {
        var wrapper = QI(((WinRT.IWinRTObject)resource).NativeObject.ThisPtr, new Guid("5F10688D-EA55-4D55-A3B0-4DDB55C0C20A"));
        try
        {
            nint result = 0;
            HR(((delegate* unmanaged[Stdcall]<nint, nint, float, Guid*, nint*, int>)Table(wrapper)[3])(wrapper, 0, 0, &iid, &result));
            return result;
        }
        finally { Release(ref wrapper); GC.KeepAlive(resource); }
    }
}
