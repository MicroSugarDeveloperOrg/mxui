using System.Globalization;
using System.Runtime.InteropServices.JavaScript;
using IWindowHandler = MicroSugar.Mxui.IViewHandler<MicroSugar.Mxui.IWindow, MicroSugar.Mxui.PlatformView<System.Runtime.InteropServices.JavaScript.JSObject>>;

namespace MicroSugar.Mxui.Wasm;

public partial class WindowHandler
{
    JSObject? _clientBody, _clientTitle, _clientTitleLabel;
    JSObject? _attachedBody, _attachedTitle;
    bool _titleAttached;

    static void MapWindowCapabilities(IWindowHandler h, IWindow v, object? args)
    { if (args is WindowCapabilitiesRequest request) request.TrySetResult(new("Wasm", WindowFeatures.CustomTitleBar | WindowFeatures.TitleBarOverlay, notes: "Application title band and transparent DOM content only. Browser chrome and desktop-window transparency/input passthrough are outside the page's control.")); }

    static void MapIsTitleBarCustomSupported(IWindowHandler h, IWindow v, object? args)
    { if (args is TitleBarSupportRequest request) request.TrySetResult(true); }

    static void MapClientTitleBar(IWindowHandler h, IWindow v)
    { if (h is WindowHandler handler) { handler.AttachClientContent(v); handler.UpdateClientSize(); } }

    void AttachClientContent(IWindow model)
    {
        if (((IViewHandler)this).PlatformView?.View is not JSObject root) return;
        if (_clientBody is null)
        {
            _clientBody = DomApiInterop.CreateElement("div");
            _clientTitle = DomApiInterop.CreateElement("header");
            _clientTitleLabel = DomApiInterop.CreateElement("span");
            foreach (var host in new[] { _clientBody, _clientTitle })
            {
                DomApiInterop.SetStyle(host, "position", "absolute");
                DomApiInterop.SetStyle(host, "left", "0");
                DomApiInterop.SetStyle(host, "width", "100%");
                DomApiInterop.SetStyle(host, "overflow", "hidden");
            }
            DomApiInterop.SetStyle(_clientTitle, "top", "0");
            DomApiInterop.SetStyle(_clientTitleLabel, "display", "flex");
            DomApiInterop.SetStyle(_clientTitleLabel, "align-items", "center");
            DomApiInterop.SetStyle(_clientTitleLabel, "height", "100%");
            DomApiInterop.SetStyle(_clientTitleLabel, "padding-inline", "16px");
            DomApiInterop.SetStyle(_clientTitleLabel, "font", "500 16px system-ui");
            DomApiInterop.ClearChildren(root);
            DomApiInterop.AppendChild(root, _clientBody);
            DomApiInterop.AppendChild(root, _clientTitle);
        }
        // Reparenting a DOM node does not destroy its native handler or bindings.
        var content = model.Content?.Handler?.PlatformView?.View as JSObject;
        if (!ReferenceEquals(content, _attachedBody))
        {
            DomApiInterop.ClearChildren(_clientBody);
            if (content is not null) DomApiInterop.AppendChild(_clientBody, content);
            _attachedBody = content;
        }
        var custom = model.TitleBarContent?.Handler?.PlatformView?.View as JSObject;
        if (!_titleAttached || !ReferenceEquals(custom, _attachedTitle))
        {
            DomApiInterop.ClearChildren(_clientTitle!);
            DomApiInterop.AppendChild(_clientTitle!, custom ?? _clientTitleLabel!);
            _attachedTitle = custom; _titleAttached = true;
        }
        DomApiInterop.SetText(_clientTitleLabel!, model.Title ?? "");
    }

    double LayoutClientTitleBar(IWindow model, double width, double availableHeight)
    {
        var height = WindowTitleBarPolicy.NeedsClientTitleBar(model) ? WindowTitleBarPolicy.Height(model, 44) : 0;
        var inset = WindowTitleBarPolicy.ContentInset(model, height);
        if (_clientBody is not null)
        {
            static string Px(double value) => value.ToString(CultureInfo.InvariantCulture) + "px";
            DomApiInterop.SetStyle(_clientBody, "top", Px(inset));
            DomApiInterop.SetStyle(_clientBody, "height", Px(Math.Max(0, availableHeight - inset)));
            DomApiInterop.SetStyle(_clientBody, "width", Px(width));
            DomApiInterop.SetStyle(_clientTitle!, "width", Px(width));
            DomApiInterop.SetStyle(_clientTitle!, "height", Px(height));
            DomApiInterop.SetStyle(_clientTitle!, "display", height > 0 ? "block" : "none");
        }
        model.TitleBarHeight = height;
        model.TitleBarLayout = new(height, new(0, 0, width, height), Rect.Zero, WindowCaptionButtons.None);
        return inset;
    }

    void ReleaseClientTitleBar()
    {
        // These JS references and containers are bridge-owned; user elements are only detached.
        if (_clientTitle is not null) DomApiInterop.ClearChildren(_clientTitle);
        if (_clientBody is not null) DomApiInterop.ClearChildren(_clientBody);
        _clientTitleLabel?.Dispose(); _clientTitle?.Dispose(); _clientBody?.Dispose();
        _clientTitleLabel = _clientTitle = _clientBody = null;
        _attachedBody = _attachedTitle = null; _titleAttached = false;
    }
}
