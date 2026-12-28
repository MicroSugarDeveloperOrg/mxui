using System.Diagnostics;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Typography;

namespace MicroSugar.Mxui.ContractTests;

public sealed partial class DrawingSoftKeyboardTests
{
    private sealed class ViewportFixture : IDisposable
    {
        internal readonly DrawingScene Scene = new(null);
        internal readonly DrawingTextBox Editor = new() { UseSystemSoftKeyboard = false, Height = 44 };
        internal readonly DrawingSoftKeyboard Keyboard = new() { InputMethod = new Method(), Mode = SoftKeyboardMode.Pinyin };
        internal readonly DrawingBorder Card;
        internal readonly DrawingStack Form = new() { Spacing = 8 };
        internal readonly DrawingScrollViewer? Viewport;
        private readonly IDisposable? _styles;
        internal DrawingSoftKeyboardViewportPresenter Host => (DrawingSoftKeyboardViewportPresenter)Keyboard.TemplateRoot!;
        internal IDrawingViewportPopupPresentation? Popup => Descendants(Scene).OfType<IDrawingViewportPopupPresentation>()
            .SingleOrDefault(popup => ReferenceEquals(popup.PlacementTarget, Host));
        internal ViewportFixture(double width = 1000, double height = 700, bool styled = false, bool avoid = false)
        {
            Keyboard.Target = Editor;
            if (styled) _styles = AntDesignStyles.Attach(Scene);
            else Keyboard.Template = Template();
            Card = new DrawingBorder { Width = 160, Child = Keyboard };
            Form.Children.Add(Editor); Form.Children.Add(Card);
            if (avoid)
            {
                Viewport = new DrawingScrollViewer { Content = Form, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
                Scene.Content = new DrawingInputPaneAvoidance { Child = Viewport };
            }
            else Scene.Content = Form;
            Scene.OnLoaded(); Resize(width, height); Scene.OnGotFocus(EventArgs.Empty); Editor.Focus();
        }
        internal static DrawingControlTemplate Template() => new(_ => new DrawingSoftKeyboardViewportPresenter
        {
            PresentationMode = SoftKeyboardPresentationMode.Adaptive,
            Child = new DrawingBorder { Background = Brushes.Green, Padding = new Thickness(4), Child = new DrawingSoftKeyboardPresenter { KeySpacing = 3 } }
        }, context => context.RegisterName("PART_KeyboardPresenter", context.Root));
        internal void Resize(double width, double height)
        {
            Adaptive.SetViewportWidth(Scene, width);
            Scene.Measure(width, height); Scene.Arrange(new Rect(0, 0, width, height)); Scene.UpdateLayout();
            // Like a normal frame/input prepare, resolve the scene's overlay
            // placement after root layout, then consume any resulting inset.
            Scene.HitTest(Point.Zero); Scene.UpdateLayout();
        }
        public void Dispose() { _styles?.Dispose(); Scene.Dispose(); }
    }
}
