using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Wasm.Rendering.Dom;

namespace MicroSugar.Mxui.ContractTests;

[TestClass, DoNotParallelize]
public sealed class DomColorPickerContractTests
{
    private sealed class Fixture : IDisposable
    {
        internal readonly DrawingScene Scene = new(null);
        internal readonly DrawingStack Content = new() { Spacing = 8 };
        internal readonly DrawingSemanticBridge Semantics = new(() => { });
        private readonly IDisposable _styles;
        internal Fixture(params DrawingElement[] controls)
        {
            foreach (var control in controls) Content.Children.Add(control);
            Scene.Content = Content; _styles = AntDesignStyles.Attach(Scene);
            Scene.OnLoaded(); Scene.OnGotFocus(EventArgs.Empty); Semantics.SetRoot(Scene); Layout();
        }
        internal void Layout() { Scene.Measure(1280, 840); Scene.Arrange(new(0, 0, 1280, 840)); Scene.UpdateLayout(); }
        internal void Key(Key key, ModifierKeys modifiers = ModifierKeys.None)
        { Scene.OnKeyDown(new(key, modifiers)); Scene.OnKeyUp(new(key, modifiers)); Layout(); }
        public void Dispose() { Semantics.Dispose(); _styles.Dispose(); Scene.Dispose(); }
    }
    private sealed class Model : BindableObject
    {
        private Color _color = Colors.Red; private bool _open;
        public Color Color { get => _color; set => SetProperty(ref _color, value); }
        public bool Open { get => _open; set => SetProperty(ref _open, value); }
    }
    private static DrawingColorPicker Picker(Model model)
    {
        var picker = new DrawingColorPicker { Palette = new(new[] { new ColorPaletteEntry("Red", Colors.Red), new ColorPaletteEntry("Blue", Colors.Blue), new ColorPaletteEntry("Green", Colors.Green) }) };
        picker.SetBinding(DrawingColorPicker.SelectedColorProperty, new TypedBinding<Model, Color>(model, static m => m.Color, nameof(Model.Color), BindingMode.TwoWay, static (m, v) => m.Color = v));
        picker.SetBinding(DrawingPickerBase.IsDropDownOpenProperty, new TypedBinding<Model, bool>(model, static m => m.Open, nameof(Model.Open), BindingMode.TwoWay, static (m, v) => m.Open = v));
        return picker;
    }
    private static IEnumerable<IDrawingElement> Descendants(IDrawingElement root)
    {
        if (root is not IDrawingContainer container) yield break;
        foreach (var child in container.Children) { yield return child; foreach (var nested in Descendants(child)) yield return nested; }
    }
    [TestMethod]
    public void ActualTriggerAndPaletteUseLiveRegisteredPartsAndTwoWayColorState()
    {
        var model = new Model(); var picker = Picker(model); using var f = new Fixture(picker);
        var trigger = picker.TemplateNameScope!.Get<DrawingButton>("PART_DropDownButton");
        Assert.IsTrue(DomNativeControlPolicy.IsSupported(picker)); Assert.AreSame(picker, DomNativeControlPolicy.NativeColorTriggerOwner(trigger));
        trigger.Focus(); f.Key(Key.F4); Assert.IsTrue(model.Open);
        Assert.AreSame(picker, DomNativeControlPolicy.NativePickerPanelOwner(picker.DropDownContent!));
        var palette = picker.Editor.TemplateNameScope!.Get<DrawingListBox>("PART_Palette");
        Assert.AreSame(picker.Editor, DomNativeControlPolicy.NativeColorPaletteOwner(palette)); Assert.IsTrue(DomNativeControlPolicy.IsSupported(palette));
        var rows = Descendants(palette).OfType<DrawingListBoxItem>().ToArray(); Assert.HasCount(3, rows);
        Assert.IsTrue(rows.All(DomNativeControlPolicy.IsSupported));
        Assert.AreEqual("Red #FF0000", rows[0].SemanticName);
        Assert.IsTrue(palette.TryGetSemanticVirtualItem(1, out var virtualItem)); Assert.AreEqual("Blue #0000FF", virtualItem.Name);
        palette.Focus(); f.Key(Key.Down); Assert.AreEqual(Colors.Blue, model.Color); Assert.IsTrue(model.Open);
        model.Color = Colors.Green; f.Layout(); Assert.AreEqual(2, palette.SelectedIndex);
        var editor = picker.Editor.TemplateNameScope.Get<DrawingTextBox>("PART_TextBox");
        // The non-rendering fixture must advance the normal Popup entrance
        // animation before asserting rectangular native editor eligibility.
        f.Scene.Animations.Tick(TimeSpan.FromSeconds(1)); f.Layout();
        Assert.IsTrue(DomNativeControlPolicy.CanPresentTextEditor(editor));
        f.Semantics.Snapshot(); Assert.IsTrue(f.Semantics.Focus(f.Semantics.GetElementId(editor)));
        Assert.AreSame(editor, f.Scene.FocusedElement);
        editor.SetSemanticText("#663399"); f.Key(Key.Return);
        Assert.AreEqual(Color.FromHtml("#663399"), model.Color); Assert.AreEqual(model.Color, picker.SelectedColor);
        editor.SetSemanticText("invalid-color"); f.Key(Key.Return); Assert.IsTrue(picker.Editor.HasInvalidText); Assert.AreEqual(Color.FromHtml("#663399"), model.Color);
        f.Key(Key.Escape); Assert.IsTrue(model.Open); Assert.IsFalse(picker.Editor.HasInvalidText);
        f.Key(Key.Escape); Assert.IsFalse(model.Open); Assert.AreSame(trigger, f.Scene.FocusedElement);
    }
    [TestMethod]
    public void DisabledReadonlyTemplateReplacementAndDetachWithdrawTheComposite()
    {
        var model = new Model(); var picker = Picker(model); using var f = new Fixture(picker);
        var trigger = picker.TemplateNameScope!.Get<DrawingButton>("PART_DropDownButton"); trigger.Focus(); f.Key(Key.Down, ModifierKeys.Alt);
        var oldText = picker.Editor.TemplateNameScope!.Get<DrawingTextBox>("PART_TextBox");
        picker.IsReadOnly = true; Assert.IsFalse(model.Open); Assert.IsTrue(oldText.IsReadOnly); Assert.IsFalse(picker.SelectPaletteColor(1));
        picker.IsReadOnly = false; picker.IsEnabled = false; Assert.IsFalse(picker.SetSemanticExpanded(true)); Assert.IsFalse(picker.SetHsv(120, 1, 1));
        picker.IsEnabled = true; trigger.Focus(); f.Key(Key.F4); Assert.IsTrue(model.Open);
        f.Content.Children.Remove(picker); Assert.IsFalse(model.Open); Assert.IsNull(DomNativeControlPolicy.NativePickerPanelOwner(picker.DropDownContent!));
        f.Content.Children.Add(picker); f.Layout();
        picker.Template = new DrawingControlTemplate(_ => new DrawingBorder()); f.Layout();
        Assert.IsFalse(DomNativeControlPolicy.IsSupported(picker)); Assert.IsNull(DomNativeControlPolicy.NativeColorTriggerOwner(trigger));
        trigger.OnClick(); Assert.IsFalse(model.Open);
    }
    private sealed class CustomPicker : DrawingColorPicker { }
    [TestMethod]
    public void PaletteNamesAreRetiredWithoutOverwritingApplicationSelectors()
    {
        var model = new Model(); var picker = Picker(model); using var f = new Fixture(picker);
        picker.IsDropDownOpen = true; f.Layout(); var palette = picker.Editor.TemplateNameScope!.Get<DrawingListBox>("PART_Palette");
        var template = picker.Editor.Template;
        picker.Editor.Template = new DrawingControlTemplate(_ => new DrawingBorder()); f.Layout();
        Assert.IsNull(palette.SemanticItemNameSelector);
        picker.Editor.Template = template; f.Layout(); palette = picker.Editor.TemplateNameScope!.Get<DrawingListBox>("PART_Palette");
        Func<object?, string?> applicationNames = static _ => "Application name"; palette.SemanticItemNameSelector = applicationNames;
        picker.Editor.Template = new DrawingControlTemplate(_ => new DrawingBorder()); f.Layout();
        Assert.AreSame(applicationNames, palette.SemanticItemNameSelector);
    }
    [TestMethod]
    public void UnknownPickersAndInteractiveTriggerContentKeepTheirDrawingPath()
    {
        var model = new Model(); var picker = Picker(model); using var f = new Fixture(picker);
        Assert.IsTrue(DomNativeControlPolicy.IsSupported(picker));
        picker.Content = new DrawingTextBox(); f.Layout(); Assert.IsFalse(DomNativeControlPolicy.IsSupported(picker));
        using var custom = new CustomPicker(); Assert.IsFalse(DomNativeControlPolicy.IsSupported(custom));
    }
    [TestMethod]
    public void ReopeningRetainsTheEditorAndPaletteRows()
    {
        var model = new Model(); var picker = Picker(model); using var f = new Fixture(picker);
        DomNativeControlPolicy.IsSupported(picker); picker.IsDropDownOpen = true; f.Layout();
        var palette = picker.Editor.TemplateNameScope!.Get<DrawingListBox>("PART_Palette");
        var rows = Descendants(palette).OfType<DrawingListBoxItem>().ToArray(); picker.IsDropDownOpen = false;
        var bytes = GC.GetAllocatedBytesForCurrentThread(); var timer = System.Diagnostics.Stopwatch.StartNew();
        for (var i = 0; i < 8; i++) { picker.IsDropDownOpen = true; f.Layout(); picker.IsDropDownOpen = false; }
        timer.Stop(); bytes = GC.GetAllocatedBytesForCurrentThread() - bytes;
        CollectionAssert.AreEqual(rows, Descendants(palette).OfType<DrawingListBoxItem>().ToArray());
        Console.WriteLine($"Color managed fixture: 8 open-layout-close cycles {timer.Elapsed.TotalMilliseconds:F2} ms / {bytes} B; same {rows.Length} palette rows. Not browser/P95.");
    }
}
