using Android.Views;
using Android.Widget;
using IWindowHandler = MicroSugar.Mxui.IViewHandler<MicroSugar.Mxui.IWindow, MicroSugar.Mxui.PlatformView<MicroSugar.Mxui.Android.AndroidWindow>>;

namespace MicroSugar.Mxui.Android;

public partial class WindowHandler
{
    FrameLayout? _clientRoot, _clientBody, _clientTitle;
    FrameLayout? _emptyClientContent;
    TextView? _clientTitleLabel;
    Action? _publishClientArea;
    bool? _nativeActionBarVisible;
    static void MapWindowCapabilities(IWindowHandler h, IWindow v, object? args)
    { if (args is WindowCapabilitiesRequest request) request.TrySetResult(new("Android", WindowFeatures.CustomTitleBar | WindowFeatures.TitleBarOverlay, notes: "Application title band and transparent window background only. Activity translucency depends on its launch theme; desktop per-pixel windows and cross-application input regions are not advertised.")); }

    static void MapIsTitleBarCustomSupported(IWindowHandler h, IWindow v, object? args)
    { if (args is TitleBarSupportRequest request) request.TrySetResult(true); }
    static void MapClientTitleBar(IWindowHandler h, IWindow v)
    {
        if (h is not WindowHandler handler) return;
        if (handler._clientRoot is null && h.PlatformView?.View is { } window)
            handler.AttachClientWindow(window, v);
        handler.ConfigureClientTitle(v);
        handler._publishClientArea?.Invoke();
        v.InvalidateMeasure();
    }
    void AttachClientWindow(AndroidWindow window, IWindow model)
    {
        var content = model.Content?.Handler?.PlatformView?.View as global::Android.Views.View;
        if (content is null && window.Context is { } context) content = _emptyClientContent ??= new FrameLayout(context);
        if (content is not null) AttachContent(window, content, model, this);
    }
    global::Android.Views.View ClientRoot(global::Android.Views.View content, IWindow model)
    {
        if (_clientRoot is null)
        {
            _clientRoot = new(content.Context!);
            _clientBody = new(content.Context!);
            _clientTitle = new AndroidClientTitleLayout(content.Context!, model, PlatformView!.View!);
            _clientTitleLabel = new(content.Context!) { Gravity = GravityFlags.CenterVertical };
            _clientTitleLabel.SetPadding(Dpi.ToPx(16, Dpi.Of(content)), 0, Dpi.ToPx(16, Dpi.Of(content)), 0);
            _clientTitleLabel.TextSize = 18;
            _clientRoot.AddView(_clientBody); _clientRoot.AddView(_clientTitle);
        }
        if (content.Parent != _clientBody)
        {
            _clientBody!.RemoveAllViews();
            (content.Parent as ViewGroup)?.RemoveView(content);
            _clientBody.AddView(content);
        }
        ConfigureClientTitle(model);
        return _clientRoot;
    }
    void ConfigureClientTitle(IWindow model)
    {
        if (_clientTitle is null) return;
        var custom = model.TitleBarContent?.Handler?.PlatformView?.View as global::Android.Views.View;
        if (custom is null)
        {
            var text = model.Title ?? "";
            if (_clientTitleLabel!.Text != text) _clientTitleLabel.Text = text;
        }
        var child = custom ?? _clientTitleLabel!;
        for (int i = _clientTitle.ChildCount - 1; i >= 0; i--)
            if (_clientTitle.GetChildAt(i) != child) _clientTitle.RemoveViewAt(i);
        if (child.Parent != _clientTitle)
        {
            (child.Parent as ViewGroup)?.RemoveView(child);
            if (custom is null) _clientTitle.AddView(child, new FrameLayout.LayoutParams(-1, -1));
            else _clientTitle.AddView(child);
        }
    }
    double LayoutClientTitle(IWindow model, AndroidWindow window, double width, double availableHeight, float density)
    {
        var height = WindowTitleBarPolicy.NeedsClientTitleBar(model) ? WindowTitleBarPolicy.Height(model, 56) : 0;
        var inset = WindowTitleBarPolicy.ContentInset(model, height);
        if (_clientBody is not null && _clientTitle is not null)
        {
            void Frame(FrameLayout view, double top, double h)
            {
                var wPx = Dpi.ToPx(width, density); var hPx = Dpi.ToPx(Math.Max(0, h), density);
                var leftPx = Dpi.ToPx(window.ContentInsetLeft, density); var topPx = Dpi.ToPx(window.ContentInsetTop + top, density);
                // SetLayoutParams requests another native layout even when its geometry is unchanged.
                if (view.LayoutParameters is FrameLayout.LayoutParams current && current.Width == wPx && current.Height == hPx &&
                    current.LeftMargin == leftPx && current.TopMargin == topPx && current.RightMargin == 0 && current.BottomMargin == 0) return;
                view.LayoutParameters = new FrameLayout.LayoutParams(wPx, hPx) { LeftMargin = leftPx, TopMargin = topPx };
            }
            Frame(_clientBody, inset, availableHeight - inset);
            Frame(_clientTitle, 0, height);
            _clientTitle.Visibility = height > 0 ? ViewStates.Visible : ViewStates.Gone;
        }
        model.TitleBarHeight = height;
        model.TitleBarLayout = new(height, new(0, 0, width, height), Rect.Zero, WindowCaptionButtons.None);
        return inset;
    }
    void ReleaseClientTitleBar()
    {
        _publishClientArea = null;
        if (_nativeActionBarVisible is { } visible && PlatformView?.View?.Activity?.ActionBar is { } bar)
        { if (visible) bar.Show(); else bar.Hide(); }
        _nativeActionBarVisible = null;
        if (_clientRoot?.Parent is ViewGroup parent) parent.RemoveView(_clientRoot);
        _clientTitle?.RemoveAllViews(); _clientBody?.RemoveAllViews(); _clientRoot?.RemoveAllViews();
        _clientTitleLabel?.Dispose(); _clientTitle?.Dispose(); _clientBody?.Dispose(); _clientRoot?.Dispose();
        _emptyClientContent?.Dispose(); _emptyClientContent = null;
        _clientTitleLabel = null; _clientTitle = _clientBody = _clientRoot = null;
    }
}

// Identifies the native title subtree without a Render dependency in the platform bridge.
// SurfaceView consumers select their composition role before native attachment.
internal sealed class AndroidClientTitleLayout(global::Android.Content.Context context, IWindow model, AndroidWindow window)
    : FrameLayout(context)
{
    internal IWindow Model => model;
    internal global::Android.Graphics.Color? SeparateBackground =>
        model.TitleBarLayoutMode == WindowTitleBarLayoutMode.Separate ? window.ClientTitleBackground : null;
}
