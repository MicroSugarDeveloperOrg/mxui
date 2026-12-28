using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Composition;

namespace MicroSugar.Mxui.ContractTests;

public sealed partial class DrawingSubtreeSnapshotTests
{
    internal sealed class BatchFeature(Host host) : Feature(host), IRenderSurfaceIndependentCompositionContentFeature, IRenderSurfaceIndependentCompositionActivationFeature
    {
        public IIndependentCompositionAnimation StartAnimationGroup(IIndependentCompositionLayer root, IndependentCompositionAnimationGroup group, IReadOnlyList<IndependentCompositionInitialValue> values)
        { foreach (var value in values) value.Layer.SetValue(value.Property, value.Value); return ((IIndependentCompositionGroupLayer)root).StartAnimationGroup(group); }
        public IIndependentSpringAnimation StartSpring(IIndependentCompositionLayer root, IndependentSpringAnimation animation, IReadOnlyList<IndependentCompositionInitialValue> values) => throw new NotSupportedException();
        internal int Commits;
        public void UpdateContents(IReadOnlyList<IndependentCompositionContentUpdate> updates)
            => IndependentCompositionContentTransaction.Run(updates, layer => (Layer)NativeLayers.Resolve(layer), (layer, update) =>
            {
                var previous = layer.Image; DrawingImage? next = null;
                var capture = IndependentCompositionRasterization.CaptureInfo(layer.Bounds, HostInfo, update.RasterScale ?? new Point(1, 1));
                return new(() =>
                    { next = TestSnapshots.Create().Capture(capture, update.Painter); },
                    () => { if (layer.IsDisposed) throw new ObjectDisposedException("layer"); },
                    () => layer.Image = next, () => layer.Image = previous, () => { }, () => { });
            }, action => { action(); Commits++; }, () => { foreach (var layer in Layers) layer.Dispose(); });
    }
}
