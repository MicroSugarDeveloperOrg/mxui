using CoreGraphics;

namespace MicroSugar.Mxui.macOS;

/// <summary>Owns only the optional placement host. AppKit owns the standard
/// buttons and their actions; they are returned to their original parents before
/// full screen, title-bar removal, or teardown.</summary>
internal sealed class MacTitleBarButtons : IDisposable
{
    private sealed class Original(NSButton button, NSView parent)
    {
        internal readonly NSButton Button = button;
        internal NSView Parent = parent;
        internal CGRect Frame = button.Frame;
        internal readonly bool Hidden = button.Hidden, Enabled = button.Enabled;
        private NSView? _slot;
        private NSObject? _frameObserver;
        private bool _originalPostsFrameChanges;

        internal void Place(NSView host, CGRect frame)
        {
            var slot = _slot ??= new NSView();
            if (slot.Superview != host) host.AddSubview(slot);
            slot.Frame = frame;

            if (Button.Superview != slot)
            {
                Button.RemoveFromSuperview();
                slot.AddSubview(Button);
            }
            if (_frameObserver is null)
            {
                _originalPostsFrameChanges = Button.PostsFrameChangedNotifications;
                _frameObserver = NSNotificationCenter.DefaultCenter.AddObserver(
                    NSView.FrameChangedNotification, _ => AlignSlotBounds(), Button);
                Button.PostsFrameChangedNotifications = true;
            }
            AlignSlotBounds();
        }

        private void AlignSlotBounds()
        {
            // AppKit can reset the native widget's frame even after reparenting it.
            // Move the slot's coordinate origin so the widget stays inside the slot.
            if (_slot is { } slot)
            {
                var bounds = new CGRect(Button.Frame.Location, slot.Frame.Size);
                if (slot.Bounds != bounds) slot.Bounds = bounds;
            }
        }

        internal void RemovePlacement()
        {
            if (_frameObserver is { } observer)
            {
                _frameObserver = null;
                NSNotificationCenter.DefaultCenter.RemoveObserver(observer);
                observer.Dispose();
                if (Button.Handle != IntPtr.Zero) Button.PostsFrameChangedNotifications = _originalPostsFrameChanges;
            }
            if (_slot is not { } slot) return;
            _slot = null;
            if (Button.Superview == slot) Button.RemoveFromSuperview();
            slot.RemoveFromSuperview();
            slot.Dispose();
        }
    }
    private readonly Dictionary<NSWindowButton, Original> _buttons = new();
    private TitleBarChromeView? _host;
    internal void RestorePlacement()
    {
        foreach (var original in _buttons.Values)
        {
            original.RemovePlacement();
            var button = original.Button;
            if (button.Handle == IntPtr.Zero || original.Parent.Handle == IntPtr.Zero) continue;
            if (!ReferenceEquals(button.Superview, original.Parent))
            { button.RemoveFromSuperview(); original.Parent.AddSubview(button); }
            button.Frame = original.Frame;
        }
        _host?.RemoveFromSuperview(); _host?.Dispose(); _host = null;
    }
    internal Rect Apply(NSWindow window, IWindow model, NSView? chrome, double height)
    {
        var visible = WindowTitleBarPolicy.NativeVisible(model);
        var enabled = WindowTitleBarPolicy.Enabled(model);
        var kinds = new[] { (NSWindowButton.CloseButton, WindowCaptionButtons.Close),
            (NSWindowButton.MiniaturizeButton, WindowCaptionButtons.Minimize), (NSWindowButton.ZoomButton, WindowCaptionButtons.Maximize) };
        foreach (var (kind, flag) in kinds)
        {
            var button = window.StandardWindowButton(kind);
            if (button is null && _buttons.TryGetValue(kind, out var cached)) button = cached.Button;
            if (button?.Superview is not { } parent) continue;
            if (!_buttons.TryGetValue(kind, out var original) || !ReferenceEquals(original.Button, button))
            {
                original?.RemovePlacement();
                original = new(button, parent);
                _buttons[kind] = original;
            }
            button.Hidden = (visible & flag) == 0;
            button.Enabled = (enabled & flag) != 0;
        }
        var custom = chrome is not null && (model.CaptionButtonsArea is not null ||
            !model.CaptionButtonsMargin.Equals(Thickness.Zero) || model.RequestedTitleBarHeight > 0);
        if (!custom && _host is not null) RestorePlacement();
        if (chrome is null) return Rect.Zero;
        var frames = new List<(Original Original, CGRect Rect)>();
        foreach (var original in _buttons.Values)
        {
            if (original.Button.Hidden) continue;
            var rect = original.Parent.ConvertRectToView(original.Frame, chrome);
            frames.Add((original, rect));
        }
        if (frames.Count == 0) { if (_host is not null) _host.Hidden = true; return Rect.Zero; }
        var left = frames.Min(f => (double)f.Rect.Left); var top = frames.Min(f => (double)f.Rect.Top);
        var right = frames.Max(f => (double)f.Rect.Right); var bottom = frames.Max(f => (double)f.Rect.Bottom);
        var natural = new Rect(Math.Max(0, left), Math.Max(0, top), right - left, bottom - top);
        if (!custom) return natural;
        _host ??= new TitleBarChromeView();
        if (_host.Superview != chrome) chrome.AddSubview(_host);
        _host.Hidden = false;
        var bounds = WindowTitleBarPolicy.PlaceButtons(model, chrome.Bounds.Width, height, natural.Size, natural);
        _host.Frame = new CGRect(bounds.X, bounds.Y, bounds.Width, bounds.Height);
        foreach (var (original, rect) in frames)
            original.Place(_host, new CGRect((double)rect.Left - left, (double)rect.Top - top, rect.Width, rect.Height));
        return bounds;
    }
    public void Dispose()
    {
        RestorePlacement();
        foreach (var original in _buttons.Values)
            if (original.Button.Handle != IntPtr.Zero) { original.Button.Hidden = original.Hidden; original.Button.Enabled = original.Enabled; }
        _buttons.Clear();
    }
}
