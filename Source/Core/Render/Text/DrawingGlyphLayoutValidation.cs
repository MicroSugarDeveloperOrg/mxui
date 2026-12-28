namespace MicroSugar.Mxui.Rendering;

/// <summary>Checks glyph ownership independently of optional text geometry.</summary>
internal static class DrawingGlyphLayoutValidation
{
    /// <summary>Throws on stale or incompatible layout access.</summary>
    public static void Validate(IDrawingGlyphRasterizer rasterizer, TextLayout layout, object owner, long generation)
    {
        if (layout is null) throw new ArgumentNullException(nameof(layout));
        if (layout.IsDisposed) throw new ObjectDisposedException(nameof(layout));
        if (rasterizer is IDrawingGlyphLayoutValidator validator)
            validator.ValidateTextLayout(layout, owner, generation);
        else
            // Preserve the established contract for third-party providers. Built-in
            // adapters all implement the dedicated validator and never query geometry.
            rasterizer.GetTextRangeBounds(layout, 0, 0, owner, generation);
    }
}
