using MicroSugar.Mxui;
using MicroSugar.Mxui.WinForms;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace WinForms.Render.Tests;

[TestClass]
public sealed class ContentBridgeTests
{
    [TestMethod]
    public async Task CombinedOfferCancellationPrecedesAnyClipboardAccess()
    {
        using var platform = new ClipboardPlatform();
        var content = platform.AsContent();
        Assert.AreSame(platform, content);
        Assert.IsTrue(content.SupportsCombinedWrite);
        Assert.IsTrue(content.SupportsLocalObjects);
        var offer = new ClipboardOffer(DataTransferPackage.Empty.WithText("sample"),
            new ClipboardImage(1, 1, [1, 2, 3, 255]));
        var token = new System.Threading.CancellationToken(true);
        await Assert.ThrowsAsync<OperationCanceledException>(() => content.WriteAsync(offer, token));
        await Assert.ThrowsAsync<OperationCanceledException>(() => content.ClearAsync(token));
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            content.ReadAsync(new ClipboardRequest([DataTransferPackage.Text], true, true), token));
    }
}
