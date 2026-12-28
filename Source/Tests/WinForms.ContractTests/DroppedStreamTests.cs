using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using MicroSugar.Mxui.WinForms;

namespace WinForms.ContractTests;

/// <summary>Another process may hand over a stream that was already read to its end, and WinRT sources refuse a request that names two media.</summary>
[TestClass]
public sealed class DroppedStreamTests
{
    private const string Format = "application/x-mxui-test";

    [TestMethod]
    public void AStreamLeftAtItsEndStillDeliversEveryByteWithoutRefusedRequests() => OnStaThread(() =>
    {
        var bytes = Enumerable.Range(1, 9000).Select(value => (byte)value).ToArray();
        var source = new Source(new() { [Format] = bytes });
        var result = ClipboardPlatform.ReadDataObject(new System.Windows.Forms.DataObject(source), [Format]);
        CollectionAssert.AreEqual(bytes, result.GetBytes(Format));
        Assert.AreEqual(0, source.Refused, "A drag reads on every pointer move; only media the source offers are requested.");
    });

    [TestMethod]
    public void VirtualFilesLeftAtTheEndOfTheirStreamsAreReadFromTheStart() => OnStaThread(() =>
    {
        var content = Enumerable.Range(1, 5000).Select(value => (byte)value).ToArray();
        var descriptor = new byte[4 + 592];
        descriptor[0] = 1;
        System.Text.Encoding.Unicode.GetBytes("图片.bin").CopyTo(descriptor, 4 + 72);
        var source = new Source(new() { ["FileGroupDescriptorW"] = descriptor, ["FileContents"] = content });
        using var files = WindowsVirtualFileImports.ReadDrop(new System.Windows.Forms.DataObject(source));
        Assert.IsNotNull(files);
        Assert.AreEqual(1, files.Files.Count);
        Assert.AreEqual("图片.bin", files.Files[0].Name);
        using var read = files.Files[0].OpenReadAsync().GetAwaiter().GetResult();
        using var copy = new MemoryStream(); read.Stream!.CopyTo(copy);
        CollectionAssert.AreEqual(content, copy.ToArray());
    });

    private static void OnStaThread(Action body)
    {
        Exception? failure = null;
        var thread = new Thread(() => { try { body(); } catch (Exception error) { failure = error; } });
        thread.SetApartmentState(ApartmentState.STA); thread.Start(); thread.Join();
        if (failure is not null) throw failure;
    }

    private sealed class Source(Dictionary<string, byte[]> contents) : System.Runtime.InteropServices.ComTypes.IDataObject
    {
        [DllImport("shlwapi.dll")] private static extern nint SHCreateMemStream(byte[] data, int length);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int Seek(nint self, long offset, int origin, nint position);
        private readonly Dictionary<short, byte[]> _contents = contents.ToDictionary(
            pair => unchecked((short)System.Windows.Forms.DataFormats.GetFormat(pair.Key).Id), pair => pair.Value);
        internal int Refused { get; private set; }

        public void GetData(ref FORMATETC format, out STGMEDIUM medium)
        {
            if (QueryGetData(ref format) != 0) { Refused++; throw new COMException("Unsupported format", unchecked((int)0x80040064)); }
            if (format.tymed != TYMED.TYMED_ISTREAM) throw new ArgumentException("One medium at a time"); // As WinUI does, although QueryGetData agreed.
            var bytes = _contents[format.cfFormat];
            var stream = SHCreateMemStream(bytes, bytes.Length);
            Marshal.GetDelegateForFunctionPointer<Seek>(Marshal.ReadIntPtr(Marshal.ReadIntPtr(stream), 5 * nint.Size))(stream, 0, 2, 0);
            medium = new STGMEDIUM { tymed = TYMED.TYMED_ISTREAM, unionmember = stream };
        }
        public int QueryGetData(ref FORMATETC format) => _contents.ContainsKey(format.cfFormat) && (format.tymed & TYMED.TYMED_ISTREAM) != 0 ? 0 : unchecked((int)0x80040064);
        public void GetDataHere(ref FORMATETC format, ref STGMEDIUM medium) => throw new NotSupportedException();
        public int GetCanonicalFormatEtc(ref FORMATETC input, out FORMATETC output) { output = input; return 0x00040130; }
        public void SetData(ref FORMATETC format, ref STGMEDIUM medium, bool release) => throw new NotSupportedException();
        public IEnumFORMATETC EnumFormatEtc(DATADIR direction) => throw new NotSupportedException();
        public int DAdvise(ref FORMATETC format, ADVF advf, IAdviseSink sink, out int connection) { connection = 0; return unchecked((int)0x80040003); }
        public void DUnadvise(int connection) => throw new NotSupportedException();
        public int EnumDAdvise(out IEnumSTATDATA? data) { data = null; return unchecked((int)0x80040003); }
    }
}
