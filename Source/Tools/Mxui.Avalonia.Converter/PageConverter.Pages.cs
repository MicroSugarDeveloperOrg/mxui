using System.Xml.Linq;

namespace MicroSugar.Mxui.AvaloniaConverter;

/// <summary>
/// Avalonia 12 pages mapped onto existing Mxui controls (no page-object stack): ContentPage → DrawingUserControl
/// (Header → DrawingNavigationView.Header, Top/BottomCommandBar docked around the content); NavigationPage →
/// DrawingNavigationView with the navigation bar; TabbedPage → DrawingTabControl (one tab per page, the page Header as
/// the tab header); DrawerPage → DrawingSplitView; CarouselPage → DrawingCarousel. Navigation code (PushAsync / PopAsync)
/// is not converted: Mxui navigates by route (DrawingNavigationView.Register / Navigate).
/// </summary>
internal sealed partial class PageConverter
{
    private static readonly HashSet<string> PageTypes = new(StringComparer.Ordinal)
    { "ContentPage", "NavigationPage", "TabbedPage", "DrawerPage", "CarouselPage" };

    private static bool IsPage(XElement element) => element.Name.Namespace == Avalonia && PageTypes.Contains(element.Name.LocalName);

    /// <summary>The non-property children of a page plus the children of its named content property element.</summary>
    private static IEnumerable<XElement> PageChildren(XElement page, string contentProperty) =>
        page.Elements().Where(e => !e.Name.LocalName.Contains('.'))
            .Concat(page.Element(Avalonia + (page.Name.LocalName + "." + contentProperty))?.Elements() ?? []);

    private XElement Wrap(string file, IEnumerable<XElement> sources)
    {
        var holder = new XElement(Mxui + "Holder");
        ConvertChildren(file, new XElement(Avalonia + "Holder", sources), holder);
        return holder;
    }

    private XElement ConvertPage(string file, XElement page)
    {
        report.Converted();
        string? Attr(string name) => (string?)page.Attribute(name);
        switch (page.Name.LocalName)
        {
            case "ContentPage":
            {
                var control = new XElement(Mxui + "DrawingUserControl");
                var plain = new XElement(page.Name, page.Attributes().Where(a => a.Name.LocalName is not ("Header" or "AutomaticallyApplySafeAreaPadding" or "SafeAreaPadding" or "Title")));
                ConvertAttributes(file, plain, control, "DrawingUserControl", "UserControl", isLibrary: false);
                if ((Attr("Header") ?? Attr("Title")) is { } header) control.SetAttributeValue("DrawingNavigationView.Header", header);
                var content = Wrap(file, PageChildren(page, "Content")).Elements().ToList();
                var top = page.Element(Avalonia + "ContentPage.TopCommandBar") is { } t ? Wrap(file, t.Elements()).Elements().ToList() : [];
                var bottom = page.Element(Avalonia + "ContentPage.BottomCommandBar") is { } b ? Wrap(file, b.Elements()).Elements().ToList() : [];
                if (top.Count == 0 && bottom.Count == 0) { foreach (var e in content) control.Add(new XElement(e)); return control; }
                var dock = new XElement(Mxui + "DrawingDockPanel");
                foreach (var e in top) { var bar = new XElement(e); bar.SetAttributeValue("DrawingDockPanel.Dock", "Top"); dock.Add(bar); }
                foreach (var e in bottom) { var bar = new XElement(e); bar.SetAttributeValue("DrawingDockPanel.Dock", "Bottom"); dock.Add(bar); }
                foreach (var e in content) dock.Add(new XElement(e));
                control.Add(dock);
                return control;
            }
            case "NavigationPage":
            {
                var nav = new XElement(Mxui + "DrawingNavigationView",
                    new XAttribute("HasNavigationBar", Attr("HasNavigationBar") ?? "True"));
                if (Attr("HasBackButton") is { } back) nav.SetAttributeValue("HasBackButton", back);
                if (PageChildren(page, "Content").FirstOrDefault() is { } root)
                    nav.Add(IsPage(root) ? ConvertPage(file, root) : Wrap(file, [root]).Elements().FirstOrDefault());
                return nav;
            }
            case "TabbedPage":
            {
                var tabs = new XElement(Mxui + "DrawingTabControl");
                if (Attr("SelectedIndex") is { } selected) tabs.SetAttributeValue("SelectedIndex", selected);
                foreach (var child in PageChildren(page, "Pages"))
                {
                    var tab = new XElement(Mxui + "DrawingTabItem");
                    if (((string?)child.Attribute("Header") ?? (string?)child.Attribute("Title")) is { } header) tab.SetAttributeValue("Header", header);
                    tab.Add(IsPage(child) ? ConvertPage(file, child) : Wrap(file, [child]).Elements().FirstOrDefault());
                    tabs.Add(tab);
                }
                return tabs;
            }
            case "DrawerPage":
            {
                var split = new XElement(Mxui + "DrawingSplitView");
                foreach (var (from, to) in new[] { ("IsOpen", "IsPaneOpen"), ("DrawerLength", "OpenPaneLength"), ("CompactDrawerLength", "CompactPaneLength"),
                    ("DrawerPlacement", "PanePlacement"), ("DisplayMode", "DisplayMode"), ("DrawerBackground", "PaneBackground") })
                    if (Attr(from) is { } value) split.SetAttributeValue(to, to == "DisplayMode" ? EnumMemberRename("DrawingSplitView", "DisplayMode", value) ?? value : value);
                // Standard DrawerBehavior: Flyout = light-dismiss overlay; Locked = pane kept open beside the content;
                // Disabled = no drawer (its content is not converted); Auto keeps the display mode.
                var behavior = Attr("DrawerBehavior");
                if (behavior == "Flyout") { if (Attr("DisplayMode") is null) split.SetAttributeValue("DisplayMode", "Overlay"); split.SetAttributeValue("UseLightDismissOverlayMode", "True"); }
                else if (behavior == "Locked") { split.SetAttributeValue("IsPaneOpen", "True"); if (Attr("DisplayMode") is null) split.SetAttributeValue("DisplayMode", "Inline"); }
                else if (behavior == "Disabled")
                {
                    split.SetAttributeValue("IsPaneOpen", "False");
                    report.Dropped(file, page, "Drawer", "DrawerBehavior=Disabled: the drawer is not available");
                    foreach (var e in Wrap(file, PageChildren(page, "Content")).Elements()) split.Add(new XElement(e));
                    return split;
                }
                if (page.Element(Avalonia + "DrawerPage.Drawer") is { } drawer)
                    split.Add(new XElement(Mxui + "DrawingSplitView.Pane", Wrap(file, drawer.Elements()).Elements()));
                else if (Attr("Drawer") is { } drawerText) split.SetAttributeValue("Pane", drawerText);
                foreach (var e in Wrap(file, PageChildren(page, "Content")).Elements()) split.Add(new XElement(e));
                return split;
            }
            default: // CarouselPage
            {
                var carousel = new XElement(Mxui + "DrawingCarousel");
                if (Attr("SelectedIndex") is { } selected) carousel.SetAttributeValue("SelectedIndex", selected);
                foreach (var child in PageChildren(page, "Pages"))
                    carousel.Add(IsPage(child) ? ConvertPage(file, child) : Wrap(file, [child]).Elements().FirstOrDefault());
                return carousel;
            }
        }
    }
}
