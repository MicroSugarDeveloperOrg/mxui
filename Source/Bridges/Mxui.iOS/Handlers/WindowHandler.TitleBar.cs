using CoreGraphics;
using UIKit;
using IWindowHandler = MicroSugar.Mxui.IViewHandler<MicroSugar.Mxui.IWindow, MicroSugar.Mxui.PlatformView<UIKit.UIWindow>>;

namespace MicroSugar.Mxui.iOS;

public partial class WindowHandler
{
    UIView? _emptyClientContent;
    static void MapWindowCapabilities(IWindowHandler h, IWindow v, object? args)
    { if (args is WindowCapabilitiesRequest request) request.TrySetResult(new("iOS", WindowFeatures.CustomTitleBar | WindowFeatures.TitleBarOverlay, notes: "Application title band and clear UIWindow background only. UIKit scene composition does not provide a desktop widget or cross-application input region.")); }

    static void MapIsTitleBarCustomSupported(IWindowHandler h, IWindow v, object? args)
    { if (args is TitleBarSupportRequest request) request.TrySetResult(true); }

    static void MapClientTitleBar(IWindowHandler h, IWindow v)
    {
        if (h is WindowHandler handler && h.PlatformView?.View is { } window)
        {
            var content = v.Content?.Handler?.PlatformView?.View as UIView ?? (handler._emptyClientContent ??= new UIView());
            AttachContent(window, content, v);
        }
    }

    // The safe-area host remains the keyboard/insets owner. Its child separates title and body
    // coordinate systems, so Core can arrange both at their own local (0,0).
    sealed class ClientTitleBarHost : UIView
    {
        readonly UIView _body = new() { ClipsToBounds = true };
        readonly UIView _title = new() { ClipsToBounds = true };
        readonly UILabel _label = new() { Font = UIFont.BoldSystemFontOfSize(17) ?? AppleFonts.SystemFont(17) };
        IWindow _model;
        public ClientTitleBarHost(IWindow model)
        {
            _model = model;
            AutoresizingMask = UIViewAutoresizing.FlexibleWidth | UIViewAutoresizing.FlexibleHeight;
            AddSubview(_body); AddSubview(_title);
        }
        public void Attach(UIView content, IWindow model)
        {
            _model = model;
            foreach (var child in _body.Subviews) if (child != content) child.RemoveFromSuperview();
            if (content.Superview != _body) { content.RemoveFromSuperview(); _body.AddSubview(content); }
            var custom = model.TitleBarContent?.Handler?.PlatformView?.View as UIView;
            if (custom is null)
            {
                var text = model.Title ?? "";
                if (_label.Text != text) _label.Text = text;
            }
            var titleChild = custom ?? _label;
            foreach (var child in _title.Subviews) if (child != titleChild) child.RemoveFromSuperview();
            if (titleChild.Superview != _title) { titleChild.RemoveFromSuperview(); _title.AddSubview(titleChild); }
            SetNeedsLayout(); LayoutIfNeeded();
        }
        public override void LayoutSubviews()
        {
            base.LayoutSubviews();
            var width = Math.Max(0, (double)Bounds.Width);
            var height = WindowTitleBarPolicy.NeedsClientTitleBar(_model) ? WindowTitleBarPolicy.Height(_model, 44) : 0;
            var inset = WindowTitleBarPolicy.ContentInset(_model, height);
            _body.Frame = new CGRect(0, inset, width, Math.Max(0, (double)Bounds.Height - inset));
            _title.Frame = new CGRect(0, 0, width, height); _title.Hidden = height <= 0;
            _label.Frame = new CGRect(16, 0, Math.Max(0, width - 32), height);
            _model.TitleBarHeight = height;
            _model.TitleBarLayout = new(height, new(0, 0, width, height), Rect.Zero, WindowCaptionButtons.None);
            using (WindowLayout.BeginUpdate(_model))
            { _model.ClientWidth = width; _model.ClientHeight = (double)_body.Bounds.Height; }
            _model.InvalidateWindowEnvironment();
        }
        public void Detach()
        {
            foreach (var child in _body.Subviews) child.RemoveFromSuperview();
            foreach (var child in _title.Subviews) child.RemoveFromSuperview();
            RemoveFromSuperview();
            _body.RemoveFromSuperview(); _title.RemoveFromSuperview();
            _label.Dispose(); _body.Dispose(); _title.Dispose();
            Dispose();
        }
    }
}
