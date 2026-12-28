using System.Diagnostics;
using MicroSugar.Mxui;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.WinForms;
using GdiBitmap = System.Drawing.Bitmap;
using MxuiImage = MicroSugar.Mxui.Image;

namespace WinForms.ContractTests;

/// <summary>The native image control in a real WinForms window.</summary>
[TestClass]
[DoNotParallelize]
public sealed class ImageLoadingTests
{
    private static byte[] Encode(int width, int height, System.Drawing.Imaging.ImageFormat format)
    {
        using var bitmap = new GdiBitmap(width, height); var random = new Random(3);
        using (var g = System.Drawing.Graphics.FromImage(bitmap)) for (var i = 0; i < 4000; i++) { using var brush = new System.Drawing.SolidBrush(System.Drawing.Color.FromArgb(random.Next(256), random.Next(256), random.Next(256))); g.FillRectangle(brush, random.Next(width), random.Next(height), width / 20, height / 20); }
        using var output = new MemoryStream(); bitmap.Save(output, format); return output.ToArray();
    }

    /// <summary>Waits on the message loop and returns the longest time it did not come round.</summary>
    private static async Task<long> Wait(Func<bool> done)
    {
        var watch = Stopwatch.StartNew(); long longest = 0, last = 0;
        while (!done()) { Assert.IsLessThan(30000L, watch.ElapsedMilliseconds); await Task.Delay(5); var now = watch.ElapsedMilliseconds; longest = Math.Max(longest, now - last); last = now; }
        return longest;
    }

    [TestMethod]
    [Timeout(120000)]
    public void APhotographLoadsWhileTheWindowStaysResponsive() => WindowDialogNativeTests.RunLoop(async window =>
    {
        var photo = Encode(5200, 3900, System.Drawing.Imaging.ImageFormat.Jpeg); var image = new MxuiImage(); var failures = new List<ImageFailedEventArgs>(); image.ImageFailed += (_, args) => failures.Add(args);
        var panel = new StackPanel(); panel.Children.Add(image); window.Content = panel; await Task.Delay(50);
        Assert.IsFalse(MxuiApplication.SharedApplication.Dispatcher.IsInvokeRequired); // binds the dispatcher to this loop, which the application start does otherwise
        var box = ((PlatformView<PictureBox>)image.Handler!.PlatformView!).View!;

        var watch = Stopwatch.StartNew(); image.Source = ImageSource.FromBytes(photo); var assigned = watch.ElapsedMilliseconds;
        Assert.IsNull(box.Image); var longest = await Wait(() => box.Image is not null || failures.Count > 0); Assert.AreEqual(0, failures.Count, failures.FirstOrDefault()?.Error.ToString());
        Console.WriteLine($"assigned in {assigned} ms, loaded after {watch.ElapsedMilliseconds} ms, longest pause {longest} ms");
        Assert.AreEqual(5200, box.Image!.Width); Assert.IsLessThan(watch.ElapsedMilliseconds / 2, assigned); await Task.Delay(50);
        Assert.IsGreaterThan(100, box.Height, "The control takes the size of the loaded picture.");

        image.Source = ImageSource.FromBytes(Encode(20, 10, System.Drawing.Imaging.ImageFormat.Png)); Assert.AreEqual(20, box.Image!.Width, "Small pictures appear at once.");
        for (var index = 0; index < 50; index++) image.Source = ImageSource.FromBytes(index == 49 ? Encode(900, 700, System.Drawing.Imaging.ImageFormat.Bmp) : [.. photo, (byte)index]);
        await Wait(() => box.Image is not null); Assert.AreEqual(900, box.Image!.Width); Assert.AreEqual(0, failures.Count);

        image.Source = ImageSource.FromBytes(photo[..70000]); image.Source = ImageSource.FromBytes([1, 2, 3]); await Wait(() => failures.Count > 0); Assert.AreEqual(1, failures.Count); Assert.IsNull(box.Image); Assert.IsInstanceOfType<InvalidDataException>(failures[0].Error);
        image.Source = ImageSource.FromFile("missing.png"); await Wait(() => failures.Count > 1); Assert.IsInstanceOfType<FileNotFoundException>(failures[1].Error);
    });

    [TestMethod]
    [Timeout(120000)]
    [DataRow(false)]
    [DataRow(true)]
    public void AShownPictureAndItsControlCanBeDisposed(bool whileLoading) => WindowDialogNativeTests.RunLoop(async window =>
    {
        var panel = new StackPanel(); window.Content = panel; await Task.Delay(50); Assert.IsFalse(MxuiApplication.SharedApplication.Dispatcher.IsInvokeRequired);
        var image = new MxuiImage { Source = ImageSource.FromBytes(Encode(20, 10, System.Drawing.Imaging.ImageFormat.Png)) }; panel.Children.Add(image);
        var box = ((PlatformView<PictureBox>)image.Handler!.PlatformView!).View!; var shown = box.Image!; Assert.AreEqual(20, shown.Width);
        if (whileLoading) image.Source = ImageSource.FromBytes(Encode(2600, 1900, System.Drawing.Imaging.ImageFormat.Jpeg));

        panel.Children.Remove(image); image.Dispose(); await Task.Delay(400);
        Assert.IsNull(box.Image, "Nothing appears after the control is gone.");
        Assert.ThrowsExactly<ArgumentException>(() => shown.Width, "The picture is released with its control.");
    });
}
