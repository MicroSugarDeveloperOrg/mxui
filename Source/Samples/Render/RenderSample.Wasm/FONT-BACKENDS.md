# Gallery font comparison

The gallery defaults to `FontFamily.Application`, which expands the startup
`Fonts.DefaultFamily` preference. Its initial value is `FontFamily.System`,
preserving each backend's default/fallback policy unless configured. Explicit
`System` opts out of the application preference; neither default policy names
one identical font file across engines.

| Gallery mode | Layout and font selection | Painting |
| --- | --- | --- |
| RenderSample.WinForms software | GdiTextLayout / GdiFontFactory (Mxui.Render.Gdi), Control.DefaultFont and GDI+ glyph fallback | Graphics.DrawString |
| RenderSample.WinForms native GPU | WinUITextLayout / Win2DFonts, CanvasTextFormat default and DirectWrite fallback | Win2D / Direct2D |
| RenderSample.Skia.WinForms software | SkiaTextLayout / SkiaFonts, default SKTypeface and MatchCharacter fallback | Skia CPU |
| RenderSample.Skia.WinForms Skia GPU | GdiTextLayout and WinFormsGlyphRasterizer | GDI+ glyph coverage uploaded to Skia GPU |
| Wasm Canvas2D / WebGL2 / CanvasKit Skia GPU | Shared browser text layout and browser font fallback | Canvas2D text or glyph mask texture |

The native navigation buttons remain native WinForms controls in these modes.
The right drawing scene changes backend. The supplied screenshots show serif
Chinese text in software mode and sans-serif Chinese text in native GPU/Skia
CPU mode. Different actual fallback faces are the likely cause of the outline
and width difference. A screenshot alone cannot identify the precise font file.

Even with the same face, hinting, antialiasing, baseline metrics and rounding can
differ between engines. The earlier fractional-DPI mask/presentation fix avoids
squashing a rounded-up bitmap; it does not change font selection.

For a controlled comparison, explicitly request an installed family containing
the sample's Latin and Chinese glyphs, or register the same embedded font and
supported fallback chain on every backend. A Latin-only family does not control
Chinese fallback. Do not silently replace a user's explicit family or claim
pixel-identical results for a `system` request.

Set `MXUI_SAMPLE_FONT` to an authorized TTF/OTF file and
`MXUI_SAMPLE_FONT_FAMILY` to its internal family name before starting a desktop
sample. The shared sample registers those bytes and sets the asset as the
application default for native controls and the drawing gallery. Win2D drawing
loads a private file from the asset bytes; native WinUI controls still need
`MXUI_SAMPLE_FONT_URI` pointing to the same packaged font. For browser/mobile
startup, register an assembly resource via `FontAsset.FromStream` and set
`Fonts.DefaultFamily` in the application configuration.

This unifies requested font resources and selection policy, not platform shaping
or rasterization. Use a font covering the compared Chinese glyphs to control
those outlines.
