using System.ComponentModel;
using System.Runtime.CompilerServices;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingLoadingContractTests
{
    [TestMethod]
    public void LoadingStatesBindWithoutThemeAndPreserveBorrowedContent()
    {
        var model = new Model(); var input = new DrawingTextBox { Text = "保留输入" };
        var skeleton = new DrawingSkeleton { Content = input };
        skeleton.SetBinding(DrawingSkeleton.IsLoadingProperty, new TypedBinding<Model, bool>(model, static m => m.Loading, nameof(Model.Loading)));
        Assert.IsTrue(skeleton.IsLoading); Assert.IsFalse(input.IsInputEnabled);
        model.Loading = false; Assert.IsFalse(skeleton.IsLoading); Assert.IsTrue(input.IsInputEnabled);
        model.Loading = true; Assert.AreSame(input, skeleton.Content); Assert.AreEqual("保留输入", input.Text);
        var spin = new DrawingSpin { IsSpinning = false };
        spin.SetBinding(DrawingSpin.IsSpinningProperty, new TypedBinding<Model, bool>(model, static m => m.Loading, nameof(Model.Loading)));
        Assert.IsTrue(spin.IsActive); model.Loading = false; Assert.IsFalse(spin.IsActive);
    }
    [TestMethod]
    public void DelayCancelsRestartsAndRunsWithMotionDisabled()
    {
        using var scene = new DrawingScene(null); scene.AnimationsEnabled = false;
        var spin = new DrawingSpin { Delay = TimeSpan.FromMilliseconds(300) }; scene.Content = spin; scene.OnLoaded();
        Assert.IsFalse(spin.IsActive); scene.AdvanceFrameParticipants(TimeSpan.FromMilliseconds(100)); Assert.IsFalse(spin.IsActive);
        spin.IsSpinning = false; scene.AdvanceFrameParticipants(TimeSpan.FromSeconds(1)); Assert.IsFalse(spin.IsActive);
        spin.IsSpinning = true; scene.AdvanceFrameParticipants(TimeSpan.FromMilliseconds(299)); Assert.IsFalse(spin.IsActive);
        scene.AdvanceFrameParticipants(TimeSpan.FromMilliseconds(1)); Assert.IsTrue(spin.IsActive);
        spin.IsSpinning = false; spin.IsSpinning = true; scene.Content = null;
        scene.AdvanceFrameParticipants(TimeSpan.FromSeconds(1)); Assert.IsFalse(spin.IsActive);
        scene.Content = spin; scene.AdvanceFrameParticipants(TimeSpan.FromMilliseconds(300)); Assert.IsTrue(spin.IsActive);
        spin.Delay = TimeSpan.Zero; Assert.IsTrue(spin.IsActive);
        spin.Percent = double.NaN; Assert.IsNull(spin.Percent);
        spin.Delay = TimeSpan.FromTicks(-1); Assert.AreEqual(TimeSpan.Zero, spin.Delay);
    }
    [TestMethod]
    public void IndependentSlotPresentersRetireContextsAndKeepVisualsReusable()
    {
        using var scene = new DrawingScene(null); scene.OnLoaded();
        var indicator = new DrawingTextBlock { Text = "自定义" }; var description = new DrawingTextBlock { Text = "等待中" };
        RecordingPresenter? slot = null;
        var spin = new DrawingSpin { Indicator = indicator, Description = description, Template = new DrawingControlTemplate(_ => slot = new RecordingPresenter(), c => c.RegisterName("PART_IndicatorPresenter", c.Root)) };
        scene.Content = spin; var oldContext = slot!.Context!; Assert.AreSame(indicator, slot.PresentedContent);
        spin.Template = null; Assert.IsFalse(oldContext.IsActive); Assert.IsTrue(slot.IsDisposed); Assert.IsFalse(indicator.IsDisposed);
        Assert.IsNull(indicator.VisualParent); Assert.AreSame(spin, indicator.LogicalParent);
        spin.Indicator = null; Assert.IsNull(indicator.LogicalParent);
        var next = new DrawingSpin { Indicator = indicator }; Assert.AreSame(next, indicator.LogicalParent);
        Assert.IsFalse(description.IsDisposed);
    }
    [TestMethod]
    public void LongLivedLoadingModelDoesNotRootAbandonedControls()
    {
        var model = new Model(); var references = Abandon(model);
        for (var i = 0; i < 5; i++) { GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect(); }
        Assert.IsFalse(references[0].IsAlive); Assert.IsFalse(references[1].IsAlive);
        model.Loading = false; GC.KeepAlive(model);
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference[] Abandon(Model model)
    {
        var skeleton = new DrawingSkeleton(); var spin = new DrawingSpin();
        skeleton.SetBinding(DrawingSkeleton.IsLoadingProperty, new TypedBinding<Model, bool>(model, static m => m.Loading, nameof(Model.Loading)));
        spin.SetBinding(DrawingSpin.IsSpinningProperty, new TypedBinding<Model, bool>(model, static m => m.Loading, nameof(Model.Loading)));
        return new[] { new WeakReference(skeleton), new WeakReference(spin) };
    }
    private sealed class RecordingPresenter : DrawingSpinPresenter, IDrawingSpinPresenter
    {
        public IDrawingSpinPresentationContext? Context;
        public new IDisposable Attach(IDrawingSpinPresentationContext context) { Context = context; return base.Attach(context); }
    }
    private sealed class Model : INotifyPropertyChanged
    {
        private bool _loading = true;
        public bool Loading { get => _loading; set { if (_loading == value) return; _loading = value; PropertyChanged?.Invoke(this, new(nameof(Loading))); } }
        public event PropertyChangedEventHandler? PropertyChanged;
    }
}
