using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.SampleCssColors;

namespace MicroSugar.Mxui.RenderSample;

/// <summary>Shared native/Skia example for static Style templates and live logical sibling selectors.</summary>
public partial class RenderSampleStyleCompatibility
{
    private int _sequence;
    private readonly CompatibilityCaption _bindingCaption = new() { Text = "修改任一输入框，观察所有绑定更新" };
    private readonly CssColorSampleModel _cssColor = new();
    public RenderSampleStyleCompatibility()
    {
        InitializeModule();
        DataContext = _bindingCaption;
        CssColorEditor[!DrawingTextBox.TextProperty] = TypedBinding.Create(_cssColor, static model => model.Text,
            nameof(CssColorSampleModel.Text), static (model, value) => model.Text = value);
        CssColorStatus[!DrawingTextBlock.TextProperty] = TypedBinding.Create(_cssColor, static model => model.Status, nameof(CssColorSampleModel.Status));
        CssLiveColor[!DrawingBorder.ForegroundProperty] = TypedBinding.Create(_cssColor, static model => model.Ink, nameof(CssColorSampleModel.Ink));
        BindingEditor[!DrawingTextBox.TextProperty] = TypedBinding.Create(_bindingCaption, static model => model.Text,
            nameof(CompatibilityCaption.Text), static (model, value) => model.Text = value);
        BindingShortcuts.Children.Add(new DrawingTextBlock
        { [!DrawingTextBlock.TextProperty] = BindingEditor[!DrawingTextBox.TextProperty] });
        BindingShortcuts.Children.Add(new DrawingTextBox
        {
            Placeholder = "C# 中括号 TwoWay",
            [!DrawingTextBox.TextProperty] = BindingEditor[DrawingTextBox.TextProperty.Bind(BindingMode.TwoWay)]
        });
        AddSibling.Click += (_, _) =>
        {
            var button = new DrawingButton { Content = "Inserted " + ++_sequence, Width = 150 };
            button.StyleClasses.Add("compat-slot");
            CompatibilitySiblings.Children.Insert(0, button);
            UpdateStatus();
        };
        RemoveSibling.Click += (_, _) =>
        {
            if (CompatibilitySiblings.Children.Count > 3)
            {
                var button = CompatibilitySiblings.Children[0];
                CompatibilitySiblings.Children.RemoveAt(0);
            }
            UpdateStatus();
        };
        ToggleExcluded.Click += (_, _) =>
        {
            if (!ExcludableSlot.StyleClasses.Remove("excluded")) ExcludableSlot.StyleClasses.Add("excluded");
            Resources[typeof(string)] = ExcludableSlot.StyleClasses.Contains("excluded") ? "Excluded: " : "Included: ";
            CompatibilityCaptionButton.Caption = new CompatibilityCaption { Text = "The typed path follows this replacement." };
            UpdateStatus();
        };
        WriteTemplatePart.Click += (_, _) =>
        {
            if (CompatibilityToggle.TemplateNameScope?.Find("PART_InverseChecked") is DrawingCheckIndicator indicator)
                indicator.IsChecked = indicator.IsChecked != true;
        };
        UpdateStatus();
    }

    private void UpdateStatus() => CompatibilityStatus.Text =
        $"Logical siblings: {CompatibilitySiblings.Children.Count}; excluded: {ExcludableSlot.StyleClasses.Contains("excluded")}";
}
