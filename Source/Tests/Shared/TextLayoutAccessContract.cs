using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Typography;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>Every drawing backend must shape text and answer font coverage at any time on the UI thread.
/// The caller mounts <see cref="Probe"/> in a scene and renders frames with its own host.</summary>
internal static class TextLayoutAccessContract
{
    internal static readonly TextLayoutRequest Request = new("Mxui 文字", FontDescriptor.Default);

    /// <summary>VisualRoot is null in a scene that is not loaded, for example during an offscreen render.</summary>
    internal static DrawingScene? SceneOf(IDrawingElement element)
    {
        for (IDrawingElement? current = element; current is not null; current = current.VisualParent)
            if (current is DrawingScene scene) return scene;
        return null;
    }

    internal sealed class Probe : DrawingElement
    {
        internal readonly List<string> Checked = new();
        internal string Stage = "measure";
        /// <summary>False for browser backends: they do not expose the resolved font face, and must say so explicitly.</summary>
        internal bool ReportsGlyphs = true;
        /// <summary>Whether the backend can tell which glyphs a font has. The standalone GDI+ backend cannot.</summary>
        internal bool ReportsCoverage { get; init; } = true;
        internal TextLayout? Kept;

        protected override Size MeasureOverride(Size available)
        {
            if (SceneOf(this) is { } scene && scene.TryGetTextLayoutProvider(out _)) VerifyProvider(scene, Stage);
            return new Size(120, 40);
        }

        protected override void OnDraw(IDrawingContext context)
        {
            var scene = SceneOf(this)!;
            VerifyProvider(scene, "draw");
            Assert.IsTrue(scene.TryGetTextLayoutProvider(out var provider));
            Assert.IsTrue(scene.TryGetTextLayoutProvider(out var again));
            Assert.AreSame(provider, again, "A painting context must not allocate a provider for every request.");
            // A layout from the scene is owned by the context that is painting.
            using (var layout = provider!.CreateTextLayout(Request))
                ((ITextLayoutContext)context).DrawTextLayout(layout, Point.Zero, Colors.Black);
            using (var direct = ((ITextLayoutContext)context).CreateTextLayout(Request))
            {
                Assert.IsTrue(direct.IsCurrent);
                VerifyGeometry(direct);
            }
            Kept?.Dispose();
            Kept = provider.CreateTextLayout(Request);
        }

        internal void VerifyProvider(DrawingScene scene, string stage)
        {
            Assert.IsTrue(scene.TryGetTextLayoutProvider(out var provider), stage);
            using var layout = provider!.CreateTextLayout(Request);
            Assert.IsTrue(layout.Metrics.Size.Width > 0, stage);
            Assert.IsTrue(layout.IsCurrent, stage);
            VerifyGeometry(layout);
            var coverage = provider.GetFontCoverage();
            if (!ReportsCoverage)
            {
                Assert.IsNull(coverage, stage); Checked.Add(stage);
                return;
            }
            Assert.IsNotNull(coverage, stage);
            var expected = ReportsGlyphs ? FontLookupStatus.Found : FontLookupStatus.Unavailable;
            Assert.AreEqual(expected, coverage.GetGlyph(FontDescriptor.Default, 'M', out var glyph), stage);
            Assert.AreEqual(ReportsGlyphs, glyph != 0, stage);
            Assert.AreEqual(expected, coverage.MatchCharacter(FontDescriptor.Default, 'M', out var match), stage);
            Assert.AreEqual(ReportsGlyphs, match is not null, stage);
            Checked.Add(stage);
        }

        private static void VerifyGeometry(TextLayout layout)
        {
            Assert.IsTrue(layout.TryGetGeometry(out var geometry));
            Assert.IsTrue(geometry!.HitTestTextRange(0, 1).Any(rect => rect.Width > 0));
        }
    }

    /// <remarks><c>render</c>: Renders one frame synchronously.</remarks>
    internal static void VerifyMounted(DrawingScene scene, Probe probe, Action render)
    {
        render();
        CollectionAssert.Contains(probe.Checked, "draw");

        // Between frames.
        probe.Checked.Clear();
        probe.VerifyProvider(scene, "idle");
        var idle = CreateLayout(scene);
        Assert.IsNotNull(probe.Kept);
        Assert.IsTrue(probe.Kept.IsCurrent, "A layout from the previous frame stays current while the surface is unchanged.");

        // Inside a frame, before painting, and in the layout that the frame runs.
        using var callback = scene.RequestAnimationFrame(_ =>
        {
            probe.VerifyProvider(scene, "animation frame");
            probe.Stage = "frame measure";
            probe.InvalidateMeasure();
        });
        probe.InvalidateVisual();
        render();
        CollectionAssert.IsSubsetOf(new[] { "idle", "animation frame", "frame measure", "draw" }, probe.Checked);
        Assert.IsTrue(idle.IsCurrent);
        idle.Dispose();
        Assert.IsFalse(idle.IsCurrent);
    }

    internal static TextLayout CreateLayout(DrawingScene scene)
    {
        Assert.IsTrue(scene.TryGetTextLayoutProvider(out var provider));
        return provider!.CreateTextLayout(Request);
    }
}
