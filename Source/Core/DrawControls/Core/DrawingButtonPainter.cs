using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls;

internal sealed class DrawingButtonPainter : IDisposable
{
    private readonly DrawingButton _button;
    private TextLayout? _layout;
    private TextLayoutRequest? _request;
    private TextLayout? _overflowLayout;
    private TextLayoutRequest? _overflowRequest;
    public DrawingButtonPainter(DrawingButton button) { _button = button ?? throw new ArgumentNullException(nameof(button)); }
    public void Dispose()
    {
        var layout = _layout; _layout = null; _request = null;
        layout?.Dispose();
        var overflow = _overflowLayout; _overflowLayout = null; _overflowRequest = null;
        overflow?.Dispose();
    }
    public void Draw(IDrawingContext context, Size size, bool drawText = true)
    {
        if (_button.IsFocused && _button.FocusIndicatorBrush is { } focusBrush)
        {
            DrawingBrushPainter.FillRectangle(context,
                new Rect(3, 2, Math.Max(0, size.Width - 6), 2), focusBrush);
        }
        if (!drawText || _button.Content is IDrawingElement || _button.ContentTemplate is not null) return;
        if (context is not ITextLayoutContext text) throw new NotSupportedException("DrawingButton requires text layout support.");
        var border = _button.BorderThickness;
        var padding = new Thickness(_button.Padding.Left + border.Left, _button.Padding.Top + border.Top,
            _button.Padding.Right + border.Right, _button.Padding.Bottom + border.Bottom);
        var alignment = _button.HorizontalContentAlignment == HorizontalAlignment.Right ? TextLayoutAlignment.End :
            _button.HorizontalContentAlignment == HorizontalAlignment.Center ? TextLayoutAlignment.Center : TextLayoutAlignment.Start;
        var hasExplicitWidth = DrawingElement.IsExplicitLayoutLength(_button.Width);
        var request = new TextLayoutRequest(_button.Content as string ?? "", constraint: new Size(hasExplicitWidth ? Math.Max(0, size.Width - padding.Horizontal) : double.PositiveInfinity,
            Math.Max(0, size.Height - padding.Vertical)), style: _button.EffectiveFont, alignment: hasExplicitWidth ? alignment : TextLayoutAlignment.Start,
            trimming: TextLayoutTrimming.CharacterEllipsis, maxLines: 1);
        var snapshot = SnapshotTextLayouts.For(text);
        if (snapshot is null && !request.Equals(_request))
        {
            var next = text.CreateTextLayout(request);
            var old = _layout; _layout = next; _request = request; old?.Dispose();
            _button.SetMeasuredTextSize(next.Metrics.Size);
        }
        if (_button.Foreground is { } foreground)
        {
            var layout = snapshot?.Get(request) ?? _layout!;
            var availableWidth = Math.Max(0, size.Width - padding.Horizontal);
            // Keep natural metrics for auto sizing, but never draw unbounded text outside
            // an allocated content slot. The bounded overflow layout is cached separately.
            if (!hasExplicitWidth && layout.Metrics.Size.Width > availableWidth)
            {
                var overflowRequest = new TextLayoutRequest(_button.Content as string ?? "",
                    constraint: new Size(availableWidth, Math.Max(0, size.Height - padding.Vertical)),
                    style: _button.EffectiveFont, alignment: alignment,
                    trimming: TextLayoutTrimming.CharacterEllipsis, maxLines: 1);
                if (snapshot is null && !overflowRequest.Equals(_overflowRequest))
                {
                    var next = text.CreateTextLayout(overflowRequest);
                    var old = _overflowLayout; _overflowLayout = next; _overflowRequest = overflowRequest; old?.Dispose();
                }
                layout = snapshot?.Get(overflowRequest) ?? _overflowLayout!;
            }
            var available = Math.Max(0, size.Height - padding.Vertical);
            var extra = Math.Max(0, available - layout.Metrics.Size.Height);
            var y = padding.Top + (_button.VerticalContentAlignment == VerticalAlignment.Bottom ? extra :
                _button.VerticalContentAlignment == VerticalAlignment.Center ? extra / 2 : 0);
            var extraWidth = Math.Max(0, availableWidth - layout.Metrics.Size.Width);
            var x = padding.Left + (hasExplicitWidth || ReferenceEquals(layout, _overflowLayout) ? 0 : _button.HorizontalContentAlignment == HorizontalAlignment.Right ? extraWidth :
                _button.HorizontalContentAlignment == HorizontalAlignment.Center ? extraWidth / 2 : 0);
            using var state = context.Save();
            context.ClipRectangle(new Rect(padding.Left, padding.Top, availableWidth, available));
            DrawingTextBrush.Draw(text, layout, new Point(x, y), foreground, _button);
        }
    }
}
