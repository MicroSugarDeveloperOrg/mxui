using System.IO;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.RenderSample;

/// <summary>Shared sample. Optional backends are supplied by application entries, never referenced by this library.</summary>
public sealed class RenderSampleImageExport : DrawingStack
{
    public static Func<IDrawingSnapshotFeature>? SnapshotBackendFactory { get; set; }
    private readonly DrawingColorPicker _picker = new() { Palette = AntDesignPalette.CreatePresetPalette(), SelectedColor = Color.FromHtml("#1677ff") };
    private readonly DrawingImageView _preview = new() { Height = 140, Stretch = ImageStretch.Uniform, AlternativeText = "Export preview", SourceLoader = new DecoderImageSourceLoader(()=>DrawingImageCodecs.GetDecoder()), LoadAsynchronously=true };
    private readonly DrawingTextBlock _status = new() { Wrapping = TextLayoutWrapping.Wrap };
    private readonly CancellationTokenSource _lifetime = new();
    private DrawingImage? _image;

    public RenderSampleImageExport()
    {
        Spacing = 12;
        Children.Add(new DrawingTextBlock { Text = "HSV、透明度、十六进制与主题色板；PNG 保留透明度，JPEG 使用白色背景。", Wrapping = TextLayoutWrapping.Wrap });
        Children.Add(_picker);
        var swatch = new DrawingButton { Content = "生成色样图片" }; swatch.Click += (_, _) => BuildSwatch(); Children.Add(swatch);
        var scene = new DrawingButton { Content = "离屏绘制控件（可选后端）" }; scene.Click += (_, _) => CaptureScene(); Children.Add(scene);
        Children.Add(_preview);
        AddSave("导出 PNG", DrawingImageEncoding.Png); AddSave("导出 JPEG", DrawingImageEncoding.Jpeg);
        Children.Add(_status); BuildSwatch();
    }
    private void BuildSwatch()
    {
        var color = _picker.SelectedColor; var pixels = new byte[160 * 80 * 4];
        for (var i = 0; i < pixels.Length; i += 4) { pixels[i] = color.R; pixels[i + 1] = color.G; pixels[i + 2] = color.B; pixels[i + 3] = color.A; }
        SetImage(DrawingImage.FromRgba32(160, 80, pixels));
    }
    private void CaptureScene()
    {
        try
        {
            if (SnapshotBackendFactory is not { } factory) { _status.Text = "当前应用尚未注册离屏后端。"; return; }
            var scene = new DrawingScene(null);
            using var theme = AntDesignStyles.Attach(scene);
            scene.Children.Add(new DrawingButton { Content = "Mxui 离屏控件", Background = new SolidColorBrush(_picker.SelectedColor) });
            SetImage(scene.RenderToImage(factory(), new DrawingSnapshotOptions(new Size(240, 80), 2, 2)));
        }
        catch (Exception error) { _status.Text = error.Message; }
    }
    private void SetImage(DrawingImage image)
    {
        _image = image; _preview.Source = ImageSource.FromBytes(image.Encode());
        _status.Text = $"{image.PixelWidth} × {image.PixelHeight} RGBA32，透明度为直通 alpha。";
    }
    private void AddSave(string caption, DrawingImageEncoding format)
    {
        var button = new DrawingButton { Content = caption };
        button.Click += async (_, _) =>
        {
            try
            {
                var image = _image; if (image is null) return;
                using var dialog = new OpenFileDialog { Mode = FileDialogMode.Save };
                var result = await dialog.ShowAsync(MxuiApplication.SharedApplication.MainView);
                if (IsDisposed || result?.Files.FirstOrDefault() is not { } file) return;
                using var encoded = new MemoryStream(image.Encode(new DrawingImageEncodeOptions(format)));
                var saved = file.StorageAccess?.CanSaveAtomically == true
                    ? await file.SaveAtomicallyAsync(encoded, _lifetime.Token)
                    : await file.SaveAsync(encoded, _lifetime.Token);
                if (!IsDisposed) _status.Text = $"{format}：{saved.Status}。请使用 .{(format == DrawingImageEncoding.Png ? "png" : "jpg")} 扩展名。";
            }
            catch (OperationCanceledException) when (_lifetime.IsCancellationRequested) { }
            catch (Exception error) { if (!IsDisposed) _status.Text = error.Message; }
        };
        Children.Add(button);
    }
    protected override void OnDispose() { _lifetime.Cancel(); _lifetime.Dispose(); _image = null; base.OnDispose(); }
}
