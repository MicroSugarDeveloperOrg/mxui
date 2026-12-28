using CoreGraphics;
using Foundation;
using UIKit;

namespace MicroSugar.Mxui.iOS;

/// <summary>
/// 应用级剪切板服务（<see cref="IClipboardProvider"/>）在本桥的平台持有物 —— 收拢 UIKit 剪贴板
/// （<c>UIPasteboard.generalPasteboard</c>）的读写与 <c>UIPasteboardChanged</c> 监听。
///
/// <para>
/// 图片通过 CGDataProvider 读取直通 RGBA，组合写入使用 PNG。
/// 读取时先转换为 sRGB 预乘像素，再还原为剪贴板的直通 RGBA。
/// </para>
///
/// <para>
/// <b>通知边界</b>：<c>UIPasteboardChangedNotification</c> 只在应用活跃时到达；
/// iOS 14+ 起读取<b>别的应用</b>写入的内容会弹系统授权提示 —— 系统行为，文档记录。
/// </para>
/// </summary>
public sealed partial class IOSClipboardPlatform : IDisposable, IClipboardProvider, IClipboardDataProvider
{
    private readonly UIPasteboard _pasteboard = UIPasteboard.General;
    private NSObject? _changedObserver;

    EventHandler? _changed;
    bool _watching;

    /// <summary>变化通知。订阅时自动开始监听（等价于一次 <see cref="StartWatching"/>），
    /// 退订由 Core 的监听生命周期调度（<see cref="StopWatching"/>）。</summary>
    public event EventHandler? Changed
    {
        add { StartWatching(); _changed += value; }
        remove => _changed -= value;
    }

    // 构造期不订阅通知：那属于 StartWatching 的职责（有人订阅了才会被调用）。
    public IOSClipboardPlatform() { }

    /// <summary><see cref="IClipboardProvider"/> 的监听生命周期：订阅
    /// <c>UIPasteboardChanged</c>（幂等）。</summary>
    public void StartWatching()
    {
        if (_watching) return;
        _changedObserver = UIPasteboard.Notifications.ObserveChanged((_, _) =>
            { _content?.CheckOwner(); _changed?.Invoke(this, EventArgs.Empty); });
        _watching = true;
    }

    /// <summary>退订并释放观察者（幂等）。</summary>
    public void StopWatching()
    {
        _changedObserver?.Dispose();
        _changedObserver = null;
        _watching = false;
    }

    public bool SetText(string? text)
    {
        if (text is null) return false;
        try
        {
            _pasteboard.String = text;
            return true;
        }
        catch (Exception) { return false; }
    }

    public string? GetText()
    {
        try
        {
            var text = _pasteboard.String;
            return string.IsNullOrEmpty(text) ? null : text;
        }
        catch (Exception) { return null; }
    }

    public bool SetImage(ClipboardImage image)
    {
        try
        {
            using var cgImage = CreateCgImage(image);
            using var native = new UIImage(cgImage);
            _pasteboard.Image = native;
            return true;
        }
        catch (Exception) { return false; }
    }

    public ClipboardImage? GetImage()
    {
        try
        {
            using var native = _pasteboard.Image;
            if (native?.CGImage is not { } cgImage) return null;
            return FromCgImage(cgImage);
        }
        catch (Exception) { return null; }
    }

    internal static CGImage CreateCgImage(ClipboardImage image) => AppleDataTransfer.CreateImage(image);

    internal static ClipboardImage FromCgImage(CGImage image) => AppleDataTransfer.DecodeImage(image);

    // —— IClipboardProvider：能力位 + 异步形状（UIKit 的 API 是同步的，包一层已完成的 Task）——

    public bool IsSupported => true;
    public bool IsTextSupported => true;
    public bool IsImageSupported => true;
    public bool IsChangedNotificationSupported => true;

    public Task<bool> SetTextAsync(string? text) => Task.FromResult(SetText(text));
    public Task<string?> GetTextAsync() => Task.FromResult(GetText());
    public Task<bool> SetImageAsync(ClipboardImage image) => Task.FromResult(SetImage(image));
    public Task<ClipboardImage?> GetImageAsync() => Task.FromResult(GetImage());

    public void Dispose() { StopWatching(); _content?.ReleaseOwnership(); }
}
