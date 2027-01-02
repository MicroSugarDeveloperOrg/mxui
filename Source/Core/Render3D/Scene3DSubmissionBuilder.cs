using System.Numerics;
using System.Runtime.CompilerServices;

namespace MicroSugar.Mxui.Rendering.ThreeD;

/// <summary>Translates a compiled <see cref="Scene3DCompiledFrame"/> into an immutable graphics-only
/// <see cref="GpuScene3DSubmission"/> suitable for multi-primitive backends (GL/GLES/Metal/D3D11/WebGL2).</summary>
public static class Scene3DSubmissionBuilder
{
    private static readonly ConditionalWeakTable<LinePrimitive3D, float[]> PackedLines = new();
    private static readonly ConditionalWeakTable<PointPrimitive3D, PackedPointsCache> PackedPoints = new();

    private sealed class PackedPointsCache
    {
        public ScalarColormap3D Colormap;
        public float ScalarMin;
        public float ScalarMax;
        public float[] Data = Array.Empty<float>();
    }

    public static GpuScene3DSubmission Build(Scene3DCompiledFrame frame)
    {
        try
        {
            return BuildCore(frame);
        }
        catch (Exception error)
        {
            Scene3DContentError.Mark(error);
            throw;
        }
    }

    private static GpuScene3DSubmission BuildCore(Scene3DCompiledFrame frame)
    {
        if (frame is null) throw new ArgumentNullException(nameof(frame));

        var camPos = frame.CameraRelative ? frame.CameraWorldPosition : Vector3d.Zero;
        var relCamPos = frame.CameraRelative ? Vector3.Zero : frame.CameraWorldPosition.ToVector3();

        // Active clip planes in camera-relative float4 form (max 6)
        var clipList = new List<Vector4>(Math.Min(GpuScene3DSubmission.MaxClipPlanes, frame.ClipPlanes.Count));
        for (var i = 0; i < frame.ClipPlanes.Count && clipList.Count < GpuScene3DSubmission.MaxClipPlanes; i++)
        {
            var cp = frame.ClipPlanes[i];
            if (!cp.Enabled) continue;
            clipList.Add(cp.ToCameraRelativeFloat4(camPos));
        }

        // Active lights in camera-relative coordinates (max 4). Place the primary shadow-casting
        // directional light at index 0 so GPU shadow maps always correspond to lights[0].
        var lightList = new List<GpuLightParameters>(Math.Min(GpuScene3DSubmission.MaxLights, frame.Lights.Count));
        Light3D? shadowLight = null;
        for (var i = 0; i < frame.Lights.Count; i++)
        {
            var l = frame.Lights[i];
            if (l.Enabled && l.Kind == LightKind3D.Directional && l.CastsShadows)
            {
                shadowLight = l;
                lightList.Add(ConvertLight(l, camPos));
                break;
            }
        }
        for (var i = 0; i < frame.Lights.Count && lightList.Count < GpuScene3DSubmission.MaxLights; i++)
        {
            var l = frame.Lights[i];
            if (!l.Enabled || ReferenceEquals(l, shadowLight)) continue;
            lightList.Add(ConvertLight(l, camPos));
        }
        if (lightList.Count == 0)
        {
            lightList.Add(GpuLightParameters.Directional(new Vector3(0.45f, 0.75f, 0.55f), Vector3.One, 1f));
        }

        var primaryLight = lightList[0];
        Matrix4x4? shadowVp = shadowLight is not null ? ComputeShadowViewProjection(frame, shadowLight.Direction, camPos) : null;

        // Meshes: opaque -> transparent -> overlays (wireframe/outline/selection)
        var meshes = new List<GpuSceneMeshDraw>(frame.OpaqueMeshes.Count + frame.TransparentMeshes.Count + frame.OverlayMeshes.Count);
        AppendMeshes(frame.OpaqueMeshes, isOverlay: false);
        AppendMeshes(frame.TransparentMeshes, isOverlay: false);
        AppendOverlays(frame.OverlayMeshes);

        // Instanced meshes
        var instanced = new List<GpuInstancedMeshDraw>(frame.InstancedMeshes.Count);
        for (var i = 0; i < frame.InstancedMeshes.Count; i++)
        {
            var src = frame.InstancedMeshes[i];
            if (src.VisibleInstanceIndices.Count == 0) continue;
            var worlds = new Matrix4x4[src.VisibleInstanceIndices.Count];
            var colors = new Vector4[src.VisibleInstanceIndices.Count];
            var protoLocal = src.Source.PrototypeMesh.Batch.World;
            for (var j = 0; j < worlds.Length; j++)
            {
                var instWorld = frame.CameraRelative
                    ? src.CameraRelativeTransforms[j]
                    : (src.Source[src.VisibleInstanceIndices[j]].Transform * src.NodeWorldMatrix).ToMatrix4x4();
                worlds[j] = protoLocal * instWorld;
                colors[j] = src.InstanceColors[j];
            }
            var instTransparent = src.Material.IsTransparent
                || src.Material.BaseColor.W < 0.999f
                || src.Source.PrototypeMesh.Batch.AlphaMode == GpuMeshAlphaMode.Blend;
            var mat = ConvertMaterial(src.Material, isOverlay: false, isSelected: false, isHighlighted: false, isTransparent: instTransparent);
            instanced.Add(new(src.Source.PrototypeMesh.Batch, mat, worlds, colors));
        }

        // Line primitives
        var lines = new List<GpuLineDraw>(frame.Lines.Count);
        for (var i = 0; i < frame.Lines.Count; i++)
        {
            var l = frame.Lines[i];
            var verts = GetOrPackLines(l.Lines);
            var world = frame.CameraRelative ? l.CameraRelativeWorld : l.WorldMatrix.ToMatrix4x4();
            var topo = l.Lines.IsStrip ? GpuPrimitiveTopology.LineStrip : GpuPrimitiveTopology.LineList;
            lines.Add(new(l.Lines.ResourceId, verts, world, topo, l.Lines.LineWidth, depthTest: true));
        }

        // Point primitives
        var points = new List<GpuPointDraw>(frame.Points.Count);
        for (var i = 0; i < frame.Points.Count; i++)
        {
            var p = frame.Points[i];
            var verts = GetOrPackPoints(p.Points, p.Material);
            var world = frame.CameraRelative ? p.CameraRelativeWorld : p.WorldMatrix.ToMatrix4x4();
            points.Add(new(p.Points.ResourceId, verts, world, p.Points.PointSize, depthTest: true));
        }

        return new GpuScene3DSubmission(
            frame.ViewProjection,
            relCamPos,
            frame.ReversedZ,
            frame.AmbientSkyColor,
            frame.AmbientGroundColor,
            frame.AmbientIntensity,
            clipList,
            lightList,
            meshes,
            instanced,
            lines,
            points,
            shadowVp,
            shadowBias: 0.002f,
            shadowStrength: 0.78f);

        void AppendMeshes(IReadOnlyList<Scene3DCompiledMesh> list, bool isOverlay)
        {
            for (var i = 0; i < list.Count; i++)
            {
                var item = list[i];
                var m = item.Material;
                if (!isOverlay && m.PolygonMode == PolygonFillMode3D.Wireframe)
                    continue; // Rendered cleanly in overlay pass as wireframe
                var batch = ResolveMeshBatch(item, frame.CameraRelative, primaryLight, overrideTint: null, forceBlend: false);
                if (batch is null) continue;
                var eng = ConvertMaterial(m, isOverlay: false, item.IsSelected, item.IsHighlighted, isTransparent: batch.AlphaMode == GpuMeshAlphaMode.Blend);
                meshes.Add(new(batch, eng, isOverlay: false));
            }
        }

        void AppendOverlays(IReadOnlyList<Scene3DCompiledMesh> list)
        {
            for (var i = 0; i < list.Count; i++)
            {
                var item = list[i];
                var m = item.Material;
                var wantWireframe = m.PolygonMode == PolygonFillMode3D.Wireframe || m.PolygonMode == PolygonFillMode3D.FillWithWireframe;
                var wantSelection = item.IsSelected || item.IsHighlighted || m.OutlineColor is not null;

                if (wantWireframe)
                {
                    var wfTint = m.WireframeColor;
                    var batch = ResolveMeshBatch(item, frame.CameraRelative, primaryLight, overrideTint: wfTint, forceBlend: wfTint.W < 0.999f);
                    if (batch is not null)
                    {
                        var eng = new GpuEngineeringMaterial(
                            GpuShadingMode.Unlit,
                            ConvertCull(m.CullMode),
                            GpuFillMode.Wireframe,
                            depthBias: m.DepthBias != 0f ? m.DepthBias : -1.5f,
                            depthBiasSlope: -1.5f,
                            depthTest: true,
                            depthWrite: m.PolygonMode == PolygonFillMode3D.Wireframe);
                        meshes.Add(new(batch, eng, isOverlay: true));
                    }
                }

                if (wantSelection)
                {
                    var highlightColor = m.OutlineColor
                        ?? (item.IsSelected ? new Vector4(1.0f, 0.62f, 0.12f, 1.0f) : new Vector4(0.25f, 0.78f, 1.0f, 1.0f));
                    var batch = ResolveMeshBatch(item, frame.CameraRelative, primaryLight, overrideTint: highlightColor, forceBlend: highlightColor.W < 0.999f);
                    if (batch is not null)
                    {
                        var eng = new GpuEngineeringMaterial(
                            GpuShadingMode.Unlit,
                            GpuCullMode.None,
                            GpuFillMode.Wireframe,
                            depthBias: -2.0f,
                            depthBiasSlope: -2.0f,
                            depthTest: true,
                            depthWrite: false,
                            outlineColor: highlightColor);
                        meshes.Add(new(batch, eng, isOverlay: true));
                    }
                }
            }
        }
    }

    internal static GpuTriangleBatch ResolveMeshContentBatch(GpuTriangleBatch src, Matrix4x4 nodeWorld, Material3D material)
    {
        var world = src.World * nodeWorld;
        var useMaterialColor = material.BaseColor != Vector4.One;
        var tint = useMaterialColor ? material.BaseColor : src.Tint;
        var texture = material.BaseColorTexture ?? src.Texture;
        var isTransparent = src.AlphaMode == GpuMeshAlphaMode.Blend || material.IsTransparent || tint.W < 0.999f;
        var alphaCutoff = isTransparent ? 0f : (material.AlphaMode == MaterialAlphaMode.Mask ? material.AlphaCutoff : src.AlphaCutoff);

        if (!useMaterialColor && ReferenceEquals(texture, src.Texture) && alphaCutoff == src.AlphaCutoff &&
            (!isTransparent || (src.AlphaMode == GpuMeshAlphaMode.Blend && material.XRayOpacity >= 0.999f)))
            return src.WithWorld(world);

        GpuMeshAlphaMode alphaMode;
        if (isTransparent)
        {
            alphaMode = GpuMeshAlphaMode.Blend;
            var alpha = Math.Max(0f, Math.Min(1f, tint.W * material.XRayOpacity));
            tint = new Vector4(tint.X, tint.Y, tint.Z, alpha);
        }
        else
        {
            alphaMode = GpuMeshAlphaMode.Opaque;
            tint = new Vector4(tint.X, tint.Y, tint.Z, 1f);
        }

        return src.WithMaterial(world, tint, texture, alphaMode, alphaCutoff);
    }

    private static GpuTriangleBatch? ResolveMeshBatch(Scene3DCompiledMesh item, bool cameraRelative, GpuLightParameters primaryLight, Vector4? overrideTint, bool forceBlend)
    {
        var world = cameraRelative ? item.CameraRelativeWorld : item.WorldMatrix.ToMatrix4x4();
        var m = item.Material;
        if (item.Mesh is not null)
        {
            var src = item.Mesh.Batch;
            if (overrideTint is null)
                return ResolveMeshContentBatch(src, world, m);
            var tint = overrideTint.Value;
            var alphaMode = forceBlend || tint.W < 0.999f ? GpuMeshAlphaMode.Blend : GpuMeshAlphaMode.Opaque;
            if (alphaMode == GpuMeshAlphaMode.Opaque) tint = new(tint.X, tint.Y, tint.Z, 1f);
            return src.WithTint(src.World * world, tint, alphaMode, clearTexture: true);
        }

        if (item.Geometry is not null && item.Geometry.TryCreateBasicMeshArrays(out var v, out var idx))
        {
            if (overrideTint is null && m.ShadingModel == MaterialShadingModel.ScalarColormap &&
                item.Geometry.Layout.TryGetAttribute(VertexAttributeSemantic.Scalar, out var scalarAttr))
            {
                v = ApplyGeometryScalarColormap(item.Geometry, v, scalarAttr.ByteOffset, m.Colormap, m.ScalarMin, m.ScalarMax);
            }
            var tint = overrideTint ?? m.BaseColor;
            var alphaMode = forceBlend || m.IsTransparent || tint.W < 0.999f ? GpuMeshAlphaMode.Blend : GpuMeshAlphaMode.Opaque;
            if (alphaMode == GpuMeshAlphaMode.Opaque) tint = new(tint.X, tint.Y, tint.Z, 1f);
            else if (overrideTint is null) tint = new(tint.X, tint.Y, tint.Z, tint.W * m.XRayOpacity);
            var lightDir = primaryLight.PositionOrDirection.W == 0f
                ? new Vector3(primaryLight.PositionOrDirection.X, primaryLight.PositionOrDirection.Y, primaryLight.PositionOrDirection.Z)
                : m.LightDirection;
            var lightInt = Math.Min(16f, primaryLight.ColorIntensity.W);
            return new GpuTriangleBatch(v, idx, world, tint, overrideTint is null ? m.BaseColorTexture : null,
                lightDir, lightInt, m.Ambient, overrideTint is null ? m.AlphaCutoff : 0f, alphaMode);
        }

        return null;
    }

    private static float[] ApplyGeometryScalarColormap(Geometry3D geom, float[] basicVertices, int scalarByteOffset, ScalarColormap3D colormap, float minVal, float maxVal)
    {
        var copy = (float[])basicVertices.Clone();
        var raw = geom.VertexData.Span;
        var stride = geom.Layout.Stride;
        var invSpan = maxVal > minVal ? 1f / (maxVal - minVal) : 0f;
        for (var i = 0; i < geom.VertexCount; i++)
        {
            var s = System.Runtime.InteropServices.MemoryMarshal.Read<float>(raw.Slice(i * stride + scalarByteOffset, 4));
            var rgb = Material3D.EvaluateColormap(colormap, (s - minVal) * invSpan);
            var o = i * 12;
            copy[o + 6] = rgb.X;
            copy[o + 7] = rgb.Y;
            copy[o + 8] = rgb.Z;
            copy[o + 9] = 1f;
        }
        return copy;
    }

    private static GpuEngineeringMaterial ConvertMaterial(Material3D m, bool isOverlay, bool isSelected, bool isHighlighted, bool isTransparent)
    {
        var shading = m.ShadingModel switch
        {
            MaterialShadingModel.Unlit => GpuShadingMode.Unlit,
            MaterialShadingModel.PbrMetallicRoughness => GpuShadingMode.PbrMetallicRoughness,
            _ => GpuShadingMode.BasicLambert
        };
        var emissive = m.EmissiveFactor;
        if (!isOverlay && (isSelected || isHighlighted))
        {
            var boost = isSelected ? new Vector3(0.18f, 0.10f, 0.02f) : new Vector3(0.05f, 0.12f, 0.18f);
            emissive += boost;
        }
        return new GpuEngineeringMaterial(
            shading,
            ConvertCull(m.CullMode),
            isOverlay ? GpuFillMode.Wireframe : GpuFillMode.Solid,
            m.MetallicFactor,
            m.RoughnessFactor,
            m.OcclusionStrength,
            emissive,
            m.DepthBias,
            0f,
            depthTest: true,
            depthWrite: !isTransparent,
            outlineColor: m.OutlineColor,
            normalTexture: isOverlay ? null : m.NormalTexture,
            normalScale: isOverlay || m.NormalTexture is null ? 0f : m.NormalScale);
    }

    private static Matrix4x4? ComputeShadowViewProjection(Scene3DCompiledFrame frame, Vector3 lightDirectionTowardLight, Vector3d camPos)
    {
        if (frame.OpaqueMeshes.Count == 0 && frame.InstancedMeshes.Count == 0)
            return null;

        var any = false;
        var min = new Vector3(float.PositiveInfinity);
        var max = new Vector3(float.NegativeInfinity);

        void Expand(Vector3 p)
        {
            if (float.IsNaN(p.X) || float.IsInfinity(p.X) || float.IsNaN(p.Y) || float.IsInfinity(p.Y) || float.IsNaN(p.Z) || float.IsInfinity(p.Z))
                return;
            min = Vector3.Min(min, p);
            max = Vector3.Max(max, p);
            any = true;
        }

        for (var i = 0; i < frame.OpaqueMeshes.Count; i++)
        {
            var b = frame.OpaqueMeshes[i].WorldBounds;
            var bMin = (b.Minimum - camPos).ToVector3();
            var bMax = (b.Maximum - camPos).ToVector3();
            Expand(bMin);
            Expand(bMax);
        }

        for (var i = 0; i < frame.InstancedMeshes.Count; i++)
        {
            var inst = frame.InstancedMeshes[i];
            for (var j = 0; j < inst.CameraRelativeTransforms.Count; j++)
            {
                var pos = inst.CameraRelativeTransforms[j].Translation;
                Expand(pos - Vector3.One);
                Expand(pos + Vector3.One);
            }
        }

        if (!any) return null;

        var center = (min + max) * 0.5f;
        var extent = (max - min) * 0.5f;
        var radius = Math.Max(1.5f, Math.Min(45f, extent.Length() + 0.5f));
        var dir = lightDirectionTowardLight.LengthSquared() > 1e-12f
            ? Vector3.Normalize(lightDirectionTowardLight)
            : Vector3.Normalize(new Vector3(0.45f, 0.75f, 0.55f));
        var up = Math.Abs(dir.Y) > 0.95f ? Vector3.UnitZ : Vector3.UnitY;
        var eye = center + dir * (radius * 2.2f);
        var lightView = Matrix4x4.CreateLookAt(eye, center, up);

        // Fit tight light-space orthographic frustum around clamped shadow box
        var boxMin = center - new Vector3(Math.Min(extent.X, radius), Math.Min(extent.Y, radius), Math.Min(extent.Z, radius));
        var boxMax = center + new Vector3(Math.Min(extent.X, radius), Math.Min(extent.Y, radius), Math.Min(extent.Z, radius));

        var lsMin = new Vector3(float.PositiveInfinity);
        var lsMax = new Vector3(float.NegativeInfinity);
        for (var cx = 0; cx < 2; cx++)
        for (var cy = 0; cy < 2; cy++)
        for (var cz = 0; cz < 2; cz++)
        {
            var corner = new Vector3(cx == 0 ? boxMin.X : boxMax.X, cy == 0 ? boxMin.Y : boxMax.Y, cz == 0 ? boxMin.Z : boxMax.Z);
            var ls = Vector3.Transform(corner, lightView);
            lsMin = Vector3.Min(lsMin, ls);
            lsMax = Vector3.Max(lsMax, ls);
        }

        var padXy = Math.Max(0.25f, radius * 0.08f);
        var near = Math.Max(0.1f, -lsMax.Z - radius * 0.5f);
        var far = Math.Max(near + 1.0f, -lsMin.Z + radius * 0.5f);
        var lightProj = Matrix4x4.CreateOrthographicOffCenter(
            lsMin.X - padXy, lsMax.X + padXy,
            lsMin.Y - padXy, lsMax.Y + padXy,
            near, far);
        return lightView * lightProj;
    }

    private static GpuCullMode ConvertCull(CullMode3D cull) => cull switch
    {
        CullMode3D.Back => GpuCullMode.Back,
        CullMode3D.Front => GpuCullMode.Front,
        _ => GpuCullMode.None
    };

    private static GpuLightParameters ConvertLight(Light3D l, Vector3d camPos)
    {
        if (l.Kind == LightKind3D.Directional)
        {
            return new GpuLightParameters(
                Vector4Factory.Create(l.Direction, 0f),
                Vector4Factory.Create(l.Color, l.Intensity),
                Vector4.Zero,
                new Vector4(1f, 0f, 1f, 0f));
        }

        var relPos = (l.Position - camPos).ToVector3();
        var kindFlag = l.Kind == LightKind3D.Spot ? 2f : 1f;
        var innerCos = (float)Math.Cos(l.InnerConeAngle);
        var outerCos = (float)Math.Cos(l.OuterConeAngle);
        return new GpuLightParameters(
            Vector4Factory.Create(relPos, kindFlag),
            Vector4Factory.Create(l.Color, l.Intensity),
            Vector4Factory.Create(l.Direction, l.Range),
            new Vector4(innerCos, outerCos, 1f, 0f));
    }

    private static float[] GetOrPackLines(LinePrimitive3D line)
    {
        if (PackedLines.TryGetValue(line, out var cached)) return cached;
        var pos = line.Positions.Span;
        var col = line.Colors.Span;
        var data = new float[pos.Length * GpuLineDraw.VertexFloats];
        for (var i = 0; i < pos.Length; i++)
        {
            var o = i * GpuLineDraw.VertexFloats;
            data[o] = pos[i].X; data[o + 1] = pos[i].Y; data[o + 2] = pos[i].Z;
            data[o + 3] = col[i].X; data[o + 4] = col[i].Y; data[o + 5] = col[i].Z; data[o + 6] = col[i].W;
        }
        try { PackedLines.Add(line, data); } catch (ArgumentException) { /* benign race */ }
        return data;
    }

    private static float[] GetOrPackPoints(PointPrimitive3D points, Material3D? material)
    {
        var map = material?.Colormap ?? ScalarColormap3D.Turbo;
        var sMin = material?.ScalarMin ?? 0f;
        var sMax = material?.ScalarMax ?? 1f;
        var hasScalars = points.Scalars.Length == points.Count;
        var hasColors = points.Colors.Length == points.Count;

        if (PackedPoints.TryGetValue(points, out var cached))
        {
            if (!hasScalars || (cached.Colormap == map && cached.ScalarMin == sMin && cached.ScalarMax == sMax))
                return cached.Data;
        }

        var pos = points.Positions.Span;
        var col = points.Colors.Span;
        var scalars = points.Scalars.Span;
        var baseCol = material?.BaseColor ?? Vector4.One;
        var invSpan = sMax > sMin ? 1f / (sMax - sMin) : 0f;

        var data = new float[pos.Length * GpuPointDraw.VertexFloats];
        for (var i = 0; i < pos.Length; i++)
        {
            var o = i * GpuPointDraw.VertexFloats;
            data[o] = pos[i].X; data[o + 1] = pos[i].Y; data[o + 2] = pos[i].Z;
            Vector4 c;
            if (hasScalars && (material?.ShadingModel == MaterialShadingModel.ScalarColormap || !hasColors))
            {
                var norm = (scalars[i] - sMin) * invSpan;
                var rgb = Material3D.EvaluateColormap(map, norm);
                c = Vector4Factory.Create(rgb, 1f);
            }
            else if (hasColors)
            {
                c = col[i];
            }
            else
            {
                c = baseCol;
            }
            data[o + 3] = c.X; data[o + 4] = c.Y; data[o + 5] = c.Z; data[o + 6] = c.W;
        }

        var entry = new PackedPointsCache { Colormap = map, ScalarMin = sMin, ScalarMax = sMax, Data = data };
        lock (PackedPoints)
        {
            PackedPoints.Remove(points);
            PackedPoints.Add(points, entry);
        }
        return data;
    }
}
