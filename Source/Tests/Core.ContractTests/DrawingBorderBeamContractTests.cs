using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>Border beam: loop, ring mask, parameters, corner priority, frame-work gates and content ownership.</summary>
[TestClass]
public sealed class DrawingBorderBeamContractTests
{
    private const int Width = 360, Height = 240, Origin = 20;

    [TestMethod]
    public void BeamLoopsLinearlyBothWaysWithoutChangingLayout()
    {
        TestSnapshots.Capture(1100, 1000, drawing =>
        {
            using var host = new Host(drawing);
            var (beam, effect) = (host.Beam, host.Effect);
            Assert.AreEqual((1, 6d, 100d, 1d), (beam.Count, beam.Duration.TotalSeconds, beam.BeamSize, beam.LineWidth));
            Assert.IsTrue(effect.IsAnimating && !effect.IsHitTestVisible);
            Assert.AreSame(beam, host.Content.LogicalParent);
            var layout = host.Content.LayoutRect;
            var phase = effect.Progress;
            host.Paint(1500);
            Assert.AreEqual((phase + .25) % 1, effect.Progress, 1e-6);
            Assert.AreEqual(layout, host.Content.LayoutRect);
            host.Paint(6000);
            Assert.AreEqual((phase + .25) % 1, effect.Progress, 1e-6, "A whole loop returns to the same phase.");
            beam.IsReversed = true;
            host.Paint(1500);
            Assert.AreEqual(phase, effect.Progress, 1e-6);
        });
    }

    [TestMethod]
    public void BeamPaintsOnlyTheRingUnlessGlowIsRequested()
    {
        TestSnapshots.Capture(1100, 1000, drawing =>
        {
            using var host = new Host(drawing);
            var sharp = Pixels(host.Effect);
            Assert.IsTrue(Visible(sharp) > 20);
            for (var y = 16; y < 164; y++)
                for (var x = 16; x < 284; x++)
                    Assert.AreEqual(0, Alpha(sharp, x, y), $"The beam painted the content at {x},{y}.");
            Assert.AreEqual(0, Alpha(sharp, 0, 0), "The rounded corner excludes the outside corner.");
            host.Beam.GlowRadius = 14;
            host.Paint();
            Assert.IsTrue(Visible(Pixels(host.Effect)) > Visible(sharp) * 2);
            host.Beam.GlowRadius = 0;
            host.Paint();
            CollectionAssert.AreEqual(sharp, Pixels(host.Effect));
            host.Beam.Count = 3;
            host.Paint();
            Assert.IsTrue(Visible(Pixels(host.Effect)) > Visible(sharp) * 1.5);
        });
    }

    [TestMethod]
    public void OutsetFollowsTheBorderAndInvalidParametersAreIgnored()
    {
        TestSnapshots.Capture(1100, 1000, drawing =>
        {
            using var host = new Host(drawing);
            var beam = host.Beam;
            beam.Outset = 5;
            host.Paint();
            Assert.AreEqual(-5, host.Effect.LocalInkBounds!.Value.Left);
            beam.Outset = null;
            host.Content.BorderThickness = 2;
            host.Paint();
            Assert.AreEqual(-2, host.Effect.LocalInkBounds!.Value.Left);
            beam.Count = 3;
            beam.Duration = TimeSpan.FromSeconds(12);
            beam.BeamSize = 56;
            beam.Count = 0;
            beam.Duration = TimeSpan.Zero;
            beam.BeamSize = double.NaN;
            beam.Outset = double.PositiveInfinity;
            Assert.AreEqual((3, 12d, 56d, (double?)null), (beam.Count, beam.Duration.TotalSeconds, beam.BeamSize, beam.Outset));
        });
    }

    [TestMethod]
    public void LocalCornerRadiusWinsOverStyleAndStyleOverContent()
    {
        TestSnapshots.Capture(1100, 1000, drawing =>
        {
            using var host = new Host(drawing);
            var beam = host.Beam;
            beam.BeamSize = 20;
            host.Paint((1 - host.Effect.Progress) * beam.Duration.TotalMilliseconds);
            bool Square() => Alpha(Pixels(host.Effect), 5, 0) > 0;
            beam.SetStyleValue(DrawingElement.CornerRadiusProperty, new CornerRadius(0));
            Assert.IsTrue(Square());
            beam.SetStyleValue(DrawingElement.CornerRadiusProperty, new CornerRadius(50));
            Assert.IsFalse(Square());
            beam.CornerRadius = new CornerRadius(0);
            Assert.IsTrue(Square());
            beam.ClearValue(DrawingElement.CornerRadiusProperty);
            Assert.IsFalse(Square());
        });
    }

    [TestMethod]
    public void EveryGateReleasesFrameWorkAndRestoresIt()
    {
        TestSnapshots.Capture(1100, 1000, drawing =>
        {
            using var host = new Host(drawing);
            var (beam, effect) = (host.Beam, host.Effect);
            void Stopped(string reason) => Assert.IsFalse(effect.IsAnimating, reason);
            void Running(string reason) => Assert.IsTrue(effect.IsAnimating, reason);

            host.App.DrawingAnimationsEnabled = false;
            Stopped("Application gate.");
            Assert.AreEqual(0, Visible(Pixels(effect)), "A stopped decoration is hidden.");
            var phase = effect.Progress;
            host.Paint(1000);
            Assert.AreEqual(phase, effect.Progress);
            host.App.DrawingAnimationsEnabled = true;
            Running("Application gate reopened.");
            host.Scene.IsReducedMotionPreferred = true;
            Stopped("Reduced motion.");
            host.App.DrawingAnimationsEnabled = false;
            host.App.DrawingAnimationsEnabled = true;
            Stopped("The application gate does not override reduced motion.");
            host.Scene.IsReducedMotionPreferred = false;
            Running("Reduced motion ended.");

            beam.IsBeamVisible = false;
            Stopped("Beam hidden.");
            beam.IsBeamVisible = true;
            beam.LineWidth = 0;
            Stopped("Zero width.");
            beam.LineWidth = 1;
            beam.BeamBrush = Brushes.Transparent;
            Stopped("Transparent palette.");
            beam.BeamBrush = null;
            beam.IsVisible = false;
            Stopped("Control hidden.");
            beam.IsVisible = true;
            host.Paint();
            Running("Control shown.");
            host.Scene.OnUnloaded();
            Stopped("Scene unloaded.");
            host.Scene.OnLoaded();
            host.Paint();
            Running("Scene reloaded.");
            effect.ReleaseDrawingResources();
            Stopped("Resources released.");
            host.Paint();
            Running("Resources recreated.");
            effect.Draw(new NoCapabilities());
            Stopped("The backend cannot draw the beam.");
            effect.ReleaseDrawingResources();
            host.Paint();
            Running("New resources restore the beam.");

            beam.Content = null;
            Stopped("No content.");
            Assert.IsFalse(host.Content.IsDisposed);
            beam.Content = host.Content;
            host.Paint();
            Running("Content restored.");
            host.Scene.Children.Remove(beam);
            Stopped("Detached.");
            host.Scene.Children.Add(beam);
            host.Paint();
            Assert.IsTrue(host.Effect.IsAnimating, "Reattached.");
        });
    }

    [TestMethod]
    public void BeamPassesInputToItsContentAndNeverOwnsIt()
    {
        TestSnapshots.Capture(1100, 1000, drawing =>
        {
            using var host = new Host(drawing);
            using var button = new DrawingButton { Content = "Click", Width = 300, Height = 180 };
            host.Beam.Content = button;
            host.Paint();
            Assert.IsTrue(!host.Content.IsDisposed && host.Content.VisualParent is null);
            var clicks = 0;
            button.Click += (_, _) => clicks++;
            host.Click(button);
            Assert.AreEqual(1, clicks);
            var effect = host.Effect;
            host.Beam.Template = new DrawingControlTemplate(_ => new DrawingContentPresenter(), context => context.PresentContent((DrawingContentPresenter)context.Root));
            host.Paint();
            Assert.IsTrue(effect.IsDisposed && !effect.IsAnimating);
            Assert.IsFalse(button.IsDisposed);
            Assert.AreSame(host.Beam, button.LogicalParent);
        });
    }

    private static byte[] Pixels(AntDesignBorderBeamEffect effect)
    {
        return TestSnapshots.Capture(Width, Height, ctx =>
        {
            ctx.ConcatTransform(DrawingTransform.Translation(Origin, Origin));
            effect.Draw(ctx);
        }).CopyRgba32Pixels();
    }

    private static int Alpha(byte[] pixels, int x, int y) => pixels[((y + Origin) * Width + x + Origin) * 4 + 3];

    private static int Visible(byte[] pixels)
    {
        var count = 0;
        for (var index = 3; index < pixels.Length; index += 4) if (pixels[index] > 0) count++;
        return count;
    }

    private sealed class Host : IDisposable
    {
        private readonly ThemedSceneHarness _host;
        internal DrawingBorder Content { get; } = new()
        {
            Width = 300, Height = 180, CornerRadius = new CornerRadius(12), BorderThickness = 1, BorderBrush = Brushes.Gray, Background = Brushes.White,
        };
        internal DrawingBorderBeam Beam { get; }
        internal DrawingScene Scene => _host.Scene;
        internal MxuiApplication App => _host.App;
        internal AntDesignBorderBeamEffect Effect => Beam.TemplateNameScope!.Get<AntDesignBorderBeamEffect>("PART_Beam");

        internal Host(IDrawingContext drawing)
        {
            _host = new(drawing);
            Beam = new DrawingBorderBeam { Content = Content, Width = 300, Height = 180, Margin = new Thickness(24), Outset = 0 };
            Scene.Children.Add(Beam);
            Paint();
        }

        internal void Paint(double milliseconds = 0) => _host.Paint(milliseconds);
        internal void Click(DrawingElement target) => _host.Click(target);
        public void Dispose() { Beam.Dispose(); Content.Dispose(); _host.Dispose(); }
    }

    private sealed class NoCapabilities : IDrawingContext
    {
        public IDrawingState Save() => new State();
        public void ConcatTransform(DrawingTransform transform) { }
        public void ClipRectangle(Rect bounds) { }
        public void FillPath(IDrawingPath path, Color color, DrawingFillRule fillRule = DrawingFillRule.NonZero) { }
        public void StrokePath(IDrawingPath path, Color color, double width = 1) { }
        public void FillRectangle(Rect bounds, Color color) { }
        public void FillEllipse(Rect bounds, Color color) { }
        public void DrawLine(Point start, Point end, Color color, double width = 1) { }
        private sealed class State : IDrawingState { public void Dispose() { } }
    }
}
