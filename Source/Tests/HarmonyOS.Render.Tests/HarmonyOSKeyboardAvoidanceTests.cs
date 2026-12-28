using Microsoft.VisualStudio.TestTools.UnitTesting;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Rendering.Hosting;

namespace MicroSugar.Mxui.HarmonyOS.Render.Tests;

public sealed partial class HarmonyOSSoftKeyboardTests
{
    /// <summary>A 1280 x 2832 px phone at 3.5 with a 1099 px keyboard (#5).</summary>
    [TestMethod, DataRow(100), DataRow(345), DataRow(560)]
    public void KeyboardAreaScrollsTheFocusedEditorAboveTheKeyboard(double top)
    {
        HarmonyOSContext.ResetForTests();
        try
        {
            var native = new HarmonyOSWindow(10, 0, 1280, 2832, 3.5);
            HarmonyOSContext.Windows.Register(native, makePrimary: true);
            native.UpdateAvoidArea(new HarmonyOSAvoidAreaPx(0, 137, 0, 98));
            _host.OnSurfaceCreated(42, 1196, 2219, 3.5);
            using var window = new Window();
            using var scene = new DrawingScene { AnimationsEnabled = false };
            using var editor = new DrawingTextBox { Text = "a", Height = 40, Template = Template() };
            var stack = new DrawingStack { MinHeight = 760 };
            stack.Children.Add(new DrawingStack { Height = top });
            stack.Children.Add(editor);
            var viewer = new DrawingScrollViewer { Content = stack };
            scene.Content = new DrawingInputPaneAvoidance { Child = viewer };
            using var view = new DrawingContentView(scene);
            var grid = new Grid { Margin = new Thickness(12) };
            grid.RowDefinitions.Add(new RowDefinition(GridLength.Pixels(84)));
            grid.RowDefinitions.Add(new RowDefinition(GridLength.Star(1)));
            Grid.SetRow(view, 1);
            grid.Children.Add(view);
            window.Content = grid;
            ((WindowHandler)window.Handler!).LayoutAndAttach();
            view.OnLoaded();
            view.Focus();
            editor.Focus();
            void Paint()
            {
                scene.UpdateLayout();
                editor.TemplateNameScope!.Get<DrawingTextBoxPresenter>("PART_TextPresenter").Draw(new PaintContext());
                scene.UpdateLayout();
            }
            Paint();
            Assert.AreEqual(0, viewer.VerticalOffset);

            native.UpdateAvoidArea(new HarmonyOSAvoidAreaPx(0, 137, 0, 98, 1099));
            Paint();
            // The surface starts below the safe area, the margin and the 84 DIP header.
            double keyboard = (2832 - 1099 - 137) / 3.5 - 12 - 84;
            Assert.AreEqual(Math.Max(0, top + 40 - keyboard), viewer.VerticalOffset, 0.6);
            Assert.IsTrue(scene.CaretBounds!.Value.Bottom <= keyboard);
        }
        finally { HarmonyOSContext.ResetForTests(); }
    }
}
