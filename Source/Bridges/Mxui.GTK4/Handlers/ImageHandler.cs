using Gdk;
using Gtk;
using MicroSugar.Mxui.Media;
using IImageHander = MicroSugar.Mxui.IViewHandler<MicroSugar.Mxui.IImage, MicroSugar.Mxui.PlatformView<Gtk.Picture>>;

namespace MicroSugar.Mxui.GTK4;

/// <summary>
/// <see cref="IImage"/> 的 GTK4 落地：宿主 <see cref="Gtk.Picture"/>（GTK4 的显示图片控件，
/// 而不是图标用途的 <c>Gtk.Image</c>）。
///
/// <para>
/// <b>Stretch → ContentFit 映射</b>：Fill→<c>Fill</c>、Uniform→<c>Contain</c>、
/// UniformToFill→<c>Cover</c>、<b>None 降级为 ScaleDown</b>（ContentFit 没有"1:1 裁剪"档位
/// —— ScaleDown 不放大也不裁剪，能力矩阵已记录）。
/// </para>
/// </summary>
public class ImageHandler : ViewHandler<IImage, PlatformView<Picture>>, IImageHander, INativeImageHandler
{
    private readonly Loader _loader;

    public ImageHandler() : base(ImageMapper, ImageCommandMapper) => _loader = new Loader(this);

    Size INativeImageHandler.NaturalSize => _loader.NaturalSize;

    public static IPropertyMapper<IImage, IImageHander> ImageMapper = new PropertyMapper<IImage, IImageHander>(ViewHandler.ViewMapper)
    {
        [nameof(IImage.Source)] = MapSource,
        [nameof(IImage.Stretch)] = MapStretch,

        [nameof(IImage.Width)] = MapWidth,
        [nameof(IImage.Height)] = MapHeight,
    };

    public static ICommandMapper<IImage, IImageHander> ImageCommandMapper = new CommandMapper<IImage, IImageHander>(ViewHandler.ViewCommandMapper)
    {
        [LayoutCommands.SetFrame] = MapSetFrame,
    };

    protected override PlatformView<Picture> CreatePlatformElement()
    {
        var picture = Gtk.Picture.New();
        return new PlatformView<Picture>(picture, picture.Handle.DangerousGetHandle(), picture.Dispose);
    }

    private Picture? _picture;
    private GObject.SignalHandler<GObject.Object, GObject.Object.NotifySignalArgs>? _notify;

    protected override void ConnectHandler(IImage virtualView, PlatformView<Picture> platformView)
    {
        if (platformView.View is not { } picture) return;
        _picture = picture;
        var weak = new WeakReference<ImageHandler>(this);
        _notify = (sender, args) =>
        {
            if (args.Pspec?.GetName() == "scale-factor" && sender is Picture view &&
                weak.TryGetTarget(out var handler) && handler._picture == view)
                handler._loader.Resize(view, handler.VirtualView.Stretch);
        };
        _picture.OnNotify += _notify;
    }

    protected override void DisconnectHandler(IImage virtualView, PlatformView<Picture> platformView)
    {
        if (_picture != null && _notify != null) _picture.OnNotify -= _notify;
        _notify = null;
        _loader.Clear(); // while _picture is still set: this loader draws through it and also drops a running upgrade
        _picture = null;
    }

    static void MapSource(IImageHander viewHandler, IImage virtualView)
    {
        if (viewHandler is ImageHandler { PlatformView: not null } handler && virtualView is not null)
        {
            if (handler._picture is { } picture) handler._loader.Resize(picture, virtualView.Stretch);
            handler._loader.Load(virtualView);
        }
    }

    private sealed record Target(double Width, double Height, ImageStretch Stretch)
    {
        internal (int Width, int Height) Pixels(int width, int height)
        {
            // Fill also requires the larger ratio to preserve detail on both axes.
            if (Stretch == ImageStretch.None) return (width, height);
            // A source can arrive before arrange. Start with a bounded preview.
            var sx = Width / width;
            var sy = Height / height;
            var scale = Width <= 1 || Height <= 1 ? 512d / Math.Max(width, height)
                : Stretch == ImageStretch.Uniform ? Math.Min(sx, sy) : Math.Max(sx, sy);
            if (scale >= 1) return (width, height);
            return (Math.Max(1, (int)Math.Ceiling(width * scale)), Math.Max(1, (int)Math.Ceiling(height * scale)));
        }
    }

    private sealed class Snapshot(Texture texture, int width, int height, byte[] bytes)
    {
        internal Texture Texture = texture;
        internal readonly int Width = width;
        internal readonly int Height = height;
        internal readonly byte[] Bytes = bytes;
    }

    private sealed class Loader(ImageHandler owner) : NativeImageLoader<Snapshot>
    {
        private readonly int _uiThread = Environment.CurrentManagedThreadId;
        private volatile Target _target = new(0, 0, ImageStretch.Uniform);
        private Snapshot? _shown;
        private bool _resizing;

        internal void Resize(Picture picture, ImageStretch stretch)
        {
            var scale = Dpi.GtkScaleOf(picture);
            var width = picture.WidthRequest * scale;
            var height = picture.HeightRequest * scale;
            if (_target.Width == width && _target.Height == height && _target.Stretch == stretch) return;
            _target = new(width, height, stretch);
            CheckResolution();
        }

        protected override Snapshot Decode(NativeImageInput input)
        {
            var bytes = input.ReadAllBytes();
            var target = _target;
            int width = 0, height = 0;
            using var loader = GdkPixbuf.PixbufLoader.New();
            loader.OnSizePrepared += (sender, args) =>
            {
                width = args.Width;
                height = args.Height;
                if (width <= 0 || height <= 0) return;
                var size = target.Pixels(width, height);
                if (size != (width, height)) sender.SetSize(size.Width, size.Height);
            };
            try
            {
                try { loader.Write(bytes); }
                finally { loader.Close(); }
                using var pixels = loader.GetPixbuf();
                if (pixels is not null && width > 0 && height > 0)
                    return new(Texture.NewForPixbuf(pixels), width, height, bytes);
            }
            catch (GLib.GException) { } // GDK can support additional formats.
            using var encoded = GLib.Bytes.New(bytes);
            var full = Texture.NewFromBytes(encoded);
            return new(full, full.Width, full.Height, bytes);
        }

        protected override void Show(Snapshot? image)
        {
            _shown = image;
            owner._picture?.SetPaintable(image?.Texture);
            CheckResolution();
        }

        private void CheckResolution()
        {
            if (_resizing || _shown is not { } image) return;
            var desired = _target.Pixels(image.Width, image.Height);
            if (image.Texture.Width >= desired.Width && image.Texture.Height >= desired.Height) return;
            _resizing = true;
            _ = Upgrade(image);
        }

        // Reuse the loader's worker limit. Keep the last texture visible, and coalesce
        // intervening resize requests rather than queuing one decode per allocation.
        private async Task Upgrade(Snapshot image)
        {
            Snapshot? next = null;
            try
            {
                next = await LoadAsync(new NativeImageInput(ImageSource.FromBytes(image.Bytes)),
                    () => ReferenceEquals(Volatile.Read(ref _shown), image)).ConfigureAwait(false);
            }
            catch (Exception error) { System.Diagnostics.Trace.TraceWarning(error.Message); }
            Gtk4MainLoopWork.Post(() =>
            {
                _resizing = false;
                if (!ReferenceEquals(_shown, image))
                {
                    if (next != null) Release(next);
                    CheckResolution();
                    return;
                }
                if (next is null || next.Texture.Width <= image.Texture.Width && next.Texture.Height <= image.Texture.Height)
                {
                    if (next != null) Release(next);
                    return;
                }
                var old = image.Texture;
                image.Texture = next.Texture;
                owner._picture?.SetPaintable(image.Texture);
                old.Dispose();
                CheckResolution();
            });
        }

        protected override Size Measure(Snapshot image)
            => owner._picture is { } view
                ? new Size(Dpi.ToDip(image.Width, view), Dpi.ToDip(image.Height, view))
                : Size.Zero;

        protected override void Release(Snapshot image)
        {
            if (Environment.CurrentManagedThreadId == _uiThread) image.Texture.Dispose();
            else Gtk4MainLoopWork.Post(image.Texture.Dispose);
        }
    }

    static void MapStretch(IImageHander viewHandler, IImage virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var picture = GetPicture(viewHandler);
        if (picture is null) return;

        var fit = virtualView.Stretch switch
        {
            ImageStretch.Fill => ContentFit.Fill,
            ImageStretch.UniformToFill => ContentFit.Cover,
            // None 降级 ScaleDown（"1:1 裁剪"没有对应档位）—— 能力矩阵已记录。
            ImageStretch.None => ContentFit.ScaleDown,
            _ => ContentFit.Contain,
        };
        if (picture.ContentFit != fit) picture.ContentFit = fit;
        if (viewHandler is ImageHandler handler) handler._loader.Resize(picture, virtualView.Stretch);
    }

    static void MapWidth(IImageHander viewHandler, IImage virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var picture = GetPicture(viewHandler);
        if (picture is null) return;
        int w = Dpi.ToGtkSize(virtualView.Width, picture);
        if (picture.WidthRequest != w) picture.WidthRequest = w;
    }

    static void MapHeight(IImageHander viewHandler, IImage virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var picture = GetPicture(viewHandler);
        if (picture is null) return;
        int h = Dpi.ToGtkSize(virtualView.Height, picture);
        if (picture.HeightRequest != h) picture.HeightRequest = h;
    }

    static void MapSetFrame(IImageHander viewHandler, IImage virtualView, object? args)
    {
        if (args is not Rect rect) return;
        if (virtualView is null || viewHandler is null) return;
        var picture = GetPicture(viewHandler);
        if (picture is null) return;

        // ① 尺寸；② 位置转交能力查询 —— 与 TextBlockHandler.MapSetFrame 完全同构
        //（逐条理由见那边的注释）。
        picture.SetSizeRequest(Dpi.ToGtkSize(rect.Width, picture), Dpi.ToGtkSize(rect.Height, picture));
        GtkFrameHosts.From(picture.Parent)?.SetChildFrame(picture, rect);
        if (viewHandler is ImageHandler handler) handler._loader.Resize(picture, virtualView.Stretch);
    }

    // 静态 Map* 只拿得到接口形式的 handler；退回可空的非泛型再转型（ButtonHandler 同法）。
    static Picture? GetPicture(IImageHander? handler)
        => handler?.PlatformView?.View as Picture;
}
