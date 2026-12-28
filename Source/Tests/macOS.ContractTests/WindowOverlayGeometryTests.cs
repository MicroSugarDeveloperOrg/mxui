using MicroSugar.Mxui;
using MicroSugar.Mxui.macOS;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace macOS.ContractTests;
[TestClass]
public sealed class WindowOverlayGeometryTests
{
    [TestMethod] public void TopLeftBoundsConvertOnceForNormalAndFlippedContentHosts()
    {
        var bounds=new Rect(35,60,90,100);
        Assert.AreEqual(new Rect(35,440,90,100),WindowOverlayGeometry.ContentRect(bounds,600,false));
        Assert.AreEqual(bounds,WindowOverlayGeometry.ContentRect(bounds,600,true));
        // Native AppKit conversion handles title bar / content-host offsets; backing scale is irrelevant here.
        Assert.AreEqual(new Rect(35,240,90,100),WindowOverlayGeometry.ContentRect(bounds,400,false));
    }
}
