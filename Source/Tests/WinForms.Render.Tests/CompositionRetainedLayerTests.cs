using System.Drawing;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Composition;
using MicroSugar.Mxui.WinForms.Rendering;
using Colors = MicroSugar.Mxui.Media.Colors;

namespace MicroSugar.Mxui.WinForms.Render.Tests;

[TestClass]
public sealed class CompositionRetainedLayerTests
{
    [TestMethod]
    [DataRow(SecondEngine.On)]
    public void NestedClipAndGroupOpacityPreservePaintOrderAndRetainedContent(bool skia)
    {
        using var bitmap = new Bitmap(120, 80); using var graphics = Graphics.FromImage(bitmap);
        using var scene = new DrawingScene(null) { Background = MicroSugar.Mxui.Media.Brushes.White };
        using var owner = new DrawingPanel { Width = 120, Height = 80, IsHitTestVisible = false }; scene.Children.Add(owner);
        var info = new RenderSurfaceInfo(new MicroSugar.Mxui.Size(120, 80), 120, 80, 1, 1, 1);
        var renderer = scene.CreateRenderer(); if (skia) renderer = renderer.UseSecondEngine();
        renderer.Attach(new Surface(graphics, info)); renderer.Resize(info);
        scene.Arrange(new Rect(0, 0, 120, 80)); owner.Arrange(new Rect(0, 0, 120, 80));
        try
        {
            var compositor = scene.Compositor!;
            var layer = compositor.CreateLayerVisual(); layer.Opacity = .5; layer.OffsetX = 5; layer.Clip = new Rect(0, 0, 30, 20);
            var red = compositor.CreateSurfaceVisual(); var blue = compositor.CreateSurfaceVisual();
            var redContent = compositor.CreateDrawingSurface(); var blueContent = compositor.CreateDrawingSurface();
            using (var recording = new WinFormsDrawingSession(graphics, info, new object(), () => { }))
            {
                redContent.SetContent(CompositionCommandList.Record(recording.Context, c => c.FillRectangle(new Rect(0, 0, 40, 20), Colors.Red)));
                blueContent.SetContent(CompositionCommandList.Record(recording.Context, c => c.FillRectangle(new Rect(10, 0, 40, 20), Colors.Blue)));
            }
            Assert.IsNotNull(redContent.Content); Assert.IsNotNull(blueContent.Content);
            red.Surface = redContent; blue.Surface = blueContent; layer.Children.Add(red); layer.Children.Add(blue);
            DrawingComposition.SetChildVisual(owner, layer);
            graphics.Clear(Color.White); renderer.Render(new(1, TimeSpan.Zero, TimeSpan.Zero));
            Assert.AreEqual(255, bitmap.GetPixel(6, 10).R);
            Assert.AreEqual(128, bitmap.GetPixel(6, 10).B, 2, $"owner={owner.LayoutRect}, attached={DrawingComposition.TryGetElementVisual(owner)?.Children.Count}, commands={redContent.Content.CommandCount}");
            Assert.AreEqual(128, bitmap.GetPixel(25, 10).R, 2, "Overlapping children must be flattened before group opacity.");
            Assert.AreEqual(255, bitmap.GetPixel(25, 10).B);
            Assert.AreEqual(Color.White.ToArgb(), bitmap.GetPixel(36, 10).ToArgb());
            var before = compositor.Commit().Visuals.Single(v => v.Id == red.Id);
            layer.OffsetX = 10; layer.Clip = new Rect(0, 0, 25, 20);
            var after = compositor.Commit().Visuals.Single(v => v.Id == red.Id);
            Assert.AreSame(before.Content, after.Content); Assert.AreEqual(before.DrawingContentVersion, after.DrawingContentVersion);
            Assert.AreEqual(before.DrawingSurfaceId, after.DrawingSurfaceId);
            graphics.Clear(Color.White); renderer.Render(new(2, TimeSpan.Zero, TimeSpan.Zero));
            Assert.AreEqual(Color.White.ToArgb(), bitmap.GetPixel(6, 10).ToArgb());
            Assert.AreEqual(Color.White.ToArgb(), bitmap.GetPixel(36, 10).ToArgb());
            redContent.Dispose();
            var released = compositor.Commit().Visuals.Single(v => v.Id == red.Id);
            Assert.IsNull(released.DrawingSurfaceId); Assert.IsNull(released.Content);
        }
        finally { renderer.Detach(); }
    }
    private sealed class Surface(Graphics graphics, RenderSurfaceInfo info) : IRenderSurface, IDrawingSurfaceFeature
    {
        private readonly object _layoutOwner = new();
        public bool IsAvailable => true; public RenderSurfaceInfo Info => info;
        public T? GetFeature<T>() where T : class, IRenderSurfaceFeature => this as T;
        public IDrawingSession BeginDraw() => new WinFormsDrawingSession(graphics, info, _layoutOwner, () => { });
    }
}
