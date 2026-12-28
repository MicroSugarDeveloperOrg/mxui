using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>
/// 锁定 <see cref="RenderSurfaceController"/> 的 <c>Update</c> 的**不可重入**契约。
///
/// <para>
/// 背景（2026-09-22 探针复现，见工作区 `证据-审计复核-2026-09-22/`）：
/// 首次 Attach 时 <c>Update</c> 先 <c>_attached = true; _info = null;</c>，
/// 之后才 <c>_renderer.Resize(info)</c> —— 从"置空"到"赋上"之间是裸窗口。
/// 而 <c>Resize</c> 可以**同步**重入：WinForms 那条链是
/// <c>DrawingScene.SceneRenderer.Resize</c> → <c>scene.Arrange(...)</c> →
/// <c>DrawingElement.InvalidateVisual()</c> → 宿主 <c>Invalidated</c> →
/// <c>controller.InvalidateVisual()</c> → 又进 <c>Update</c>。重入时
/// <c>_attached</c> 已为 true、<c>_info</c> 仍为 null ⇒ <c>_info!.Generation</c> 抛 NRE ⇒
/// <c>LastError</c> 非空 ⇒ <c>WinFormsDrawingSceneMount</c> 构造直接抛
/// <c>InvalidOperationException</c> ⇒ <b>挂载失败</b>。
/// </para>
/// <para>
/// 真机上它取决于"逻辑尺寸 ↔ 物理尺寸往返是否可逆"（<c>SetFrame</c> 用
/// <c>round(逻辑 × scale)</c>、<c>OnChanged</c> 用 <c>ClientSize / scale</c> 还原）：
/// 1.0× / 2.0× 恒可逆所以测不出来，1.25× / 1.75× 要尺寸是 4 的倍数、1.5× 要偶数。
/// 依赖这种巧合的缺陷人工测不住，所以这三条测试必须存在。
/// </para>
/// </summary>
[TestClass]
public class RenderSurfaceReentrancyContractTests
{
    private sealed class FakeSurface : IRenderSurface
    {
        public bool IsAvailable { get; set; } = true;
        public RenderSurfaceInfo Info { get; set; } = new(new Size(300d, 200d), 300, 200, 1d, 7);
        public TFeature? GetFeature<TFeature>() where TFeature : class, IRenderSurfaceFeature => null;
    }

    private sealed class FakeHost : IRenderSurfaceHost
    {
        public FakeSurface S { get; } = new();
        public IRenderSurface Surface => S;
        public IPlatformView PlatformView { get; } = new PlatformView<object>(new object(), 0, () => { });
        public bool IsVisible { get; set; } = true;
        public event EventHandler? StateChanged;
        public event EventHandler? Frame;
        public void SetFrame(Rect rect) { }
        public void RequestFrame() { }
        public void CancelFrame() { }
        public void Dispose() { }
        // 让两个事件"被使用"（与 RenderSurfaceContractTests.Host 同一写法，避免 CS0067/CS0414）
        public void Change() => StateChanged?.Invoke(this, EventArgs.Empty);
        public void Tick() => Frame?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>可选的"在某一环里同步重入"的渲染器 —— 就是真实链路在控制器层的样子。</summary>
    private sealed class ProbeRenderer(bool reenterOnAttach, bool reenterOnResize) : IRenderSurfaceRenderer
    {
        private RenderSurfaceController? _controller;
        public int AttachCount { get; private set; }
        public int ResizeCount { get; private set; }
        public void Bind(RenderSurfaceController controller) => _controller = controller;

        public void Attach(IRenderSurface surface)
        {
            AttachCount++;
            if (reenterOnAttach) _controller!.InvalidateVisual();
        }

        public void Resize(RenderSurfaceInfo info)
        {
            ResizeCount++;
            if (reenterOnResize) _controller!.InvalidateVisual();
        }

        public void Render(RenderFrame frame) { }
        public void Detach() { }
    }

    private static Exception? MountAndCaptureError(ProbeRenderer renderer)
    {
        var host = new FakeHost();
        var controller = new RenderSurfaceController(host);
        renderer.Bind(controller);
        controller.Renderer = renderer;   // ← setter 内部就是 Update()：Attach → _info = null → Resize
        var error = controller.LastError;
        controller.Dispose();
        host.Dispose();
        return error;
    }

    [TestMethod]
    public void ReenteringDuringResizeIsNotAFailure()
    {
        var renderer = new ProbeRenderer(reenterOnAttach: false, reenterOnResize: true);

        var error = MountAndCaptureError(renderer);

        Assert.IsNull(error, $"Resize 期间重入 InvalidateVisual 不得变成失败，实际：{error}");
        Assert.AreEqual(1, renderer.ResizeCount, "Resize 只应真正执行一次（重入那次必须被闸门挡掉）");
    }

    /// <summary>
    /// 这条是**闸门相对"提前赋 _info"的必要性**所在：重入发生在 <c>Attach</c> 期间时，
    /// <c>_info</c> 尚无值可赋，任何"把赋值提前"的写法都救不了这一段。
    /// </summary>
    [TestMethod]
    public void ReenteringDuringAttachIsNotAFailure()
    {
        var renderer = new ProbeRenderer(reenterOnAttach: true, reenterOnResize: false);

        var error = MountAndCaptureError(renderer);

        Assert.IsNull(error, $"Attach 期间重入 InvalidateVisual 不得变成失败，实际：{error}");
    }

    [TestMethod]
    public void MountWithoutReentrancyIsNotAFailure()
    {
        var renderer = new ProbeRenderer(reenterOnAttach: false, reenterOnResize: false);

        var error = MountAndCaptureError(renderer);

        Assert.IsNull(error, "对照：不重入的挂载本来就不该失败");
        Assert.AreEqual(1, renderer.AttachCount);
        Assert.AreEqual(1, renderer.ResizeCount);
    }
}
