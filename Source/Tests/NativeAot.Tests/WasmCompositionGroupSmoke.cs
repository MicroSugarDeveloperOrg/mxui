using System.Text.Json;
using MicroSugar.Mxui.Rendering.Composition;
using MicroSugar.Mxui.Wasm.Rendering;

namespace MicroSugar.Mxui.AotSmoke;

internal static class WasmCompositionGroupSmoke
{
    internal static void Verify()
    {
        var request=new IndependentCompositionAnimationGroup(new[] {
            new IndependentDoubleAnimation(CompositionVisual.OffsetXProperty,-12.25,24.5,TimeSpan.FromTicks(12345),
                delay:TimeSpan.FromTicks(9876),iterationCount:3,autoReverse:true,holdFinalValue:true),
            new IndependentDoubleAnimation(CompositionVisual.OpacityProperty,1,.5,TimeSpan.FromTicks(1)) },new[] {
            new IndependentCompositionBaseline(CompositionVisual.OpacityProperty,.75),
            new IndependentCompositionBaseline(CompositionVisual.OffsetXProperty,3.25) },true);
        using var document=JsonDocument.Parse(WasmCompositionGroupSerializer.Serialize(request));
        var rows=document.RootElement;
        if(rows.GetArrayLength()!=2 || rows[0].GetProperty("from").GetDouble()!=-12.25 ||
            rows[0].GetProperty("baseline").GetDouble()!=3.25 || rows[0].GetProperty("duration").GetDouble()!=1.2345 ||
            !rows[0].GetProperty("reverse").GetBoolean() || !rows[0].GetProperty("hold").GetBoolean() ||
            rows[1].GetProperty("duration").GetDouble()!=.0001 || rows[1].GetProperty("hold").GetBoolean() ||
            rows[1].GetProperty("baseline").GetDouble()!=.75)
            throw new InvalidOperationException("Static Wasm group serialization failed under AOT.");
    }
}
