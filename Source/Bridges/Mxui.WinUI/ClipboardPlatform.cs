using Microsoft.UI.Xaml.Media.Imaging;
using System.Runtime.InteropServices.WindowsRuntime;
using Windows.ApplicationModel.DataTransfer;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;

namespace MicroSugar.Mxui.WinUI;

/// <summary>
/// 应用级剪切板服务（<see cref="IClipboardProvider"/>）在本桥的平台持有物 —— 收拢 WinRT 剪切板 API
/// （<c>Windows.ApplicationModel.DataTransfer.Clipboard</c>）的异步形态与
/// 剪切板位图（Core 的 ClipboardImage）⇄ 位图流的互转。
///
/// <para>
/// <b>图片走 PNG 流</b>：WinUI 剪贴板的位图档是"一条可随机访问的图像流"
/// （<c>RandomAccessStreamReference</c>），PNG 是双方都解码得动的交换格式 ——
/// 写：RGBA → <c>SoftwareBitmap</c> → <c>BitmapEncoder</c>(PNG) → 内存流；
/// 读：<c>GetBitmapAsync</c> → <c>BitmapDecoder</c> → <c>GetPixelDataAsync</c>
/// （Rgba8 + <b>Straight</b> alpha —— 剪切板位图契约是非预乘 RGBA）。
/// </para>
///
/// <para>
/// <b>绝不抛</b>：剪切板被别的进程占用时 WinRT 会抛 <c>COMException</c> ——
/// 全部收掉（读路径 null、写路径 false）。
/// </para>
/// </summary>
public sealed partial class ClipboardPlatform : IClipboardProvider, IDisposable, IClipboardDataProvider
{
    EventHandler? _changed;
    bool _watching;

    /// <summary>变化通知。订阅时自动开始监听（等价于一次 <see cref="StartWatching"/>），
    /// 退订由 Core 的监听生命周期调度（<see cref="StopWatching"/>）。</summary>
    public event EventHandler? Changed
    {
        add { StartWatching(); _changed += value; }
        remove => _changed -= value;
    }

    // 构造期不订阅平台事件：那属于 StartWatching 的职责（有人订阅了才会被调用）。
    public ClipboardPlatform() { }

    /// <summary><see cref="IClipboardProvider"/> 的监听生命周期：订阅 WinRT 的
    /// <c>Clipboard.ContentChanged</c>（幂等）。</summary>
    public void StartWatching()
    {
        if (_watching) return;
        Clipboard.ContentChanged += OnContentChanged;
        _watching = true;
    }

    /// <summary>退订（幂等）。<c>ContentChanged</c> 是静态事件，退了才不占资源。</summary>
    public void StopWatching()
    {
        if (!_watching) return;
        Clipboard.ContentChanged -= OnContentChanged;
        _watching = false;
    }

    private void OnContentChanged(object? sender, object e) => _changed?.Invoke(this, EventArgs.Empty);

    // —— IClipboardProvider：能力位（读写成员见下，其中 GetTextAsync / SetImageAsync /
    // GetImageAsync 本就是平台的原生异步形态，直接满足接口）——

    public bool IsSupported => true;
    public bool IsTextSupported => true;
    public bool IsImageSupported => true;
    public bool IsChangedNotificationSupported => true;

    public Task<bool> SetTextAsync(string? text) => Task.FromResult(SetText(text));

    public void Dispose() { ReleaseContent(); _persistence?.Dispose(); _persistence = null; StopWatching(); }

    private ClipboardPersistence? _persistence;

    /// <summary>放上剪贴板并持久化。放不上时抛出异常，<paramref name="streams"/> 仍归调用方。</summary>
    private void Publish(DataPackage package, IReadOnlyList<IRandomAccessStream> streams)
    {
        _persistence ??= new(static () => { try { Clipboard.Flush(); return true; } catch (Exception) { return false; } },
            static (retry, exit) => Microsoft.UI.Dispatching.DispatcherQueue.GetForCurrentThread() is { } queue ? new RetryTimer(queue, retry, exit) : null,
            RebaseGeneration);
        _persistence.Commit(() => Clipboard.SetContent(package), streams);
        ReleaseContent();
    }

    private sealed class RetryTimer : IDisposable
    {
        private readonly Microsoft.UI.Dispatching.DispatcherQueueTimer _timer;
        private readonly Microsoft.UI.Dispatching.DispatcherQueue _queue;
        private readonly Action _exit;
        internal RetryTimer(Microsoft.UI.Dispatching.DispatcherQueue queue, Action retry, Action exit)
        {
            _queue = queue;
            _exit = exit;
            _queue.ShutdownStarting += OnShutdownStarting;
            _timer = queue.CreateTimer();
            _timer.Interval = TimeSpan.FromMilliseconds(250);
            _timer.Tick += (_, _) => retry();
            _timer.Start();
        }
        private void OnShutdownStarting(Microsoft.UI.Dispatching.DispatcherQueue sender, Microsoft.UI.Dispatching.DispatcherQueueShutdownStartingEventArgs e) => _exit();
        public void Dispose() { _queue.ShutdownStarting -= OnShutdownStarting; _timer.Stop(); }
    }

    public bool SetText(string? text)
    {
        if (text is null) return false;
        try
        {
            var package = new DataPackage { RequestedOperation = DataPackageOperation.Copy };
            package.SetText(text);
            Publish(package, []);
            return true;
        }
        catch (Exception) { return false; }
    }

    public async Task<string?> GetTextAsync()
    {
        try
        {
            var content = Clipboard.GetContent();
            if (!content.Contains(StandardDataFormats.Text)) return null;
            var text = await content.GetTextAsync();
            return text.Length == 0 ? null : text;
        }
        catch (Exception) { return null; }
    }

    public async Task<bool> SetImageAsync(ClipboardImage image)
    {
        var streams = new List<IRandomAccessStream>();
        try
        {
            var package = new DataPackage { RequestedOperation = DataPackageOperation.Copy };
            await AddImageAsync(package, image, streams);
            Publish(package, streams);
            return true;
        }
        catch (Exception) { foreach (var stream in streams) stream.Dispose(); return false; }
    }

    private static async Task AddImageAsync(DataPackage package, ClipboardImage image, List<IRandomAccessStream> streams)
    {
        var png = new InMemoryRandomAccessStream();
        streams.Add(png);
        var encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId, png);
        // 直接经编码器写像素（Rgba8 + Straight → PNG 流）—— 绑定上的 SoftwareBitmap
        // 没有 SetPixelData，也不需要这个中间对象。
        encoder.SetPixelData(BitmapPixelFormat.Rgba8, BitmapAlphaMode.Straight,
            (uint)image.PixelWidth, (uint)image.PixelHeight, 96d, 96d, image.Rgba32);
        await encoder.FlushAsync();
        png.Seek(0);
        package.SetBitmap(RandomAccessStreamReference.CreateFromStream(png));
        // SetBitmap 在剪贴板上只有位图句柄，系统由它转换出的 CF_DIB 是残缺的（见 WindowsClipboardReader），
        // 粘贴到画图等程序会错位，所以自己放上完整的一份。
        var dib = new InMemoryRandomAccessStream();
        streams.Add(dib);
        await dib.WriteAsync(ClipboardDib.Encode(image).AsBuffer());
        dib.Seek(0);
        package.SetData("DeviceIndependentBitmap", dib);
    }

    public async Task<ClipboardImage?> GetImageAsync()
    {
        try
        {
            return await ReadImageAsync(Clipboard.GetContent());
        }
        catch (Exception) { return null; }
    }

    private static async Task<ClipboardImage?> ReadImageAsync(DataPackageView content)
    {
        if (!content.Contains(StandardDataFormats.Bitmap)) return null;

        var reference = await content.GetBitmapAsync();
        using var stream = await reference.OpenReadAsync();
        var decoder = await BitmapDecoder.CreateAsync(stream);
        var pixelData = await decoder.GetPixelDataAsync(
            BitmapPixelFormat.Rgba8, BitmapAlphaMode.Straight,
            new BitmapTransform(),
            ExifOrientationMode.IgnoreExifOrientation,
            ColorManagementMode.DoNotColorManage);
        return new ClipboardImage(
            (int)decoder.OrientedPixelWidth, (int)decoder.OrientedPixelHeight,
            pixelData.DetachPixelData());
    }
}
