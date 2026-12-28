using System.Globalization;
using System.Text.Json;
using MicroSugar.Mxui.Rendering.Composition;
using MicroSugar.Mxui.Wasm.Rendering;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class WasmCompositionGroupSerializerTests
{
    [TestMethod]
    public void GroupAndSingleClockSendTheSameKeyframeOffsets()
    {
        var property = CompositionVisual.OffsetXProperty;
        var curve = new IndependentDoubleAnimation(property, [new(0, 0), new(.25, 50), new(1, 20)],
            TimeSpan.FromSeconds(1));
        var group = new IndependentCompositionAnimationGroup([curve], [new(property, 0)]);
        using var document = JsonDocument.Parse(WasmCompositionGroupSerializer.Serialize(group));
        var frames = document.RootElement[0].GetProperty("frames");
        Assert.AreEqual(WasmCompositionGroupSerializer.Frames(curve), frames.GetRawText());
        Assert.AreEqual(3, frames.GetArrayLength());
        Assert.AreEqual(.25, frames[1][0].GetDouble());
        Assert.AreEqual(50, frames[1][1].GetDouble());
    }

    [TestMethod]
    [DataRow("en-US")] [DataRow("fr-FR")] [DataRow("ar-SA")]
    public void FixedWireSchemaPreservesNumbersBaselinesAndEveryPropertyAcrossCulture(string culture)
    {
        var previous=CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture=CultureInfo.GetCultureInfo(culture);
            var properties=new[] {CompositionVisual.OpacityProperty,CompositionVisual.OffsetXProperty,CompositionVisual.OffsetYProperty,
                CompositionVisual.ScaleXProperty,CompositionVisual.ScaleYProperty,CompositionVisual.RotationAngleProperty};
            var requests=properties.Select(property=>new IndependentDoubleAnimation(property, .25, .75,
                TimeSpan.FromTicks(12345), CompositionEasing.EaseInOut, TimeSpan.FromTicks(9876), 3, true, true)).ToArray();
            var baselines=properties.Reverse().Select(property=>new IndependentCompositionBaseline(property,.625)).ToArray();
            using var document=JsonDocument.Parse(WasmCompositionGroupSerializer.Serialize(new(requests,baselines,true)));
            var rows=document.RootElement; Assert.AreEqual(6,rows.GetArrayLength());
            for(var i=0;i<properties.Length;i++)
            {
                var row=rows[i]; Assert.AreEqual(properties[i].Name,row.GetProperty("name").GetString());
                Assert.AreEqual(.25,row.GetProperty("from").GetDouble()); Assert.AreEqual(.75,row.GetProperty("to").GetDouble());
                Assert.AreEqual(1.2345,row.GetProperty("duration").GetDouble()); Assert.AreEqual(.9876,row.GetProperty("delay").GetDouble());
                Assert.AreEqual(3,row.GetProperty("count").GetInt32()); Assert.IsTrue(row.GetProperty("reverse").GetBoolean());
                Assert.IsTrue(row.GetProperty("hold").GetBoolean()); Assert.AreEqual(.625,row.GetProperty("baseline").GetDouble());
                Assert.AreEqual(WasmCompositionGroupSerializer.Easing(CompositionEasing.EaseInOut),row.GetProperty("easing").GetString());
            }
        }
        finally { CultureInfo.CurrentCulture=previous; }
    }
    [TestMethod]
    public void SmallestDurationAndNonHoldRequestDoNotDisappearInWireFormat()
    {
        var request=new IndependentCompositionAnimationGroup(new[] {new IndependentDoubleAnimation(CompositionVisual.OffsetXProperty,
            -123.456789012345,1e11,TimeSpan.FromTicks(1))},new[] {new IndependentCompositionBaseline(CompositionVisual.OffsetXProperty,-12.5)});
        using var document=JsonDocument.Parse(WasmCompositionGroupSerializer.Serialize(request)); var row=document.RootElement[0];
        Assert.AreEqual(.0001,row.GetProperty("duration").GetDouble()); Assert.AreEqual(-123.456789012345,row.GetProperty("from").GetDouble());
        Assert.AreEqual(1e11,row.GetProperty("to").GetDouble()); Assert.AreEqual(0d,row.GetProperty("delay").GetDouble());
        Assert.IsFalse(row.GetProperty("hold").GetBoolean()); Assert.IsFalse(row.GetProperty("reverse").GetBoolean());
        Assert.AreEqual("linear",row.GetProperty("easing").GetString());
    }
}
