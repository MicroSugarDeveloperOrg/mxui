using Android.Content;

namespace MicroSugar.Mxui.Android;

/// <summary>
/// 应用级剪切板服务（<see cref="IClipboardProvider"/>）在本桥的平台持有物 —— 收拢 Android 剪贴板
/// （<c>ClipboardManager</c>）的文本读写与 <c>OnPrimaryClipChanged</c> 监听。
///
/// <para>
/// 图片写入通过受限 ContentProvider URI 传递，未实现图片解码读取。
/// 双向能力 IsImageSupported 仍为 false，单向能力见 ClipboardCapabilities.WriteImage。
/// </para>
///
/// <para>
/// <b>通知边界</b>：<c>OnPrimaryClipChangedListener</c> 在 Android 10+ 只对
/// <b>前台应用</b>触发（系统限流,后台静默）—— 系统行为,文档记录。
/// </para>
/// </summary>
public sealed partial class AndroidClipboardPlatform : IDisposable, IClipboardProvider, IClipboardDataProvider
{
    private readonly ClipboardManager _manager;
    private readonly Listener _listener = new();

    EventHandler? _changed;
    bool _watching;

    /// <summary>变化通知。订阅时自动开始监听（等价于一次 <see cref="StartWatching"/>），
    /// 退订由 Core 的监听生命周期调度（<see cref="StopWatching"/>）。</summary>
    public event EventHandler? Changed
    {
        add { StartWatching(); _changed += value; }
        remove => _changed -= value;
    }

    public AndroidClipboardPlatform()
    {
        var context = AndroidContext.CurrentActivity
            ?? throw new InvalidOperationException(
                "AndroidContext.CurrentActivity is null. " +
                "Ensure MainActivity.OnCreate sets it before constructing views.");
        _manager = (ClipboardManager)(context.GetSystemService(Context.ClipboardService)
            ?? throw new InvalidOperationException("Android clipboard service is unavailable."));

        // 内部转发只在构造期接一次 —— 它不是平台订阅，重复挂会叠加回调。
        _listener.Changed += (_, e) => _changed?.Invoke(this, e);
    }

    /// <summary><see cref="IClipboardProvider"/> 的监听生命周期：注册
    /// <c>OnPrimaryClipChanged</c> 监听（幂等）。</summary>
    public void StartWatching()
    {
        if (_watching) return;
        _manager.AddPrimaryClipChangedListener(_listener);
        _watching = true;
    }

    /// <summary>注销监听（幂等）。</summary>
    public void StopWatching()
    {
        if (!_watching) return;
        _manager.RemovePrimaryClipChangedListener(_listener);
        _watching = false;
    }

    public bool SetText(string? text)
    {
        if (text is null) return false;
        try
        {
            _manager.PrimaryClip = ClipData.NewPlainText("mxui", text);
            ReleaseContent();
            return true;
        }
        catch (Exception) { return false; }
    }

    public string? GetText()
    {
        try
        {
            var clip = _manager.PrimaryClip;
            if (clip is null || clip.ItemCount == 0) return null;
            var item = clip.GetItemAt(0);
            var text = item?.Text?.ToString();
            return string.IsNullOrEmpty(text) ? null : text;
        }
        catch (Exception) { return null; }
    }

    // —— IClipboardProvider：能力位 + 异步形状（平台实现是同步的，包一层已完成的 Task）——

    public bool IsSupported => true;
    public bool IsTextSupported => true;
    public bool IsImageSupported => false;
    public bool IsChangedNotificationSupported => true;

    public Task<bool> SetTextAsync(string? text) => Task.FromResult(SetText(text));
    public Task<string?> GetTextAsync() => Task.FromResult(GetText());
    public async Task<bool> SetImageAsync(ClipboardImage image) =>
        await WriteAsync(new ClipboardOffer(DataTransferPackage.Empty, Image: image)) == ClipboardStatus.Success;
    public Task<ClipboardImage?> GetImageAsync() => Task.FromResult<ClipboardImage?>(null);

    public void Dispose() { ReleaseContent(); StopWatching(); }

    /// <summary>Java 回调桥（与 TextBoxHandler 的 TextWatcherBridge 同一形态：自持有引用,防 GC 回收）。</summary>
    private sealed class Listener : Java.Lang.Object, global::Android.Content.ClipboardManager.IOnPrimaryClipChangedListener
    {
        public event EventHandler? Changed;

        public void OnPrimaryClipChanged() => Changed?.Invoke(this, EventArgs.Empty);
    }
}
