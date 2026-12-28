using MicroSugar.Mxui.Data;
namespace MicroSugar.Mxui.DrawControls.Styles;
/// <summary>Static mapping between the notification kind and the shared vector feedback glyph.</summary>
public sealed class AntDesignNotificationIndicator : DrawingMessageIndicator
{
    public static readonly BindableProperty<AntDesignNotificationIndicator, NotificationKind> NotificationKindProperty = BindableProperty<AntDesignNotificationIndicator, NotificationKind>.Create(nameof(NotificationKind), NotificationKind.Information, propertyChanged: static (p, _, value) => p.SetValueFromProvider(KindProperty, value switch { NotificationKind.Success => MessageKind.Success, NotificationKind.Warning => MessageKind.Warning, NotificationKind.Error => MessageKind.Error, _ => MessageKind.Information }, BindableValuePriority.ThemeTrigger, p));
    public NotificationKind NotificationKind { get => GetValue(NotificationKindProperty); set => SetValue(NotificationKindProperty, value); }
}
