using System.Collections.Specialized;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls.Styles;

/// <summary>Default DataValidationErrors.ErrorTemplate: one explain line per presented error (Ant form-item explain),
/// in the presenter's foreground and font size.</summary>
public static class AntDesignValidationText
{
    public static IDrawingDataTemplate Errors { get; } = new DrawingDataTemplate(
        (data, host) => new Lines(data as IReadOnlyList<object?>, host as DrawingContentPresenter), typeof(IReadOnlyList<object?>));

    /// <summary>Follows the wrapper's observable error list in place: lines are updated, and spare lines are hidden
    /// rather than discarded, so errors appearing and clearing never rebuild the presentation.</summary>
    private sealed class Lines : DrawingStack
    {
        private readonly IReadOnlyList<object?>? _errors;
        private readonly DrawingContentPresenter? _host;
        public Lines(IReadOnlyList<object?>? errors, DrawingContentPresenter? host)
        {
            _errors = errors; _host = host;
            if (errors is INotifyCollectionChanged observable) observable.CollectionChanged += ErrorsChanged;
            Update();
        }
        private void ErrorsChanged(object? sender, NotifyCollectionChangedEventArgs e) => Update();
        private void Update()
        {
            if (IsDisposed) return;
            var count = _errors?.Count ?? 0;
            for (var i = 0; i < count; i++)
            {
                DrawingTextBlock line;
                if (i < Children.Count) line = (DrawingTextBlock)Children[i];
                else Children.Add(line = CreateLine());
                line.Text = _errors![i]?.ToString();
                if (!line.IsVisible) line.IsVisible = true;
            }
            for (var i = count; i < Children.Count; i++)
                if (Children[i].IsVisible) ((DrawingTextBlock)Children[i]).IsVisible = false;
        }
        private DrawingTextBlock CreateLine()
        {
            var line = new DrawingTextBlock { Wrapping = TextLayoutWrapping.Wrap, IsHitTestVisible = false, Theme = null };
            if (_host is not null)
                line.SetBinding(DrawingTextBlock.ForegroundProperty, new TypedBinding<DrawingContentPresenter, Brush?>(
                    _host, static source => source.Foreground, nameof(DrawingContentPresenter.Foreground)));
            return line;
        }
        protected override void OnDispose()
        {
            if (_errors is INotifyCollectionChanged observable) observable.CollectionChanged -= ErrorsChanged;
            base.OnDispose();
        }
    }
}
