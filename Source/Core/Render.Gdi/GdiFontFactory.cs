using System.Drawing;
using System.Drawing.Text;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using MicroSugar.Mxui.Typography;
using DrawingFontStyle = System.Drawing.FontStyle;

namespace MicroSugar.Mxui.Rendering.Gdi;

/// <summary>Font factory shared by native WinForms controls, drawing and printing, so one embedded font is
/// loaded once per process. Returned Fonts belong to the caller.</summary>
internal static class GdiFontFactory
{
    private static readonly ConditionalWeakTable<FontAsset, PrivateFace> Assets = new();
    private static readonly ConditionalWeakTable<Font, PrivateFace> Owners = new();
    internal static bool UsesEmbeddedFont(Font font) => Owners.TryGetValue(font, out _);
    // GdipGetFamilyName exposes at most LF_FACESIZE - 1 UTF-16 characters.
    // Only a collection loaded from this single asset may use this comparison;
    // installed names still require an exact match to avoid prefix collisions.
    internal static bool MatchesPrivateFamilyName(FontAsset asset, string? nativeName)
    {
        if (asset.MatchesFamilyName(nativeName)) return true;
        if (nativeName?.Length != 31) return false;
        foreach (var original in asset.FamilyNames)
            if (original.Length > 31 && original.StartsWith(nativeName, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }
    // A managed scalar distinguishes private faces without keeping an asset, registry
    // or native font alive in the text measurement cache.
    private static long _nextMeasurementIdentity;
    internal static long GetMeasurementIdentity(Font font) => Owners.TryGetValue(font, out var face) ? face.MeasurementIdentity : 0;
    // Each registered asset owns one native family, shared by its fonts at all
    // sizes and styles. Read its GDI+ name once when the family is installed.
    internal static (string Family, long AssetIdentity) GetMeasurementFace(Font font) =>
        Owners.TryGetValue(font, out var face)
            ? (face.MeasurementFamilyName ?? font.Name, face.MeasurementIdentity)
            : (font.Name, 0);

    internal static Font Create(FontDescriptor descriptor, GraphicsUnit unit = GraphicsUnit.Pixel, Func<System.Drawing.FontFamily>? defaultFamily = null)
    {
        if (descriptor is null) throw new ArgumentNullException(nameof(descriptor));
        if (unit is not (GraphicsUnit.Pixel or GraphicsUnit.Point)) throw new ArgumentOutOfRangeException(nameof(unit));
        var size = (float)(unit == GraphicsUnit.Point ? FontUnits.ToPoints(descriptor.FontSize) : descriptor.FontSize);
        if (!float.IsFinite(size) || size <= 0) throw new ArgumentOutOfRangeException(nameof(descriptor), "Font size cannot be represented by GDI+.");
        // GDI+ offers two styles for installed families. Embedded assets are selected
        // at their exact registered weight before this native style fallback.
        var style = descriptor.Weight.ToOpenTypeWeight() >= 600 ? DrawingFontStyle.Bold : DrawingFontStyle.Regular;
        if (descriptor.Style == Typography.FontStyle.Italic) style |= DrawingFontStyle.Italic;
        var font = FontFamilyResolver.ResolveFirst(descriptor,
            name => TryCreateFace(name, null, size, style, unit),
            asset => TryCreateFace(asset.FamilyName, asset, size, style, unit));
        return font ?? Create(defaultFamily?.Invoke() ?? SystemFonts.MessageBoxFont?.FontFamily ?? System.Drawing.FontFamily.GenericSansSerif, size, style, unit);
    }
    internal static Font? TryCreateFace(string name, FontAsset? asset, float size, DrawingFontStyle style, GraphicsUnit unit)
    {
        if (asset is null)
        {
            try { using var family = new System.Drawing.FontFamily(name); return Create(family, size, style, unit); }
            catch (ArgumentException) { return null; }
        }
        var face = Assets.GetValue(asset, static asset => new PrivateFace(asset));
        if (face.Family is null) return null;
        var result = Create(face.Family, size, style, unit);
        Owners.Add(result, face);
        return result;
    }
    private static Font Create(System.Drawing.FontFamily family, float size, DrawingFontStyle requested, GraphicsUnit unit)
    {
        if (family.IsStyleAvailable(requested)) return new Font(family, size, requested, unit);
        foreach (var fallback in new[] { DrawingFontStyle.Regular, DrawingFontStyle.Bold, DrawingFontStyle.Italic, DrawingFontStyle.Bold | DrawingFontStyle.Italic })
            if (family.IsStyleAvailable(fallback)) return new Font(family, size, fallback, unit);
        throw new ArgumentException("The font contains no usable face.");
    }
    private sealed class PrivateFace
    {
        internal readonly long MeasurementIdentity = System.Threading.Interlocked.Increment(ref _nextMeasurementIdentity);
        private readonly PrivateFontCollection collection = new();
        private IntPtr memory;
        private IntPtr gdiRegistration;
        public System.Drawing.FontFamily? Family { get; }
        internal string? MeasurementFamilyName { get; }
        internal unsafe PrivateFace(FontAsset asset)
        {
            try
            {
                memory = Marshal.AllocHGlobal(asset.Length);
                // GDI+ borrows this allocation for the lifetime of the face. Copy
                // directly from the read-only asset rather than cloning a large
                // temporary byte[] before the required persistent native copy.
                using (var source = asset.OpenRead())
                using (var target = new System.IO.UnmanagedMemoryStream((byte*)memory,
                    asset.Length, asset.Length, System.IO.FileAccess.Write)) source.CopyTo(target);
                collection.AddMemoryFont(memory, asset.Length);
                uint count = 0; gdiRegistration = AddFontMemResourceEx(memory, (uint)asset.Length, IntPtr.Zero, ref count);
                Family = collection.Families.FirstOrDefault(family => MatchesPrivateFamilyName(asset, family.Name) || MatchesPrivateFamilyName(asset, family.GetName(1033)));
                MeasurementFamilyName = Family?.Name;
            }
            catch (ArgumentException) { } // A font signature is not a complete native font validation.
        }
        ~PrivateFace()
        {
            if (gdiRegistration != IntPtr.Zero) RemoveFontMemResourceEx(gdiRegistration);
            Family?.Dispose(); collection.Dispose();
            if (memory != IntPtr.Zero) Marshal.FreeHGlobal(memory);
        }
    }
    [DllImport("gdi32.dll")] private static extern IntPtr AddFontMemResourceEx(IntPtr font, uint size, IntPtr reserved, ref uint count);
    [DllImport("gdi32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool RemoveFontMemResourceEx(IntPtr handle);
}
