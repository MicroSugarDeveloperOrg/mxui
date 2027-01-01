#if IOS
using MicroSugar.Mxui.iOS.Rendering.Tests;
#else
using MicroSugar.Mxui.macOS.Rendering.Tests;
#endif

internal sealed partial class AppleRenderTestRunner
{
    private void RunTests()
    {
        var text = new AppleTextLayoutTests();
        var image = new AppleImageDrawingTests();
        Check(AppleTextAccessTests.MeasuresBeforeWindowAttachment);
        Check(AppleTextAccessTests.SurfaceChangesInvalidateLayouts);
        Check(AppleTextAccessTests.Snapshot);
        Check(AppleTextAccessTests.Software);
#if MXUI_TEST_METAL_EFFECTS
        Check(AppleTextAccessTests.NativeMetal);
#endif
        Check(text.FormattedLinesMatchParagraphPixels);
        Check(text.SingleLineGeometryUsesCoreTextAndTextElementBoundaries);
        Check(text.ColorGlyphDetectionUsesTheFontOfTheVisibleRun);
        Check(text.LayoutPreservesUtf16RangesAndReportsOverflow);
        Check(text.LayoutRejectsForeignStaleAndDisposedResourcesBeforeDrawing);
        Check(text.EmptyAndCollapsedLayoutsOwnNoNativeLines);
        Check(text.ExplicitCrLfConsecutiveAndTrailingBreaksProduceEmptyParagraphLines);
        Check(text.TrimmingReportsOnlyTheVisibleOriginalRange);
        Check(text.IntrinsicLabelWidthDoesNotTrimAfterLayoutRounding);
        Check(text.WordTrimmingUsesNoMoreTextThanClusterTrimming);
        Check(text.WidthOverflowTrimsTheAffectedParagraphInsteadOfTheLastParagraph);
        Check(text.AutoDirectionIsResolvedIndependentlyForEveryParagraph);
        Check(text.RtlStartEndAndTrimmingKeepTheParagraphDirection);
        Check(text.AutoDirectionRecognizesSupplementaryRtlScripts);
        Check(text.UntrimmedEllipsisLayoutSuppliesGeometryWhileTrimmedLayoutRejectsIt);
        Check(text.TrimmedLineWidthIncludesEllipsisForLtrAndRtl);
        Check(text.SingleLineDrawingTextBoxTextAlignmentMatchesCoreTextPixelsCaretAndHitTest);
        Check(text.ShortSingleLineTextBoxRealCoreTextCentersSymmetricallyAndPreservesTallPixels);
        Check(image.FontWeightInk);
        Check(image.PlainLineEnd);
        Check(image.RichLineEnd);
        Check(image.RasterColorFilters);
        Check(image.RasterPixelEffects);
        Check(image.RasterEffectsFollowElementTransform);
#if MXUI_TEST_METAL_EFFECTS
        Check(image.MetalColorFilters);
        Check(image.MetalPixelEffects);
        Check(AppleShaderTests.Run);
        Check(image.MetalEffectsFollowElementTransform);
#endif
        Check(image.ImageAndBrushKeepTopAndBottomRowsWhenCroppedAndScaled);
        Check(image.VerticalMirrorTilesPreserveTheirDeclaredOrder);
        Check(image.SolidRectanglesAndPathsPreserveSrgbChannels);
        Check(image.TextLayoutAndDirectTextPreserveSrgbChannels);
        Check(image.PremultipliedRasterFramesMatchTheImagePathAtFractionalScaleAndClip);
#if IOS
        Check(IOSOwnedPreeditTests.UnmarkTextCommitsOnlySystemOwnedPreedit);
#else
        Check(MacTextMeasurementTests.TextHeightMatchesNativeCell);
        Check(new MacNativeColorTests().NativeControlColoursKeepTheirSrgbChannels);
        Check(image.NativePanelLinearGradientMatchesSoftware);
        Check(image.NativePanelReprojectsLinearGradientOnResize);
        Check(image.NativeHorizontalGradientMatchesSoftware);
        Check(image.NativeVerticalGradientMatchesSoftware);
        Check(image.NativeRadialGradientMatchesSoftware);
        Check(image.PublishedBitmapSurvivesLaterRendersAndPoolDisposal);
        Check(image.RetainedBitmapRepairsOnlyPixelAlignedDamage);
        Check(image.RetainedBitmapRepairsSeparatedRegionsWithoutTouchingTheGap);
        Check(image.TiledPresentationMatchesWholeBitmapAfterDisjointUpdates);
        Check(image.TiledPresentationPublishesOnlyPixelsChangedSinceThePreviousFrame);
        Check(image.TiledPresentationRebuildsOnResizeAndBackingScaleChanges);
#endif
    }
}
