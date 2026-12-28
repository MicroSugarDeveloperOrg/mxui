using MicroSugar.Mxui.Rendering;
namespace MicroSugar.Mxui.StatusNotifier;

/// <summary>将 Core 图像源转换为 StatusNotifierItem 的 ARGB32 像素图标。</summary>
internal sealed class StatusNotifierIconPixmapConverter
{
    private ImageSource? _source;
    private StatusNotifierIconPixmap[] _pixmaps = Array.Empty<StatusNotifierIconPixmap>();

    internal StatusNotifierIconPixmap[] GetPixmaps(ImageSource? source)
    {
        if (Equals(_source, source)) return _pixmaps;

        _source = source;
        _pixmaps = Decode(source);
        return _pixmaps;
    }

    private static StatusNotifierIconPixmap[] Decode(ImageSource? source)
    {
        try
        {
            if(source is null)return Array.Empty<StatusNotifierIconPixmap>();
            var image = new DecoderImageSourceLoader(()=>DrawingImageCodecs.GetDecoder()).Load(source,512,512);
            var pixels = image.CopyRgba32Pixels();
            for(var offset=0;offset<pixels.Length;offset+=4)
            {
                var r=pixels[offset];var g=pixels[offset+1];var b=pixels[offset+2];var alpha=pixels[offset+3];
                pixels[offset]=alpha;pixels[offset+1]=r;pixels[offset+2]=g;pixels[offset+3]=b;
            }
            return new[] { new StatusNotifierIconPixmap(image.PixelWidth, image.PixelHeight, pixels) };
        }
        catch
        {
            // 图标解析失败不能影响托盘项注册；宿主仍可使用 IconName 回退。
            return Array.Empty<StatusNotifierIconPixmap>();
        }
    }


}

/// <summary>StatusNotifierItem D-Bus 结构 <c>(iiay)</c>。</summary>
internal readonly record struct StatusNotifierIconPixmap(int Width, int Height, byte[] Data);
