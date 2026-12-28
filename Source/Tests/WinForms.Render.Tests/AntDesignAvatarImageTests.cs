using System.Diagnostics;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.RenderSample;

namespace MicroSugar.Mxui.WinForms.Render.Tests;

public partial class AntDesignInputTests
{
    // An application on Windows supplies the system decoder; a scene without a host has none.
    private static InputRasterFixture Fixture()
    { var fixture = new InputRasterFixture(); var codec = new MicroSugar.Mxui.Imaging.Wic.WicImageCodec(); fixture.Scene.ImageSourceLoader = new PlatformImageLoader(codec, new PlatformImageDecoder(codec)); return fixture; }
    [TestMethod]
    public void AvatarsUseAntMetricsFitTextClipPixelsAndFallbackWithMvvm()
    {
        using var f = Fixture(); f.Scene.RequestedThemeVariant = ThemeVariant.Light;
        foreach (var size in new[] { AvatarSize.Small, AvatarSize.Medium, AvatarSize.Large })
        {
            var avatar = new DrawingAvatar { Content = "VeryLongUserName", Margin = new Thickness(24) }; AvatarAssist.SetSize(avatar, size); f.Scene.Content = avatar; f.Paint();
            var expected = size == AvatarSize.Small ? 24d : size == AvatarSize.Large ? 40d : 32d;
            Assert.AreEqual(expected, avatar.LayoutRect.Width); Assert.AreEqual(expected, avatar.LayoutRect.Height);
            var box = SelectWalk(avatar).OfType<DrawingViewbox>().Single(); Assert.IsTrue(SelectWalk(box).OfType<DrawingPanel>().First().RenderTransform.M11 < 1);
            AvatarAssist.SetShape(avatar, AvatarShape.Square); f.Paint(); Assert.IsTrue(avatar.CornerRadius.TopLeft < expected / 2);
            avatar.Width = 60; AvatarAssist.SetSize(avatar, AvatarSize.Small); f.Paint(); Assert.AreEqual(60d, avatar.LayoutRect.Width);
        }
        var imageAvatar = new DrawingAvatar { Source = AvatarImageExampleData.Portrait, SourceLoader = AvatarImageExampleData.Loader, Margin = new Thickness(24) }; AvatarAssist.SetDiameter(imageAvatar, 64); f.Scene.Content = imageAvatar; f.Paint();
        Assert.IsTrue(imageAvatar.HasImage); var bounds = AvatarBounds(imageAvatar);
        Assert.AreEqual(System.Drawing.Color.White.ToArgb(), f.Bitmap.GetPixel((int)((bounds.X + 1) * 1.25), (int)((bounds.Y + 1) * 1.25)).ToArgb());
        Assert.AreNotEqual(System.Drawing.Color.White.ToArgb(), f.Bitmap.GetPixel((int)((bounds.X + 32) * 1.25), (int)((bounds.Y + 32) * 1.25)).ToArgb());
        var page = new RenderSampleAvatars(); f.Scene.Content = page; f.Paint(); Assert.IsTrue(page.Main.HasImage);
        page.Model.ToggleSource.Execute(null); f.Paint(); Assert.IsFalse(page.Main.HasImage); Assert.IsTrue(page.Main.HasFallback);
        page.Model.ChangeName.Execute(null); f.Paint(); Assert.AreEqual(page.Model.Name, ((DrawingTextBlock)page.Main.TemplateNameScope!.Get<DrawingContentPresenter>("PART_ContentPresenter").PresentedContent!).Text);
    }
    [TestMethod]
    public void ImagesOpenFromPointerAndMvvmNavigateGroupsAndRestoreFocus()
    {
        using var f = Fixture(); var page = new RenderSampleImages { Margin = new Thickness(24) }; f.Scene.Content = new DrawingScrollViewer { Content = page }; f.Paint();
        page.Main.Focus(); f.Click(page.Main); f.Paint(); Assert.IsTrue(page.GroupPreview.IsOpen); Assert.IsTrue(page.Model.Open);
        f.Scene.OnKeyDown(new KeyEventArgs(Key.Right)); f.Paint(); Assert.AreEqual(1, page.Model.Index);
        page.Model.Rename.Execute(null); f.Paint(); Assert.IsTrue(page.GroupPreview.Caption.Contains("更新"));
        page.Model.ChangeItems.Execute(null); f.Paint(); Assert.AreEqual(4, page.GroupPreview.Entries.Count);
        f.Scene.OnKeyDown(new KeyEventArgs(Key.Escape)); f.Paint(); Assert.IsFalse(page.Model.Open); Assert.AreSame(page.Main, f.Scene.FocusedElement);
        page.Model.Open = true; f.Paint(); Assert.IsTrue(page.GroupPreview.IsOpen);
        page.Model.Open = false; f.Paint(); Assert.IsFalse(page.GroupPreview.IsOpen);
        page.Main.IsPreviewEnabled = false; f.Click(page.Main); f.Paint(); Assert.IsFalse(page.GroupPreview.IsOpen);
    }
    [TestMethod]
    public void PreviewToolbarWheelPanAndTemplateRetirementUseCoreState()
    {
        using var f = Fixture(); var page = new RenderSampleImages(); f.Scene.Content = page; f.Paint(); Assert.IsTrue(page.Main.OpenPreview()); f.Paint();
        var preview = page.GroupPreview; var viewport = preview.TemplateNameScope!.Get<DrawingImagePreviewPresenter>("PART_Viewport");
        var zoom = SelectWalk(preview).OfType<DrawingButton>().Single(b => ReferenceEquals(b.Command, preview.ZoomInCommand)); f.Click(zoom); f.Paint(); Assert.AreEqual(1.5d, preview.Scale);
        f.Pointer(viewport, PointerPhase.WheelChanged, 120); f.Paint(); Assert.IsTrue(preview.Scale > 1.5);
        preview.Rotation = 90; preview.FlipX = true; f.Paint(); Assert.IsTrue(((DrawingElement)viewport.Children[0]).RenderTransform.M12 < 0);
        preview.Scale = 8; f.Paint(); var middle = viewport.LayoutRect.Width / 2; var vertical = viewport.LayoutRect.Height / 2;
        viewport.OnPointerPressed(new PointerEventArgs(PointerPhase.Pressed, PointerDeviceType.Mouse) { X = middle, Y = vertical, Button = MouseButton.Left });
        viewport.OnPointerMoved(new PointerEventArgs(PointerPhase.Moved, PointerDeviceType.Mouse) { X = middle + 40, Y = vertical + 20 });
        viewport.OnPointerReleased(new PointerEventArgs(PointerPhase.Released, PointerDeviceType.Mouse) { X = middle + 40, Y = vertical + 20, Button = MouseButton.Left }); f.Paint(); Assert.AreEqual(new Point(40, 20), preview.Offset);
        preview.ResetCommand.Execute(null); f.Paint(); Assert.AreEqual(Point.Zero, preview.Offset); Assert.AreEqual(0, preview.Rotation);
        viewport.OnPointerPressed(new PointerEventArgs(PointerPhase.Pressed, PointerDeviceType.Mouse) { X = 4, Y = 4, Button = MouseButton.Left });
        viewport.OnPointerReleased(new PointerEventArgs(PointerPhase.Released, PointerDeviceType.Mouse) { X = 4, Y = 4, Button = MouseButton.Left }); f.Paint(); Assert.IsFalse(preview.IsOpen);
        page.Main.OpenPreview(); f.Paint();
        var old = viewport; preview.Template = null; f.Paint(); Assert.IsTrue(old.IsDisposed);
        page.Main.ClosePreview(); f.Scene.Content = null; Assert.IsNull(preview.PlacementTarget);
    }
    [TestMethod]
    public void ImageFailureFallbackAndCustomPlaceholderKeepBorrowedVisuals()
    {
        using var f = Fixture(); var image = new DrawingImageView { Source = AvatarImageExampleData.Missing, FallbackSource = AvatarImageExampleData.Portrait, SourceLoader = AvatarImageExampleData.Loader, Width = 240, Height = 160 };
        f.Scene.Content = image; f.Paint(); Assert.IsTrue(image.IsUsingFallback); Assert.AreEqual(DrawingImageLoadState.Ready, image.LoadState);
        image.FallbackSource = null; f.Paint(); Assert.AreEqual(DrawingImageLoadState.Failed, image.LoadState);
        var loader = new PendingImageLoader(); var dispatcher = new ImageTestDispatcher(); var placeholder = new DrawingTextBlock { Text = "自定义占位" };
        image.LoadDispatcher = dispatcher; image.Placeholder = placeholder; image.SourceLoader = loader; image.LoadAsynchronously = true; image.Source = AvatarImageExampleData.Landscape; f.Paint();
        Assert.AreEqual(DrawingImageLoadState.Loading, image.LoadState); var part = image.TemplateNameScope!.Get<DrawingImagePlaceholderPresenter>("PART_PlaceholderPresenter"); Assert.IsTrue(part.IsVisible); Assert.AreSame(placeholder, part.PresentedContent);
        loader.Completion.SetResult(AvatarImageExampleData.Loader.Load(AvatarImageExampleData.Landscape)); dispatcher.Pump(image.LoadTask); f.Paint(); Assert.AreEqual(DrawingImageLoadState.Ready, image.LoadState); Assert.IsFalse(part.IsVisible);
        image.Template = null; f.Paint(); Assert.IsFalse(placeholder.IsDisposed); Assert.IsNull(placeholder.VisualParent);
    }
    [TestMethod]
    public void ImagePreviewMotionFollowsGlobalPolicyAndRetiresWithoutRootingPages()
    {
        using var f = Fixture(); f.Scene.IsReducedMotionPreferred = false; var page = new RenderSampleImages(); f.Scene.Content = page; f.Paint(); page.Main.OpenPreview(); f.Paint();
        var preview = page.GroupPreview; var viewport = preview.TemplateNameScope!.Get<DrawingImagePreviewPresenter>("PART_Viewport"); var host = (DrawingElement)viewport.Children[0];
        preview.ZoomInCommand.Execute(null); f.Paint(); f.Scene.Animations.Tick(TimeSpan.FromMilliseconds(60)); f.Paint();
        Assert.IsTrue(host.RenderTransform.M11 > 1 && host.RenderTransform.M11 < preview.Scale, "Zoom should have an intermediate style frame.");
        f.Scene.AnimationsEnabled = false; f.Paint(); Assert.AreEqual(preview.Scale, host.RenderTransform.M11, 0.001);
        f.Scene.Content = null; Assert.IsFalse(preview.IsOpen); Assert.IsNull(preview.PlacementTarget); Assert.IsFalse(page.IsDisposed);
        f.Scene.Content = page; f.Paint(); Assert.IsTrue(page.Main.OpenPreview()); f.Paint(); Assert.IsTrue(preview.IsOpen);
        f.Scene.Content = null;
    }
    public static void RenderAvatarImageGallery(string directory)
    {
        Directory.CreateDirectory(directory); using var f = Fixture();
        foreach (var theme in new[] { ThemeVariant.Light, ThemeVariant.Dark })
        {
            f.Scene.RequestedThemeVariant = theme; f.Scene.Content = new DrawingScrollViewer { Content = new RenderSampleAvatars { Margin = new Thickness(24) } }; f.Paint(); f.Bitmap.Save(Path.Combine(directory, $"avatar-{theme}.png"));
            var images = new RenderSampleImages { Margin = new Thickness(24) }; f.Scene.Content = new DrawingScrollViewer { Content = images }; f.Paint(); f.Bitmap.Save(Path.Combine(directory, $"image-{theme}.png"));
            images.Main.OpenPreview(); f.Paint(); f.Bitmap.Save(Path.Combine(directory, $"preview-{theme}.png")); images.Main.ClosePreview();
        }
        foreach (var name in new[] { "avatar", "image" })
        {
            DrawingElement page = name == "avatar" ? new RenderSampleAvatars { Margin = new Thickness(24) } : new RenderSampleImages { Margin = new Thickness(24) };
            f.Scene.Content = new DrawingScrollViewer { Content = page }; f.Paint();
            for (var i = 0; i < 5; i++) f.Paint();
            var allocated = GC.GetAllocatedBytesForCurrentThread(); var watch = Stopwatch.StartNew();
            for (var i = 0; i < 30; i++) f.Paint(); watch.Stop();
            Console.WriteLine($"{name} GDI actual sample 1100x1400 @125%, full paint: {watch.Elapsed.TotalMilliseconds / 30:F2} ms/frame, {(GC.GetAllocatedBytesForCurrentThread() - allocated) / 30} B/frame");
        }
        var sample = new RenderSampleImages(); f.Scene.Content = new DrawingScrollViewer { Content = sample }; f.Paint();
        var stages = new Dictionary<string, double>();
        using (RenderPerformanceDiagnostics.Subscribe(s => stages[s.Stage] = stages.GetValueOrDefault(s.Stage) + s.Elapsed.TotalMilliseconds))
        {
            var first = Stopwatch.StartNew(); f.Click(sample.Main); first.Stop(); var pointer = first.Elapsed.TotalMilliseconds;
            first.Restart(); f.Paint(); first.Stop(); Console.WriteLine($"Image preview pointer+first open: {pointer:F2} ms, first full paint: {first.Elapsed.TotalMilliseconds:F2} ms");
        }
        foreach (var stage in stages.OrderByDescending(p => p.Value).Take(8)) Console.WriteLine($"  {stage.Key}: {stage.Value:F2} ms (nested diagnostic scopes)");
    }
    private static Rect AvatarBounds(IDrawingElement element)
    { var x = 0d; var y = 0d; for (var node = element; node is not null; node = node.VisualParent) { x += node.LayoutRect.X; y += node.LayoutRect.Y; } return new Rect(x, y, element.LayoutRect.Width, element.LayoutRect.Height); }
    private sealed class PendingImageLoader : IAsyncDrawingImageSourceLoader
    {
        public TaskCompletionSource<DrawingImage> Completion { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public DrawingImage Load(ImageSource source) => AvatarImageExampleData.Loader.Load(source);
        public Task<DrawingImage> LoadAsync(ImageSource source, CancellationToken token) => Completion.Task;
    }
    private sealed class ImageTestDispatcher : IMxuiDispatcher
    {
        private readonly int _thread = Environment.CurrentManagedThreadId;
        private readonly System.Collections.Concurrent.ConcurrentQueue<(Action Action, TaskCompletionSource<bool> Done)> _queue = new();
        public bool IsInvokeRequired => Environment.CurrentManagedThreadId != _thread;
        public void Invoke(Action action) => action();
        public Task InvokeAsync(Action action, CancellationToken cancellationToken = default)
        { var completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously); _queue.Enqueue((action, completion)); return completion.Task; }
        public Task<T> InvokeAsync<T>(Func<T> action, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<T> InvokeAsync<T>(Func<Task<T>> action, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public void Pump(Task task)
        {
            var watch = Stopwatch.StartNew();
            while (!task.IsCompleted)
            {
                if (_queue.TryDequeue(out var work)) { try { work.Action(); work.Done.SetResult(true); } catch (Exception error) { work.Done.SetException(error); throw; } }
                else Thread.Sleep(1);
                if (watch.Elapsed > TimeSpan.FromSeconds(5)) Assert.Fail("Image dispatcher did not complete.");
            }
            task.GetAwaiter().GetResult();
        }
    }
}
