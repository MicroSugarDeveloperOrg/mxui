namespace MicroSugar.Mxui.DrawControls;

/// <summary>Immutable compiled box lengths, in Thickness constructor order.</summary>
internal sealed class DrawingCssBoxLengths
{
    private readonly DrawingLength[] _lengths;
    public DrawingCssBoxLengths(params DrawingLength[] lengths)
    {
        if (lengths is null || lengths.Length != 4 || lengths.Any(length => !DrawingLength.IsFinite(length))) throw new ArgumentException("Four finite box lengths are required.", nameof(lengths));
        _lengths = (DrawingLength[])lengths.Clone();
    }
    internal bool HasFontUnits => _lengths.Any(length => length.Em != 0 || length.Rem != 0);
    internal DrawingCssBoxLengths WithFonts(double font, double root) => new(_lengths.Select(length => length.WithFonts(font, root)).ToArray());
    internal Thickness Resolve(double width, double font, double root, bool clamp)
    {
        // An indefinite containing width contributes zero to percentage spacing.
        if (double.IsInfinity(width) || double.IsNaN(width)) width = 0;
        double At(int i) { var v = _lengths[i].Resolve(width, font, root); return clamp ? Math.Max(0, v) : v; }
        return new(At(0), At(1), At(2), At(3));
    }
}
