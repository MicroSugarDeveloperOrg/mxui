namespace MicroSugar.Mxui.HarmonyOS;

internal sealed class NativeViewFocusAdapter : IViewFocusAdapter
{
    internal static readonly NativeViewFocusAdapter Instance = new();

    // XComponent has its own surface input binding.
    public IDisposable? Bind(IView view, IPlatformView platform) =>
        platform.View is OhosArkUINode { NodeType: not OhosArkUINodeType.XComponent } node
            ? new Binding(view, node) : null;

    public bool RequestFocus(IPlatformView platform) =>
        platform.View is OhosArkUINode { NodeType: not OhosArkUINodeType.XComponent } node && node.RequestFocus();

    private sealed class Binding : ViewFocusBinding
    {
        private readonly OhosArkUINode _node;

        internal Binding(IView view, OhosArkUINode node) : base(view)
        {
            _node = node;
            node.NativeFocusChanged += Changed;
            if (node.IsFocused) Gained();
        }

        private void Changed(bool focused)
        {
            if (focused) Gained();
            else Lost();
        }

        protected override void Unsubscribe() => _node.NativeFocusChanged -= Changed;
    }
}
