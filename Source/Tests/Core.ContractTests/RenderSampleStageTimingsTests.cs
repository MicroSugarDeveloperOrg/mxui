using System.Text.Json;
using MicroSugar.Mxui.RenderSample;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class RenderSampleStageTimingsTests
{
    [TestMethod]
    public void MeasuredStagesKeepTheirOwnCountsAndOverlappingDurations()
    {
        var timing = new RenderSampleStageTimings();
        timing.Record("Surface.Frame", TimeSpan.FromMilliseconds(20));
        timing.Record("Text.Prepare", TimeSpan.FromMilliseconds(4));
        timing.Record("Text.Prepare", TimeSpan.FromMilliseconds(6));
        using var json = JsonDocument.Parse(timing.ToJson(2));
        var root = json.RootElement;
        Assert.IsTrue(root.GetProperty("overlappingScopes").GetBoolean());
        Assert.IsTrue(root.GetProperty("stageSetComplete").GetBoolean());
        Assert.AreEqual(2, root.GetProperty("measuredSteps").GetInt32());
        var stages = root.GetProperty("stages");
        Assert.AreEqual("Surface.Frame", stages[0].GetProperty("stage").GetString());
        Assert.AreEqual(10d, stages[0].GetProperty("meanPerStepMs").GetDouble());
        Assert.AreEqual(2, stages[1].GetProperty("calls").GetInt32());
        Assert.AreEqual(5d, stages[1].GetProperty("meanPerStepMs").GetDouble());
        Assert.AreEqual(6d, stages[1].GetProperty("maxCallMs").GetDouble());
    }

    [TestMethod]
    public void UnknownStageGrowthIsBoundedAndExistingStagesContinueRecording()
    {
        var timing = new RenderSampleStageTimings();
        for (var index = 0; index < 1000; index++) timing.Record("stage" + index, TimeSpan.FromMilliseconds(1));
        timing.Record("stage0", TimeSpan.FromMilliseconds(2));
        timing.Record("invalid", TimeSpan.FromMilliseconds(-1));
        using var json = JsonDocument.Parse(timing.ToJson(1));
        Assert.AreEqual(64, json.RootElement.GetProperty("stages").GetArrayLength());
        Assert.AreEqual(936, json.RootElement.GetProperty("droppedSamples").GetInt32());
        Assert.IsFalse(json.RootElement.GetProperty("stageSetComplete").GetBoolean());
        Assert.AreEqual(3d, json.RootElement.GetProperty("stages")[0].GetProperty("totalMs").GetDouble());
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => timing.ToJson(0));
    }
    [TestMethod]
    public void StepTotalsIncludeRepeatedCallsAndZeroWorkAndIdentifySlowFrames()
    {
        var timing = new RenderSampleStageTimings();
        for (var step = 0; step < 20; step++)
        {
            timing.BeginStep(step);
            timing.Record("Surface.Frame", TimeSpan.FromMilliseconds(step + 1));
            if (step == 18)
            {
                timing.Record("DataGrid.Row.Enter", TimeSpan.FromMilliseconds(3));
                timing.Record("DataGrid.Row.Enter", TimeSpan.FromMilliseconds(4));
            }
        }
        using var json = JsonDocument.Parse(timing.ToJson(20));
        var root = json.RootElement;
        Assert.AreEqual(20, root.GetProperty("recordedSteps").GetInt32());
        var entry = root.GetProperty("stages")[0];
        Assert.AreEqual(4d, entry.GetProperty("p95CallMs").GetDouble());
        Assert.AreEqual(0d, entry.GetProperty("p95StepTotalMs").GetDouble(), "19 of 20 steps perform no entering-row work.");
        Assert.AreEqual(7d, entry.GetProperty("maxStepTotalMs").GetDouble());
        var peaks = root.GetProperty("slowestSteps");
        Assert.AreEqual(5, peaks.GetArrayLength());
        Assert.AreEqual(19, peaks[0].GetProperty("step").GetInt32());
        Assert.AreEqual(18, peaks[1].GetProperty("step").GetInt32());
        var row = peaks[1].GetProperty("stages")[0];
        Assert.AreEqual("DataGrid.Row.Enter", row.GetProperty("stage").GetString());
        Assert.AreEqual(2, row.GetProperty("calls").GetInt32());
        Assert.AreEqual(7d, row.GetProperty("totalMs").GetDouble());
    }

    [TestMethod]
    public void QuantileAndStepStorageAreBoundedWithoutLosingTotalCounts()
    {
        var timing = new RenderSampleStageTimings(); timing.BeginStep(0);
        for (var call = 0; call < 5000; call++) timing.Record("Surface.Frame", TimeSpan.FromMilliseconds(1));
        timing.BeginStep(512); timing.Record("Surface.Frame", TimeSpan.FromMilliseconds(9));
        using var json = JsonDocument.Parse(timing.ToJson(513));
        var root = json.RootElement; var entry = root.GetProperty("stages")[0];
        Assert.AreEqual(5001, entry.GetProperty("calls").GetInt32());
        Assert.AreEqual(5009d, entry.GetProperty("totalMs").GetDouble());
        Assert.AreEqual(4096, entry.GetProperty("callQuantileSamples").GetInt32());
        Assert.AreEqual(905, entry.GetProperty("omittedCallQuantileSamples").GetInt32());
        Assert.AreEqual(1, root.GetProperty("droppedSteps").GetInt32());
        Assert.AreEqual(9d, entry.GetProperty("maxCallMs").GetDouble());
        Assert.IsFalse(root.GetProperty("stepQuantilesComplete").GetBoolean());
        Assert.IsFalse(entry.TryGetProperty("p95StepTotalMs", out _));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => timing.BeginStep(-1));
    }

}
