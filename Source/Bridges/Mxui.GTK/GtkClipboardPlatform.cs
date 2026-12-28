namespace MicroSugar.Mxui.GTK;

/// <summary>
/// 应用级剪切板服务（<see cref="IClipboardProvider"/>）在本桥的平台持有物 —— 收拢 GTK3 剪贴板
/// （默认 <c>CLIPBOARD</c> 选区）的同步 API 与 <c>OwnerChange</c> 信号。
///
/// <para>
/// <b>图片走 <c>Gdk.Pixbuf </c></b>：GTK 剪贴板的图像档就是 Pixbuf。写：
/// RGBA 字节（行对齐按 4 字节对齐 — RGBA 每像素恰 4 字节，rowstride = width × 4）
/// → <c>Pixbuf.NewFromData</c> → <c>SetImage</c>；读：
/// <c>WaitIsImageAvailable</c> → <c>WaitForImage</c> → Pixbuf →
/// 按 <c>Rowstride</c>/<c>NChannels</c> 逐行取回 RGBA（n_channels=3 的无 alpha 源
/// 透明补 255）。
/// </para>
///
/// <para>
/// <b>绝不抛</b>：Gtk.Clipboard 在无 X 会话 / 显示关闭时可能抛 — 全部收掉。
/// </para>
/// </summary>
public sealed partial class GtkClipboardPlatform : IDisposable, IClipboardProvider, IClipboardDataProvider
{
    // 刻意【不在构造期】取 Gtk.Clipboard：显示尚未就绪时 gtk_clipboard_get_for_display
    // 断言失败并返回 null（实测：应用级 Provider 在 Build() 里构造，那一刻 GTK 还没初始化，
    // 于是 StartWatching 直接 NRE、进程起不来）。与 DisplayProvider 同一条立场 ——
    // Provider 的构造不许抓平台资源。取到就缓存；取不到留 null，下次再试。
    private Native.Clipboard? _clipboard;

    private Native.Clipboard? ClipboardOrNull()
    {
        if (_clipboard is not null) return _clipboard;
        try { _clipboard = Native.Clipboard.Get(); }
        catch (Exception) { _clipboard = null; }
        return _clipboard;
    }

    EventHandler? _changed;
    UIntPtr _watching;

    /// <summary>变化通知。订阅时自动开始监听（等价于一次 <see cref="StartWatching"/>），
    /// 退订由 Core 的监听生命周期调度（<see cref="StopWatching"/>）。</summary>
    public event EventHandler? Changed
    {
        add { StartWatching(); _changed += value; }
        remove => _changed -= value;
    }

    public nint Handle => ClipboardOrNull()?.Handle ?? IntPtr.Zero;

    // 构造期不订阅信号：那属于 StartWatching 的职责（有人订阅了才会被调用）。
    public GtkClipboardPlatform() { }

    /// <summary><see cref="IClipboardProvider"/> 的监听生命周期：订阅 <c>OwnerChange</c>（幂等）。</summary>
    public void StartWatching()
    {
        if (_watching != UIntPtr.Zero) return;

        var clipboard = ClipboardOrNull();
        // 显示未就绪（GTK 还没初始化）：不抛，留给下一次（新订阅者 / 显式 StartWatching）再试。
        if (clipboard is null) return;

        _watching = clipboard.Watch(() => _changed?.Invoke(this, EventArgs.Empty));
    }

    /// <summary>退订（幂等）。</summary>
    public void StopWatching()
    {
        if (_watching == UIntPtr.Zero) return;
        _clipboard?.Unwatch(_watching);
        _watching = UIntPtr.Zero;
    }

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

    public string? GetText()
    {
        try
        {
            var clipboard = ClipboardOrNull();
            if (clipboard is null) return null;
            var text = clipboard.WaitForText();
            return string.IsNullOrEmpty(text) ? null : text;
        }
        catch (Exception) { return null; }
    }

    public bool SetImage(ClipboardImage image)
    {
        try
        {
            // 旧版 GdkSharp 未封装 gdk_pixbuf_new_from_data（数据生命周期陷阱：Pixbuf 不拷贝
            // 传入缓冲），改走 gdk_pixbuf_new + 直写像素 —— 缓冲归 Pixbuf 自己持有，
            // 剪贴板引用它多久都安全。rowstride 由 GDK 决定，必须读回而不是按 w*4 猜。
            var pixbuf = Gdk3Interop.PixbufNew(image.PixelWidth, image.PixelHeight);
            if (pixbuf == IntPtr.Zero) return false;
            try
            {
                var rowstride = Gdk3Interop.PixbufGetRowstride(pixbuf);
                var pixels = Gdk3Interop.PixbufGetPixels(pixbuf);
                unsafe
                {
                    var target = (byte*)pixels;
                    var source = image.Rgba32;
                    for (var y = 0; y < image.PixelHeight; y++)
                    {
                        for (var x = 0; x < image.PixelWidth; x++)
                        {
                            var sourceOffset = (y * image.PixelWidth + x) * 4;
                            var write = y * rowstride + x * 4;
                            target[write] = source[sourceOffset];
                            target[write + 1] = source[sourceOffset + 1];
                            target[write + 2] = source[sourceOffset + 2];
                            target[write + 3] = source[sourceOffset + 3];
                        }
                    }
                }
                var clipboard = ClipboardOrNull();
                if (clipboard is null) return false;
                Gdk3Interop.ClipboardSetImage(clipboard.Handle, pixbuf);
                return true;
            }
            finally { Gdk3Interop.PixbufUnref(pixbuf); }
        }
        catch (Exception) { return false; }
    }

    private static unsafe byte[] EncodePng(ClipboardImage image)
    {
        using var buffer = new Native.Pixbuf(image.PixelWidth, image.PixelHeight);
        var stride = buffer.Rowstride;
        int size = checked(image.PixelWidth * 4);
        for (int y = 0; y < image.PixelHeight; y++)
            System.Runtime.InteropServices.Marshal.Copy(image.Rgba32, y * size, buffer.Pixels + y * stride, size);
        IntPtr bytes = IntPtr.Zero, error = IntPtr.Zero;
        UIntPtr length = UIntPtr.Zero;
        try
        {
            fixed (byte* format = Native.Utf8.Terminated("png"))
                if (Native.Abi.gdk_pixbuf_save_to_bufferv(buffer.Handle, (IntPtr)(&bytes), (IntPtr)(&length),
                    (IntPtr)format, IntPtr.Zero, IntPtr.Zero, (IntPtr)(&error)) == 0)
                    throw new System.IO.IOException(Native.Callbacks.TakeError(ref error));
            if (length.ToUInt64() > DataTransferPackage.MaximumBytes) throw new System.IO.InvalidDataException();
            var result = new byte[(int)length.ToUInt32()];
            System.Runtime.InteropServices.Marshal.Copy(bytes, result, 0, result.Length);
            return result;
        }
        finally { Native.Abi.g_free(bytes); }
    }

    private static ClipboardImage ReadPixels(IntPtr pixbuf)
    {
        var width = Native.Abi.gdk_pixbuf_get_width(pixbuf);
        var height = Native.Abi.gdk_pixbuf_get_height(pixbuf);
        var rowstride = Native.Abi.gdk_pixbuf_get_rowstride(pixbuf);
        var channels = Native.Abi.gdk_pixbuf_get_n_channels(pixbuf);
        var rgba = new byte[checked(width * height * 4)];

        // 绑定里 Pixbuf.Pixels 是 IntPtr（原生缓冲）—— unsafe 指针逐行取回。
        unsafe
        {
            var basePtr = (byte*)Native.Abi.gdk_pixbuf_get_pixels(pixbuf);
            for (var y = 0; y < height; y++)
            {
                for (var x = 0; x < width; x++)
                {
                    var source = y * rowstride + x * channels;
                    var target = (y * width + x) * 4;
                    rgba[target] = basePtr[source];
                    rgba[target + 1] = basePtr[source + 1];
                    rgba[target + 2] = basePtr[source + 2];
                    // n_channels == 3 的无 alpha 源：没有 alpha 通道可读，补全不透明。
                    rgba[target + 3] = channels >= 4 ? basePtr[source + 3] : (byte)255;
                }
            }
        }
        return new ClipboardImage(width, height, rgba);
    }

    public ClipboardImage? GetImage()
    {
        try
        {
            var clipboard = ClipboardOrNull();
            if (clipboard is null) return null;
            if (Native.Abi.gtk_clipboard_wait_is_image_available(clipboard.Handle) == 0) return null;
            var pixbuf = Native.Abi.gtk_clipboard_wait_for_image(clipboard.Handle);
            if (pixbuf == IntPtr.Zero) return null;
            try
            {
                return ReadPixels(pixbuf);
            }
            finally { Native.Abi.g_object_unref(pixbuf); }
        }
        catch (Exception) { return null; }
    }

    // —— IClipboardProvider：能力位 + 异步形状（GTK3 的 API 是同步阻塞式的，包一层已完成 Task）——

    public bool IsSupported => true;
    public bool IsTextSupported => true;
    public bool IsImageSupported => true;
    public bool IsChangedNotificationSupported => true;

    public Task<bool> SetTextAsync(string? text) => Task.FromResult(SetText(text));
    public Task<string?> GetTextAsync() => Task.FromResult(GetText());
    public Task<bool> SetImageAsync(ClipboardImage image) => Task.FromResult(SetImage(image));
    public Task<ClipboardImage?> GetImageAsync() => Task.FromResult(GetImage());

    public void Dispose() { ReleaseContent(); StopWatching(); }
}
