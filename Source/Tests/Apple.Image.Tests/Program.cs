using AppKit;
using MicroSugar.Mxui.macOS.Rendering.Tests;

// Run the pixel assertions in an Apple native host. Generic vstest's
// dotnet testhost does not initialize the Apple runtime and cannot call Quartz.
NSApplication.Init();
new AppleImageDrawingTests().ImageAndBrushKeepTopAndBottomRowsWhenCroppedAndScaled();
new AppleImageDrawingTests().VerticalMirrorTilesPreserveTheirDeclaredOrder();
new AppleImageDrawingTests().PublishedBitmapSurvivesLaterRendersAndPoolDisposal();
new AppleImageDrawingTests().RetainedBitmapRepairsOnlyPixelAlignedDamage();
Console.WriteLine("MXUI_APPLE_IMAGE_PIXELS_PASS");
