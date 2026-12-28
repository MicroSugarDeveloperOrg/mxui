using System.Runtime.InteropServices;
using System.Text;

namespace MicroSugar.Mxui;

/// <summary>
/// 打开剪贴板，一次取完请求的内容再关闭。经 OLE（<c>Clipboard.GetDataObject</c>）读取时，每取一种格式都要重新打开剪贴板，
/// 中途被别的程序占用就会缺项，而且系统把它说成“没有这种内容”。自己一直开着，别的程序既插不进来，也换不掉内容。
/// </summary>
/// <remarks>
/// 必须用真实的窗口打开：<c>OpenClipboard(NULL)</c> 并不独占，另一个同样传 NULL 的线程能再次打开，它关闭时会把这里的也关掉。
/// </remarks>
internal sealed class WindowsClipboardReader
{
    private const uint UnicodeText = 13, Bitmap = 2, Dib = 8, DibV5 = 17, FileDrop = 15;
    private const int Attempts = 10, Delay = 20;
    // .NET 程序直接放对象时，WinForms 写入的序列化标记；只有它自己能还原。
    private static readonly byte[] SerializedObject = new Guid("FD9EA796-3B13-4370-A679-56106BB288FB").ToByteArray();

    internal DataTransferPackage Data { get; private set; } = DataTransferPackage.Empty;
    internal IReadOnlyList<string> Paths { get; private set; } = Array.Empty<string>();
    internal byte[]? ImageDib { get; private set; }
    /// <summary>内容是 .NET 程序序列化的对象，要由平台的剪贴板接口还原。</summary>
    internal List<string> Serialized { get; } = new();
    internal uint Sequence { get; private set; }

    /// <summary>别的程序一直占用时返回 null。</summary>
    internal static WindowsClipboardReader? Read(ClipboardRequest request)
    {
        var window = CreateWindowExW(0, "STATIC", null, 0, 0, 0, 0, 0, -3, 0, 0, 0); // -3 是 HWND_MESSAGE：只收消息，不显示。
        if (window == 0) throw new InvalidOperationException("Cannot create the clipboard window.");
        var opened = false;
        try
        {
            for (var attempt = 1; !(opened = OpenClipboard(window)); attempt++)
            {
                if (attempt == Attempts) return null;
                Thread.Sleep(Delay);
            }
            var reader = new WindowsClipboardReader();
            foreach (var format in request.Formats) reader.ReadFormat(format);
            if (request.IncludeFiles)
            {
                reader.Paths = ReadPaths(GetClipboardData(FileDrop));
                if (reader.Paths.Count == 0 && !reader.Data.Contains(TransferUriList.Format)) reader.ReadFormat(TransferUriList.Format);
            }
            if (request.IncludeImage && ReliableImage() is var image and not 0) reader.ImageDib = Bytes(image, ClipboardImageBytes);
            // 取延迟提供的内容会改变序号，所以取完再读。
            reader.Sequence = GetClipboardSequenceNumber();
            return reader;
        }
        finally { if (opened) CloseClipboard(); DestroyWindow(window); }
    }

    /// <summary>
    /// 程序放上的格式排在前面，系统由它转换出的格式排在后面。只有 CF_DIB 是程序自己放上的才能读它：系统由位图或 CF_DIBV5
    /// （例如截图、WinRT 复制的图片）转换出的 CF_DIB 会把颜色掩码写两遍，末尾少 3 个像素，本身就是残缺的。
    /// </summary>
    private static uint ReliableImage()
    {
        uint format = 0;
        while ((format = EnumClipboardFormats(format)) != 0)
            if (format == Dib) return Dib;
            else if (format is Bitmap or DibV5) return DibV5; // 系统总能由位图转换出它，像素是完整的。
        return 0;
    }

    // 图片不受传输包的大小限制，只防止异常的巨大内存块。
    private const long ClipboardImageBytes = 512L * 1024 * 1024;

    private void ReadFormat(string format)
    {
        var id = format switch
        {
            DataTransferPackage.Text => UnicodeText,
            DataTransferPackage.Html => RegisterClipboardFormatW("HTML Format"),
            DataTransferPackage.Rtf => RegisterClipboardFormatW("Rich Text Format"),
            _ => RegisterClipboardFormatW(format)
        };
        if (Bytes(id, DataTransferPackage.MaximumBytes - Data.ByteCount) is not { } bytes) return;
        switch (format)
        {
            case DataTransferPackage.Text:
                Data = Data.WithText(Terminated(Encoding.Unicode.GetString(bytes)), format);
                break;
            case DataTransferPackage.Html:
                Data = Data.WithText(WindowsHtmlClipboard.Decode(Terminated(Encoding.UTF8.GetString(bytes))), format);
                break;
            case DataTransferPackage.Rtf:
                Data = Data.WithText(Terminated(AnsiText(bytes)), format);
                break;
            default:
                if (bytes.AsSpan().StartsWith(SerializedObject)) Serialized.Add(format);
                else Data = Data.WithBytes(format, bytes);
                break;
        }
    }

    private static string Terminated(string text) => text.IndexOf('\0') is >= 0 and var end ? text[..end] : text;

    private static unsafe string AnsiText(byte[] bytes)
    {
        fixed (byte* data = bytes) return bytes.Length == 0 ? "" : Marshal.PtrToStringAnsi((nint)data, bytes.Length);
    }

    private static byte[]? Bytes(uint format, long maximum)
    {
        var handle = GetClipboardData(format);
        if (handle == 0) return null;
        var size = (long)GlobalSize(handle);
        if (size > maximum) throw new InvalidOperationException("Transfer budget exceeded.");
        var bytes = new byte[size];
        if (size == 0) return bytes;
        var data = GlobalLock(handle);
        if (data == 0) return null;
        try { Marshal.Copy(data, bytes, 0, bytes.Length); return bytes; }
        finally { GlobalUnlock(handle); }
    }

    private static unsafe string[] ReadPaths(nint drop)
    {
        if (drop == 0) return Array.Empty<string>();
        var paths = new string[DragQueryFileW(drop, uint.MaxValue, null, 0)];
        for (var i = 0u; i < paths.Length; i++)
        {
            var buffer = new char[DragQueryFileW(drop, i, null, 0) + 1];
            fixed (char* text = buffer) paths[i] = new string(buffer, 0, (int)DragQueryFileW(drop, i, text, (uint)buffer.Length));
        }
        return paths;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern nint CreateWindowExW(uint extended, string type, string? name, uint style, int x, int y, int width, int height, nint parent, nint menu, nint instance, nint data);
    [DllImport("user32.dll")] private static extern bool DestroyWindow(nint window);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern uint RegisterClipboardFormatW(string name);
    [DllImport("user32.dll")] private static extern bool OpenClipboard(nint owner);
    [DllImport("user32.dll")] private static extern bool CloseClipboard();
    [DllImport("user32.dll")] private static extern nint GetClipboardData(uint format);
    [DllImport("user32.dll")] private static extern uint EnumClipboardFormats(uint format);
    [DllImport("user32.dll")] private static extern uint GetClipboardSequenceNumber();
    [DllImport("kernel32.dll")] private static extern nint GlobalLock(nint handle);
    [DllImport("kernel32.dll")] private static extern bool GlobalUnlock(nint handle);
    [DllImport("kernel32.dll")] private static extern nuint GlobalSize(nint handle);
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] private static extern unsafe uint DragQueryFileW(nint drop, uint index, char* name, uint length);
}
