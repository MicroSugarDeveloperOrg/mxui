using System.Numerics;
using System.Runtime.CompilerServices;
using Microsoft.Graphics.Canvas.Geometry;
using Microsoft.UI.Composition;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.WinUI.Rendering;

internal sealed partial class WinUIDrawingSession
{
    // Geometry lives with the published frame, not with the short-lived recording
    // session. Host replacement/detach releases it after removing the visual tree.
    private static readonly ConditionalWeakTable<Canvas, ClipResources> FrameClips = new();

    public void ClipPath(DrawingPath path, DrawingFillRule fillRule = DrawingFillRule.NonZero)
    {
        CheckAccess(); DrawingPathValidation.Fill(path, fillRule);
        if (path.Commands.Count == 0) { ClipRectangle(new Rect(0, 0, 0, 0)); return; }
        using var builder = new CanvasPathBuilder(_device);
        builder.SetFilledRegionDetermination(fillRule == DrawingFillRule.EvenOdd
            ? CanvasFilledRegionDetermination.Alternate : CanvasFilledRegionDetermination.Winding);
        float Coordinate(double value)
        {
            var result = (float)value;
            if (!float.IsFinite(result)) throw new ArgumentOutOfRangeException(nameof(path));
            return result;
        }
        Vector2 PointValue(Point p) => new(Coordinate(p.X), Coordinate(p.Y));
        var active = false;
        foreach (var command in path.Commands)
        {
            switch (command.Kind)
            {
                case DrawingPathCommandKind.MoveTo:
                    if (active) builder.EndFigure(CanvasFigureLoop.Open);
                    builder.BeginFigure(PointValue(command.P1)); active = true; break;
                case DrawingPathCommandKind.LineTo: builder.AddLine(PointValue(command.P1)); break;
                case DrawingPathCommandKind.CubicTo:
                    builder.AddCubicBezier(PointValue(command.P1), PointValue(command.P2), PointValue(command.P3)); break;
                case DrawingPathCommandKind.Close: builder.EndFigure(CanvasFigureLoop.Closed); active = false; break;
            }
        }
        if (active) builder.EndFigure(CanvasFigureLoop.Open);
        var source = CanvasGeometry.CreatePath(builder);
        CompositionPathGeometry? geometry = null;
        CompositionGeometricClip? clip = null;
        try
        {
            var child = new Canvas { Width = _canvas.Width, Height = _canvas.Height, IsHitTestVisible = false };
            var visual = ElementCompositionPreview.GetElementVisual(child);
            geometry = visual.Compositor.CreatePathGeometry(new CompositionPath(source));
            clip = visual.Compositor.CreateGeometricClip(geometry);
            visual.Clip = clip;
            FrameClips.GetValue(_canvas, static _ => new ClipResources()).Add(child, source, geometry, clip);
            source = null!; geometry = null; clip = null;
            AddScope(child);
        }
        finally { clip?.Dispose(); geometry?.Dispose(); source?.Dispose(); }
    }

    internal static void ReleaseFrame(Canvas canvas)
    {
        if (!FrameClips.TryGetValue(canvas, out var resources)) return;
        FrameClips.Remove(canvas);
        resources.Dispose();
    }

    private sealed class ClipResources : IDisposable
    {
        private readonly List<(Canvas Canvas, CanvasGeometry Source, CompositionPathGeometry Geometry, CompositionGeometricClip Clip)> items = new();
        internal void Add(Canvas canvas, CanvasGeometry source, CompositionPathGeometry geometry, CompositionGeometricClip clip)
            => items.Add((canvas, source, geometry, clip));
        public void Dispose()
        {
            var owned = items.ToArray(); items.Clear();
            DrawingSessionCleanup.Run(owned.SelectMany(item => new Action[] {
                () => ElementCompositionPreview.GetElementVisual(item.Canvas).Clip = null,
                item.Clip.Dispose, item.Geometry.Dispose, item.Source.Dispose }).ToArray());
        }
    }
}
