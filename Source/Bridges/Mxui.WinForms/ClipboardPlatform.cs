using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace MicroSugar.Mxui.WinForms;

/// <summary>
/// 应用级剪切板服务（<see cref="IClipboardProvider"/>）在本桥的平台持有物 —— 收拢 WinForms 剪切板 API 与
/// 变化监听的全部平台细节，Handler 只跟本类说话。
///
/// <para>
/// <b>变化监听</b>：WinForms 没有托管事件，标准做法是
/// <c>AddClipboardFormatListener</c> + 一个 message-only 窗口收 <c>WM_CLIPBOARDUPDATE</c>。
/// 窗口在这里创建（HWND_MESSAGE 父级，永远不可见），监听器随本类 Dispose 注销 ——
/// Clipboard.Handler 常驻单例，监听器生命周期跟着它走是正确的。
/// </para>
///
/// <para>
/// <b>绝不抛</b>（契约硬约束）：剪切板被别的进程长时间占用时 WinForms 会抛
/// <c>ExternalException</c> —— 这里全部收掉，读路径返回 null、写路径返回 false。
/// </para>
/// </summary>
public sealed partial class ClipboardPlatform : IDisposable, IClipboardProvider, IClipboardDataProvider
{
    private const int WM_CLIPBOARDUPDATE = 0x031D;

    private ListenerWindow? _listener;

    public event EventHandler? Changed
    {
        add => EnsureListener().Changed += value;
        // 刻意不在这里 EnsureListener()：StopWatching 之后再退订会把那个窗口又建起来 ——
        // 退订不该有"开始监听"的副作用。
        remove => _listener?.Changed -= value;
    }

    private ListenerWindow EnsureListener()
    {
        if (_listener is not null) return _listener;
        _listener = new ListenerWindow();
        if (!AddClipboardFormatListener(_listener.Handle))
            throw new InvalidOperationException("AddClipboardFormatListener failed.");
        return _listener;
    }

    /// <summary>
    /// <see cref="IClipboardProvider"/> 的监听生命周期：建那个 message-only 窗口并注册
    /// <c>WM_CLIPBOARDUPDATE</c>（幂等）。订阅 <see cref="Changed"/> 时也会自动走到这里 ——
    /// 订阅即等价于一次 <see cref="StartWatching"/>。
    /// </summary>
    public void StartWatching() => EnsureListener();

    /// <summary>停掉监听并销毁那个 message-only 窗口（幂等）。未开始时调用安全。</summary>
    public void StopWatching()
    {
        if (_listener is null) return;
        RemoveClipboardFormatListener(_listener.Handle);
        _listener.DestroyHandle();
        _listener.ReleaseHandle();
        _listener = null;
    }

    private ClipboardPersistence? _persistence;

    /// <summary>放上剪贴板并持久化。放不上时抛出异常。</summary>
    private void Publish(DataObject data)
    {
        _persistence ??= new(static () => OleFlushClipboard() >= 0, static (retry, exit) => new RetryTimer(retry, exit), RebaseGeneration);
        _persistence.Commit(() => Clipboard.SetDataObject(data, false), []);
        ReleaseContent();
    }

    private sealed class RetryTimer : IDisposable
    {
        private readonly System.Windows.Forms.Timer _timer = new() { Interval = 250 };
        private readonly int _thread = Environment.CurrentManagedThreadId;
        private readonly Action _exit;
        internal RetryTimer(Action retry, Action exit)
        {
            _exit = exit;
            _timer.Tick += (_, _) => retry();
            _timer.Start();
            Application.ThreadExit += OnThreadExit; // 每个界面线程结束时都会触发。
        }
        private void OnThreadExit(object? sender, EventArgs e) { if (Environment.CurrentManagedThreadId == _thread) _exit(); }
        public void Dispose() { Application.ThreadExit -= OnThreadExit; _timer.Dispose(); }
    }

    // —— 文本 ——

    public bool SetText(string? text)
    {
        if (text is null) return false;   // 契约：不接受 null 写（见 ITextClipboard.SetTextAsync）
        if (text.Length == 0) return false;
        try { var data = new DataObject(); data.SetText(text); Publish(data); return true; }
        catch (Exception) { return false; }
    }

    public string? GetText()
    {
        using var snapshot = ReadContent(new([DataTransferPackage.Text]), default).Snapshot;
        return snapshot?.Data.GetText() is { Length: > 0 } text ? text : null;   // 剪切板为空的口径收敛到 null
    }

    // —— 位图 ——

    public bool SetImage(ClipboardImage image)
    {
        try
        {
            var data = new DataObject();
            AddImage(data, image);
            Publish(data);
            return true;
        }
        catch (Exception) { return false; }
    }

    public ClipboardImage? GetImage()
    {
        using var snapshot = ReadContent(new([], IncludeImage: true), default).Snapshot;
        return snapshot?.Image;
    }

    // 图片以 CF_DIB（一块内存）交换，CF_BITMAP 由系统按需转换。直接放 GDI 位图句柄时，
    // 如果持久化被推迟、期间又有别的程序读取，剪贴板上会留下失效的句柄，图片就丢了。
    internal static void AddImage(DataObject data, ClipboardImage image)
        => data.SetData(DataFormats.Dib, false, new System.IO.MemoryStream(ClipboardDib.Encode(image), writable: false));

    private static ClipboardImage? ReadBitmap(IDataObject data)
    {
        using var bitmap = data.GetData(DataFormats.Bitmap, true) as Bitmap;
        return bitmap is null ? null : FromBitmap(bitmap);
    }

    private const int DibHeader = ClipboardDib.Header;

    // DIB 加上 14 字节文件头就是 BMP，交给 GDI+ 解码各种位深和压缩方式。
    internal static ClipboardImage? FromDib(byte[] dib)
    {
        if (dib.Length < DibHeader) return null;
        int header = BitConverter.ToInt32(dib, 0), depth = BitConverter.ToInt16(dib, 14), compression = BitConverter.ToInt32(dib, 16), colors = BitConverter.ToInt32(dib, 32);
        if (header < DibHeader || header > dib.Length || colors is < 0 or > 256) return null;
        var masks = header == DibHeader ? compression switch { 3 => 12, 6 => 16, _ => 0 } : 0;
        // CF_DIBV5 的头里已有掩码，但系统截图和 WinRT 仍会在头后再放一遍。
        if (header > DibHeader + 12 && compression == 3 && dib.Length >= header + 12 && dib.AsSpan(header, 12).SequenceEqual(dib.AsSpan(DibHeader, 12))) masks = 12;
        var palette = (colors != 0 ? colors : depth <= 8 ? 1 << depth : 0) * 4;
        var file = new byte[14 + dib.Length];
        file[0] = (byte)'B'; file[1] = (byte)'M';
        BitConverter.TryWriteBytes(file.AsSpan(2), file.Length);
        BitConverter.TryWriteBytes(file.AsSpan(10), 14 + header + masks + palette);
        dib.CopyTo(file, 14);
        try
        {
            using var bitmap = new Bitmap(new System.IO.MemoryStream(file));
            return FromBitmap(bitmap);
        }
        catch (ArgumentException) { return null; } // GDI+ 不认识这种 DIB，改用系统转换的位图。
    }

    // —— GDI+ 位图 → RGBA（32bppArgb 即 BGRA 字节序，行序 top-down）——

    internal static ClipboardImage FromBitmap(Bitmap bitmap)
    {
        var bounds = new System.Drawing.Rectangle(0, 0, bitmap.Width, bitmap.Height);
        var data = bitmap.LockBits(bounds, System.Drawing.Imaging.ImageLockMode.ReadOnly, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        try
        {
            var rgba = new byte[bitmap.Width * bitmap.Height * 4];
            unsafe
            {
                var stride = data.Stride;
                fixed (byte* target = rgba)
                {
                    for (var y = 0; y < bitmap.Height; y++)
                    {
                        var row = (byte*)data.Scan0 + y * stride;
                        for (var x = 0; x < bitmap.Width; x++)
                        {
                            var source = x * 4;
                            var targetOffset = (y * bitmap.Width + x) * 4;
                            target[targetOffset] = row[source + 2];
                            target[targetOffset + 1] = row[source + 1];
                            target[targetOffset + 2] = row[source];
                            target[targetOffset + 3] = row[source + 3];
                        }
                    }
                }
            }
            return new ClipboardImage(bitmap.Width, bitmap.Height, rgba);
        }
        finally { bitmap.UnlockBits(data); }
    }

    // —— IClipboardProvider：能力位 + 异步形状（平台实现是同步的，包一层已完成的 Task）——

    public bool IsSupported => true;
    public bool IsTextSupported => true;
    public bool IsImageSupported => true;
    public bool IsChangedNotificationSupported => true;

    public Task<bool> SetTextAsync(string? text) => Task.FromResult(SetText(text));
    public Task<string?> GetTextAsync() => Task.FromResult(GetText());
    public Task<bool> SetImageAsync(ClipboardImage image) => Task.FromResult(SetImage(image));
    public Task<ClipboardImage?> GetImageAsync() => Task.FromResult(GetImage());

    public void Dispose() { ReleaseContent(); _persistence?.Dispose(); _persistence = null; StopWatching(); }

    private sealed class ListenerWindow : NativeWindow
    {
        public event EventHandler? Changed;

        public ListenerWindow()
        {
            // HWND_MESSAGE 父级 = message-only 窗口：永不显示、不进 Z 序、只收广播消息。
            CreateHandle(new CreateParams { Parent = new IntPtr(-3), Style = 0, ExStyle = 0 });
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_CLIPBOARDUPDATE) Changed?.Invoke(this, EventArgs.Empty);
            base.WndProc(ref m);
        }
    }

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool AddClipboardFormatListener(nint hwnd);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool RemoveClipboardFormatListener(nint hwnd);
}
