using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Windows.Forms;
using ComData = System.Runtime.InteropServices.ComTypes.IDataObject;

namespace MicroSugar.Mxui.WinForms;

/// <summary>Indexed FILECONTENTS is not a CLR serialized object. Read its native
/// stream while the source apartment/drop callback is alive, then hand off staging.</summary>
internal static class WindowsVirtualFileImports
{
    [DllImport("ole32.dll")] private static extern int OleGetClipboard(out nint data);
    [DllImport("ole32.dll")] private static extern void ReleaseStgMedium(ref RawMedium medium);
    [DllImport("kernel32.dll")] private static extern nint GlobalLock(nint handle);
    [DllImport("kernel32.dll")] private static extern bool GlobalUnlock(nint handle);
    [DllImport("kernel32.dll")] private static extern nuint GlobalSize(nint handle);
    [StructLayout(LayoutKind.Sequential)] private struct RawMedium { public int Type; public nint Data; public nint Release; }
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int Get(nint self, ref FORMATETC format, out RawMedium medium);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int Read(nint self, nint buffer, int count, out int read);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int Seek(nint self, long offset, int origin, nint position);
    internal static FileImportBatch? ReadClipboard()
    {
        if (OleGetClipboard(out var data) < 0 || data == 0) return null;
        try
        {
            var get = Marshal.GetDelegateForFunctionPointer<Get>(Marshal.ReadIntPtr(Marshal.ReadIntPtr(data), 3 * nint.Size));
            return ReadFiles((index, name) =>
            {
                RawMedium medium = default; var error = 0;
                foreach (var type in FileMedia) { var format = Format(index, name, type); error = get(data, ref format, out medium); if (error >= 0) break; }
                Marshal.ThrowExceptionForHR(error);
                try { return (OpenMedium(medium), () => ReleaseStgMedium(ref medium)); }
                catch { ReleaseStgMedium(ref medium); throw; }
            });
        }
        finally { Marshal.Release(data); }
    }
    internal static FileImportBatch? ReadDrop(System.Windows.Forms.IDataObject data)
    {
        // DataObject implements this interface directly: no reflection, RCW
        // activation or general-purpose object deserialization is requested.
        if (data is not ComData native || !data.GetDataPresent("FileGroupDescriptorW", false)) return null;
        return ReadFiles((index, name) =>
        {
            var medium = GetMedium(native, index, name, FileMedia);
            var raw = new RawMedium { Type = (int)medium.tymed, Data = medium.unionmember };
            Action release = medium.pUnkForRelease is null ? () => ReleaseStgMedium(ref raw) : () => GC.KeepAlive(medium.pUnkForRelease);
            // With pUnkForRelease the framework's managed wrapper owns the native
            // release object. Do not independently free its union member.
            try { return (OpenMedium(raw), release); } catch { release(); throw; }
        });
    }
    /// <summary>
    /// 直接取一种格式的原始字节。WinForms 读取流时按长度分配缓冲区，却不检查实际读到多少：
    /// 对方给的流如果已经读到末尾，会得到长度正确但全为 0 的内容。这里先回到开头，再读到结束。
    /// </summary>
    internal static byte[]? ReadBytes(ComData native, string name, int maximum)
    {
        // 只取对方答应的介质：拖动时每次鼠标移动都会读取，向已经拒绝的介质请求只会反复产生异常。
        var offered = Array.FindAll(DataMedia, type => { var format = Format(-1, name, type); return native.QueryGetData(ref format) == 0; });
        if (offered.Length == 0) return null;
        var medium = GetMedium(native, -1, name, offered);
        var raw = new RawMedium { Type = (int)medium.tymed, Data = medium.unionmember };
        try
        {
            using var stream = OpenMedium(raw);
            using var copy = new MemoryStream();
            var buffer = new byte[8192]; int count;
            while ((count = stream.Read(buffer, 0, buffer.Length)) > 0)
            {
                if (copy.Length + count > maximum) throw new InvalidDataException("Transfer budget exceeded.");
                copy.Write(buffer, 0, count);
            }
            return copy.ToArray();
        }
        finally { if (medium.pUnkForRelease is null) ReleaseStgMedium(ref raw); else GC.KeepAlive(medium.pUnkForRelease); }
    }
    // 每次只请求一种介质。合并请求时，WinRT 的数据源（例如 WinUI 程序拖出的内容）对 QueryGetData 答应，GetData 却返回 E_INVALIDARG。
    // 文件先要流，不必整个装进内存；一般内容先要内存块，绝大多数程序给的就是它，拖动时不会反复失败。
    private static readonly TYMED[] FileMedia = { TYMED.TYMED_ISTREAM, TYMED.TYMED_HGLOBAL }, DataMedia = { TYMED.TYMED_HGLOBAL, TYMED.TYMED_ISTREAM };
    private static STGMEDIUM GetMedium(ComData native, int index, string name, TYMED[] media)
    {
        for (var i = 0; ; i++)
        {
            var format = Format(index, name, media[i]);
            try { native.GetData(ref format, out var medium); return medium; }
            catch (Exception error) when (i + 1 < media.Length && error is COMException or ArgumentException or NotImplementedException) { }
        }
    }
    private static FORMATETC Format(int index, string name, TYMED type) => new() { cfFormat = unchecked((short)DataFormats.GetFormat(name).Id), dwAspect = DVASPECT.DVASPECT_CONTENT, lindex = index, tymed = type };
    internal static FileImportBatch ReadFiles(Func<int, string, (Stream Stream, Action Release)> open)
    {
        var files = new List<ImportedFile>();
        try
        {
            byte[] descriptors;
            var header = open(-1, "FileGroupDescriptorW");
            try
            {
                using var source = header.Stream; using var bounded = new ImportReadStream(source, 4 + TransferUriList.MaximumItems * 592); using var copy = new MemoryStream(); bounded.CopyTo(copy); descriptors = copy.ToArray();
            }
            finally { header.Release(); }
            var names = ParseDescriptors(descriptors); long remaining = 268435456;
            for (var i = 0; i < names.Count; i++)
            {
                var content = open(i, "FileContents");
                try { using var source = content.Stream; var file = VirtualFileImport.Capture(names[i], source, Math.Min(67108864, remaining)); files.Add(file); remaining -= file.Length ?? 0; }
                finally { content.Release(); }
            }
            return new(files);
        }
        finally { foreach (var file in files) file.Dispose(); }
    }
    internal static IReadOnlyList<string> ParseDescriptors(byte[] bytes)
    {
        if (bytes.Length < 4) throw new FormatException("Missing FILEGROUPDESCRIPTORW header.");
        var count = BitConverter.ToUInt32(bytes, 0);
        if (count == 0 || count > TransferUriList.MaximumItems || bytes.Length < 4L + count * 592) throw new FormatException("Invalid file descriptor count.");
        var names = new List<string>();
        for (var i = 0; i < count; i++)
        {
            var offset = 4 + i * 592;
            if ((BitConverter.ToUInt32(bytes, offset) & 4) != 0 && (BitConverter.ToUInt32(bytes, offset + 36) & 16) != 0) throw new NotSupportedException("Directory promises are not files.");
            var value = System.Text.Encoding.Unicode.GetString(bytes, offset + 72, 520); var end = value.IndexOf('\0');
            if (end < 0 || end == 0) throw new FormatException("Invalid virtual file name.");
            names.Add(value.Substring(0, end));
        }
        return names;
    }
    private static Stream OpenMedium(RawMedium medium)
    {
        if (medium.Data == 0) throw new IOException("Empty storage medium.");
        if (medium.Type == (int)TYMED.TYMED_ISTREAM)
        {
            // Sources may leave the stream at its end. Not every source can seek; reading then starts wherever it was left.
            _ = Marshal.GetDelegateForFunctionPointer<Seek>(Marshal.ReadIntPtr(Marshal.ReadIntPtr(medium.Data), 5 * nint.Size))(medium.Data, 0, 0, 0);
            return new NativeReadStream(medium.Data, true);
        }
        if (medium.Type == (int)TYMED.TYMED_HGLOBAL) return new NativeReadStream(medium.Data, false);
        throw new NotSupportedException("Virtual files require IStream or HGLOBAL.");
    }
    private sealed class NativeReadStream : Stream
    {
        private readonly nint _data, _memory; private readonly long _length; private readonly Read? _read;
        private long _position; private bool _disposed;
        internal NativeReadStream(nint data, bool stream)
        {
            _data = data;
            if (stream) _read = Marshal.GetDelegateForFunctionPointer<Read>(Marshal.ReadIntPtr(Marshal.ReadIntPtr(data), 3 * nint.Size));
            else { _length = checked((long)GlobalSize(data)); if (_length > 0) { _memory = GlobalLock(data); if (_memory == 0) throw new IOException("Cannot lock virtual file."); } }
        }
        public override int Read(byte[] buffer, int offset, int count)
        {
            if (_disposed) throw new ObjectDisposedException(nameof(NativeReadStream));
            if (offset < 0 || count < 0 || offset > buffer.Length - count) throw new ArgumentOutOfRangeException(nameof(count));
            count = Math.Min(count, 65536);
            if (count == 0) return 0;
            if (_read is null) { count = (int)Math.Min(count, _length - _position); if (count == 0) return 0; Marshal.Copy(_memory + checked((int)_position), buffer, offset, count); _position += count; return count; }
            var memory = Marshal.AllocHGlobal(count);
            try { Marshal.ThrowExceptionForHR(_read(_data, memory, count, out var read)); if (read < 0 || read > count) throw new IOException("Invalid IStream read."); Marshal.Copy(memory, buffer, offset, read); return read; }
            finally { Marshal.FreeHGlobal(memory); }
        }
        public override bool CanRead => !_disposed; public override bool CanSeek => false; public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException(); public override long Position { get => _position; set => throw new NotSupportedException(); }
        public override void Flush() { } public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException(); public override void SetLength(long value) => throw new NotSupportedException(); public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        protected override void Dispose(bool disposing) { if (!_disposed) { _disposed = true; if (_memory != 0) GlobalUnlock(_data); } base.Dispose(disposing); }
    }
}
