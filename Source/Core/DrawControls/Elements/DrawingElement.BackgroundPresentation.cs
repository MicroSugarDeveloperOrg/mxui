using System.ComponentModel;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.DrawControls;

public abstract partial class DrawingElement
{
    private bool _backgroundPresentationObserved, _backgroundPresentationNotifying, _backgroundFontsStarting;
    private Dictionary<Brush,(BackgroundPresentationKey Key,Brush Paint)>? _brushPresentations;
    private DrawingFontMetrics? _backgroundPresentationFonts;
    private readonly record struct BackgroundPresentationKey(Brush? Input,
        DrawingBrushList<DrawingBrushPosition> Position, DrawingBrushList<DrawingBrushSize> Size,
        DrawingBrushList<DrawingBrushRepeat> Repeat, DrawingBrushList<DrawingBrushBox> Origin,
        DrawingBrushList<DrawingBrushBox> Clip, Thickness Border, Thickness Content, double Font, double Root);
    /// <summary>Shared background presentation for custom client-side painters and templates.
    /// The original Background value and its binding source remain unchanged.</summary>
    protected Brush? GetBackgroundPresentation() => ResolveBrushPresentation(Background);
    internal Brush? ResolveBrushPresentation(Brush? input)
    {
        var settings = input as DrawingLayoutBrush;
        if (settings is null) return input;
        if (!_backgroundPresentationObserved)
        { _backgroundPresentationObserved = true; PropertyChanged += BackgroundPresentationChanged; }
        var positions = settings.Position; var sizes = settings.Size;
        var origins = settings.Origin; var clips = settings.Clip;
        var fonts = DrawingBrushLayout.HasFontLengths(positions,sizes);
        if (fonts && _backgroundPresentationFonts is null && !_backgroundFontsStarting)
        {
            _backgroundFontsStarting = true;
            try { _backgroundPresentationFonts = new(this, false, BackgroundFontChanged,true); }
            finally { _backgroundFontsStarting = false; }
        }
        var content = origins.Any(box => box == DrawingBrushBox.ContentBox) || clips.Any(box => box == DrawingBrushBox.ContentBox);
        var key = new BackgroundPresentationKey(input,
            positions, sizes, settings.Repeat, origins, clips, BorderThickness,
            content ? BrushBoxInsets(DrawingBrushBox.ContentBox) : Thickness.Zero, fonts ? FontSize : 0, fonts ? DrawingFontMetrics.RootFontSize(this, false) : 0);
        var cache=_brushPresentations??=new();
        if(cache.TryGetValue(input!,out var value)&&value.Key==key)return value.Paint;
        if(cache.Count>=8)cache.Clear();
        var paint=settings.Resolve(this); cache[input!]=(key,paint); return paint;
    }
    private void BackgroundFontChanged()
    { _brushPresentations?.Clear(); if (!_backgroundFontsStarting) NotifyBackgroundPresentation(); }
    private void BackgroundPresentationChanged(object? sender, PropertyChangedEventArgs args)
    { if (args.PropertyName is "Padding" or "PaddingLength" or nameof(BorderThickness) or "BorderThicknessLength") NotifyBackgroundPresentation(); }
    private void BackgroundPresentationSetCompleted(BindableProperty property)
    {
        if(typeof(Brush).IsAssignableFrom(property.PropertyType))_brushPresentations?.Clear();
        if (property == BorderThicknessProperty || property == BorderThicknessLengthProperty || property == PaddingLengthProperty || property.Name == "Padding" && property.PropertyType == typeof(Thickness)) NotifyBackgroundPresentation();
    }
    private void NotifyBackgroundPresentation()
    {
        if (!_backgroundPresentationObserved || _backgroundPresentationNotifying || IsDisposed) return;
        _brushPresentations?.Clear(); _backgroundPresentationNotifying = true;
        try { RaisePropertyChanged(nameof(Background)); RaisePropertyChanged(nameof(BorderBrush)); RaisePropertyChanged("Foreground"); InvalidateVisual(); }
        finally { _backgroundPresentationNotifying = false; }
    }
    private void ReleaseBackgroundPresentation()
    {
        if (_backgroundPresentationObserved) PropertyChanged -= BackgroundPresentationChanged;
        _backgroundPresentationObserved = false;
        _backgroundPresentationFonts?.Dispose(); _backgroundPresentationFonts = null;
        _brushPresentations?.Clear(); _brushPresentations=null;
    }
}
