using MicroSugar.Mxui;
using MicroSugar.Mxui.TestSupport;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace HarmonyOS.Device.Tests;

/// <summary>The shared image tests, run by the application itself: there is no test host on the device.</summary>
[TestClass]
public sealed class CodecTests : PlatformImageCodecContract
{
    protected override IMxuiApplication Application => MxuiApplication.SharedApplication;

    internal static async Task<string> RunAsync(Action<string> report)
    {
        PrepareFiles();
        var tests = new CodecTests(); int passed = 0, failed = 0, skipped = 0;
        (string Name, Func<Task> Run)[] all =
        [
            (nameof(PngAndBmpKeepTheirPixels), tests.PngAndBmpKeepTheirPixels),
            (nameof(JpegAppliesEveryOrientation), tests.JpegAppliesEveryOrientation),
            (nameof(LargeJpegIsReducedWithoutAliasing), tests.LargeJpegIsReducedWithoutAliasing),
            (nameof(GifAnimationHasTheSameFramesEverywhere), tests.GifAnimationHasTheSameFramesEverywhere),
            (nameof(WebPShowsStillsAndAnimations), tests.WebPShowsStillsAndAnimations),
            (nameof(IconsUseTheirLargestAndDeepestPicture), tests.IconsUseTheirLargestAndDeepestPicture),
            (nameof(DamagedFilesFailWithoutTakingTheApplicationDown), tests.DamagedFilesFailWithoutTakingTheApplicationDown),
            (nameof(OversizedImagesAreRejectedAndCancellationIsHonoured), tests.OversizedImagesAreRejectedAndCancellationIsHonoured),
            (nameof(FilesLoadWithoutARegisteredLoader), tests.FilesLoadWithoutARegisteredLoader),
            (nameof(SynchronousCodecEncodesJpegOrSaysWhatToDo), () => { tests.SynchronousCodecEncodesJpegOrSaysWhatToDo(); return Task.CompletedTask; })
        ];
        foreach (var (name, run) in all)
        {
            report($"RUN  {name}"); // the last line names the test when the process ends
            try { await run(); passed++; report($"PASS {name}"); }
            catch (AssertInconclusiveException error) { skipped++; report($"SKIP {name}: {error.Message}"); }
            catch (Exception error) { failed++; report($"FAIL {name}: {error.GetType().Name}: {error.Message}"); }
        }
        var result = $"DONE codec tests: {passed} passed, {failed} failed, {skipped} skipped"; report(result); return result;
    }

    // The tests read their sample files beside the application, where a HAP has no writable folder.
    private static void PrepareFiles()
    {
        const string name = "assets/image-codec-animation.webp";
        var root = Path.Combine(Path.GetTempPath(), "codec-tests") + "/";
        Directory.CreateDirectory(root + "assets");
        using (var source = typeof(CodecTests).Assembly.GetManifestResourceStream(name)!)
        using (var target = File.Create(root + name)) source.CopyTo(target);
        AppContext.SetData("APP_CONTEXT_BASE_DIRECTORY", root);
    }

    // Premultiplied pixels of the system lose at most one step.
    protected override int LosslessTolerance => 1;
}
