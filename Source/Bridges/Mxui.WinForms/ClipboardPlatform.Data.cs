using System.IO;
using System.Text;
using System.Windows.Forms;

namespace MicroSugar.Mxui.WinForms;

public sealed partial class ClipboardPlatform : IClipboardFileImportProvider, IClipboardFileExportProvider
{
    [System.Runtime.InteropServices.DllImport("ole32.dll")] private static extern int OleFlushClipboard();
    public bool CanPublishFiles => true;
    public Task<bool> SetFilesAsync(FileExportBatch files, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try { var data = CreateDataObject(files.GetUriData()); AddFiles(data, files); Publish(data); return Task.FromResult(true); }
        catch { return Task.FromResult(false); }
    }
    internal static void AddFiles(DataObject data, FileExportBatch files)
        => data.SetData(DataFormats.FileDrop, false, files.Files.Select(file => file.Path).ToArray());
    public Task<FileImportBatch?> GetFileImportsAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            if (Clipboard.ContainsData("FileGroupDescriptorW")) return Task.FromResult(WindowsVirtualFileImports.ReadClipboard());
            var result = ReadContent(new ClipboardRequest([], IncludeFiles: true), cancellationToken);
            using var snapshot = result.Snapshot;
            return Task.FromResult(result.Status == ClipboardStatus.NoMatch ? new FileImportBatch([]) : snapshot?.Files?.Retain());
        }
        catch { return Task.FromResult<FileImportBatch?>(null); }
    }
    internal static FileImportBatch ReadFileImports(IDataObject data)
        => data.GetData(DataFormats.FileDrop, false) is string[] paths ? NativeFileImports.Paths(paths) :
            FileImportBatch.FromUris(TransferUriList.Parse(ReadDataObject(data, new[] { TransferUriList.Format }).GetText(TransferUriList.Format)));
    internal static string NativeFormat(string mime) => mime switch { DataTransferPackage.Text => DataFormats.UnicodeText, DataTransferPackage.Html => DataFormats.Html, DataTransferPackage.Rtf => DataFormats.Rtf, _ => mime };
    internal static DataObject CreateDataObject(DataTransferPackage package)
    {
        var data = new DataObject();
        foreach (var format in package.Formats)
        {
            object value = format == DataTransferPackage.Html ? WindowsHtmlClipboard.Encode(package.GetText(format)!) :
                format is DataTransferPackage.Text or DataTransferPackage.Rtf ? package.GetText(format)! : new MemoryStream(package.GetBytes(format)!, writable: false);
            data.SetData(NativeFormat(format), false, value);
        }
        return data;
    }
    internal static DataTransferPackage ReadDataObject(IDataObject source, IReadOnlyList<string> formats)
    {
        var data = DataTransferPackage.Empty;
        foreach (var name in formats.Take(DataTransferPackage.MaximumFormats))
        {
            var format = DataTransferPackage.NormalizeFormat(name); var native = NativeFormat(format);
            if (!source.GetDataPresent(native, false)) continue;
            // Read the native value without TryGetData<T>: its typed decoding (NRBF/JSON) needs runtime
            // code generation under NativeAOT. Only text, raw bytes and raw streams are accepted.
            var value = source.GetData(native, false);
            if (value is string text) data = data.WithText(format == DataTransferPackage.Html ? WindowsHtmlClipboard.Decode(text) : text, format);
            else if (value is byte[] bytes) data = data.WithBytes(format, bytes);
            else if (value is Stream stream)
            {
                // Only raw streams, never BinaryFormatter/automatic CLR conversion.
                if (source is System.Runtime.InteropServices.ComTypes.IDataObject raw)
                {
                    try
                    {
                        if (WindowsVirtualFileImports.ReadBytes(raw, native, DataTransferPackage.MaximumBytes - data.ByteCount) is { } content)
                            data = data.WithBytes(format, content);
                    }
                    catch (Exception error) when (error is System.Runtime.InteropServices.COMException or ArgumentException or NotImplementedException) { } // The source cannot deliver this format.
                    continue; // WinForms' own copy of a native stream may be zeros.
                }
                using var copy = new MemoryStream(); var buffer = new byte[8192]; int count;
                if (stream.CanSeek) stream.Position = 0;
                while ((count = stream.Read(buffer, 0, buffer.Length)) > 0)
                { if (copy.Length + count > DataTransferPackage.MaximumBytes) throw new InvalidDataException("Transfer budget exceeded."); copy.Write(buffer, 0, count); }
                data = data.WithBytes(format, copy.ToArray());
            }
        }
        return data;
    }
    public Task<bool> SetDataAsync(DataTransferPackage data, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try { if (data.Formats.Count == 0) return Task.FromResult(false); Publish(CreateDataObject(data)); return Task.FromResult(true); }
        catch { return Task.FromResult(false); }
    }
    public Task<DataTransferPackage?> GetDataAsync(IReadOnlyList<string> formats, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ClipboardReadResult result;
        try { result = ReadContent(ClipboardRequest.Normalize(new(formats.Take(DataTransferPackage.MaximumFormats).ToArray())), cancellationToken); }
        catch (OperationCanceledException) { throw; }
        catch { return Task.FromResult<DataTransferPackage?>(null); }
        using var snapshot = result.Snapshot;
        return Task.FromResult(result.Status == ClipboardStatus.NoMatch ? DataTransferPackage.Empty : snapshot?.Data);
    }
}
