using System.IO;
using System.Runtime.InteropServices.JavaScript;

namespace MicroSugar.Mxui.Wasm;

internal static partial class WasmFileImports
{
    [JSImport("captureDroppedFileImports", "mxui")]
    internal static partial JSObject CaptureDrop();
    [JSImport("clipboardReadFileImports", "mxui")]
    internal static partial Task<JSObject?> ReadClipboard();
    [JSImport("readImportFileChunk", "mxui")]
    internal static partial Task<string> ReadChunk(JSObject file, double offset, int length);
    internal static FileImportBatch Create(JSObject collection)
    {
        var files = new List<ImportedFile>();
        try
        {
            var count = collection.GetPropertyAsInt32("length");
            if (count < 0 || count > TransferUriList.MaximumItems) throw new FormatException("Too many browser files.");
            for (var i = 0; i < count; i++)
            {
                var file = collection.GetPropertyAsJSObject(i.ToString(System.Globalization.CultureInfo.InvariantCulture))!;
                try
                {
                    var length = file.GetPropertyAsDouble("size");
                    if (!double.IsFinite(length) || length < 0 || length > 9007199254740991d) throw new FormatException("Invalid browser file size.");
                    var size = checked((long)length);
                    files.Add(new(file.GetPropertyAsString("name") ?? "clipboard", length: size, contentType: file.GetPropertyAsString("type"),
                        openReadAsync: _ => Task.FromResult<Stream?>(new BlobStream(file, size)), lease: file));
                }
                catch { file.Dispose(); throw; }
            }
            foreach (var uri in TransferUriList.Parse(collection.GetPropertyAsString("uriList"))) files.Add(FileImportBatch.FromUri(uri));
            return new(files);
        }
        finally { foreach (var file in files) file.Dispose(); }
    }
    private sealed class BlobStream(JSObject file, long length) : Stream
    {
        private long _position;
        private bool _disposed;
        public override bool CanRead => !_disposed;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => length;
        public override long Position { get => _position; set => throw new NotSupportedException(); }
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException("Browser imports require async reads.");
        public override async Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
        {
            if (_disposed) throw new ObjectDisposedException(nameof(BlobStream));
            if (buffer is null || offset < 0 || count < 0 || offset > buffer.Length - count) throw new ArgumentOutOfRangeException(nameof(count));
            cancellationToken.ThrowIfCancellationRequested(); if (count == 0 || _position == length) return 0;
            var request = (int)Math.Min(65536, Math.Min(count, length - _position));
            var bytes = Convert.FromBase64String(await ReadChunk(file, _position, request));
            cancellationToken.ThrowIfCancellationRequested();
            if (bytes.Length == 0 || bytes.Length > request) throw new IOException("Invalid browser file chunk.");
            bytes.CopyTo(buffer, offset); _position += bytes.Length; return bytes.Length;
        }
        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        protected override void Dispose(bool disposing) { _disposed = true; base.Dispose(disposing); }
    }
}
