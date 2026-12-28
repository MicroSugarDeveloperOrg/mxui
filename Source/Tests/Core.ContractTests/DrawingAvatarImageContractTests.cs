using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingAvatarImageContractTests
{
    [TestMethod]
    public void ImageColorAdjustmentsCacheImmutablePixelsAndKeepAlpha()
    {
        var original = DrawingImage.FromRgba32(2, 1, new byte[] { 30, 100, 220, 128, 255, 20, 0, 255 });
        Assert.AreSame(original, new DrawingImageColorAdjustment().Apply(original));
        var invert = new DrawingImageColorAdjustment(invert: 1); var adjusted = invert.Apply(original);
        CollectionAssert.AreEqual(new byte[] { 225, 155, 35, 128, 0, 235, 255, 255 }, adjusted.CopyRgba32Pixels());
        Assert.AreSame(adjusted, invert.Apply(original));
        CollectionAssert.AreEqual(new byte[] { 30, 100, 220, 128, 255, 20, 0, 255 }, original.CopyRgba32Pixels());
        var gray = new DrawingImageColorAdjustment(grayscale: 1).Apply(original).CopyRgba32Pixels();
        Assert.AreEqual(gray[0], gray[1]); Assert.AreEqual(gray[1], gray[2]); Assert.AreEqual((byte)128, gray[3]);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new DrawingImageColorAdjustment(brightness: double.NaN));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new DrawingImageColorAdjustment(sepia: 1.1));
        var image = new DrawingImageView { IsPreviewEnabled = true, Source = Good, IsGenerating = true, LoadingProgress = 35 };
        Assert.IsFalse(image.OpenPreviewCommand.CanExecute(null));
        image.LoadingProgress = 100; Assert.IsTrue(image.IsGenerating, "Progress does not fabricate generation completion.");
    }
    private static readonly ImageSource Good = ImageSource.FromAsset("good");
    private static readonly ImageSource Bad = ImageSource.FromAsset("bad");
    [TestMethod]
    public void ImageFallbackCachesFailureRetainsSourceAndPreservesStrictMode()
    {
        var loader = new Loader(); var image = new DrawingImageView { Source = Bad, FallbackSource = Good, SourceLoader = loader };
        var changes = new List<string?>(); image.PropertyChanged += (_, e) => changes.Add(e.PropertyName);
        image.Measure(100, 100); Assert.AreEqual(DrawingImageLoadState.Ready, image.LoadState); Assert.IsTrue(image.IsUsingFallback); Assert.AreSame(Bad, image.Source);
        Assert.IsTrue(changes.Contains(nameof(DrawingImageView.LoadState))); Assert.AreEqual(2, loader.Calls);
        image.InvalidateMeasure(); image.Measure(100, 100); Assert.AreEqual(2, loader.Calls);
        image.FallbackSource = Bad; image.IsFaultTolerant = true; image.Measure(100, 100); Assert.AreEqual(DrawingImageLoadState.Failed, image.LoadState);
        var calls = loader.Calls; image.InvalidateMeasure(); image.Measure(100, 100); Assert.AreEqual(calls, loader.Calls);
        image.IsFaultTolerant = false; image.InvalidateMeasure(); image.Measure(100, 100); Assert.AreEqual(calls, loader.Calls, "Withdrawing a theme policy must not retry an already handled failure.");
        var strict = new DrawingImageView { Source = Bad, SourceLoader = loader }; Assert.ThrowsExactly<IOException>(() => strict.Measure(100, 100));
        image.Source = Good; image.Measure(100, 100); Assert.IsFalse(image.IsUsingFallback); Assert.AreEqual(DrawingImageLoadState.Ready, image.LoadState);
    }
    [TestMethod]
    public Task AsyncFallbackAndCancelledSourceUseTheCurrentRequest() => DrawingUiThreadTest.Run(async dispatcher =>
    {
        var loader = new AsyncLoader(); var image = new DrawingImageView { Source = Bad, FallbackSource = Good, SourceLoader = loader, LoadAsynchronously = true, LoadDispatcher = dispatcher };
        image.Measure(100, 100); Assert.AreEqual(DrawingImageLoadState.Loading, image.LoadState); await image.LoadTask;
        image.Measure(100, 100); await image.LoadTask; image.Measure(100, 100);
        Assert.AreEqual(DrawingImageLoadState.Ready, image.LoadState); Assert.IsTrue(image.IsUsingFallback);
        image.Source = ImageSource.FromAsset("slow"); image.Measure(100, 100); var old = image.LoadTask;
        image.Source = Good; image.Measure(100, 100); await image.LoadTask; await old;
        Assert.AreEqual(DrawingImageLoadState.Ready, image.LoadState); Assert.IsFalse(image.IsUsingFallback);
    });
    [TestMethod]
    public void AvatarWorksWithIndependentImageAndContentTemplates()
    {
        DrawingAvatarImagePresenter? part = null; var avatar = new DrawingAvatar { Source = Good, SourceLoader = new Loader(), Content = "USER",
            Template = new DrawingControlTemplate(_ => part = new DrawingAvatarImagePresenter(), c => c.RegisterName("PART_ImagePresenter", c.Root)) };
        part!.Measure(40, 40); Assert.IsTrue(avatar.HasImage);
        avatar.Source = Bad; part.Measure(40, 40); Assert.IsFalse(avatar.HasImage); Assert.IsTrue(avatar.HasFallback);
        var icon = new DrawingTextBlock { Text = "★" }; DrawingContentPresenter? content = null;
        avatar.Icon = icon; avatar.Template = new DrawingControlTemplate(_ => content = new DrawingContentPresenter(), c => c.RegisterName("PART_ContentPresenter", c.Root));
        Assert.AreSame(icon, content!.PresentedContent); avatar.Icon = null; Assert.IsFalse(icon.IsDisposed); Assert.IsNull(icon.LogicalParent);
        Assert.AreEqual("USER", ((DrawingTextBlock)content.PresentedContent!).Text);
    }
    [TestMethod]
    public void PreviewGroupsObserveModelsCollectionsSelectionAndBuiltinCommands()
    {
        using var scene = new DrawingScene(null); scene.OnLoaded();
        var first = new Model("first", Good); var second = new Model("second", ImageSource.FromAsset("second"));
        var items = new ObservableCollection<Model> { first, second }; var preview = MakePreview(items);
        var view = new DrawingImageView { Source = Good, SourceLoader = new Loader(), IsPreviewEnabled = true, Preview = preview }; scene.Content = view;
        Assert.IsTrue(view.OpenPreview()); Assert.IsTrue(view.IsPreviewOpen); Assert.IsTrue(preview.NextCommand.CanExecute(null));
        preview.NextCommand.Execute(null); Assert.AreEqual(1, preview.SelectedIndex); Assert.IsFalse(preview.NextCommand.CanExecute(null));
        preview.ZoomInCommand.Execute(null); Assert.AreEqual(1.5d, preview.Scale); preview.RotateRightCommand.Execute(null); Assert.AreEqual(90, preview.Rotation);
        preview.FlipHorizontalCommand.Execute(null); Assert.IsTrue(preview.FlipX); preview.ResetCommand.Execute(null); Assert.AreEqual(1d, preview.Scale); Assert.IsFalse(preview.FlipX);
        second.Name = "updated"; Assert.IsTrue(preview.Caption.Contains("updated")); items.Insert(0, new Model("new", Good)); Assert.AreEqual(2, preview.SelectedIndex);
        items.Remove(second); Assert.AreEqual(1, preview.SelectedIndex); Assert.AreEqual(2, preview.Entries.Count);
        preview.CloseImmediately(); Assert.IsFalse(view.IsPreviewOpen); Assert.IsFalse(preview.ZoomInCommand.CanExecute(null));
        Assert.IsTrue(view.OpenPreview()); items.Clear(); Assert.IsFalse(preview.IsOpen); Assert.IsFalse(view.IsPreviewOpen);
    }
    [TestMethod]
    public void PreviewCommandGuardAndTemplateRetirementPreserveBorrowedPlaceholder()
    {
        using var scene = new DrawingScene(null); scene.OnLoaded(); var allow = false; var count = 0;
        var placeholder = new DrawingTextBlock { Text = "Loading" }; var preview = MakePreview(new[] { new Model("first", Good) });
        var view = new DrawingImageView { Source = Good, SourceLoader = new Loader(), IsPreviewEnabled = true, Preview = preview, Placeholder = placeholder,
            PreviewOpeningCommand = new Command(() => count++, () => allow), Template = new DrawingControlTemplate(_ => new DrawingImagePlaceholderPresenter(), c => c.RegisterName("PART_PlaceholderPresenter", c.Root)) };
        scene.Content = view; Assert.IsFalse(view.OpenPreview()); allow = true; Assert.IsTrue(view.OpenPreview()); Assert.AreEqual(1, count);
        var old = view.TemplateRoot!; view.Template = null; Assert.IsTrue(old.IsDisposed); Assert.IsFalse(preview.IsOpen); Assert.IsFalse(placeholder.IsDisposed); Assert.IsNull(placeholder.VisualParent);
        scene.Content = null; Assert.IsNull(preview.PlacementTarget);
    }
    [TestMethod]
    public void RetainedGroupAndModelsDoNotRootUnmountedThumbnail()
    {
        using var scene = new DrawingScene(null); scene.OnLoaded(); var items = new ObservableCollection<Model> { new("first", Good) }; var preview = MakePreview(items);
        var reference = Abandon(scene, preview);
        for (var i = 0; i < 5; i++) { GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect(); }
        Assert.IsFalse(reference.IsAlive); Assert.IsNull(preview.PlacementTarget); items[0].Name = "still live"; GC.KeepAlive(preview); GC.KeepAlive(items);
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference Abandon(DrawingScene scene, DrawingImagePreview preview)
    { var view = new DrawingImageView { Source = Good, SourceLoader = new Loader(), IsPreviewEnabled = true, Preview = preview }; scene.Content = view; Assert.IsTrue(view.OpenPreview()); scene.Content = null; return new WeakReference(view); }
    private static DrawingImagePreview MakePreview(IEnumerable<Model> items) => new()
    {
        SourceLoader = new Loader(), ItemsSource = items, SourceSelector = static item => ((Model)item!).Source, AlternativeTextSelector = static item => ((Model)item!).Name,
        Template = new DrawingControlTemplate(_ => new DrawingImagePreviewPresenter(), c => c.RegisterName("PART_Viewport", c.Root))
    };
    private sealed class Model(string name, ImageSource source) : INotifyPropertyChanged
    {
        private string _name = name; public ImageSource Source { get; } = source;
        public string Name { get => _name; set { _name = value; PropertyChanged?.Invoke(this, new(nameof(Name))); } }
        public event PropertyChangedEventHandler? PropertyChanged;
    }
    private class Loader : IDrawingImageSourceLoader
    {
        public int Calls;
        public DrawingImage Load(ImageSource source)
        { Calls++; if (source == Bad) throw new IOException("missing"); return DrawingImage.FromRgba32(2, 2, new byte[16]); }
    }
    private sealed class AsyncLoader : Loader, IAsyncDrawingImageSourceLoader
    { public async Task<DrawingImage> LoadAsync(ImageSource source, CancellationToken token) { await Task.Delay(10, token); return Load(source); } }
}
