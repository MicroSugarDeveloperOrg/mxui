using MicroSugar.Mxui.GTK4;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

[TestClass, DoNotParallelize]
public sealed class Gtk4ImageResolutionTests
{
    private sealed class SizedImage : Image
    {
        internal Size Natural => GetNaturalSize(new Size(4096, 4096));
    }

    [TestMethod, TestCategory("GtkDisplay")]
    public void ResizingUsesTheEncodedSnapshotAndPreservesNaturalSize()
    {
        if (!Gtk.Functions.InitCheck()) Assert.Inconclusive("A GTK4 display is required.");
        var previous = MxuiApplication.SharedApplication;
        var path = Path.GetTempFileName();
        try
        {
            var app = ApplicationBuilder.UseMxuiApp<App>().UseGTK4().Build();
            app.ExitMode = AppExitMode.Never;
            using var image = new SizedImage();
            using var window = new Window { Width = 320, Height = 240, Content = image };
            window.Show();
            var picture = (Gtk.Picture)((IVirtualView)image).Handler!.PlatformView!.View!;
            var context = GLib.MainContext.Default();
            void Wait(Func<bool> ready)
            {
                Assert.IsTrue(SpinWait.SpinUntil(() =>
                {
                    for (var i = 0; i < 20 && context.Pending(); i++) context.Iteration(false);
                    return ready();
                }, 5000), $"Texture width {picture.Paintable?.GetIntrinsicWidth()}");
            }
            Wait(() => picture.GetWidth() > 0);
            var data = DrawingImage.FromRgba32(2048, 1024, new byte[2048 * 1024 * 4]);
            File.WriteAllBytes(path, data.EncodePng());
            image.Source = ImageSource.FromFile(path);
            Wait(() => picture.Paintable != null);
            var width = picture.Paintable!.GetIntrinsicWidth();
            Console.WriteLine($"Initial {width}, allocation {picture.GetWidth()}");
            Assert.IsTrue(width < 2048, $"Uploaded {width} pixels");
            var natural = image.Natural;
            Assert.IsTrue(natural.Width > width);
            File.Delete(path);
            window.Width = 640;
            window.Height = 480;
            Wait(() => picture.Paintable!.GetIntrinsicWidth() >= width * 2);
            Console.WriteLine($"Enlarged {picture.Paintable!.GetIntrinsicWidth()}, natural {image.Natural}");
            image.Stretch = ImageStretch.None;
            Wait(() => picture.Paintable!.GetIntrinsicWidth() == 2048);
            Assert.AreEqual(natural, image.Natural);
            image.Source = null;
            Assert.IsNull(picture.Paintable);
            image.Source = ImageSource.FromBytes(data.EncodePng());
            Wait(() => picture.Paintable != null);
            window.Close();
        }
        finally
        {
            File.Delete(path);
            typeof(MxuiApplication).GetProperty(nameof(MxuiApplication.SharedApplication))!.SetValue(null, previous);
        }
    }

    private sealed class App : MxuiApplication
    {
        protected override Task<bool> OnStarting() => Task.FromResult(true);
        protected override Task<bool> OnStopping() => Task.FromResult(true);
        protected override Task<bool> OnStopped() => Task.FromResult(true);
        protected override Task<IVirtualView?> OnCreating() => Task.FromResult<IVirtualView?>(null);
    }
}
