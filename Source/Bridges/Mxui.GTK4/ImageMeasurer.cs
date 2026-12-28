using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Shared;

namespace MicroSugar.Mxui.GTK4;

/// <summary>
/// GTK4 桥的 <c>IMeasureCapability&lt;ImageSource&gt;</c>：用 <see cref="Gdk.Texture"/>
/// （与 <see cref="ImageHandler"/> 渲染同一个解码语义）量出图片的原始尺寸。
///
/// <para>
/// <b>换算链</b>：Texture 的 Width/Height 是 GTK 应用像素 —— 与几何侧
/// <c>Dpi.ToGtkSize</c> 同一套单位（Windows 分数缩放下是物理像素，见 TextMeasurer
/// 的同一份说明），出口用 <see cref="Dpi.ToDip"/> 换回逻辑像素。
/// </para>
///
/// <para>
/// <b>契约</b>：同步、不抛（在布局链上被调用；来源不存在/格式不支持/解码失败
/// 返回 <see cref="Size.Zero"/> —— 与"没注册"在调用方眼里同义）。
/// 只能在 GTK 主线程用 —— Core 布局本来就跑在 UI 线程上。
/// </para>
/// </summary>
public class ImageMeasurer : IMeasureCapability<ImageSource>
{
    /// <summary>单格解码缓存（static，进程生命周期 —— 与渲染侧共享"同一份文件"）。</summary>
    static Gdk.Texture? _texture;
    static ImageSource? _key;

    /// <inheritdoc />
    public bool IsSupported => true;

    /// <inheritdoc />
    public Size Measure(ImageSource source)
    {
        try
        {
            // 单格缓存：来源没变不重解码（测量与渲染交替调用时的关键）。
            if (_texture is null || _key is null || !_key.Equals(source))
            {
                var path = source.ToLocalFilePath()
                    ?? ImageBytes.ToTempFile(ImageBytes.Of(source));
                if (path is null) return Size.Zero;

                Gdk.Texture? texture = null;
                try { texture = Gdk.Texture.NewFromFile(Gio.FileHelper.NewForPath(path)); }
                catch { texture = null; }

                _texture = texture;
                _key = source;
            }

            if (_texture is null) return Size.Zero;

            var factor = Dpi.FactorOf(Scratch);
            return new Size(Dpi.ToDip(_texture.Width, Scratch), Dpi.ToDip(_texture.Height, Scratch));
        }
        catch
        {
            // 测量失败不能让布局炸掉 —— 返回 0（缺省尺寸语义，见 IMeasureCapability<ImageSource>.Measure）。
            return Size.Zero;
        }
    }

    /// <summary>
    /// 测量专用的离场 Picture（不挂进任何窗口）：只为借它的 Widget 身份取 DPI 因子
    ///（Gtk.Picture 是 <c>Gtk.Widget</c>，Core 布局发生在窗口创建之后）。
    /// </summary>
    static Gtk.Picture? _scratch;

    static Gtk.Picture Scratch => _scratch ??= Gtk.Picture.New();
}
