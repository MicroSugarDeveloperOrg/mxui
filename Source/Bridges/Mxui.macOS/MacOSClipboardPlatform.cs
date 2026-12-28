using AppKit;
using CoreGraphics;
using Foundation;

namespace MicroSugar.Mxui.macOS;

/// <summary>
/// 应用级剪切板服务（<see cref="IClipboardProvider"/>）在本桥的平台持有物 —— 收拢 AppKit 剪贴板
/// （<c>NSPasteboard.generalPasteboard</c>）的读写与变化轮询。
///
/// <para>
/// 图片通过 CGDataProvider 读取直通 RGBA，组合写入使用 PNG。
/// 读取时先转换为 sRGB 预乘像素，再还原为剪贴板的直通 RGBA。
/// </para>
///
/// <para>
/// <b>变化通知是轮询</b>（AppKit 没有推送）：低频 <c>NSTimer</c>（500ms）比对
/// <c>ChangeCount</c>，变化才回调 —— 静止时零成本。定时器归本持有物所有，
/// Dispose 时失效。
/// </para>
///
/// <para>
/// <b>构造期不碰 AppKit</b>：本类由 <c>UseClipboard&lt;T&gt;()</c> 注册，Core 在
/// <c>Build()</c> 里就用工厂把它 new 出来，而 macOS 桥的 <c>NSApplication.Init()</c>
/// 要到 <c>RunAsync()</c> 的 OnStarting 才执行 —— 在此之前调任何 AppKit API
/// （包括 <c>NSPasteboard.generalPasteboard</c>）都会抛
/// <c>AppKitThreadAccessException</c>。所以剪贴板引用走惰性解析：
/// 首次使用（必然在 Init 之后的 UI 线程上）才取。与其他平台 Provider 的
/// "构造期零副作用"约定一致。
/// </para>
///
/// <para>
/// <b>绝不抛</b>：剪贴板被占用时 AppKit 会抛异常 —— 全部收掉（读 null、写 false）。
/// </para>
/// </summary>
public sealed partial class MacOSClipboardPlatform : IDisposable, IClipboardProvider, IClipboardDataProvider
{
    private const double PollIntervalSeconds = 0.5;

    private NSPasteboard? _pasteboard;
    /// <summary>惰性解析的共享剪贴板。所有使用点都在 <c>NSApplication.Init()</c> 之后的
    /// UI 线程上，不需要锁；即使极端情况下解析两次，拿到的也是同一个共享实例。</summary>
    private NSPasteboard Pasteboard => _pasteboard ??= NSPasteboard.GeneralPasteboard;
    private NSTimer? _timer;
    private nint _lastChangeCount;

    EventHandler? _changed;
    bool _watching;

    /// <summary>变化通知。订阅时自动开始监听（等价于一次 <see cref="StartWatching"/>），
    /// 退订由 Core 的监听生命周期调度（<see cref="StopWatching"/>）。</summary>
    public event EventHandler? Changed
    {
        add { StartWatching(); _changed += value; }
        remove => _changed -= value;
    }

    // 构造期不起轮询定时器：那属于 StartWatching 的职责（有人订阅了才会被调用）。
    public MacOSClipboardPlatform() { }

    /// <summary><see cref="IClipboardProvider"/> 的监听生命周期：起 500ms 轮询定时器（幂等）。
    /// 起点先记一次 <c>ChangeCount</c>，免得把"开始之前的最后一次复制"当成刚发生的变化。</summary>
    public void StartWatching()
    {
        if (_watching) return;
        _lastChangeCount = Pasteboard.ChangeCount;
        _timer = NSTimer.CreateRepeatingScheduledTimer(PollIntervalSeconds, OnTick);
        _watching = true;
    }

    /// <summary>停掉轮询定时器并释放（幂等）。</summary>
    public void StopWatching()
    {
        if (!_watching) return;
        _timer?.Invalidate();
        _timer?.Dispose();
        _timer = null;
        _watching = false;
    }

    private void OnTick(NSTimer timer)
    {
        var current = Pasteboard.ChangeCount;
        if (current == _lastChangeCount) return;
        _lastChangeCount = current;
        _content?.CheckOwner();
        _changed?.Invoke(this, EventArgs.Empty);
    }

    public bool SetText(string? text)
    {
        if (text is null) return false;
        try
        {
            Pasteboard.ClearContents();
            return Pasteboard.SetStringForType(text, NativeFormat(DataTransferPackage.Text));
        }
        catch (Exception) { return false; }
    }

    public string? GetText()
    {
        try
        {
            var text = Pasteboard.GetStringForType(NativeFormat(DataTransferPackage.Text));
            return string.IsNullOrEmpty(text) ? null : text;
        }
        catch (Exception) { return null; }
    }

    public bool SetImage(ClipboardImage image)
    {
        try
        {
            using var cgImage = CreateCgImage(image);
            using var native = new NSImage(cgImage, new CGSize(image.PixelWidth, image.PixelHeight));
            Pasteboard.ClearContents();
            return Pasteboard.WriteObjects(new INSPasteboardWriting[] { native });
        }
        catch (Exception) { return false; }
    }

    public ClipboardImage? GetImage()
    {
        try
        {
            using var data = Pasteboard.GetDataForType("public.png");
            if (data is null) return null;
            using var rep = new NSBitmapImageRep(data);
            return rep.CGImage is { } cg ? AppleDataTransfer.DecodeImage(cg) : null;
        }
        catch (Exception) { return null; }
    }

    internal static CGImage CreateCgImage(ClipboardImage image) => AppleDataTransfer.CreateImage(image);

    // —— IClipboardProvider：能力位 + 异步形状（AppKit 的 API 是同步的，包一层已完成的 Task）——

    public bool IsSupported => true;
    public bool IsTextSupported => true;
    public bool IsImageSupported => true;
    public bool IsChangedNotificationSupported => true;   // 轮询实现（500ms）

    public Task<bool> SetTextAsync(string? text) => Task.FromResult(SetText(text));
    public Task<string?> GetTextAsync() => Task.FromResult(GetText());
    public Task<bool> SetImageAsync(ClipboardImage image) => Task.FromResult(SetImage(image));
    public Task<ClipboardImage?> GetImageAsync() => Task.FromResult(GetImage());

    public void Dispose() { StopWatching(); _content?.ReleaseOwnership(); }
}
