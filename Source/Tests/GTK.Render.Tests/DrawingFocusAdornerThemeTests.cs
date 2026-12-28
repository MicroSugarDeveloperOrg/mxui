using System.Runtime.InteropServices;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.GTK.Rendering;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.RenderSample;

namespace MicroSugar.Mxui.ContractTests;

using Cairo = MicroSugar.Mxui.GTK.Native.Cairo.Drawing;

[TestClass]
public class DrawingFocusAdornerThemeTests
{
    [TestMethod]
    [DataRow(false, 1), DataRow(false, 2), DataRow(true, 1), DataRow(true, 2)]
    public void InsetThemeFocusKeepsStateBordersLayoutAndPointerInput(bool dark, int scale)
    {
        var info = new RenderSurfaceInfo(new Size(1100, 1400), 1100 * scale, 1400 * scale, scale, scale, 1);
        using var pixels = new Cairo.ImageSurface(Cairo.Format.Argb32, info.PixelWidth, info.PixelHeight);
        using var native = new Cairo.Context(pixels); native.Scale(scale, scale);
        using var scene = new DrawingScene(new RenderSampleApp())
            { Background = Brushes.White, RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light };
        var controls = new DrawingTemplatedControl[] {
            new DrawingToggleButton { Content = "Toggle", IsChecked = true },
            new DrawingCheckBox { Content = "Check", IsChecked = true },
            new DrawingRadioButton { Content = "Radio", IsChecked = true },
            // Switch (cefaa6dd) and SplitButton (4f96041a) use the outset Ant Design button focus
            // ring, covered by GalleryItemsReserveSpaceForAllFourFocusOutlineEdges, not this inset contract.
            new DrawingThumb(),
            new DrawingCalendarDayButton { Content = "20" },
            new DrawingTabHeader { Content = "Selected tab", IsChecked = true },
            new DrawingMenuItem { Header = "Menu", IsChecked = true },
            // Select owns separate editable/slot chrome; its current theme uses
            // focus-within feedback rather than PART_FocusAdorner (AntDesignSelectTests).
            new DrawingListBox { ItemsSource = new[] { "One", "Two" }, SelectedIndex = 1 },
            new DrawingDataGrid(), new DrawingExpander { Header = "Expand", IsExpanded = true },
            new DrawingColorSpectrum(),
            new DrawingSegmented { ItemsSource = new[] { "One", "Two" }, SelectedIndex = 1 }
        };
        foreach (var control in controls) { control.Width = 420; control.Height = 80; scene.Children.Add(control); }
        var renderer = scene.CreateRenderer(); renderer.Attach(new Surface(native, info)); renderer.Resize(info); scene.OnLoaded();
        var frame = 0;
        void Paint()
        {
            for (var i = 0; i < controls.Length; i++)
                controls[i].Arrange(new Rect(30 + i % 2 * 520, 30 + i / 2 * 160, 420, 80));
            renderer.Render(new(++frame, TimeSpan.FromMilliseconds(frame * 350), TimeSpan.FromMilliseconds(350)));
        }
        try
        {
            Paint(); Paint(); scene.OnGotFocus(EventArgs.Empty);
            foreach (var control in controls)
            {
                scene.OnPointerPressed(new(PointerPhase.Pressed, PointerDeviceType.Mouse) { X = 1090, Y = 1390, Button = MouseButton.Left });
                Paint();
                var adorner = control.TemplateNameScope!.Get<DrawingFocusAdorner>("PART_FocusAdorner");
                var border = control.BorderBrush; var thickness = control.BorderThickness;
                var layout = control.LayoutRect; var desired = control.DesiredSize;
                Assert.AreEqual(0d, adorner.Opacity, control.GetType().Name);
                scene.OnKeyDown(new(Key.Tab)); Assert.IsTrue(control.Focus()); Paint(); Paint();
                Assert.AreEqual(1d, adorner.Opacity, control.GetType().Name);
                Assert.AreSame(border, control.BorderBrush, "Keyboard focus must not override selected/error/state border colors.");
                Assert.AreEqual(thickness, control.BorderThickness);
                Assert.AreEqual(layout, control.LayoutRect); Assert.AreEqual(desired, control.DesiredSize);
                Assert.IsTrue(adorner.IsInset, control.GetType().Name); Assert.IsFalse(adorner.IsHitTestVisible); Assert.IsFalse(adorner.Focusable);
                Assert.AreEqual(0d, adorner.LocalInkBounds!.Value.Left);
                var bounds = DrawingSemanticTree.GetBounds(scene, adorner)!.Value;
                var expected = ((SolidColorBrush)adorner.BorderBrush!).Color;
                pixels.Flush();
                var found = false;
                var x = (int)((bounds.Left + adorner.Offset) * scale);
                var y = (int)((bounds.Top + bounds.Height / 2) * scale);
                for (var offset = -1; offset <= 2 * scale; offset++)
                {
                    var pixel = Marshal.ReadInt32(pixels.DataPtr, y * pixels.Stride + (x + offset) * 4);
                    // A one-DIP circular radio outline has partial pixel coverage at 1x.
                    found |= Math.Abs(((pixel >> 16) & 255) - expected.R) <= 24 &&
                        Math.Abs(((pixel >> 8) & 255) - expected.G) <= 24 && Math.Abs((pixel & 255) - expected.B) <= 24;
                }
                Assert.IsTrue(found, $"{control.GetType().Name} inset focus ink must survive clipping at {scale}x.");
                // Local/third-party template contributions win over the default theme trigger.
                adorner.IsVisible = false; Paint(); Assert.IsFalse(adorner.IsVisible);
                adorner.ClearValue(DrawingElement.IsVisibleProperty); Paint(); Assert.IsTrue(adorner.IsVisible);
                scene.OnLostFocus(EventArgs.Empty); Paint(); Assert.AreEqual(0d, adorner.Opacity);
                scene.OnGotFocus(EventArgs.Empty);
            }
        }
        finally { renderer.Detach(); foreach (var control in controls) control.Dispose(); scene.Children.Clear(); }
    }

    [TestMethod]
    public void StepsDecorationTracksCurrentItemWithoutReplacingItsStatusBorder()
    {
        var info = new RenderSurfaceInfo(new Size(1100, 1400), 1100, 1400, 1, 1);
        using var pixels = new Cairo.ImageSurface(Cairo.Format.Argb32, 1100, 1400);
        using var native = new Cairo.Context(pixels);
        using var scene = new DrawingScene(new RenderSampleApp()) { Background = Brushes.White };
        using var steps = new DrawingSteps { ItemsSource = new[] { "One", "Two", "Three" }, IsNavigationEnabled = true, IsResponsive = false };
        scene.Children.Add(steps);
        var renderer = scene.CreateRenderer(); renderer.Attach(new Surface(native, info)); renderer.Resize(info); scene.OnLoaded();
        var frame = 0;
        void Paint() { steps.Arrange(new Rect(24, 24, 900, 160)); renderer.Render(new(++frame, TimeSpan.FromMilliseconds(frame * 350), TimeSpan.FromMilliseconds(350))); }
        try
        {
            Paint(); Paint(); scene.OnGotFocus(EventArgs.Empty); Assert.IsTrue(steps.Focus()); Paint();
            var items = steps.TemplateNameScope!.Get<DrawingStepsPresenter>("PART_ItemsPresenter").Containers;
            Assert.AreEqual(3, items.Count);
            foreach (var item in items) item.BorderBrush = Brushes.Gold;
            for (var index = 0; index < 3; index++)
            {
                steps.CurrentIndex = index; Paint(); Paint();
                for (var other = 0; other < items.Count; other++)
                {
                    var adorner = items[other].TemplateNameScope!.Get<DrawingFocusAdorner>("PART_FocusAdorner");
                    Assert.AreEqual(index == other ? 1d : 0d, adorner.Opacity);
                    Assert.AreSame(Brushes.Gold, items[other].BorderBrush);
                }
            }
            scene.Resources["antd.focus"] = Brushes.Green; Paint();
            Assert.AreSame(Brushes.Green, items[2].TemplateNameScope!.Get<DrawingFocusAdorner>("PART_FocusAdorner").BorderBrush);
            scene.OnKeyDown(new(Key.Home)); Paint(); Assert.AreEqual(0, steps.CurrentIndex);
            Assert.AreEqual(1d, items[0].TemplateNameScope!.Get<DrawingFocusAdorner>("PART_FocusAdorner").Opacity);
            scene.OnLostFocus(EventArgs.Empty); Paint();
            Assert.IsTrue(items.All(item => item.TemplateNameScope!.Get<DrawingFocusAdorner>("PART_FocusAdorner").Opacity == 0));
        }
        finally { renderer.Detach(); steps.Dispose(); scene.Children.Clear(); }
    }

    [TestMethod]
    public void InsetAdornerReservesNoExternalDamageAndTinyBoundsRemainDrawable()
    {
        using var target = new Cairo.ImageSurface(Cairo.Format.Argb32, 20, 20);
        using var native = new Cairo.Context(target);
        using var session = new GtkDrawingSession(native, new RenderSurfaceInfo(new Size(20, 20), 20, 20, 1, 1), () => { });
        using var adorner = new DrawingFocusAdorner { BorderBrush = Brushes.Blue, BorderThickness = 2, Offset = 1 };
        adorner.Arrange(new Rect(0, 0, 10, 10)); Assert.AreEqual(-3d, adorner.LocalInkBounds!.Value.X);
        adorner.IsInset = true; Assert.AreEqual(new Rect(0, 0, 10, 10), adorner.LocalInkBounds);
        adorner.Draw(session.Context); adorner.Arrange(new Rect(0, 0, 1, 1)); adorner.Draw(session.Context);
        Assert.AreEqual(Cairo.Status.Success, native.Status);
    }

    private sealed class Surface(Cairo.Context native, RenderSurfaceInfo info) : IRenderSurface, IDrawingSurfaceFeature
    {
        private readonly object _layouts = new();
        public bool IsAvailable => true;
        public RenderSurfaceInfo Info => info;
        public TFeature? GetFeature<TFeature>() where TFeature : class, IRenderSurfaceFeature => this as TFeature;
        public IDrawingSession BeginDraw() => new GtkDrawingSession(native, info, _layouts, () => { });
    }
}
