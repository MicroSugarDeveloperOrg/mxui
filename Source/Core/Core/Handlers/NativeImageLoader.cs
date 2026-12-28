using System.Diagnostics;
using System.Runtime.CompilerServices;

namespace MicroSugar.Mxui;

/// <summary>A handler that loads the picture of an <see cref="IImage"/> itself, so that nobody decodes it a second time to measure it.</summary>
internal interface INativeImageHandler
{
    /// <summary>The size of the picture that is shown, in logical units; zero while it loads and after a failure.</summary>
    Size NaturalSize { get; }
}

/// <summary>The control that tells the application about a picture that cannot be shown.</summary>
internal interface IImageFailureTarget
{
    /// <summary>Returns false when the application does not listen.</summary>
    bool ReportImageFailure(ImageSource source, Exception error);
}

/// <summary>An image source that any thread can read. Borrowed streams belong to the caller and are read on the UI thread before.</summary>
internal sealed class NativeImageInput
{
    // A stream can be read once, but its source may be shown again or by several controls.
    private static readonly ConditionalWeakTable<Stream, byte[]> Streams = new();

    internal ImageSource Source { get; }
    /// <summary>Encoded data that is already in memory; do not change it.</summary>
    internal byte[]? Bytes { get; }
    /// <summary>An existing local file.</summary>
    internal string? File { get; }
    /// <summary>Unknown for addresses and packaged assets that only the platform can open.</summary>
    internal long? Length { get; }

    internal NativeImageInput(ImageSource source)
    {
        Source = source;
        if (source.EncodedBytes is { } bytes) Bytes = bytes;
        else if (source.Stream is { } stream) Bytes = Read(stream);
        else if (source.ToLocalFilePath() is { } path)
        {
            if (Uri.TryCreate(path, UriKind.Absolute, out var address) && address.IsFile) path = address.LocalPath;
            if (System.IO.File.Exists(path)) { File = path; Length = new FileInfo(path).Length; }
        }
        if (Bytes is not null) Length = Bytes.Length;
    }

    /// <summary>The encoded picture, for platforms where every source is a file or in memory.</summary>
    internal byte[] ReadAllBytes() => Bytes ?? System.IO.File.ReadAllBytes(File ?? throw new FileNotFoundException("The image file does not exist.", Source.Path ?? Source.Asset));

    private static byte[] Read(Stream stream)
    {
        lock (Streams)
        {
            if (Streams.TryGetValue(stream, out var known)) return known;
            using var buffer = new MemoryStream(); stream.CopyTo(buffer);
            var bytes = buffer.ToArray(); Streams.Add(stream, bytes); return bytes;
        }
    }
}

/// <summary>
/// Loads the picture of one native image control. Decoding happens on a background thread, small pictures excepted; a
/// result that arrives after the source has changed is dropped. All members are used on the UI thread unless noted.
/// </summary>
/// <typeparam name="TImage">The platform's picture.</typeparam>
internal abstract class NativeImageLoader<TImage> where TImage : class
{
    /// <summary>Icons and other small pictures appear at once instead of flashing.</summary>
    internal const int ImmediateLength = 64 * 1024;
    private static readonly SemaphoreSlim Slots = new(Math.Max(1, Math.Min(4, Environment.ProcessorCount / 2)));

    private ImageSource? _source;
    private TImage? _image;
    private int _version;

    /// <summary>Decodes on any thread. Throws when the picture cannot be opened or decoded.</summary>
    protected abstract TImage Decode(NativeImageInput input);

    /// <summary>Shows a picture, or nothing.</summary>
    protected abstract void Show(TImage? image);

    /// <summary>The logical size of a picture on the control's display.</summary>
    protected abstract Size Measure(TImage image);

    /// <summary>Frees a picture that is not shown any more. May run on any thread.</summary>
    protected virtual void Release(TImage image) => (image as IDisposable)?.Dispose();

    /// <summary>Platforms whose own loader is asynchronous return false here and override <see cref="LoadAsync"/>.</summary>
    protected virtual bool CanDecodeImmediately(NativeImageInput input) => input.Length <= ImmediateLength;

    /// <summary>Loads without blocking the UI thread; continues on any thread. <paramref name="isCurrent"/> says whether the result is still wanted.</summary>
    protected virtual async Task<TImage?> LoadAsync(NativeImageInput input, Func<bool> isCurrent)
    {
        await Slots.WaitAsync().ConfigureAwait(false);
        try { return isCurrent() ? await Task.Run(() => Decode(input)).ConfigureAwait(false) : null; }
        finally { Slots.Release(); }
    }

    internal Size NaturalSize => _image is { } image ? Measure(image) : Size.Zero;

    /// <summary>Loads the view's source unless it is shown or loading already.</summary>
    internal void Load(IImage view)
    {
        var source = view.Source;
        if (source is not null && source.Equals(_source)) return;
        var version = ++_version; _source = source;
        if (source is null) { Replace(null); return; }
        NativeImageInput input;
        try
        {
            input = new(source);
            if (CanDecodeImmediately(input)) { Replace(Decode(input)); view.InvalidateMeasure(); return; }
        }
        catch (Exception error) { Fail(view, source, version, error); return; }
        Replace(null); // a recycled row must not show the picture of another one meanwhile
        _ = Finish(view, input, version);
    }

    /// <summary>Shows nothing and forgets the source; a running load is dropped.</summary>
    internal void Clear() { _version++; _source = null; Replace(null); }

    /// <summary>For DisconnectHandler, where the handler has no platform view any more: <paramref name="showNothing"/> takes the
    /// picture off the control it was given, then the picture is released. A load still running is dropped.</summary>
    internal void Disconnect(Action showNothing)
    {
        _version++; _source = null;
        var previous = _image; _image = null;
        try { showNothing(); }
        finally { if (previous is not null) Release(previous); }
    }

    private async Task Finish(IImage view, NativeImageInput input, int version)
    {
        TImage? image = null; Exception? error = null;
        try { image = await LoadAsync(input, () => Volatile.Read(ref _version) == version).ConfigureAwait(false); }
        catch (Exception caught) { error = caught; }
        try
        {
            Dispatcher.Post(() =>
            {
                if (version != _version) { if (image is not null) Release(image); return; }
                if (error is not null) { Fail(view, input.Source, version, error); return; }
                Replace(image); view.InvalidateMeasure();
            });
        }
        catch (Exception closed) { if (image is not null) Release(image); Trace.TraceWarning($"An image finished loading after the application ended: {closed.Message}"); }
    }

    private static IMxuiDispatcher Dispatcher => MxuiApplication.SharedApplication.Dispatcher;

    private void Fail(IImage view, ImageSource source, int version, Exception error)
    {
        Replace(null); view.InvalidateMeasure();
        // Applications tell a missing or locked file from a damaged one; how each system reports damage is not their concern.
        if (error is not (IOException or UnauthorizedAccessException or InvalidDataException or System.Net.Http.HttpRequestException))
            error = new InvalidDataException("The picture cannot be decoded.", error);
        // Never inside the property change, the measurement or the drawing that led here.
        Dispatcher.Post(() =>
        {
            if (version != _version) return;
            if ((view as IImageFailureTarget)?.ReportImageFailure(source, error) != true) Trace.TraceWarning($"{source} cannot be shown: {error.Message}");
        });
    }

    private void Replace(TImage? image)
    {
        if (ReferenceEquals(_image, image)) return;
        var previous = _image; _image = image;
        Show(image);
        if (previous is not null) Release(previous);
    }
}
