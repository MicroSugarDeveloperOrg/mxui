namespace MicroSugar.Mxui.Rendering;

// Shared with external backends by source link. Keep the layout in sync with DrawingShader.Sources.
internal static class DrawingShaderLayout
{
    internal const int ValueOffset = 7 * 4;

    internal static void Write(Span<float> data, DrawingShaderEffect effect, Rect element,
        DrawingTransform matrix, double layerX, double layerY, int flipHeight = 0)
    {
        data.Clear();
        var origin = matrix.TransformPoint(new Point(element.X, element.Y));
        double a = matrix.M11 * element.Width, b = matrix.M12 * element.Width;
        double c = matrix.M21 * element.Height, d = matrix.M22 * element.Height;
        double determinant = a * d - b * c;
        data[0] = (float)element.Width;
        data[1] = (float)element.Height;
        data[2] = (float)DrawingPixelEffects.ScaleOf(matrix.M11, matrix.M12, matrix.M21, matrix.M22);
        data[3] = flipHeight;
        data[4] = (float)a; data[5] = (float)b; data[6] = (float)c; data[7] = (float)d;
        data[8] = (float)(origin.X - layerX);
        data[9] = (float)(origin.Y - layerY);
        data[12] = (float)(d / determinant); data[13] = (float)(-b / determinant);
        data[14] = (float)(-c / determinant); data[15] = (float)(a / determinant);
        for (int i = 0; i < effect.Images.Length; i++)
        {
            data[18 + 4 * i] = effect.Images[i]?.PixelWidth ?? 1;
            data[19 + 4 * i] = effect.Images[i]?.PixelHeight ?? 1;
        }
        effect.Values.CopyTo(data.Slice(ValueOffset));
    }
}
