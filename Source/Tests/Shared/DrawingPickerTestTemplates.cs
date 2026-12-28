using MicroSugar.Mxui.DrawControls;
namespace MicroSugar.Mxui.Tests;
/// <summary>Explicit independent spinner template, retained to test editor contracts alongside the new default columns.</summary>
internal static class DrawingPickerTestTemplates
{
    private static DrawingNumericUpDown Spinner(decimal maximum) => new()
    {
        Theme = null, Minimum = 0, Maximum = maximum, FormatString = "00", Width = 90, Height = 32,
        Template = new DrawingControlTemplate(_ =>
        {
            var root = new DrawingStack { Theme = null, Orientation = Orientation.Horizontal };
            var editor = new DrawingTextBox { Theme = null, Width = 64, Height = 32,
                Foreground = MicroSugar.Mxui.Media.Brushes.Black, Background = MicroSugar.Mxui.Media.Brushes.White,
                Template = new DrawingControlTemplate(_ => new DrawingTextBoxPresenter(),
                    context => context.RegisterName("PART_TextPresenter", context.Root)) };
            var arrows = new DrawingStack { Theme = null };
            arrows.Children.Add(new DrawingRepeatButton { Theme = null, Width = 20, Height = 16, Focusable = false });
            arrows.Children.Add(new DrawingRepeatButton { Theme = null, Width = 20, Height = 16, Focusable = false });
            root.Children.Add(editor); root.Children.Add(arrows); return root;
        }, context =>
        {
            var root = (DrawingStack)context.Root; var arrows = (DrawingStack)root.Children[1];
            context.RegisterName("PART_TextBox", root.Children[0]);
            context.RegisterName("PART_IncreaseButton", arrows.Children[0]);
            context.RegisterName("PART_DecreaseButton", arrows.Children[1]);
            context.Bind((DrawingElement)arrows.Children[0], DrawingControl.IsEnabledProperty, DrawingNumericUpDown.CanIncreaseProperty);
            context.Bind((DrawingElement)arrows.Children[1], DrawingControl.IsEnabledProperty, DrawingNumericUpDown.CanDecreaseProperty);
        })
    };
    internal static void UseSpinners(DrawingTimePickerPresenter presenter)
    {
        presenter.Template = new DrawingControlTemplate(_ =>
        {
            var root = new DrawingStack { Spacing = 8 };
            root.Children.Add(Spinner(23));
            root.Children.Add(Spinner(59));
            root.Children.Add(Spinner(59));
            root.Children.Add(new DrawingToggleButton()); root.Children.Add(new DrawingButton()); return root;
        }, context =>
        {
            var children = ((DrawingStack)context.Root).Children;
            var names = new[] { "PART_Hour", "PART_Minute", "PART_Second", "PART_Period", "PART_AcceptButton" };
            for (var i = 0; i < names.Length; i++) context.RegisterName(names[i], children[i]);
        });
        presenter.FocusEditor();
    }
}
