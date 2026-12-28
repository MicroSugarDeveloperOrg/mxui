# Bidi implementation provenance

The isolated UAX #9 processor and array helpers are derived from Topten RichTextKit,
commit ae434c82d8a197e3d259761879fb3f862f12efd8 (Apache-2.0).
Source: https://github.com/toptensoftware/RichTextKit/tree/ae434c82d8a197e3d259761879fb3f862f12efd8/Topten.RichTextKit

Changes: private Mxui namespace, internal helper visibility, nullable annotations disabled
for the imported pre-nullable source. The RichTextKit UI/layout/font implementation
and its NuGet package are not imported. BidiData reads Mxui-generated Unicode 17.0.0
property ranges instead of the upstream trie; defaults for unassigned characters are retained.
Local corrections: BN sets the X9-removal flag even without embedding controls;
N0 propagates the resolved bracket direction to following NSMs in the working types
rather than mutating the original Unicode properties. These cases are checked against
Unicode 17 BidiCharacterTest, including the full external test file when supplied.

Unicode data: https://www.unicode.org/Public/17.0.0/ucd/extracted/DerivedBidiClass.txt
and https://www.unicode.org/Public/17.0.0/ucd/BidiBrackets.txt (Unicode License V3).
Both licenses are included here. The processor is now compiled once into Render from
ProjectTextBidiShared. GDI+ and the managed DOM bridge reuse resolved levels to orient
the native grapheme boxes of each retained visual line with its paragraph base;
neither consumer substitutes Unicode data for native glyph advances. Paragraph processing supplies original code points;
soft-wrap line L1 whitespace reset and L2 visual reordering happen in SkiaShapedText.

Regenerate property ranges with `python generate-data.py <Unicode-17-data-directory> <UnicodeClasses.cs>`.
The input directory must contain DerivedBidiClass.txt and BidiBrackets.txt from the URLs above.
The conformance regression accepts `MXUI_BIDI_CHARACTER_TEST` pointing to the complete official
Unicode 17 BidiCharacterTest.txt; the repository carries a small pinned representative subset.
