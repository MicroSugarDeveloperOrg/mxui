using System.Text;
using IMessageBoxHandler = MicroSugar.Mxui.IViewHandler<MicroSugar.Mxui.IMessageBox, MicroSugar.Mxui.PlatformView<MicroSugar.Mxui.HarmonyOS.HarmonyOSMessageBoxState>>;

namespace MicroSugar.Mxui.HarmonyOS;

public sealed class HarmonyOSMessageBoxState
{
    public string? Title { get; set; }
    public string? Message { get; set; }
    public string? Detail { get; set; }
    public MessageBoxButtons Buttons { get; set; } = MessageBoxButtons.Ok;
    public MessageBoxIcon Icon { get; set; }
}

/// <summary>
/// HarmonyOS <see cref="IMessageBox"/> handler dispatching native dialog requests over
/// <see cref="MxuiOhosHostApiV1.ShowMessageBoxAsync"/> and resolving via
/// <see cref="HarmonyOSAsyncRequests"/>. Never throws; degrades to <c>null</c> when the
/// host bridge is unavailable, and maps non-button dismissals to <see cref="MessageBoxResult.None"/>.
/// </summary>
public sealed unsafe class MessageBoxHandler : ViewHandler<IMessageBox, PlatformView<HarmonyOSMessageBoxState>>, IMessageBoxHandler, IMessageBoxPresenter
{
    public MessageBoxHandler() : base(MessageBoxMapper, MessageBoxCommandMapper) { }

    public static readonly IPropertyMapper<IMessageBox, IMessageBoxHandler> MessageBoxMapper =
        new PropertyMapper<IMessageBox, IMessageBoxHandler>(ViewHandler.ViewMapper)
        {
            [nameof(IMessageBox.Title)] = (h, v) => { if (h.PlatformView?.View is { } s) s.Title = v.Title; },
            [nameof(IMessageBox.Message)] = (h, v) => { if (h.PlatformView?.View is { } s) s.Message = v.Message; },
            [nameof(IMessageBox.Detail)] = (h, v) => { if (h.PlatformView?.View is { } s) s.Detail = v.Detail; },
            [nameof(IMessageBox.Buttons)] = (h, v) => { if (h.PlatformView?.View is { } s) s.Buttons = v.Buttons; },
            [nameof(IMessageBox.Icon)] = (h, v) => { if (h.PlatformView?.View is { } s) s.Icon = v.Icon; },
            [nameof(IMessageBox.OkText)] = static (_, _) => { },
            [nameof(IMessageBox.CancelText)] = static (_, _) => { },
            [nameof(IMessageBox.YesText)] = static (_, _) => { },
            [nameof(IMessageBox.NoText)] = static (_, _) => { },
            [nameof(IMessageBox.DefaultResult)] = static (_, _) => { },
        };

    public static readonly ICommandMapper<IMessageBox, IMessageBoxHandler> MessageBoxCommandMapper =
        new CommandMapper<IMessageBox, IMessageBoxHandler>(ViewHandler.ViewCommandMapper);

    protected override PlatformView<HarmonyOSMessageBoxState> CreatePlatformElement()
        => new(new HarmonyOSMessageBoxState(), 0, static () => { });

    protected override void ConnectHandler(IMessageBox virtualView, PlatformView<HarmonyOSMessageBoxState> platformView) { }
    protected override void DisconnectHandler(IMessageBox virtualView, PlatformView<HarmonyOSMessageBoxState> platformView) { }

    public async Task<MessageBoxResult?> ShowAsync(IVirtualView? owner)
    {
        try
        {
            if (VirtualView is not { } box)
                return null;
            if (!HarmonyOSContext.HasHostApi || HarmonyOSContext.HostApi.ShowMessageBoxAsync is null)
                return null;

            var (requestId, pendingTask) = HarmonyOSAsyncRequests.Create();
            string payloadJson = HarmonyOSDialogJson.EncodeMessageBoxRequest(box);
            byte[] utf8 = Encoding.UTF8.GetBytes(payloadJson + "\0");
            int submitResult;
            fixed (byte* ptr = utf8)
            {
                submitResult = HarmonyOSContext.HostApi.ShowMessageBoxAsync(requestId, ptr);
            }

            if (submitResult != 0)
            {
                HarmonyOSAsyncRequests.Cancel(requestId);
                return null;
            }

            var response = await pendingTask.ConfigureAwait(false);
            return HarmonyOSDialogJson.DecodeMessageBoxResult(response.StatusCode, response.PayloadJson);
        }
        catch (Exception error)
        {
            HarmonyOSErrors.Log(error);
            return null;
        }
    }
}
