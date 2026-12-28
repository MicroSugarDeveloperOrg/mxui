namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class ClipboardCapabilityTests
{
    class Legacy : IClipboardProvider
    {
        public bool IsSupported { get; set; } = true;
        public bool IsTextSupported { get; set; } = true;
        public bool IsImageSupported { get; set; } = true;
        public bool IsChangedNotificationSupported { get; set; } = true;
        public Task<string?> GetTextAsync() => Task.FromResult<string?>(null);
        public Task<bool> SetTextAsync(string? text) => Task.FromResult(text is not null);
        public Task<ClipboardImage?> GetImageAsync() => Task.FromResult<ClipboardImage?>(null);
        public Task<bool> SetImageAsync(ClipboardImage image) => Task.FromResult(true);
        public void StartWatching() { }
        public void StopWatching() { }
        public event EventHandler? Changed { add { } remove { } }
    }
    sealed class WriteOnlyImage : Legacy, IClipboardCapabilitiesProvider
    {
        public ClipboardCapabilities Capabilities => ClipboardCapabilities.ReadText | ClipboardCapabilities.WriteText
            | ClipboardCapabilities.WriteImage | ClipboardCapabilities.ChangedNotification;
    }
    [TestMethod]
    public void NoProviderReportsNoCapabilities()
        => Assert.AreEqual(ClipboardCapabilities.None, new ClipboardService().GetCapabilities());
    [TestMethod]
    public void LegacyProvidersRemainCompatibleWithoutAdditionalInterface()
    {
        var provider = new Legacy();
        var all = ClipboardCapabilities.ReadText | ClipboardCapabilities.WriteText | ClipboardCapabilities.ReadImage
            | ClipboardCapabilities.WriteImage | ClipboardCapabilities.ChangedNotification;
        Assert.AreEqual(all, provider.GetCapabilities());
        var service = new ClipboardService(); service.Attach(provider);
        Assert.AreEqual(all, service.GetCapabilities());
        provider.IsImageSupported = false;
        Assert.AreEqual(all & ~(ClipboardCapabilities.ReadImage | ClipboardCapabilities.WriteImage), service.GetCapabilities());
        provider.IsSupported = false;
        Assert.AreEqual(ClipboardCapabilities.None, service.GetCapabilities());
    }
    [TestMethod]
    public void AsymmetricCapabilitiesAreNotExpandedByCore()
    {
        var provider = new WriteOnlyImage { IsImageSupported = false };
        var service = new ClipboardService(); service.Attach(provider);
        Assert.AreEqual(provider.Capabilities, service.GetCapabilities());
        Assert.IsFalse(service.IsImageSupported);
        Assert.IsTrue(service.GetCapabilities().HasFlag(ClipboardCapabilities.WriteImage));
        Assert.IsFalse(service.GetCapabilities().HasFlag(ClipboardCapabilities.ReadImage));
        service.Attach(null);
        Assert.AreEqual(ClipboardCapabilities.None, service.GetCapabilities());
    }
}
