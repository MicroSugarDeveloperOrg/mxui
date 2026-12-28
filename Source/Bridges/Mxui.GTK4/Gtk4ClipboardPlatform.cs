using Gdk;
using GLib;

namespace MicroSugar.Mxui.GTK4;

/// <summary>
/// 应用级剪切板服务（<see cref="IClipboardProvider"/>）在本桥的平台持有物 —— 收拢 GDK4 剪贴板
/// （<c>Gdk.Clipboard.GetDefault()</c>）的异步 API 与纹理互转。
///
/// <para>
/// <b>图片走 <c>Gdk.Texture</c></b>：写：RGBA → <c>MemoryTextureBuilder</c>
/// （R8g8b8a8，行距按 4 字节对齐恰好 width×4）→ <c>SetTexture</c>；
/// GirCore 0.8.1 未提供图片读取包装；由明确的 GDK async ABI 读取并转换预乘纹理，
/// 完成时释放原生返回对象，因此细粒度能力同时报告图片读取与写入。
/// </para>
///
/// <para>
/// changed 信号表示剪贴板所有权变化；实际推送范围由 GDK 后端决定。
/// </para>
/// </summary>
public sealed partial class Gtk4ClipboardPlatform : IDisposable, IClipboardProvider, IClipboardCapabilitiesProvider, IClipboardDataProvider
{
    // GDK4 的剪贴板挂在 Display 上（没有静态 GetDefault —— 反射核对过 GirCore 0.8.1 的成员面，
    // 取法是 display.GetClipboard()）。
    //
    // 刻意【不在构造期】取：Display 要 GTK 初始化之后才有，而应用级 Provider 是在 Build() 里
    // 构造的 —— 那一刻取会拿到 null（GTK3 侧实测过同一个坑，会直接 NRE 让进程起不来）。
    // 与 DisplayProvider 同一条立场：Provider 的构造不许抓平台资源。取到就缓存，取不到留 null。
    //
    // ⚠️ 2026-09-29 顺带修复：原实现在取到 display 之后是**无条件 throw**（变量取了却没用），
    // 于是 Gtk4ClipboardPlatform 只要被构造就必然抛 —— 这个缺陷一直没暴露，是因为
    // 该桥此前根本没登记 IClipboard（handler 从未被创建）。
    private Gdk.Clipboard? _clipboard;

    private Gdk.Clipboard? ClipboardOrNull()
    {
        if (_clipboard is not null) return _clipboard;
        try
        {
            var display = Gdk.Display.GetDefault();
            if (display is null) return null;      // 还没初始化：留到下次再取
            _clipboard = display.GetClipboard();
        }
        catch (Exception) { _clipboard = null; }
        return _clipboard;
    }

    EventHandler? _changed;
    bool _watching;

    /// <summary>变化通知。订阅时自动开始监听（等价于一次 <see cref="StartWatching"/>），
    /// 退订由 Core 的监听生命周期调度（<see cref="StopWatching"/>）。</summary>
    public event EventHandler? Changed
    {
        add { StartWatching(); _changed += value; }
        remove => _changed -= value;
    }

    // 构造期不订阅信号：那属于 StartWatching 的职责（有人订阅了才会被调用）。
    public Gtk4ClipboardPlatform() { }

    /// <summary><see cref="IClipboardProvider"/> 的监听生命周期：订阅 <c>OnChanged</c>（幂等）。</summary>
    public void StartWatching()
    {
        if (_watching) return;

        var clipboard = ClipboardOrNull();
        // 显示未就绪：不抛，留给下一次（新订阅者 / 显式 StartWatching）再试。
        if (clipboard is null) return;

        clipboard.OnChanged += OnChanged;
        _watching = true;
    }

    /// <summary>退订（幂等）。</summary>
    public void StopWatching()
    {
        if (!_watching) return;
        _clipboard?.OnChanged -= OnChanged;
        _watching = false;
    }

    private void OnChanged(Gdk.Clipboard sender, EventArgs args)
        => _changed?.Invoke(this, args);

    public bool SetText(string? text)
    {
        if (text is null) return false;
        try
        {
            var clipboard = ClipboardOrNull();
            if (clipboard is null) return false;
            clipboard.SetText(text);
            return true;
        }
        catch (Exception) { return false; }
    }

    public async Task<string?> GetTextAsync()
    {
        try
        {
            var clipboard = ClipboardOrNull();
            if (clipboard is null) return null;
            var text = await clipboard.ReadTextAsync();
            return string.IsNullOrEmpty(text) ? null : text;
        }
        catch (Exception) { return null; }
    }

    public bool SetImage(ClipboardImage image)
    {
        if (image is null) return false;
        try
        {
            var clipboard = ClipboardOrNull();
            if (clipboard is null) return false;
            using var bytes = Bytes.New(image.Rgba32);
            using var builder = MemoryTextureBuilder.New();
            {
                builder.Width = image.PixelWidth;
                builder.Height = image.PixelHeight;
                builder.Format = MemoryFormat.R8g8b8a8;
                builder.Bytes = bytes;
                builder.Stride = (ulong)(image.PixelWidth * 4);   // RGBA 每像素 4 字节，天然 4 对齐
            };
            using var texture = builder.Build();
            clipboard.SetTexture(texture);
            return true;
        }
        catch (Exception) { return false; }
    }

    public async Task<ClipboardImage?> GetImageAsync()
    {
        try
        {
            var clipboard = ClipboardOrNull();
            return clipboard is null ? null : await Gtk4ClipboardTextureReader.ReadAsync(clipboard.Handle.DangerousGetHandle());
        }
        catch { return null; }
    }

    // —— IClipboardProvider：能力位 + 异步形状（GetTextAsync / GetImageAsync 已是平台原生形态）——

    public bool IsSupported => true;
    public bool IsTextSupported => true;
    public bool IsImageSupported => true;
    public ClipboardCapabilities Capabilities => ClipboardCapabilities.WriteFiles | ClipboardCapabilities.ReadFiles | ClipboardCapabilities.ReadData | ClipboardCapabilities.WriteData | ClipboardCapabilities.ReadText
        | ClipboardCapabilities.WriteText | ClipboardCapabilities.ReadImage | ClipboardCapabilities.WriteImage
        | ClipboardCapabilities.ChangedNotification;
    public bool IsChangedNotificationSupported => true;

    public Task<bool> SetTextAsync(string? text) => Task.FromResult(SetText(text));
    public Task<bool> SetImageAsync(ClipboardImage image) => Task.FromResult(SetImage(image));

    public void Dispose() { ReleaseContent(); StopWatching(); }
}
