using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.Headless;

public static class HeadlessNative
{
    public static void Click(Button button)
    {
        Check(button);
        if (button.IsEnabledEffective) button.OnClick();
    }

    public static void SetText(TextBox textBox, string text)
    {
        Check(textBox);
        if (textBox.IsReadOnly) return;
        if (text == null) throw new ArgumentNullException(nameof(text));
        if (textBox.MaxLength > 0 && text.Length > textBox.MaxLength)
        {
            int end = textBox.MaxLength;
            if (char.IsHighSurrogate(text[end - 1]) && char.IsLowSurrogate(text[end])) end--;
            text = text.Substring(0, end);
        }
        if (textBox.Text != text) textBox.OnTextChanged(new TextChangedEventArgs(text));
    }

    private static void Check(View view)
    {
        if (view == null) throw new ArgumentNullException(nameof(view));
        if (view.Handler is not HeadlessPlatform.Handler || MxuiApplication.SharedApplication.Dispatcher.IsInvokeRequired)
            throw new InvalidOperationException("Use a headless control on its UI thread.");
        for (IVirtualView? node = view; node != null; node = node.Parent)
            if (node.Handler is HeadlessPlatform.Handler { Blocked: true })
                throw new InvalidOperationException("The window is blocked by a modal dialog.");
    }

    internal static IEnumerable<Rect> Boxes(IVirtualView? view, double x, double y)
    {
        if (view is not IView element) yield break;
        var bounds = element.LayoutRect;
        x += bounds.X;
        y += bounds.Y;
        if (view is IPanel panel)
        {
            foreach (var child in panel.Children)
                foreach (var box in Boxes(child, x, y)) yield return box;
        }
        else if (view is not Rendering.Hosting.DrawingContentView && bounds.Width > 0 && bounds.Height > 0)
            yield return new Rect(x, y, bounds.Width, bounds.Height);
    }

    internal static DrawingImage Capture(IWindow window, HeadlessPlatform.Handler handler, IDrawingSnapshotFeature backend)
    {
        var image = handler.Host?.CaptureFrame(backend);
        var boxes = Boxes(window.Content, 0, 0).ToArray();
        if (image != null && boxes.Length == 0) return image;
        var scale = window.GetDisplayDensity();
        var size = new Size(window.ClientWidth, window.ClientHeight);
        return backend.Capture(new DrawingSnapshotOptions(size, scale, scale).SurfaceInfo, context =>
        {
            if (image != null)
                ((IImageDrawingContext)context).DrawImage(image, new Rect(0, 0, image.PixelWidth, image.PixelHeight), new Rect(size));
            foreach (var box in boxes) context.FillRectangle(box, Color.FromRgb(190, 195, 204));
        });
    }
}
