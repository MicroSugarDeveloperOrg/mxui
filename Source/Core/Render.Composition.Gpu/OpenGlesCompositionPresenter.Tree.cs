namespace MicroSugar.Mxui.Rendering.IndependentGpu;

public sealed unsafe partial class OpenGlesCompositionPresenter
{
    private readonly List<TreeTarget> _treeTargets = new();
    private int _treeWidth, _treeHeight;
    private sealed class TreeTarget { internal uint Framebuffer, Color, Stencil; }

    // Pool one RGBA+stencil target per simultaneous isolated group. The feature reserves the
    // maximum hierarchy depth before publishing. All allocation/deletion stays on this GL thread.
    private TreeTarget TreeTargetAt(int depth, RenderSurfaceInfo info)
    {
        var gl = _gl!;
        while (_treeTargets.Count <= depth)
        {
            var target = new TreeTarget();
            try
            {
                uint name = 0; gl.GenTextures(1, &name); target.Color = name;
                gl.BindTexture(0x0de1, name); gl.TexParameter(0x0de1, 0x2801, 0x2601); gl.TexParameter(0x0de1, 0x2800, 0x2601);
                gl.TexParameter(0x0de1, 0x2802, 0x812f); gl.TexParameter(0x0de1, 0x2803, 0x812f);
                gl.TexImage(0x0de1, 0, 0x1908, info.PixelWidth, info.PixelHeight, 0, 0x1908, 0x1401, null);
                gl.GenRenderbuffers(1, &name); target.Stencil = name;
                gl.BindRenderbuffer(0x8d41, name); gl.RenderbufferStorage(0x8d41, 0x8d48, info.PixelWidth, info.PixelHeight);
                gl.GenFramebuffers(1, &name); target.Framebuffer = name; gl.BindFramebuffer(0x8d40, name);
                gl.FramebufferTexture(0x8d40, 0x8ce0, 0x0de1, target.Color, 0);
                gl.FramebufferRenderbuffer(0x8d40, 0x8d20, 0x8d41, target.Stencil);
                if (gl.CheckFramebuffer(0x8d40) != 0x8cd5) throw new NotSupportedException("GLES retained composition requires an RGBA/stencil framebuffer.");
                gl.CheckGl(); _treeTargets.Add(target);
            }
            catch { DeleteTreeTarget(target); throw; }
        }
        return _treeTargets[depth];
    }
    private void DeleteTreeTarget(TreeTarget target)
    {
        var gl = _gl!;
        if (target.Framebuffer != 0) { var name = target.Framebuffer; gl.DeleteFramebuffers(1, &name); }
        if (target.Stencil != 0) { var name = target.Stencil; gl.DeleteRenderbuffers(1, &name); }
        if (target.Color != 0) { var name = target.Color; gl.DeleteTextures(1, &name); }
    }
    private void ReleaseTreeTargets()
    { foreach (var target in _treeTargets) DeleteTreeTarget(target); _treeTargets.Clear(); }
    private void BindTreeTarget(TreeTarget target, RenderSurfaceInfo info, bool clear, int clipLevel)
    {
        var gl = _gl!; gl.BindFramebuffer(0x8d40, target.Framebuffer); gl.Viewport(0, 0, info.PixelWidth, info.PixelHeight);
        gl.Disable(0x0c11); gl.Enable(0x0b90); gl.StencilMask(0xff); gl.ColorMask(1, 1, 1, 1);
        if (clear) { gl.ClearColor(0, 0, 0, 0); gl.ClearStencil(0); gl.Clear(0x4000 | 0x0400); }
        StencilAt(clipLevel);
    }
    private void StencilAt(int level)
    { var gl = _gl!; gl.StencilFunction(0x0202, level, 0xff); gl.StencilOperation(0x1e00, 0x1e00, 0x1e00); }
    private void TreeQuad(uint texture, Rect rect, DrawingTransform world, double opacity, RenderSurfaceInfo info, bool framebuffer = false, bool solid = false)
    {
        if (rect.IsEmpty) return;
        var transform = world.Concat(DrawingTransform.Translation(rect.X, rect.Y)).Concat(DrawingTransform.Scaling(rect.Width, rect.Height));
        var x = 2 / info.LogicalSize.Width; var y = -2 / info.LogicalSize.Height;
        float* matrix = stackalloc float[9] {
            (float)(x * transform.M11), (float)(y * transform.M12), 0,
            (float)(x * transform.M21), (float)(y * transform.M22), 0,
            (float)(x * transform.OffsetX - 1), (float)(y * transform.OffsetY + 1), 1 };
        var gl = _gl!;
        gl.UniformMatrix(_matrix, 1, 0, matrix); gl.Uniform1f(_opacity, (float)opacity);
        gl.Uniform1f(_flipY, framebuffer ? 1 : 0); gl.Uniform1f(_sourceBgra, framebuffer ? 0 : 1); gl.Uniform1f(_solid, solid ? 1 : 0);
        gl.BindTexture(0x0de1, texture); gl.Draw(5, 0, 4);
    }
    private void TreeClip(Rect clip, DrawingTransform world, int level, bool push, RenderSurfaceInfo info)
    {
        var gl = _gl!; gl.StencilFunction(0x0202, level, 0xff);
        gl.StencilOperation(0x1e00, 0x1e00, push ? 0x1e02u : 0x1e03u); gl.ColorMask(0, 0, 0, 0);
        // Use an ordinary source texture, never the framebuffer being written.
        TreeQuad(_textures.Values.First(), clip, world, 1, info, solid: true);
        gl.ColorMask(1, 1, 1, 1); StencilAt(push ? level + 1 : level - 1);
    }
    private void TreeNode(GpuCompositionLayerFrame[] nodes, int count, int index, DrawingTransform parent,
        int targetDepth, int clipLevel, RenderSurfaceInfo info)
    {
        var node = nodes[index];
        if (node.Opacity <= 0 || node.Clip is { IsEmpty: true }) return;
        if (node.IsProjected) { ProjectedLeaf(nodes, count, node, parent, info); return; }
        var world = parent.Concat(DrawingTransform.Translation(node.Bounds.X + node.OffsetX, node.Bounds.Y + node.OffsetY))
            .Concat(DrawingTransform.Rotation(node.RotationAngle)).Concat(DrawingTransform.Scaling(node.ScaleX, node.ScaleY));
        var hasChildren = false;
        for (var i = 0; i < count; i++) if (nodes[i].ParentId == node.Id) { hasChildren = true; break; }
        if (hasChildren && node.Opacity < 1)
        {
            var isolated = TreeTargetAt(targetDepth + 1, info);
            BindTreeTarget(isolated, info, true, 0);
            TreeContents(nodes, count, index, world, targetDepth + 1, 0, 1, info);
            BindTreeTarget(_treeTargets[targetDepth], info, false, clipLevel);
            TreeQuad(isolated.Color, new Rect(info.LogicalSize), DrawingTransform.Identity, node.Opacity, info, framebuffer: true);
        }
        else TreeContents(nodes, count, index, world, targetDepth, clipLevel, node.Opacity, info);
    }
    // A projected layer is a flat snapshot leaf (the framework never builds native trees for projections).
    private void ProjectedLeaf(GpuCompositionLayerFrame[] nodes, int count, GpuCompositionLayerFrame node, DrawingTransform parent, RenderSurfaceInfo info)
    {
        for (var i = 0; i < count; i++) if (nodes[i].ParentId == node.Id) throw new NotSupportedException("A projected native layer cannot carry child layers.");
        if (node.Clip is not null) throw new NotSupportedException("A projected native layer cannot carry a clip.");
        if (!_textures.TryGetValue(node.Id, out var texture)) return;
        float* matrix = stackalloc float[9];
        GpuCompositionLayerFrame.ClipMatrix(DrawingProjectiveTransform.FromAffine(parent).Concat(node.LayerTransform),
            new Rect(0, 0, node.Bounds.Width, node.Bounds.Height), info.LogicalSize, new Span<float>(matrix, 9));
        var gl = _gl!; gl.UniformMatrix(_matrix, 1, 0, matrix); gl.Uniform1f(_opacity, (float)node.Opacity);
        gl.Uniform1f(_flipY, 0); gl.Uniform1f(_sourceBgra, 1); gl.Uniform1f(_solid, 0); gl.BindTexture(0x0de1, texture); gl.Draw(5, 0, 4);
    }
    private void TreeContents(GpuCompositionLayerFrame[] nodes, int count, int index, DrawingTransform world,
        int targetDepth, int clipLevel, double opacity, RenderSurfaceInfo info)
    {
        var node = nodes[index];
        if (node.Clip is { } clip) TreeClip(clip, world, clipLevel++, true, info);
        if (_textures.TryGetValue(node.Id, out var texture)) TreeQuad(texture, new Rect(0, 0, node.Bounds.Width, node.Bounds.Height), world, opacity, info);
        for (var i = 0; i < count; i++) if (nodes[i].ParentId == node.Id) TreeNode(nodes, count, i, world, targetDepth, clipLevel, info);
        if (node.Clip is { } endClip) TreeClip(endClip, world, clipLevel, false, info);
    }
    public void PresentTree(GpuCompositionLayerFrame[] nodes, int count, RenderSurfaceInfo info)
    {
        Check(); LastFramePresented = false;
        if (nodes is null) throw new ArgumentNullException(nameof(nodes));
        if (count < 0 || count > 16 || count > nodes.Length) throw new ArgumentOutOfRangeException(nameof(count));
        for (var i = 0; i < count; i++)
        {
            var node = nodes[i]; var parentFound = node.ParentId == 0;
            if (node.Id <= 0) throw new ArgumentException("Tree IDs must be positive.", nameof(nodes));
            for (var j = 0; j < i; j++)
            {
                if (nodes[j].Id == node.Id) throw new ArgumentException("Duplicate tree ID.", nameof(nodes));
                if (nodes[j].Id == node.ParentId) parentFound = true;
            }
            if (!parentFound) throw new ArgumentException("Tree parents must precede children.", nameof(nodes));
        }
        var clipped = _window as IEglClippedCompositionWindow; var x = 0; var y = 0; var width = info.PixelWidth; var height = info.PixelHeight;
        if (clipped is not null)
        {
            clipped.BeforePresent(); clipped.GetPixelClip(info, out x, out y, out width, out height);
            if (width == 0 || height == 0) return;
        }
        if (info.LogicalSize.Width <= 0 || info.LogicalSize.Height <= 0) return;
        var root = TreeTargetAt(0, info); BindTreeTarget(root, info, true, 0);
        for (var i = 0; i < count; i++) if (nodes[i].ParentId == 0) TreeNode(nodes, count, i, DrawingTransform.Identity, 0, 0, info);
        var gl = _gl!; gl.BindFramebuffer(0x8d40, 0); gl.Disable(0x0b90); gl.Disable(0x0c11);
        gl.ColorMask(1, 1, 1, 1); gl.ClearColor(0, 0, 0, _window is X11CompositionWindow ? 1 : 0); gl.Clear(0x4000);
        DrawBackdrop(info);
        if (clipped is not null) { gl.Enable(0x0c11); gl.Scissor(x, info.PixelHeight - y - height, width, height); }
        TreeQuad(root.Color, new Rect(info.LogicalSize), DrawingTransform.Identity, 1, info, framebuffer: true);
        Swap(); LastFramePresented = true; clipped?.AfterPresent();
    }
}
