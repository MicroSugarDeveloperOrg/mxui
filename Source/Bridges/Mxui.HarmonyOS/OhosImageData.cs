using MicroSugar.Mxui.HarmonyOS.Native;

namespace MicroSugar.Mxui.HarmonyOS;

/// <summary>Opens the files and packaged assets that image sources name. Can be used on any thread.</summary>
internal static class OhosImageData
{
    internal static Stream Open(ImageSource source)
    {
        if (source.Asset is { } name)
        {
            ValidateAsset(name);
            return HarmonyOSArkUI.OpenImageAsset?.Invoke(name) ?? OhosRawFile.TryOpen(name)
                ?? throw new FileNotFoundException("The packaged image does not exist.", name);
        }
        if (source.Path is not { Length: > 0 } path) throw new ArgumentException("The image source has no content.", nameof(source));
        // Pickers return file://docs/… addresses that only the system can translate.
        return path.StartsWith("file://", StringComparison.OrdinalIgnoreCase)
            ? PickedFileBookmarkProvider.Open(path) ?? throw new FileNotFoundException("The image file cannot be opened.", path)
            : File.OpenRead(path);
    }

    internal static void ValidateAsset(string name)
    {
        if (name.IndexOfAny(['\\', ':', '\0']) >= 0 || name.Split('/').Any(part => part is "" or "." or ".."))
            throw new ArgumentException("Expected a relative asset name.", nameof(name));
    }
}

/// <summary>A file of the rawfile folder in the HAP.</summary>
internal sealed unsafe class OhosRawFile : Stream
{
    private static nint _manager;
    private nint _file;
    private long _position;

    private OhosRawFile(nint file) { _file = file; Length = Math.Max(0, Abi.OH_ResourceManager_GetRawFileSize64(file)); }

    /// <param name="env">The host's napi environment.</param>
    /// <param name="manager">The ability's resource manager object. Must be called on the UI thread.</param>
    internal static void Initialize(nint env, nint manager)
    {
        // Keep the first one for the life of the process: loads may run while an ability is recreated.
        if (env != 0 && manager != 0 && _manager == 0) Volatile.Write(ref _manager, Abi.OH_ResourceManager_InitNativeResourceManager(env, manager));
    }

    internal static OhosRawFile? TryOpen(string name)
    {
        var manager = Volatile.Read(ref _manager);
        if (manager == 0) return null;
        fixed (byte* text = System.Text.Encoding.UTF8.GetBytes(name + "\0"))
            return Abi.OH_ResourceManager_OpenRawFile64(manager, (nint)text) is not 0 and var file ? new(file) : null;
    }

    public override bool CanRead => _file != 0;
    public override bool CanSeek => false;
    public override bool CanWrite => false;
    public override long Length { get; }
    public override long Position { get => _position; set => throw new NotSupportedException(); }

    public override int Read(byte[] buffer, int offset, int count) { ValidateBufferArguments(buffer, offset, count); return Read(buffer.AsSpan(offset, count)); }

    public override int Read(Span<byte> buffer)
    {
        ObjectDisposedException.ThrowIf(_file == 0, this);
        var count = Math.Min(buffer.Length, Length - _position);
        if (count <= 0) return 0;
        long read;
        fixed (byte* target = buffer) read = Abi.OH_ResourceManager_ReadRawFile64(_file, (nint)target, count);
        if (read <= 0) throw new IOException("The packaged file could not be read.");
        _position += read;
        return (int)read;
    }

    protected override void Dispose(bool disposing)
    {
        var file = Interlocked.Exchange(ref _file, 0);
        if (file != 0) Abi.OH_ResourceManager_CloseRawFile64(file);
        base.Dispose(disposing);
    }

    public override void Flush() { }
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
}
