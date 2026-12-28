using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Media;
namespace MicroSugar.Mxui.ContractTests;
[TestClass]
public sealed class StyleResourceProjectionTests
{
    private sealed class ColorView:DrawingControl
    {
        internal static readonly BindableProperty<ColorView,Color> InkProperty=BindableProperty<ColorView,Color>.Create("Ink",Colors.Black);
    }
    [TestMethod]
    public void ExplicitResourceProjectionStaysLivePreservesLocalValuesAndWithdraws()
    {
        using var target=new ColorView();target.Resources["ink"]=Brushes.Red;
        var reference=new DrawingStyleResourceReference("ink",static value=>value is SolidColorBrush brush?brush.Color:value);
        var sheet=new DrawingStyleSheet(new[]{new DrawingStyleRule(DrawingStyleSelector.ForType<ColorView>(),new[]{new DrawingStyleSetter(ColorView.InkProperty,reference)})});
        Assert.IsFalse(DrawingStyleSnapshot.TryReuse(sheet, sheet), "Executable resource converters must refresh after metadata updates.");
        var lease=sheet.Attach(target);Assert.AreEqual(Colors.Red,target.GetValue(ColorView.InkProperty));
        target.Resources["ink"]=Brushes.Green;Assert.AreEqual(Colors.Green,target.GetValue(ColorView.InkProperty));
        target.SetValue(ColorView.InkProperty,Colors.Blue);target.Resources["ink"]=Colors.White;Assert.AreEqual(Colors.Blue,target.GetValue(ColorView.InkProperty));
        target.ClearValue(ColorView.InkProperty);Assert.AreEqual(Colors.White,target.GetValue(ColorView.InkProperty));
        lease.Dispose();Assert.AreEqual(Colors.Black,target.GetValue(ColorView.InkProperty));
    }
}
