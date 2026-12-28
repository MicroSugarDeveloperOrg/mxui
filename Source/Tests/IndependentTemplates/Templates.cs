using System.Windows.Input;
using MicroSugar.Mxui;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Data;

namespace IndependentTemplates;

/// <summary>A consumer-owned template pack. It references no project skin assembly.</summary>
public static class Templates
{
    public static DrawingResourceDictionary Create() => new()
    {
        [typeof(DrawingButton)] = new DrawingControlTheme(typeof(DrawingButton), template: Button()),
        [typeof(DrawingSwitch)] = new DrawingControlTheme(typeof(DrawingSwitch), template: Button()),
        [typeof(DrawingBadge)] = new DrawingControlTheme(typeof(DrawingBadge), template: new DrawingControlTemplate(context =>
        {
            var badge = (DrawingBadge)context;
            var count = new DrawingTextBlock();
            count.SetBinding(DrawingTextBlock.TextProperty, TypedBinding.Create(badge, static b => b.DisplayCount, nameof(DrawingBadge.DisplayCount)));
            count.SetBinding(DrawingElement.IsVisibleProperty, TypedBinding.Create(badge, static b => b.IsIndicatorVisible, nameof(DrawingBadge.IsIndicatorVisible)));
            return count;
        })),
        [typeof(DrawingDrawer)] = new DrawingControlTheme(typeof(DrawingDrawer), template: Button()),
        [typeof(DrawingTextBox)] = new DrawingControlTheme(typeof(DrawingTextBox), template: new DrawingControlTemplate(
            _ => new DrawingTextBoxPresenter(), context => context.RegisterName("PART_TextPresenter", context.Root))),
        [typeof(DrawingListBox)] = new DrawingControlTheme(typeof(DrawingListBox), template: new DrawingControlTemplate(
            _ => new StackedListPresenter(), context => context.RegisterName("PART_ItemsPresenter", context.Root)))
    };

    public static DrawingControlTemplate Button() => new(_ => new DrawingContentPresenter(),
        context => context.PresentContent((DrawingContentPresenter)context.Root));
}

/// <summary>Finite, nonvirtualizing layout implemented against the public presenter contract.</summary>
public sealed class StackedListPresenter : DrawingStack, IDrawingListBoxPresenter
{
    private IDrawingListBoxPresentationContext? _context;
    public int DetachCount { get; private set; }
    public double ViewportHeight => LayoutRect.Height;
    public IDisposable Attach(IDrawingListBoxPresentationContext context)
    {
        if (_context is not null) throw new InvalidOperationException("Already attached.");
        _context = context;
        RefreshItems();
        return new Lease(this, context);
    }
    public void Synchronize() => RefreshItems();
    public void RefreshItems()
    {
        Children.Clear();
        if (_context is not { IsActive: true } context) return;
        var index = 0;
        foreach (var item in context.Items)
        {
            var captured = index++;
            var row = new DrawingButton
            {
                Content = item, ContentTemplate = context.ItemTemplate,
                Height = context.ItemExtent,
                Command = new SelectCommand(context, captured)
            };
            // These are generated template parts, never borrowed application data.
            context.OwnGeneratedElement(row);
            Children.Add(row);
        }
        SynchronizeContainers();
    }
    public void SynchronizeContainers()
    {
        if (_context is not { IsActive: true } context) return;
        for (var index = 0; index < Children.Count; index++)
            ((DrawingButton)Children[index]).Background = context.IsSelected(index) ? Brushes.Blue : Brushes.Transparent;
    }
    public void ScrollIntoView(int index) { /* This finite test layout has no scrolling viewport. */ }
    public IDrawingSemanticSelectionItemElement? GetSemanticItem(int index) => null;
    private sealed class SelectCommand(IDrawingListBoxPresentationContext context, int index) : ICommand
    {
        public bool CanExecute(object? parameter) => context.IsActive;
        public void Execute(object? parameter) => context.Select(index);
        public event EventHandler? CanExecuteChanged { add { } remove { } }
    }
    private sealed class Lease(StackedListPresenter presenter, IDrawingListBoxPresentationContext context) : IDisposable
    {
        private bool _disposed;
        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            if (!ReferenceEquals(presenter._context, context)) return;
            presenter._context = null;
            presenter.Children.Clear();
            presenter.DetachCount++;
        }
    }
}
