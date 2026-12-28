namespace MicroSugar.Mxui;

/// <summary>已实现的剪贴板操作，不代表权限已授予或本次操作一定成功。</summary>
[Flags]
public enum ClipboardCapabilities
{
    None = 0,
    ReadText = 1,
    WriteText = 2,
    ReadImage = 4,
    WriteImage = 8,
    ChangedNotification = 16, ReadData = 32, WriteData = 64, ReadFiles = 128, WriteFiles = 256,
    /// <summary>Rich text copy uses the standard plain text and HTML representations.</summary>
    WriteRichTextAsHtml = 512
}

/// <summary>可选细粒度能力；旧 IClipboardProvider 实现无需增加成员。</summary>
public interface IClipboardCapabilitiesProvider
{
    ClipboardCapabilities Capabilities { get; }
}

public static class ClipboardCapabilityExtensions
{
    /// <summary>优先取细粒度能力；旧实现按原来的双向文本/图片能力解释。</summary>
    public static ClipboardCapabilities GetCapabilities(this IClipboardProvider provider)
    {
        if (provider is null) throw new ArgumentNullException(nameof(provider));
        if (!provider.IsSupported) return ClipboardCapabilities.None;
        var data = provider is IClipboardDataProvider ? ClipboardCapabilities.ReadData | ClipboardCapabilities.WriteData : ClipboardCapabilities.None;
        if (provider is IClipboardFileImportProvider) data |= ClipboardCapabilities.ReadFiles;
        if (provider.CanPublishFiles()) data |= ClipboardCapabilities.WriteFiles;
        if (provider is IClipboardCapabilitiesProvider detailed) return detailed.Capabilities;
        return data | (provider.IsTextSupported ? ClipboardCapabilities.ReadText | ClipboardCapabilities.WriteText : 0)
            | (provider.IsImageSupported ? ClipboardCapabilities.ReadImage | ClipboardCapabilities.WriteImage : 0)
            | (provider.IsChangedNotificationSupported ? ClipboardCapabilities.ChangedNotification : 0);
    }
}
