using System.Text;
using MicroSugar.Mxui.HarmonyOS;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MicroSugar.Mxui.HarmonyOS.ContractTests;

[TestClass]
public sealed class HarmonyOSClipboardDataTests
{
    /// <summary>Keeps entries the way the ArkTS host does and answers with the formats that were asked for.</summary>
    private sealed class DataBackend : IOhosClipboardBackend
    {
        public Dictionary<string, string> Entries { get; } = new();
        public List<string> Order { get; } = [];
        public int Status { get; set; }
        public bool IsTextSupported => true;
        public bool IsDataSupported => true;
        public bool IsChangedNotificationSupported => false;
        public bool SetText(string? text) => throw new InvalidOperationException();
        public string? GetText() => throw new InvalidOperationException("Reads through a fixed buffer.");
        public void StartWatching(Action changed) { }
        public void StopWatching() { }

        public int SendDataRequest(bool write, long id, string payload)
        {
            if (Status == 0 && write)
            {
                Entries.Clear(); Order.Clear();
                foreach (var line in payload.Split('\n'))
                { var parts = line.Split(':'); Entries.Add(parts[0], parts[1]); Order.Add(parts[0]); }
            }
            HarmonyOSAsyncRequests.Complete(id, Status, write ? "" :
                string.Join('\n', payload.Split('\n').Where(Entries.ContainsKey).Select(name => $"{name}:{Entries[name]}")));
            return 0;
        }
    }

    [TestMethod]
    public async Task AllFormatsArriveTogetherWithTextFirst()
    {
        var backend = new DataBackend();
        using var clipboard = new HarmonyOSClipboardPlatform(backend);
        var custom = DataTransferFormats.Application("contract.cells");
        byte[] bytes = [0, 10, 58, 255];
        var data = DataTransferPackage.Empty.WithBytes(custom, bytes).WithText("<b>x</b>", DataTransferPackage.Html).WithText("甲\0\n:乙");
        Assert.IsTrue(await clipboard.SetDataAsync(data));
        CollectionAssert.AreEqual(new[] { DataTransferPackage.Text, DataTransferPackage.Html, custom }, backend.Order);

        var read = await clipboard.GetDataAsync([custom, DataTransferPackage.Text, DataTransferPackage.Rtf, "not a format", "image/*"]);
        CollectionAssert.AreEqual(bytes, read!.GetBytes(custom));
        Assert.AreEqual("甲\0\n:乙", read.GetText());
        Assert.IsFalse(read.Contains(DataTransferPackage.Html), "Only requested formats are returned.");
        Assert.IsFalse(read.Contains(DataTransferPackage.Rtf));
    }

    [TestMethod]
    public async Task LongTextIsNotCutOff()
    {
        using var clipboard = new HarmonyOSClipboardPlatform(new DataBackend());
        var text = string.Concat(Enumerable.Repeat("长文本", 4000));
        Assert.IsTrue(await clipboard.SetDataAsync(DataTransferPackage.Empty.WithText(text)));
        Assert.AreEqual(text, await clipboard.GetTextAsync());
    }

    [TestMethod]
    public async Task RefusedRequestsAreUnavailableAndNotEmpty()
    {
        using var clipboard = new HarmonyOSClipboardPlatform(new DataBackend { Status = -1 });
        Assert.IsFalse(await clipboard.SetDataAsync(DataTransferPackage.Empty.WithText("x")));
        Assert.IsNull(await clipboard.GetDataAsync([DataTransferPackage.Text]));
        Assert.IsNull(await clipboard.GetTextAsync());
        Assert.IsNull(await clipboard.GetFileImportsAsync());
    }

    [TestMethod]
    public async Task PastedFilesKeepTheirAddressAndCanBeOpened()
    {
        var backend = new DataBackend();
        using var clipboard = new HarmonyOSClipboardPlatform(backend);
        Assert.IsTrue(clipboard.CanPublishFiles);
        const string list = "file://docs/storage/Users/currentUser/a%20b.txt\r\nhttps://example.com/page";
        backend.Entries[TransferUriList.Format] = Convert.ToBase64String(Encoding.UTF8.GetBytes(list));
        using var files = await clipboard.GetFileImportsAsync();
        Assert.AreEqual(2, files!.Files.Count);
        Assert.AreEqual("a b.txt", files.Files[0].Name);
        Assert.AreEqual("file://docs/storage/Users/currentUser/a%20b.txt", files.Files[0].Uri!.OriginalString);
        Assert.IsTrue(files.Files[0].HasReadAccess);
        Assert.IsFalse(files.Files[1].HasReadAccess, "A link is not a file.");
    }
}
