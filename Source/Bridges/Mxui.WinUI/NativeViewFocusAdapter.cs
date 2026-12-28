using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Input;

namespace MicroSugar.Mxui.WinUI;

internal sealed class NativeViewFocusAdapter : IViewFocusAdapter
{
    internal static readonly NativeViewFocusAdapter Instance = new();
    public IDisposable? Bind(IView view, IPlatformView platform) => platform.View is UIElement element ? new Binding(view, element) : null;
    public bool RequestFocus(IPlatformView platform) => platform.View is UIElement element && element.Focus(FocusState.Programmatic);
    private sealed class Binding : ViewFocusBinding
    {
        private readonly UIElement _element;
        internal Binding(IView view, UIElement element) : base(view)
        {
            _element = element; element.GotFocus += Got; element.LostFocus += Left;
            if (element is Microsoft.UI.Xaml.Controls.Control { FocusState: not FocusState.Unfocused } &&
                TryGetFocusedElement(out var focused) && ReferenceEquals(focused,_element)) Gained();
        }
        // Got/Lost are delivered asynchronously. OriginalSource identifies the
        // old event, not necessarily the current owner after a later transfer.
        // Descendant events still belong to their own native handlers.
        private void Got(object sender, RoutedEventArgs args)
        { if (ReferenceEquals(args.OriginalSource,_element) && TryGetFocusedElement(out var focused) && ReferenceEquals(focused,_element)) Gained(); }
        private void Left(object sender, RoutedEventArgs args)
        { if (ReferenceEquals(args.OriginalSource,_element) && TryGetFocusedElement(out var focused) && !ReferenceEquals(focused,_element)) Lost(); }
        private bool TryGetFocusedElement(out object? focused)
        {
            focused=null;
            try
            {
                if (_element.XamlRoot is not { } root) return false;
                focused=FocusManager.GetFocusedElement(root);
                return true;
            }
            catch { return false; }
        }
        protected override void Unsubscribe() { _element.GotFocus -= Got; _element.LostFocus -= Left; }
    }
}
