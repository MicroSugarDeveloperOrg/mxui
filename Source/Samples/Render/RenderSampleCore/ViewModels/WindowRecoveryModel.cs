using System.ComponentModel;
using System.Windows.Input;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Hosting;

namespace MicroSugar.Mxui.RenderSample.ViewModels;

public sealed class WindowRecoveryModel : INotifyPropertyChanged
{
    private readonly WindowRenderRecovery _recovery;
    private readonly Command _frame, _resources, _presentation;
    public ICommand RetryCommand => _recovery.RetryCommand;
    public ICommand InjectFrameCommand => _frame;
    public ICommand InjectResourcesCommand => _resources;
    public ICommand InjectPresentationCommand => _presentation;
    public bool CanInjectFault => _recovery.CanInjectFault;
    public string Summary => $"恢复：{_recovery.Status.Phase}；阶段：{_recovery.Status.Stage}；尝试：{_recovery.Status.Attempt}；代次：{_recovery.Status.Generation}" +
        (_recovery.Status.Error is null ? "" : $"\n{_recovery.Status.Code}: {_recovery.Status.Error.Message}");
    public WindowRecoveryModel(IWindow window)
    {
        _recovery = RenderApplication.For(MxuiApplication.SharedApplication).GetWindowRecovery(window);
        _frame = new(() => _recovery.InjectFailure(), () => CanInjectFault);
        _resources = new(() => _recovery.InjectFailure(RenderRecoveryFaultPoint.ResourceReset), () => CanInjectFault);
        _presentation = new(() => _recovery.InjectFailure(RenderRecoveryFaultPoint.PresentationReset), () => CanInjectFault);
        _recovery.Changed += (_, _) =>
        {
            PropertyChanged?.Invoke(this, new(nameof(Summary))); PropertyChanged?.Invoke(this, new(nameof(CanInjectFault)));
            _frame.RaiseCanExecuteChanged(); _resources.RaiseCanExecuteChanged(); _presentation.RaiseCanExecuteChanged();
        };
    }
    public event PropertyChangedEventHandler? PropertyChanged;
}
