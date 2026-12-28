using MicroSugar.Mxui.Input;
using System.ComponentModel;
using System.Windows.Input;
using MicroSugar.Mxui.Rendering.Hosting;
using MicroSugar.Mxui.RenderSample.Views.Windows;

namespace MicroSugar.Mxui.RenderSample.ViewModels;

public sealed class WidgetViewModel : INotifyPropertyChanged
{
    private readonly IWindow? _owner;
    private ShapedWidgetWindow? _widget;
    public WindowRecoveryModel? Recovery { get; private set; }
    private bool _topMost = true, _clickThrough, _large;
    private string _status = "打开一种形状后，在独立窗口中测试拖动与命中。";
    public bool CanOpen { get; }
    public bool CanOpenPng { get; }
    public ICommand OpenPngCommand { get; }
    public ICommand OpenVectorCommand { get; }
    public string Capabilities { get; }
    public string Status => _status;
    public ICommand OpenCircleCommand { get; }
    public ICommand OpenBubbleCommand { get; }
    public ICommand OpenPolygonCommand { get; }
    public ICommand CloseCommand { get; }
    public ICommand ResizeCommand { get; }
    public ICommand ChangeImageCommand { get; }
    public ICommand ChangeStretchCommand { get; }
    public ICommand ChangeThresholdCommand { get; }
    public bool IsTopMost { get => _topMost; set { _topMost = value; if (_widget is { } w) w.TopMost = value; Changed(nameof(IsTopMost)); } }
    public bool IsClickThrough { get => _clickThrough; set { _clickThrough = value; if (_widget is { } w) w.IsInputTransparent = value; Changed(nameof(IsClickThrough)); } }
    public WidgetViewModel()
    {
        var app = MxuiApplication.SharedApplication;
        _owner = app?.Windows.Active ?? app?.Windows.All.FirstOrDefault();
        var report = _owner is null || app is null ? null : RenderApplication.For(app).GetWindowCapabilities(_owner);
        var region = report?.Platform.Supports(WindowFeatures.ShapeRegion) == true;
        CanOpen = app?.Windows.IsMultiWindowSupported == true && region;
        CanOpenPng = app?.Windows.IsMultiWindowSupported == true && report is not null && (report.Features & WindowFeatures.PerPixelTransparency) != 0;
        Capabilities = $"独立多窗口：{app?.Windows.IsMultiWindowSupported == true}；真实异形区域：{region}；当前绘制承载逐像素透明：{CanOpenPng}；输入区域：{report?.GetAvailability(WindowFeatures.InputRegion)}；{report?.Platform.Notes}";
        OpenPngCommand = new Command(() => Open(null, true), () => CanOpenPng);
        OpenVectorCommand = new Command(() => Open(null, false, true), () => CanOpenPng);
        OpenCircleCommand = new Command(() => Open(new(new WindowShapeEllipse(new Point(.5, .5), .5, .5))), () => CanOpen);
        OpenBubbleCommand = new Command(() => Open(new(
            new WindowShapeRectangle(new Rect(0, 0, 1, .84)),
            new WindowShapeEllipse(new Point(.5, .65), .4, .25),
            new WindowShapePolygon(new Point(.62, .78), new Point(.88, .78), new Point(.72, 1)))), () => CanOpen);
        OpenPolygonCommand = new Command(() => Open(new(new WindowShapePolygon(
            new Point(.12, 0), new Point(.88, 0), new Point(1, .12), new Point(1, .88),
            new Point(.88, 1), new Point(.12, 1), new Point(0, .88), new Point(0, .12)))), () => CanOpen);
        CloseCommand = new Command(() => _widget?.Close());
        ChangeImageCommand = new Command(() => _widget?.Model.ChangeImageCommand.Execute(null));
        ChangeStretchCommand = new Command(() => _widget?.Model.ChangeStretchCommand.Execute(null));
        ChangeThresholdCommand = new Command(() => _widget?.Model.ChangeThresholdCommand.Execute(null));
        ResizeCommand = new Command(() => { if (_widget is not { } w) return; _large = !_large; w.Width = _large ? 440 : 360; w.Height = _large ? 360 : 300; });
    }
    private void Open(WindowShape? shape, bool png = false, bool vector = false)
    {
        if (png || vector ? !CanOpenPng : !CanOpen) return;
        _widget?.Close(); _large = false;
        var widget = new ShapedWidgetWindow(shape, _owner, png, vector) { TopMost = _topMost, IsInputTransparent = _clickThrough };
        _widget = widget;
        Recovery = new(widget); Changed(nameof(Recovery));
        widget.Closed += (_, _) => { if (ReferenceEquals(_widget, widget)) _widget = null; Report("挂件已关闭。"); };
        widget.Show(); Report("挂件已打开；拖动“拖动这里”区域移动窗口。");
    }
    private void Report(string message) { _status = message; Changed(nameof(Status)); }
    public event PropertyChangedEventHandler? PropertyChanged;
    private void Changed(string name) => PropertyChanged?.Invoke(this, new(name));
}

public sealed class WidgetContentModel : INotifyPropertyChanged
{
    private int _count;
    public string Counter => $"有效点击：{_count}";
    public ICommand IncrementCommand { get; }
    public ICommand CloseCommand { get; }
    private ImageSource? _backgroundImage, _originalImage, _alternateImage;
    public ImageSource? BackgroundImage => _backgroundImage;
    public MicroSugar.Mxui.Media.ImageStretch ImageStretch { get; private set; } = MicroSugar.Mxui.Media.ImageStretch.Fill;
    public int? AlphaThreshold { get; private set; } = 16;
    public ICommand ChangeImageCommand { get; }
    public ICommand ChangeStretchCommand { get; }
    public ICommand ChangeThresholdCommand { get; }
    public WindowInputRegion? InputRegion { get; private set; }
    public MicroSugar.Mxui.Rendering.DrawingGeometry? ShapeGeometry { get; }
    public WidgetContentModel(Action close, bool png = false, bool vector = false)
    {
        if (vector) ShapeGeometry = MicroSugar.Mxui.Rendering.DrawingGeometry.Parse(
            "M 42 4 C 100 20 260 0 318 20 C 365 45 338 120 350 160 C 370 260 280 286 180 278 C 75 300 0 260 12 170 C -8 85 0 15 42 4 Z");
        if (png)
        {
            using var stream = typeof(WidgetContentModel).Assembly.GetManifestResourceStream("Mxui.WidgetBubble.png")
                ?? throw new InvalidOperationException("Missing widget image.");
            using var bytes = new MemoryStream(); stream.CopyTo(bytes);
            var encoded = bytes.ToArray();
            _backgroundImage = _originalImage = ImageSource.FromBytes(encoded);
            using var alternate = typeof(WidgetContentModel).Assembly.GetManifestResourceStream("Mxui.WidgetAlternate.png")
                ?? throw new InvalidOperationException("Missing alternate widget image.");
            using var alternateBytes = new MemoryStream(); alternate.CopyTo(alternateBytes);
            _alternateImage = ImageSource.FromBytes(alternateBytes.ToArray());
        }
        if (ShapeGeometry is { } geometry)
            InputRegion = MicroSugar.Mxui.Rendering.DrawingWindowInputRegion.FromGeometry(geometry);
        // AutoInputRegion adds current buttons/editors from retained layout, rather
        // than requiring a hard-coded central rectangle to cover future content.
        ChangeImageCommand = new Command(() => { _backgroundImage = ReferenceEquals(_backgroundImage, _originalImage) ? _alternateImage : _originalImage; PropertyChanged?.Invoke(this, new(nameof(BackgroundImage))); }, () => png);
        ChangeStretchCommand = new Command(() => { ImageStretch = (MicroSugar.Mxui.Media.ImageStretch)(((int)ImageStretch + 1) % 4); PropertyChanged?.Invoke(this, new(nameof(ImageStretch))); }, () => png);
        ChangeThresholdCommand = new Command(() => { AlphaThreshold = AlphaThreshold == 16 ? 160 : 16; PropertyChanged?.Invoke(this, new(nameof(AlphaThreshold))); }, () => png);
        IncrementCommand = new Command(() => { _count++; PropertyChanged?.Invoke(this, new(nameof(Counter))); });
        CloseCommand = new Command(close);
    }
    public event PropertyChangedEventHandler? PropertyChanged;
}
