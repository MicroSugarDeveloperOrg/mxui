using MicroSugar.Mxui.HarmonyOS.Native;

namespace MicroSugar.Mxui.HarmonyOS;

/// <summary>One picture decoded by the system. Can be created and released on any thread.</summary>
internal sealed unsafe class OhosPixelMap(nint handle, int width, int height, Action<nint>? release = null) : IDisposable
{
    private const int UnsupportedMimeType = 7600101, UnknownMimeType = 7600102;
    private const int Rgba8888 = 3, Bgra8888 = 4;
    private const int Opaque = 1, Straight = 3;
    private const int StandardRange = 1, Srgb = 4;
    private nint _handle = handle;

    internal nint Handle => _handle;
    internal int Width { get; } = width;
    internal int Height { get; } = height;

    /// <summary>The stored size, before the decoder reduced it.</summary>
    internal int SourceWidth { get; private init; } = width;
    internal int SourceHeight { get; private init; } = height;

    ~OhosPixelMap() => Release();
    public void Dispose() { Release(); GC.SuppressFinalize(this); }

    private void Release()
    {
        var pixels = Interlocked.Exchange(ref _handle, 0);
        if (pixels == 0) return;
        if (release is null) ReleasePixels(pixels); else release(pixels);
    }

    /// <summary>Decodes a picture for an ArkUI node, which accepts every pixel format of the system.</summary>
    internal static OhosPixelMap Decode(byte[] encoded)
        => Decode(encoded, null) ?? throw new InvalidDataException("The system cannot decode this image format.");

    /// <summary>
    /// Decodes the first picture; with <paramref name="request"/>, as 8-bit sRGB. Returns null when the system has no
    /// decoder for the format and throws <see cref="InvalidDataException"/> for damaged data.
    /// </summary>
    internal static OhosPixelMap? Decode(byte[] encoded, PlatformImageRequest? request)
    {
        if (encoded.Length == 0) return null;
        nint source = 0, options = 0, pixels = 0;
        fixed (byte* data = encoded)
        {
            try
            {
                var error = Abi.OH_ImageSourceNative_CreateFromData((nint)data, encoded.Length, (nint)(&source));
                if (error != 0) return Reject(encoded, error);
                error = ReadSize(source, out var width, out var height);
                if (error != 0) return Reject(encoded, error);
                if (width <= 0 || height <= 0) throw Damaged(0);
                var target = request?.Accept(width, height) ?? (width, height);
                Check(Abi.OH_DecodingOptions_Create((nint)(&options)));
                if (request is not null)
                {
                    Check(Abi.OH_DecodingOptions_SetPixelFormat(options, Rgba8888));
                    _ = Abi.OH_DecodingOptions_SetDesiredDynamicRange(options, StandardRange);
                    if (HarmonyOSContext.HasHostApi && Abi.OH_GetSdkApiVersion() >= 20)
                        _ = Abi.OH_DecodingOptions_SetDesiredColorSpace(options, Srgb);
                    var sample = GetSample(encoded, width, height, target);
                    if (sample > 1)
                    {
                        var size = stackalloc uint[] { (uint)((width + sample - 1) / sample), (uint)((height + sample - 1) / sample) };
                        Check(Abi.OH_DecodingOptions_SetDesiredSize(options, (nint)size));
                    }
                }
                error = Abi.OH_ImageSourceNative_CreatePixelmap(source, options, (nint)(&pixels));
                if (error != 0 || pixels == 0) return Reject(encoded, error);
                var info = ReadInfo(pixels);
                if (info.Width <= 0 || info.Height <= 0) throw Damaged(0);
                var result = new OhosPixelMap(pixels, info.Width, info.Height) { SourceWidth = width, SourceHeight = height };
                pixels = 0;
                return result;
            }
            finally
            {
                if (pixels != 0) ReleasePixels(pixels);
                if (options != 0) _ = Abi.OH_DecodingOptions_Release(options);
                if (source != 0) _ = Abi.OH_ImageSourceNative_Release(source);
            }
        }
    }

    /// <summary>JPEG decoders can skip detail while they decode. Other formats are always decoded in full.</summary>
    internal static int GetSample(byte[] encoded, int width, int height, (int Width, int Height) target)
    {
        if (encoded.Length < 2 || encoded[0] != 0xFF || encoded[1] != 0xD8) return 1;
        var sample = 1;
        while (sample < 8 && width / sample / 2 >= target.Width && height / sample / 2 >= target.Height) sample *= 2;
        return sample;
    }

    /// <summary>The pixels as straight RGBA rows without padding.</summary>
    internal byte[] ReadRgba()
    {
        var info = ReadInfo(_handle);
        if (info.Format is not (Rgba8888 or Bgra8888)) throw new InvalidDataException($"The system decoded the image to pixel format {info.Format}.");
        var rgba = new byte[checked(Width * Height * 4)];
        nuint length = (nuint)rgba.Length;
        fixed (byte* pixels = rgba) Check(Abi.OH_PixelmapNative_ReadPixels(_handle, (nint)pixels, (nint)(&length)));
        GC.KeepAlive(this);
        ToStraightRgba(rgba, info.Format == Bgra8888, info.Alpha is not (Opaque or Straight));
        return rgba;
    }

    internal static void ToStraightRgba(byte[] pixels, bool swapRedAndBlue, bool premultiplied)
    {
        if (!swapRedAndBlue && !premultiplied) return;
        for (var i = 0; i < pixels.Length; i += 4)
        {
            if (swapRedAndBlue) (pixels[i], pixels[i + 2]) = (pixels[i + 2], pixels[i]);
            int alpha = pixels[i + 3];
            if (!premultiplied || alpha is 0 or 255) continue;
            for (var c = i; c < i + 3; c++) pixels[c] = (byte)Math.Min(255, (pixels[c] * 255 + alpha / 2) / alpha);
        }
    }

    /// <summary>Wraps RGBA pixels; <paramref name="alpha"/> is the system's alpha type.</summary>
    internal static OhosPixelMap FromRgba(byte[] rgba, int width, int height, int alpha)
    {
        nint options = 0, result = 0;
        Check(Abi.OH_PixelmapInitializationOptions_Create((nint)(&options)));
        try
        {
            Check(Abi.OH_PixelmapInitializationOptions_SetWidth(options, (uint)width));
            Check(Abi.OH_PixelmapInitializationOptions_SetHeight(options, (uint)height));
            Check(Abi.OH_PixelmapInitializationOptions_SetSrcPixelFormat(options, Rgba8888));
            Check(Abi.OH_PixelmapInitializationOptions_SetPixelFormat(options, Rgba8888));
            Check(Abi.OH_PixelmapInitializationOptions_SetAlphaType(options, alpha));
            fixed (byte* data = rgba)
                Check(Abi.OH_PixelmapNative_CreatePixelmap((nint)data, (ulong)rgba.Length, options, (nint)(&result)));
            return new(result, width, height);
        }
        finally { _ = Abi.OH_PixelmapInitializationOptions_Release(options); }
    }

    internal static byte[] EncodeJpeg(byte[] rgba, int width, int height, int quality)
    {
        using var pixels = FromRgba(rgba, width, height, Opaque);
        nint packer = 0, options = 0;
        try
        {
            if (Abi.OH_ImagePackerNative_Create((nint)(&packer)) != 0 || Abi.OH_PackingOptions_Create((nint)(&options)) != 0)
                throw new IOException("HarmonyOS could not create a JPEG encoder.");
            // Even noise at the best quality stays below the size of the pixels; small pictures need room for the headers.
            var output = new byte[checked(rgba.Length + 65536)];
            nuint length = (nuint)output.Length;
            fixed (byte* type = "image/jpeg"u8, target = output)
            {
                var name = stackalloc nint[] { (nint)type, "image/jpeg"u8.Length };
                var error = Abi.OH_PackingOptions_SetMimeType(options, (nint)name);
                if (error == 0) error = Abi.OH_PackingOptions_SetQuality(options, (uint)quality);
                if (error == 0) error = Abi.OH_ImagePackerNative_PackToDataFromPixelmap(packer, options, pixels.Handle, (nint)target, (nint)(&length));
                if (error != 0 || length == 0 || length > (nuint)output.Length) throw new IOException($"HarmonyOS could not encode JPEG ({error}).");
            }
            return output[..(int)length];
        }
        finally
        {
            if (options != 0) _ = Abi.OH_PackingOptions_Release(options);
            if (packer != 0) _ = Abi.OH_ImagePackerNative_Release(packer);
        }
    }

    private static int ReadSize(nint source, out int width, out int height)
    {
        uint w = 0, h = 0; nint info = 0;
        width = height = 0;
        var error = Abi.OH_ImageSourceInfo_Create((nint)(&info));
        if (error != 0) return error;
        try
        {
            error = Abi.OH_ImageSourceNative_GetImageInfo(source, 0, info);
            if (error == 0) error = Abi.OH_ImageSourceInfo_GetWidth(info, (nint)(&w));
            if (error == 0) error = Abi.OH_ImageSourceInfo_GetHeight(info, (nint)(&h));
            if (error == 0) (width, height) = ((int)Math.Min(w, int.MaxValue), (int)Math.Min(h, int.MaxValue));
            return error;
        }
        finally { _ = Abi.OH_ImageSourceInfo_Release(info); }
    }

    private static (int Width, int Height, int Format, int Alpha) ReadInfo(nint pixels)
    {
        uint width = 0, height = 0; int format = 0, alpha = 0; nint info = 0;
        Check(Abi.OH_PixelmapImageInfo_Create((nint)(&info)));
        try
        {
            Check(Abi.OH_PixelmapNative_GetImageInfo(pixels, info));
            Check(Abi.OH_PixelmapImageInfo_GetWidth(info, (nint)(&width)));
            Check(Abi.OH_PixelmapImageInfo_GetHeight(info, (nint)(&height)));
            Check(Abi.OH_PixelmapImageInfo_GetPixelFormat(info, (nint)(&format)));
            Check(Abi.OH_PixelmapImageInfo_GetAlphaType(info, (nint)(&alpha)));
            return ((int)width, (int)height, format, alpha);
        }
        finally { _ = Abi.OH_PixelmapImageInfo_Release(info); }
    }

    private static OhosPixelMap? Reject(byte[] encoded, int error)
        => error is UnsupportedMimeType or UnknownMimeType || DependsOnDevice(encoded) ? null : throw Damaged(error);

    /// <summary>HEIF and AVIF need a video decoder that some devices do not have; the error does not say so.</summary>
    internal static bool DependsOnDevice(byte[] encoded) => encoded.AsSpan(Math.Min(4, encoded.Length)).StartsWith("ftyp"u8);

    private static void Check(int error) { if (error != 0) throw Damaged(error); }

    private static InvalidDataException Damaged(int error) => new($"HarmonyOS could not decode the image ({error}).");

    private static void ReleasePixels(nint pixels)
    {
        if (HarmonyOSContext.HasHostApi && Abi.OH_GetSdkApiVersion() >= 18) _ = Abi.OH_PixelmapNative_Destroy((nint)(&pixels));
        else _ = Abi.OH_PixelmapNative_Release(pixels);
    }
}
