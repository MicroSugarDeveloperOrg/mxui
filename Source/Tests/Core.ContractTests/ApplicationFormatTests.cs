namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class ApplicationFormatTests
{
    [TestMethod]
    public void IdentifierRoundTripsWithoutCase()
    {
        var format = DataTransferFormats.Application("TKCode.Arc-Markdown2");
        Assert.AreEqual("application/x-mxui-app.tkcode.arc-markdown2", format);
        Assert.AreEqual(format, DataTransferFormats.Application("tkcode.arc-markdown2"));
        Assert.AreEqual(format, DataTransferPackage.NormalizeFormat(format));
        Assert.IsTrue(DataTransferFormats.TryGetApplicationId(format.ToUpperInvariant(), out var id));
        Assert.AreEqual("tkcode.arc-markdown2", id);
        var data = DataTransferPackage.Empty.WithText("value", format);
        Assert.IsTrue(data.Contains(DataTransferFormats.Application("TKCODE.ARC-MARKDOWN2")));
        Assert.AreEqual("value", data.GetText(format));
    }

    [TestMethod]
    public void LongestIdentifierIsAValidFormat()
    {
        var format = DataTransferFormats.Application(new string('a', 96));
        Assert.AreEqual(format, DataTransferPackage.NormalizeFormat(format));
        Assert.ThrowsExactly<ArgumentException>(() => DataTransferFormats.Application(new string('a', 97)));
    }

    [TestMethod, DataRow(""), DataRow("a b"), DataRow("a/b"), DataRow("a_b"), DataRow("\u6587"), DataRow("a\r\nb")]
    public void InvalidIdentifiersAreRejected(string id)
    {
        Assert.ThrowsExactly<ArgumentException>(() => DataTransferFormats.Application(id));
        Assert.IsFalse(DataTransferFormats.TryGetApplicationId("application/x-mxui-app." + id, out var found));
        Assert.IsNull(found);
    }

    [TestMethod]
    public void OtherNamesHaveNoApplicationIdentifier()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => DataTransferFormats.Application(null!));
        foreach (var name in new[] { null, "", "Files", "text/plain", "application/x-mxui-app" })
            Assert.IsFalse(DataTransferFormats.TryGetApplicationId(name!, out _), name);
    }

    [TestMethod, DataRow("Files"), DataRow("Text"), DataRow("HTML Format"), DataRow(""), DataRow("text/plain; charset=utf-8")]
    public void QueriesTreatInvalidNamesAsAbsentAndWritesRejectThem(string name)
    {
        var data = DataTransferPackage.Empty.WithText("value");
        Assert.IsFalse(data.Contains(name));
        Assert.IsNull(data.GetBytes(name));
        Assert.IsNull(data.GetText(name));
        CollectionAssert.AreEqual(new[] { DataTransferPackage.Text }, data.Select(new[] { name, "TEXT/PLAIN" }).Formats.ToArray());
        Assert.ThrowsExactly<ArgumentException>(() => data.WithText("x", name));
        Assert.ThrowsExactly<ArgumentException>(() => data.WithBytes(name, new byte[1]));
        Assert.ThrowsExactly<ArgumentException>(() => new DataTransferPackage(new[] { new KeyValuePair<string, byte[]>(name, new byte[1]) }));
    }
}
