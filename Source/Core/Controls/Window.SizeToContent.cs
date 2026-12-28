using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui;

public partial class Window : IWindowSizeToContent, IWindowSizeToContentFrame
{
    /// <summary>Standard SizeToContent: the chosen dimensions follow the content's desired size (plus Padding and the
    /// platform frame). Resizing the window by hand switches it back to Manual. Windows that always fill the screen or page
    /// (iOS, Android, Wasm) keep their size, as they do for Width/Height.</summary>
    public static readonly BindableProperty<Window, SizeToContent> SizeToContentProperty =
        BindableProperty<Window, SizeToContent>.Create(nameof(SizeToContent), SizeToContent.Manual,
            validateValue: static (_, value) => value is >= SizeToContent.Manual and <= SizeToContent.WidthAndHeight,
            propertyChanged: static (window, _, _) => { window._sizeToContentFrame = null; window.InvalidateMeasure(); });
    /// <inheritdoc cref="SizeToContentProperty"/>
    public SizeToContent SizeToContent { get => GetValue(SizeToContentProperty); set => SetValue(SizeToContentProperty, value); }

    private bool SizesWidthToContent => SizeToContent is SizeToContent.Width or SizeToContent.WidthAndHeight;
    private bool SizesHeightToContent => SizeToContent is SizeToContent.Height or SizeToContent.WidthAndHeight;
    // Window size minus client size, learned from the first client report after a size this window requested.
    private Size? _sizeToContentFrame;
    // Client size when a new window size was requested, and which dimensions that request changed.
    private Size? _sizeToContentPending;
    private (bool Width, bool Height) _sizeToContentChanged;

    void IWindowSizeToContentFrame.SetInitialSizeToContentFrame(Size frame) => _sizeToContentFrame ??= frame;

    /// <summary>Measures the content unbounded in the sized dimensions and requests the matching window size.</summary>
    private void ApplySizeToContent(IView content, Size inner)
    {
        if (SizeToContent == SizeToContent.Manual) return;
        content.Measure(SizesWidthToContent ? double.PositiveInfinity : inner.Width, SizesHeightToContent ? double.PositiveInfinity : inner.Height);
        var desired = content.DesiredSize;
        var measure = (content as IWindowProvisionalContentMeasure)?.GetSizeToContentMeasure() ?? WindowContentMeasure.Ready;
        if (measure == WindowContentMeasure.AwaitingFrame) return;
        var sizeWidth = SizesWidthToContent && (measure == WindowContentMeasure.Ready || desired.Width > 0);
        var sizeHeight = SizesHeightToContent && (measure == WindowContentMeasure.Ready || desired.Height > 0);
        var frame = _sizeToContentFrame ?? default; // unknown until the platform reports a client size for a requested window size
        var width = sizeWidth ? Math.Ceiling(desired.Width + Padding.Horizontal) + frame.Width : Width;
        var height = sizeHeight ? Math.Ceiling(desired.Height + Padding.Vertical) + frame.Height : Height;
        if (Math.Abs(width - Width) < 0.5 && Math.Abs(height - Height) < 0.5) return;
        _sizeToContentPending = new Size(ClientWidth, ClientHeight);
        _sizeToContentChanged = (Math.Abs(width - Width) >= 0.5, Math.Abs(height - Height) >= 0.5);
        Width = width; Height = height;
    }

    /// <summary>A client size report: learns the frame after a requested size, or detects a user resize (back to Manual).</summary>
    private void ObserveSizeToContentClient()
    {
        if (SizeToContent == SizeToContent.Manual || ClientWidth <= 0 || ClientHeight <= 0) return;
        var frame = new Size(Math.Max(0, Width - ClientWidth), Math.Max(0, Height - ClientHeight));
        if (_sizeToContentPending is { } before)
        {
            // Wait until the platform has reported every dimension the request changed (reports may arrive one by one).
            if (_sizeToContentChanged.Width && ClientWidth == before.Width || _sizeToContentChanged.Height && ClientHeight == before.Height) return;
            _sizeToContentPending = null; _sizeToContentFrame = frame; return;
        }
        if (_sizeToContentFrame is null) { _sizeToContentFrame = frame; return; }
        var known = _sizeToContentFrame.Value;
        if (SizesWidthToContent && Math.Abs(frame.Width - known.Width) > 1 || SizesHeightToContent && Math.Abs(frame.Height - known.Height) > 1)
            SizeToContent = SizeToContent.Manual;
    }
}
