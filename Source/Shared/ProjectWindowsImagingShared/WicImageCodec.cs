using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace MicroSugar.Mxui.Imaging.Wic;

/// <summary>
/// The Windows Imaging Component. It needs no window, works on any thread and uses the codecs installed on the system,
/// such as the WebP and HEIF extensions.
/// </summary>
internal sealed unsafe class WicImageCodec : PlatformImageCodec
{
    private const int ComponentNotFound = unchecked((int)0x88982F50), UnknownFormat = unchecked((int)0x88982F07);
    private static readonly Guid Rgba32 = new("f5c7ad2d-6a8d-43dd-a7a8-a29935261ae9"), Bgr24 = new("6fddc324-4e03-4bfe-b185-3d77768dc90c"),
        JpegContainer = new("19e4a5aa-5662-4fc5-a0c0-1758028e1057");

    internal override PlatformImagePixels? Decode(byte[] encoded, PlatformImageRequest request)
    {
        if (encoded.Length == 0) return null;
        using var scope = new Scope();
        fixed (byte* data = encoded)
        {
            var factory = Factory(scope);
            void* stream, decoder, frame;
            Check(((delegate* unmanaged[Stdcall]<void*, void**, int>)Method(factory, 14))(factory, &stream)); scope.Add(stream);
            Check(((delegate* unmanaged[Stdcall]<void*, byte*, uint, int>)Method(stream, 16))(stream, data, (uint)encoded.Length));
            var result = ((delegate* unmanaged[Stdcall]<void*, void*, Guid*, uint, void**, int>)Method(factory, 4))(factory, stream, null, 0, &decoder);
            if (result is ComponentNotFound or UnknownFormat) return null;
            Check(result); scope.Add(decoder);
            Check(((delegate* unmanaged[Stdcall]<void*, uint, void**, int>)Method(decoder, 13))(decoder, 0, &frame)); scope.Add(frame);
            var (width, height) = Size(frame);
            var target = request.Accept(width, height);
            var source = frame;
            // JPEG has no alpha, so the codec may scale while it decodes. Other pictures are scaled by the shared code.
            if ((target.Width < width || target.Height < height) && encoded is [0xff, 0xd8, ..])
            {
                void* scaler;
                Check(((delegate* unmanaged[Stdcall]<void*, void**, int>)Method(factory, 11))(factory, &scaler)); scope.Add(scaler);
                Check(((delegate* unmanaged[Stdcall]<void*, void*, uint, uint, int, int>)Method(scaler, 8))(scaler, source, (uint)target.Width, (uint)target.Height, 3)); // Fant
                source = scaler;
            }
            void* converter; var format = Rgba32;
            Check(((delegate* unmanaged[Stdcall]<void*, void**, int>)Method(factory, 10))(factory, &converter)); scope.Add(converter);
            Check(((delegate* unmanaged[Stdcall]<void*, void*, Guid*, int, void*, double, int, int>)Method(converter, 8))(converter, source, &format, 0, null, 0, 0));
            var (outputWidth, outputHeight) = Size(converter);
            var pixels = new byte[checked(outputWidth * outputHeight * 4)];
            fixed (byte* output = pixels)
                Check(((delegate* unmanaged[Stdcall]<void*, void*, uint, uint, byte*, int>)Method(converter, 7))(converter, null, (uint)outputWidth * 4, (uint)pixels.Length, output));
            return new(pixels, outputWidth, outputHeight) { SourceWidth = width, SourceHeight = height };
        }
    }

    internal override byte[] EncodeJpeg(byte[] rgba, int width, int height, int quality)
    {
        var stride = width * 3; var bgr = new byte[checked(stride * height)];
        for (int from = 0, to = 0; to < bgr.Length; from += 4, to += 3) { bgr[to] = rgba[from + 2]; bgr[to + 1] = rgba[from + 1]; bgr[to + 2] = rgba[from]; }
        using var scope = new Scope();
        var factory = Factory(scope);
        void* encoder, frame, options; var container = JpegContainer; var format = Bgr24;
        var stream = SHCreateMemStream(null, 0); if (stream is null) throw new OutOfMemoryException(); scope.Add(stream);
        Check(((delegate* unmanaged[Stdcall]<void*, Guid*, Guid*, void**, int>)Method(factory, 8))(factory, &container, null, &encoder)); scope.Add(encoder);
        Check(((delegate* unmanaged[Stdcall]<void*, void*, int, int>)Method(encoder, 3))(encoder, stream, 2)); // no cache
        Check(((delegate* unmanaged[Stdcall]<void*, void**, void**, int>)Method(encoder, 10))(encoder, &frame, &options)); scope.Add(frame); scope.Add(options);
        fixed (char* name = "ImageQuality")
        {
            var property = new PropertyBag2 { Name = name }; var value = new Variant { Type = 4, Single = quality / 100f };
            Check(((delegate* unmanaged[Stdcall]<void*, uint, PropertyBag2*, Variant*, int>)Method(options, 4))(options, 1, &property, &value));
        }
        Check(((delegate* unmanaged[Stdcall]<void*, void*, int>)Method(frame, 3))(frame, options));
        Check(((delegate* unmanaged[Stdcall]<void*, uint, uint, int>)Method(frame, 4))(frame, (uint)width, (uint)height));
        Check(((delegate* unmanaged[Stdcall]<void*, Guid*, int>)Method(frame, 6))(frame, &format));
        if (format != Bgr24) throw new NotSupportedException("The system's JPEG encoder does not accept 24-bit colour.");
        fixed (byte* pixels = bgr)
            Check(((delegate* unmanaged[Stdcall]<void*, uint, uint, uint, byte*, int>)Method(frame, 10))(frame, (uint)height, (uint)stride, (uint)bgr.Length, pixels));
        Check(((delegate* unmanaged[Stdcall]<void*, int>)Method(frame, 12))(frame));
        Check(((delegate* unmanaged[Stdcall]<void*, int>)Method(encoder, 11))(encoder));
        ulong length;
        Check(((delegate* unmanaged[Stdcall]<void*, long, uint, ulong*, int>)Method(stream, 5))(stream, 0, 2, &length)); // from the end
        Check(((delegate* unmanaged[Stdcall]<void*, long, uint, ulong*, int>)Method(stream, 5))(stream, 0, 0, null));
        var result = new byte[checked((int)length)]; uint read;
        fixed (byte* output = result) Check(((delegate* unmanaged[Stdcall]<void*, byte*, uint, uint*, int>)Method(stream, 3))(stream, output, (uint)result.Length, &read));
        return read == result.Length ? result : throw new IOException("The encoded image could not be read back.");
    }

    private static void* Factory(Scope scope)
    {
        var type = new Guid("cacaf262-9370-4615-a13b-9f5539da4c0a"); var contract = new Guid("ec5ec8a9-c395-4314-9c77-54d7a935ff70"); void* factory;
        Check(CoCreateInstance(&type, null, 1, &contract, &factory)); scope.Add(factory);
        return factory;
    }

    private static (int Width, int Height) Size(void* source)
    {
        uint width, height;
        Check(((delegate* unmanaged[Stdcall]<void*, uint*, uint*, int>)Method(source, 3))(source, &width, &height));
        return width is 0 or > int.MaxValue || height is 0 or > int.MaxValue ? throw new InvalidDataException("The image has no usable size.") : ((int)width, (int)height);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void* Method(void* instance, int slot) => (*(void***)instance)[slot];

    // WIC reports damaged data with many codes; all of its own describe the file.
    private static void Check(int result)
    {
        if (result >= 0) return;
        if ((result & 0xffff0000) == 0x88980000 || result == unchecked((int)0x8007000D)) throw new InvalidDataException($"The system could not decode the image (0x{result:X8}).");
        Marshal.ThrowExceptionForHR(result);
    }

    /// <summary>Releases what a call created, in reverse order.</summary>
    private sealed class Scope : IDisposable
    {
        private readonly nint[] _items = new nint[8]; private int _count;
        internal void Add(void* item) => _items[_count++] = (nint)item;
        public void Dispose() { while (_count > 0) { var item = (void*)_items[--_count]; ((delegate* unmanaged[Stdcall]<void*, uint>)Method(item, 2))(item); } }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PropertyBag2 { public uint Kind; public ushort Type; public ushort Format; public uint Hint; public char* Name; public Guid Class; }

    [StructLayout(LayoutKind.Explicit, Size = 24)]
    private struct Variant { [FieldOffset(0)] public ushort Type; [FieldOffset(8)] public float Single; }

    [DllImport("ole32.dll", ExactSpelling = true)]
    private static extern int CoCreateInstance(Guid* type, void* outer, uint context, Guid* contract, void** instance);

    [DllImport("shlwapi.dll", ExactSpelling = true)]
    private static extern void* SHCreateMemStream(byte* initial, uint length);
}
