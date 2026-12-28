using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace MicroSugar.Mxui.AvaloniaConverter;

/// <summary>
/// Converts Avalonia views (.axaml UserControl/Window) into Mxui pages. Standard controls map through
/// Data/mapping.seed.json (and the "Drawing" + name convention); library controls through the library
/// map, where enum properties such as Variant become style classes next to the library scope class. Properties are
/// validated against the Mxui inventory; anything that cannot be converted is dropped and reported. Code-behind is
/// not converted.
/// </summary>
internal sealed partial class PageConverter(LibraryMap map, MxuiInventory inventory, MappingSeed seed, ConversionReport report)
{
    private static readonly XNamespace Avalonia = "https://github.com/avaloniaui";
    private static readonly XNamespace Xaml = "http://schemas.microsoft.com/winfx/2006/xaml";
    private static readonly XNamespace Mxui = "http://www.microsugar.com/mxui";
    private readonly Stack<string?> _templateTargets = new();
    private static readonly HashSet<string> PassThroughGeometry = new(StringComparer.Ordinal)
    { "PathGeometry", "EllipseGeometry", "RectangleGeometry", "LineGeometry", "PolylineGeometry", "GeometryGroup", "CombinedGeometry", "StreamGeometry", "ConicGradientBrush",
      // DrawingBrush content (DrawingGroup / GeometryDrawing / Pen / geometry) is compiled as written.
      "DrawingBrush", "VisualBrush" };

    public XDocument Convert(string path, string? classNamespace)
    {
        var file = Path.GetFileName(path);
        var source = XDocument.Load(path, LoadOptions.SetLineInfo).Root!;
        if (source.Name != Avalonia + "UserControl" && !IsPage(source)) report.Drop(file, source, $"root {source.Name.LocalName} converted to DrawingUserControl (window chrome is not converted)");
        var root = new XElement(Mxui + "DrawingUserControl", new XAttribute(XNamespace.Xmlns + "x", Xaml.NamespaceName));
        if ((string?)source.Attribute(Xaml + "Class") is { } className)
            root.Add(new XAttribute(Xaml + "Class", classNamespace is null ? className : classNamespace + "." + className[(className.LastIndexOf('.') + 1)..]));
        if (File.Exists(path + ".cs")) report.Drop(file, source, "code-behind is not converted");
        if (IsPage(source))
        {
            // A page root: the page converts into the user control's content (a ContentPage's own content directly).
            var page = ConvertPage(file, source);
            if (page.Name == Mxui + "DrawingUserControl") { foreach (var a in page.Attributes()) root.SetAttributeValue(a.Name, a.Value); root.Add(page.Nodes()); }
            else root.Add(page);
        }
        else
        {
        ConvertAttributes(file, source, root, "DrawingUserControl", "UserControl", isLibrary: false);
        ConvertChildren(file, source, root);
        }
        ApplyRenderTransformOrigin(root);
        HoistInlineTemplates(root);
        // Avalonia rounds layout to device pixels by default; Mxui keeps it opt-in, so the converted page turns it on (a value the
        // source set explicitly is already on the root).
        if (root.Attribute("UseLayoutRounding") is null) root.SetAttributeValue("UseLayoutRounding", "True");
        PreserveSourceSemantics(file, root);
        report.Page(Path.GetFileName(Path.GetDirectoryName(path)) + "/" + file);
        return new XDocument(root);
    }

    private (string? Mxui, bool IsLibrary, string? VariantClass) ResolveType(XName name)
    {
        if (name.Namespace == Avalonia)
        {
            if (seed.Types.TryGetValue(name.LocalName, out var mapped)) return (mapped[(mapped.LastIndexOf('.') + 1)..], false, null);
            if (inventory.HasType("Drawing" + name.LocalName)) return ("Drawing" + name.LocalName, false, null);
            return (inventory.HasType(name.LocalName) ? name.LocalName : null, false, null);
        }
        if (map.Namespaces.TryGetValue(name.NamespaceName, out var prefix))
        {
            var key = prefix + ":" + name.LocalName;
            if (map.PageTypes.TryGetValue(key, out var pageType))
                return (pageType, true, map.PageTypeClasses.GetValueOrDefault(key) ?? map.TypeClasses.GetValueOrDefault(key));
            if (map.Types.TryGetValue(key, out var type))
                return (type, true, map.TypeClasses.GetValueOrDefault(key));
        }
        return (null, false, null);
    }

    private void ConvertChildren(string file, XElement source, XElement target)
    {
        foreach (var node in source.Nodes())
        {
            // Mixed content (text beside inline elements) keeps its whitespace; standalone text is trimmed.
            if (node is XText text) { if (!string.IsNullOrWhiteSpace(text.Value)) target.Add(new XText(source.Elements().Any() ? text.Value : text.Value.Trim())); continue; }
            if (node is not XElement child) continue;
            var dot = child.Name.LocalName.IndexOf('.');
            // Carousel page transitions: PageSlide / CrossFade become the carousel's TransitionEffect (Scroll / Fade) and
            // TransitionDuration; other transitions (composite, 3D) and other controls' PageTransition have no counterpart.
            if (child.Name.LocalName.EndsWith(".PageTransition", StringComparison.Ordinal) || child.Name.LocalName.EndsWith(".ContentTransition", StringComparison.Ordinal))
            {
                var transition = child.Elements().FirstOrDefault();
                var effect = transition?.Name.LocalName switch { "PageSlide" => "Scroll", "CrossFade" => "Fade", _ => null };
                if (target.Name.LocalName is "DrawingTabControl" or "DrawingExpander" && effect is not null) effect = effect == "Scroll" ? "Slide" : "Fade";
                if (target.Name.LocalName is "DrawingCarousel" or "DrawingTabControl" or "DrawingExpander" && effect is not null)
                {
                    target.SetAttributeValue("TransitionEffect", effect);
                    if ((string?)transition!.Attribute("Duration") is { } duration) target.SetAttributeValue("TransitionDuration", duration);
                    report.Converted();
                }
                else report.Drop(file, child, $"{child.Name.LocalName}: only PageSlide / CrossFade on a Carousel, TabControl or Expander convert (to TransitionEffect / TransitionDuration)");
                continue;
            }
            // Platform menus and tray icons are native objects set in code, not page content.
            if (child.Name.LocalName is "NativeMenu.Menu" or "TrayIcon.Icons")
            {
                report.Drop(file, child, child.Name.LocalName == "NativeMenu.Menu"
                    ? "NativeMenu.Menu: assign Window.NativeMenu in code (NativeMenu with TrayMenuItem / TrayMenuSeparator items); it maps to each platform's native menu"
                    : "TrayIcon.Icons: create MicroSugar.Mxui.TrayIcon in code (Menu items are TrayMenuItem / TrayMenuSeparator)");
                continue;
            }
            if (dot > 0) { ConvertPropertyElement(file, child, target, dot); continue; }
            if (map.Namespaces.TryGetValue(child.Name.NamespaceName, out var wrapperPrefix) && map.UnwrapTypes.Contains(wrapperPrefix + ":" + child.Name.LocalName))
            {
                foreach (var dropped in child.Elements().Where(e => e.Name.LocalName.Contains('.'))) report.Drop(file, dropped, $"{dropped.Name.LocalName} of unwrapped {child.Name.LocalName}");
                ConvertChildren(file, new XElement(child.Name, child.Nodes().Where(n => n is not XElement e || !e.Name.LocalName.Contains('.'))), target);
                continue;
            }
            // MultiBinding (with its Binding children) and geometry objects (PathGeometry / PathFigure / segments, â¦) are
            // markup the Mxui compiler lowers itself: copy them through.
            // Transition objects in <Transitions> are compiled by the Mxui transition compiler (which also maps Float/Vector/
            // TransformOperations/Effect transitions); copy them, renaming the Effect property to Mxui's Effects chain.
            if (IsPage(child)) { target.Add(ConvertPage(file, child)); continue; }
            // Template keywords keep their names in Mxui XAML (<DataTemplate>, not the DrawingDataTemplate runtime class). <Template> in a
            // Setter is compiled to per-target content.
            if (child.Name.Namespace == Avalonia && child.Name.LocalName is "DataTemplate" or "TreeDataTemplate" or "ItemsPanelTemplate" or "ControlTemplate" or "Template")
            {
                var template = new XElement(Mxui + child.Name.LocalName, child.Attributes().Where(a => !a.IsNamespaceDeclaration &&
                    (a.Name.Namespace == XNamespace.None || a.Name == Xaml + "Key" || a.Name == Xaml + "DataType")));
                // Type names in DataType / TargetType: Avalonia control types become the Mxui ones.
                foreach (var typeAttribute in template.Attributes().Where(a => a.Name == Xaml + "DataType" || a.Name.LocalName is "DataType" or "TargetType").ToList())
                    typeAttribute.Value = typeAttribute.Value.StartsWith('{') ? RewriteTypeReferences(file, child, typeAttribute.Value)
                        : !typeAttribute.Value.Contains(':') && ResolveType(Avalonia + typeAttribute.Value.Trim()) is { Mxui: { } mappedType } ? mappedType : typeAttribute.Value;
                // Template part rules apply inside a ControlTemplate whose target control is known.
                string? templateTarget = null;
                if (child.Name.LocalName == "ControlTemplate")
                {
                    var targetType = ((string?)child.Attribute("TargetType"))?.Trim();
                    if (targetType is not null && targetType.StartsWith("{x:Type ", StringComparison.Ordinal)) targetType = targetType[8..].TrimEnd('}').Trim();
                    if (targetType is not null && targetType.IndexOf(':') is var colon and >= 0) targetType = targetType[(colon + 1)..];
                    templateTarget = targetType ?? (source.Name.LocalName.EndsWith(".Template", StringComparison.Ordinal) ? source.Name.LocalName[..^".Template".Length] : null);
                }
                _templateTargets.Push(templateTarget);
                try { ConvertChildren(file, child, template); if (templateTarget is not null) HoistReplacedParts(template, templateTarget); } finally { _templateTargets.Pop(); }
                target.Add(template);
                report.Converted();
                continue;
            }
            // TableViewColumn: a DataGrid column (template column when it has a CellTemplate).
            if (child.Name == Avalonia + "TableViewColumn")
            {
                var templated = child.Attribute("CellTemplate") is not null || child.Element(Avalonia + "TableViewColumn.CellTemplate") is not null;
                var columnName = templated ? "DataGridTemplateColumn" : "DataGridTextColumn";
                child = new XElement(Avalonia + columnName, child.Attributes(),
                    child.Nodes().Select(n => n is XElement e && e.Name.LocalName.StartsWith("TableViewColumn.", StringComparison.Ordinal)
                        ? new XElement(Avalonia + (columnName + e.Name.LocalName["TableViewColumn".Length..]), e.Attributes(), e.Nodes()) : n));
            }
            // <Image><Image.Source><DrawingImage>â¦</DrawingImage></Image.Source></Image>: a vector picture, converted into a
            // DrawingViewbox of path shapes (the image's own attributes apply to the viewbox).
            // ExperimentalAcrylicBorder: the blur comes from the window material in Mxui (Window.Backdrop = Acrylic); the
            // border keeps its shape and paints the material's tint (TintColor at TintOpacity, or FallbackColor).
            if (child.Name == Avalonia + "ExperimentalAcrylicBorder")
            {
                var border = new XElement(Mxui + "DrawingBorder");
                ConvertAttributes(file, new XElement(child.Name, child.Attributes()), border, "DrawingBorder", "Border", isLibrary: false);
                if (child.Element(Avalonia + "ExperimentalAcrylicBorder.Material")?.Elements().SingleOrDefault() is { } material &&
                    EffectTranslator.AcrylicTint(material) is { } tint)
                    border.SetAttributeValue("Background", tint);
                ConvertChildren(file, new XElement(child.Name, child.Nodes().Where(n => n is not XElement e || !e.Name.LocalName.Contains('.'))), border);
                target.Add(border);
                report.Converted();
                continue;
            }
            if (child.Name == Avalonia + "Image" && DrawingTranslator.VectorSource(child) is { } picture)
            {
                var viewbox = new XElement(Mxui + "DrawingViewbox");
                ConvertAttributes(file, new XElement(child.Name, child.Attributes()), viewbox, "DrawingViewbox", "Image", isLibrary: false);
                if (DrawingTranslator.Picture(picture, (dropped, reason) => report.Drop(file, dropped, reason)) is { } content) viewbox.Add(content);
                target.Add(viewbox);
                report.Converted();
                continue;
            }
            if (child.Name.Namespace == Avalonia && source.Name.LocalName == "Transitions" && child.Name.LocalName.EndsWith("Transition", StringComparison.Ordinal))
            {
                var transition = new XElement(Mxui + child.Name.LocalName, child.Attributes().Where(a => !a.IsNamespaceDeclaration)
                    .Select(a => a.Name.LocalName == "Property" && a.Value.Trim() == "Effect" ? new XAttribute("Property", "Effects") : new XAttribute(a)));
                target.Add(transition);
                report.Converted();
                continue;
            }
            if (child.Name == Avalonia + "BitmapCache")
            {
                target.Add(CacheModeTranslator.Copy(child)); report.Converted(); continue;
            }
            if(child.Name==Avalonia+"Binding")
            {
                var binding=new XElement(Mxui+"Binding");
                foreach(var attribute in child.Attributes().Where(a=>!a.IsNamespaceDeclaration))
                    if(ConvertValue(file,child,attribute.Value,attribute.Name.LocalName) is { } value)binding.Add(new XAttribute(attribute.Name,value));
                ConvertChildren(file,child,binding);target.Add(binding);report.Converted();continue;
            }
            if (child.Name.LocalName == "MultiBinding" || child.Name.Namespace == Avalonia && PassThroughGeometry.Contains(child.Name.LocalName))
            {
                static XElement Copy(XElement source) => new(Mxui + source.Name.LocalName,
                    source.Attributes().Where(a => !a.IsNamespaceDeclaration), source.Elements().Select(Copy));
                target.Add(Copy(child));
                report.Converted();
                continue;
            }
            // <MenuItem Header="-"/> is a separator in the standard menu model; Mxui menus take a DrawingSeparator item.
            if (child.Name.LocalName == "MenuItem" && ((string?)child.Attribute("Header"))?.Trim() == "-" &&
                !child.Elements().Any(e => !e.Name.LocalName.Contains('.')))
            {
                child = new XElement(child.Name.Namespace + "Separator",
                    child.Attributes().Where(a => a.Name.LocalName != "Header"), child.Elements());
            }
            // Template parts the Mxui control names or provides differently (seed templateParts).
            if (_templateTargets.Count > 0 && _templateTargets.Peek() is { } templateOwner &&
                ((string?)child.Attribute("Name") ?? (string?)child.Attribute(Xaml + "Name")) is { } partName &&
                seed.TemplateParts.TryGetValue(templateOwner + "." + partName, out var partRule))
            {
                if (partRule.Kind is "owned" or "drawn")
                { report.Drop(file, child, $"{partName}: {partRule.Note ?? (partRule.Kind == "owned" ? "provided by the Mxui control" : "drawn by the Mxui theme presenter")}"); continue; }
                if (partRule.Kind == "rename" && partRule.Into is { } renamedPart)
                    child = new XElement(child.Name, child.Attributes().Select(a => a.Name == "Name" || a.Name == Xaml + "Name" ? new XAttribute(a.Name, renamedPart) : a), child.Nodes());
                // replace: the Avalonia part becomes an element of the given (Avalonia) type carrying the required Mxui part name.
                if (partRule.Kind == "replace" && partRule.Into is { } replacementPart && partRule.Element is { } replacementType)
                {
                    report.Drop(file, child, $"{partName}: {partRule.Note ?? "replaced by " + replacementPart}");
                    child = new XElement(child.Name.Namespace + replacementType, new XAttribute("Name", replacementPart));
                }
            }
            if (TryConvertStyle(file, child, target)) continue;
            var (type, isLibrary, variantClass) = ResolveType(child.Name);
            if (type is null)
            {
                report.Drop(file, child, $"element {child.Name.LocalName}: no Mxui control mapping");
                target.Add(new XComment($" unconverted {child.Name.LocalName} "));
                continue;
            }
            var element = new XElement(Mxui + type);
            ConvertAttributes(file, child, element, type, child.Name.LocalName, isLibrary, variantClass);
            if (element.Attribute("Content") is not null && !map.ChildProperties.ContainsKey(type) &&
                type is "DrawingSplitButton" or "DrawingToggleSplitButton" or "DrawingDropDownButton" or "DrawingButton" or "DrawingToggleButton")
            {
                foreach (var nested in child.Elements())
                {
                    if (nested.Name.LocalName.Contains('.')) ConvertPropertyElement(file, nested, element, nested.Name.LocalName.IndexOf('.'));
                    else report.Drop(file, nested, $"child {nested.Name.LocalName}: explicit Content cannot be combined with child elements on {type}");
                }
            }
            else
            {
                ConvertChildren(file, child, element);
            }
            // TextBlock.Padding: Mxui text blocks draw from their origin, so the padding (with the layout, size, background
            // and attached properties that describe the padded box) moves to a wrapping DrawingBorder.
            if (type == "DrawingTextBlock" && (string?)child.Attribute("Padding") is { } padding)
            {
                var border = new XElement(Mxui + "DrawingBorder", new XAttribute("Padding", padding));
                foreach (var moved in element.Attributes().Where(a => a.Name.Namespace == XNamespace.None && (a.Name.LocalName.Contains('.') ||
                    a.Name.LocalName is "Margin" or "HorizontalAlignment" or "VerticalAlignment" or "Background" or "Width" or "Height" or
                        "MinWidth" or "MinHeight" or "MaxWidth" or "MaxHeight" or "IsVisible" or "Opacity")).ToList())
                { moved.Remove(); border.Add(moved); }
                border.Add(element);
                target.Add(border);
                report.Converted();
                continue;
            }
            // TableView is a read-only DataGrid without user sorting or column reordering.
            if (child.Name == Avalonia + "TableView")
                foreach (var setting in new[] { "IsReadOnly", "CanUserSortColumns", "CanUserReorderColumns" })
                    if (element.Attribute(setting) is null) element.SetAttributeValue(setting, setting == "IsReadOnly" ? "True" : "False");
            // <TabItem IsSelected="True"> selects that tab: Mxui tab items are data, so the TabControl takes SelectedIndex.
            if (type == "DrawingTabControl" && element.Attribute("SelectedIndex") is null)
            {
                var tabs = child.Elements(Avalonia + "TabItem").ToList();
                var selected = tabs.FindIndex(tab => string.Equals((string?)tab.Attribute("IsSelected"), "True", StringComparison.OrdinalIgnoreCase));
                if (selected >= 0) element.SetAttributeValue("SelectedIndex", selected);
            }
            // Children of item hosts go into their collection property (DataGrid columns).
            if (map.ChildProperties.TryGetValue(type, out var childProperty) && element.Elements().Any(e => !e.Name.LocalName.Contains('.')))
            {
                var items = element.Elements().Where(e => !e.Name.LocalName.Contains('.')).ToList();
                items.ForEach(item => item.Remove());
                element.Add(new XElement(Mxui + (type + "." + childProperty), items));
            }
            else if (type is "DrawingListBox" or "DrawingItemsControl")
            {
                // Declared items are data (Items content): a DrawingListBoxItem declaration contributes its data Content.
                // Element content cannot be data; it is removed from the declaration and reported.
                foreach (var item in element.Elements().Where(e => e.Name.LocalName == "DrawingListBoxItem"))
                {
                    item.Attribute("Classes")?.Remove();
                    if (item.Elements().Any(e => !e.Name.LocalName.Contains('.')))
                    {
                        item.Elements().Where(e => !e.Name.LocalName.Contains('.')).Remove();
                        report.Drop(file, child, "element content of a declared list item: items are data in Mxui (use ItemTemplate)");
                    }
                }
            }
            target.Add(element);
            report.Converted();
        }
    }

    // A replaced part must stay in the template namescope: content of a button is not, so it moves next to that button.
    private void HoistReplacedParts(XElement template, string owner)
    {
        var names = seed.TemplateParts.Where(rule => rule.Key.StartsWith(owner + ".", StringComparison.Ordinal) && rule.Value.Kind == "replace")
            .Select(rule => rule.Value.Into).ToHashSet();
        if (names.Count == 0) return;
        foreach (var part in template.Descendants().Where(e => names.Contains((string?)e.Attribute(Xaml + "Name"))).ToArray())
        {
            if (part.Parent is { } host && host.Name.LocalName is "DrawingButton" or "DrawingToggleButton" && host.Parent is not null)
            { part.Remove(); host.AddAfterSelf(part); } // above the button, so the text stays visible
        }
    }

    private void ConvertPropertyElement(string file, XElement child, XElement target, int dot)
    {
        var owner = child.Name.LocalName[..dot]; var property = child.Name.LocalName[(dot + 1)..];
        // <X.GestureRecognizers>: Mxui recognizers are attached settings (DrawingGestures.*) raising the standard events.
        if (property == "GestureRecognizers")
        {
            foreach (var recognizer in child.Elements())
            {
                bool Flag(string name) => string.Equals((string?)recognizer.Attribute(name), "True", StringComparison.OrdinalIgnoreCase);
                switch (recognizer.Name.LocalName)
                {
                    case "PinchGestureRecognizer": target.SetAttributeValue("DrawingGestures.Pinch", "True"); break;
                    case "ScrollGestureRecognizer": target.SetAttributeValue("DrawingGestures.Scroll", "True"); break;
                    case "PullGestureRecognizer":
                        target.SetAttributeValue("DrawingGestures.Pull", (string?)recognizer.Attribute("PullDirection") ?? "TopToBottom"); break;
                    case "SwipeGestureRecognizer":
                        var axes = (Flag("CanHorizontallySwipe"), Flag("CanVerticallySwipe")) switch
                        { (true, true) => "Both", (true, false) => "Horizontal", (false, true) => "Vertical", _ => "None" };
                        target.SetAttributeValue("DrawingGestures.SwipeAxes", axes);
                        if ((string?)recognizer.Attribute("Threshold") is { } threshold) target.SetAttributeValue("DrawingGestures.SwipeThreshold", threshold);
                        if (Flag("IsMouseEnabled")) target.SetAttributeValue("DrawingGestures.SwipeMouseEnabled", "True");
                        break;
                    default: report.Drop(file, recognizer, $"gesture recognizer {recognizer.Name.LocalName}: no Mxui counterpart"); continue;
                }
                report.Converted();
            }
            return;
        }
        // <X.Effect><DropShadowEffect|DropShadowDirectionEffect|BlurEffect â¦/></X.Effect> â the Effects chain.
        if (property == "Effect" && inventory.HasProperty(target.Name.LocalName, "Effects") && child.Elements().ToArray() is [var effect])
        {
            if (EffectTranslator.FromElement(effect) is { } chain) { target.SetAttributeValue("Effects", chain); report.Converted(); }
            else report.Drop(file, effect, $"effect {effect.Name.LocalName}: not convertible");
            return;
        }
        // <Image.Source><CroppedBitmap Source="â¦" SourceRect="x,y,w,h" /></Image.Source> â Source + SourceRect on the image view.
        if (property == "Source" && child.Elements().ToArray() is [{ Name.LocalName: "CroppedBitmap" } cropped] &&
            target.Name.LocalName == "DrawingImageView")
        {
            if ((string?)cropped.Attribute("Source") is { } source && ConvertValue(file, cropped, source, "Source") is { } value)
                target.SetAttributeValue("Source", value);
            if ((string?)cropped.Attribute("SourceRect") is { } rect) target.SetAttributeValue("SourceRect", rect);
            report.Converted();
            return;
        }
        // <TextBlock.TextDecorations><TextDecoration â¦/></TextBlock.TextDecorations> â TextDecorationStyles (Mxui's
        // TextDecorations is the flag form). Scalar attributes are kept; bindings are reported.
        if (property == "TextDecorations" && target.Name.LocalName == "DrawingTextBlock" && child.Elements().Any())
        {
            var styles = new XElement(Mxui + "DrawingTextBlock.TextDecorationStyles");
            foreach (var decoration in child.Elements())
            {
                if (decoration.Name.LocalName != "TextDecoration" || decoration.HasElements)
                { report.Drop(file, decoration, $"text decoration {decoration.Name.LocalName}: only attribute-form TextDecoration converts"); continue; }
                var converted = new XElement(Mxui + "TextDecoration");
                foreach (var attribute in decoration.Attributes().Where(a => !a.IsNamespaceDeclaration))
                {
                    if (attribute.Name.LocalName is "Location" or "Stroke" or "StrokeThickness" or "StrokeThicknessUnit" or "StrokeOffset" or
                        "StrokeOffsetUnit" or "StrokeDashArray" or "StrokeDashOffset" or "StrokeLineCap" && !attribute.Value.TrimStart().StartsWith('{'))
                        converted.SetAttributeValue(attribute.Name.LocalName, attribute.Value);
                    else report.Dropped(file, decoration, attribute.Name.LocalName, "TextDecoration bindings are not converted");
                }
                styles.Add(converted);
            }
            target.Add(styles); report.Converted();
            return;
        }
        // Transform objects go to RenderTransformSource (Mxui's RenderTransform is a matrix value).
        if (property == "RenderTransform" && child.Elements().Any()) property = "RenderTransformSource";
        var ownerType = ResolveType(child.Name.Namespace + owner).Mxui;
        // Seed renames apply to property elements too (Popup.Child -> Content).
        property = seed.Properties.GetValueOrDefault(owner + "." + property) ?? seed.Properties.GetValueOrDefault("*." + property) ?? property;
        var targetType = target.Name.LocalName;
        if (ownerType is null || !inventory.HasProperty(ownerType, property, allowReadOnly: true))
        { report.Drop(file, child, $"property element {child.Name.LocalName}: no Mxui property"); return; }
        if (ownerType != targetType && !inventory.HasProperty(targetType, property, allowReadOnly: true))
        { report.Drop(file, child, $"property element {child.Name.LocalName} on {targetType}"); return; }
        var element = new XElement(Mxui + (ownerType + "." + property));
        ConvertChildren(file, child, element);
        target.Add(element);
    }

    private void ConvertAttributes(string file, XElement source, XElement target, string mxType, string avaloniaType, bool isLibrary, string? variantClass = null)
    {
        var classes = new List<string>();
        if (isLibrary && map.ScopeClass.Length > 0 && !map.UnscopedTypes.Contains(mxType) && inventory.IsControl(mxType)) classes.Add(map.ScopeClass);
        if (isLibrary && !string.IsNullOrEmpty(variantClass))
            foreach (var cls in variantClass.Split('.', StringSplitOptions.RemoveEmptyEntries))
                if (!classes.Contains(cls)) classes.Add(cls);
        foreach (var attribute in source.Attributes())
        {
            if (attribute.IsNamespaceDeclaration) continue;
            var name = attribute.Name;
            if (name.Namespace == Xaml)
            {
                if (name.LocalName is "Name" or "Key") target.Add(new XAttribute(name, attribute.Value));
                else if(name.LocalName=="DataType")
                {
                    var dataTypeValue=attribute.Value;
                    if(!dataTypeValue.Contains(':')&&ResolveType(Avalonia+dataTypeValue) is {Mxui:{ } mapped})dataTypeValue=mapped;
                    target.Add(new XAttribute(name,dataTypeValue));
                    // Ordinary model namespaces are preserved for build-time binding discovery.
                    foreach(var scope in source.AncestorsAndSelf().Reverse())foreach(var alias in scope.Attributes().Where(a=>a.IsNamespaceDeclaration&&a.Name.LocalName!="xmlns"&&a.Name.LocalName!="x"&&a.Value!=Avalonia.NamespaceName))target.SetAttributeValue(alias.Name,alias.Value);
                }
                continue;
            }
            if (name.NamespaceName.Length > 0 && name.Namespace != Avalonia) continue; // designer (d:, mc:) attributes
            var property = name.LocalName;
            // Shape dashes: Avalonia lengths are multiples of StrokeThickness, Mxui's are pixels.
            if (property is "StrokeDashArray" or "StrokeDashOffset" && inventory.HasProperty(mxType, property))
            {
                var thickness = (string?)source.Attribute("StrokeThickness") is { } t && double.TryParse(t, System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out var parsed) ? parsed : 1;
                var scaled = property == "StrokeDashArray" ? DrawingTranslator.ScaleDashes(attribute.Value, thickness)
                    : double.TryParse(attribute.Value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var offset)
                        ? (offset * thickness).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) : null;
                if (scaled is null) report.Dropped(file, source, property, "dash value not convertible");
                else { target.Add(new XAttribute(property, scaled)); report.Converted(); }
                continue;
            }
            // TabItem.IsSelected becomes the parent TabControl's SelectedIndex (see ConvertChildren).
            if (property == "IsSelected" && avaloniaType == "TabItem") { report.Converted(); continue; }
            // ColorSlider: Component1-3 are relative to ColorModel (Rgba: R/G/B, Hsva: H/S/V); Mxui names the channel.
            if (avaloniaType == "ColorSlider" && property is "ColorComponent" or "ColorModel")
            {
                if (property == "ColorComponent")
                {
                    var hsv = string.Equals((string?)source.Attribute("ColorModel"), "Hsva", StringComparison.OrdinalIgnoreCase);
                    var channel = attribute.Value.Trim() switch
                    {
                        "Alpha" => "Alpha", "Component1" => hsv ? "Hue" : "Red", "Component2" => hsv ? "Saturation" : "Green", "Component3" => hsv ? "Value" : "Blue", _ => null,
                    };
                    if (channel is null) report.Dropped(file, source, property, "unknown color component");
                    else { target.Add(new XAttribute("Component", channel)); report.Converted(); }
                }
                else report.Converted();
                continue;
            }
            // TextBlock.Padding moves to a wrapping border (see ConvertChildren).
            if (property == "Padding" && avaloniaType is "TextBlock" or "SelectableTextBlock" && mxType == "DrawingTextBlock") { report.Converted(); continue; }
            if (property == "Effect" && inventory.HasProperty(mxType, "Effects"))
            {
                if (EffectTranslator.FromString(attribute.Value) is { } chain) { target.Add(new XAttribute("Effects", chain)); report.Converted(); }
                else report.Dropped(file, source, property, "effect value not convertible");
                continue;
            }
            if (property == "Classes") { classes.AddRange(attribute.Value.Split(' ', StringSplitOptions.RemoveEmptyEntries)); continue; }
            // RenderOptions.BitmapBlendingMode (attached, any element) is the element's BlendMode.
            if (property == "RenderOptions.BitmapBlendingMode" && inventory.HasProperty(mxType, "BlendMode"))
            { target.Add(new XAttribute("BlendMode", attribute.Value.Trim() == "Unspecified" ? "SourceOver" : attribute.Value)); report.Converted(); continue; }
            // LayoutTransformControl: a transform string is the Transform matrix; transform objects (element form) stay LayoutTransform.
            if (property == "LayoutTransform" && mxType == "DrawingLayoutTransformControl") { target.Add(new XAttribute("Transform", attribute.Value)); report.Converted(); continue; }
            // Flyout / MenuFlyout: the flyout is its own presenter, so presenter classes are the flyout's classes.
            if (property == "FlyoutPresenterClasses" && mxType is "DrawingFlyout" or "DrawingMenuFlyout") { classes.AddRange(attribute.Value.Split(' ', StringSplitOptions.RemoveEmptyEntries)); report.Converted(); continue; }
            if (property == "Name") { target.Add(new XAttribute(Xaml + "Name", attribute.Value)); continue; }
            // PageTransition="{x:Null}" on a Carousel: switch without animation.
            if (property == "PageTransition" && mxType is "DrawingCarousel" or "DrawingTabControl" && attribute.Value.Replace(" ", "") == "{x:Null}") { target.Add(new XAttribute("TransitionDuration", "0:0:0")); report.Converted(); continue; }
            if (map.ClassProperties.Contains(property))
            {
                var trimmed = attribute.Value.Trim();
                if (ValidStyleClass().IsMatch(trimmed)) { classes.Add(trimmed.ToLowerInvariant()); continue; }
                report.Dropped(file, source, property, $"value '{trimmed}' is not a valid style class");
                continue;
            }
            // DisplayMemberBinding: an ItemTemplate showing the member as text (Mxui bindings are compiled, so the template
            // takes the item type from the binding's DataType or the element's x:DataType).
            // ValueMemberBinding (AutoCompleteBox): the same text ItemTemplate for display; the item text used for filtering and
            // the committed text is TextSelector, a delegate set in code (Mxui has no runtime binding evaluation).
            if (property == "ValueMemberBinding" && inventory.HasProperty(mxType, "TextSelector"))
            {
                var member = DisplayMemberBindingPattern().Match(attribute.Value);
                var itemType = (member.Success && member.Groups["type"].Success ? member.Groups["type"].Value : (string?)source.Attribute(Xaml + "DataType"))?.Split(':')[^1] ?? "ItemType";
                report.Drop(file, source, "ValueMemberBinding: set TextSelector = item => ((" + itemType + ")item!)." + (member.Success ? member.Groups["path"].Value : "Member") + " in code (filtering and committed text)");
                if (source.Attribute("DisplayMemberBinding") is not null) continue;
            }
            if (property is "DisplayMemberBinding" or "ValueMemberBinding" && inventory.HasProperty(mxType, "ItemTemplate"))
            {
                if (source.Attribute("ItemTemplate") is not null || source.Element(source.Name + ".ItemTemplate") is not null)
                { report.Dropped(file, source, property, "ItemTemplate is set and takes precedence"); continue; }
                var binding = DisplayMemberBindingPattern().Match(attribute.Value);
                if (!binding.Success) { report.Dropped(file, source, property, "only {Binding Path[, DataType=...]} converts"); continue; }
                var path = binding.Groups["path"].Value;
                var dataType = binding.Groups["type"].Success ? binding.Groups["type"].Value : (string?)source.Attribute(Xaml + "DataType");
                var template = new XElement(Mxui + "DataTemplate");
                if (dataType is not null) template.Add(new XAttribute(Xaml + "DataType", dataType));
                else report.Drop(file, source, "DisplayMemberBinding: add x:DataType (the item type) to the generated DataTemplate; Mxui bindings are compiled");
                template.Add(new XElement(Mxui + "DrawingTextBlock", new XAttribute("Text", "{Binding " + path + "}")));
                target.Add(new XElement(Mxui + (mxType + ".ItemTemplate"), template));
                report.Converted();
                continue;
            }
            var dot = property.IndexOf('.');
            if (dot > 0)
            {
                var owner = ResolveType(Avalonia + property[..dot]).Mxui;
                var attached = property[(dot + 1)..];
                // Attached in Avalonia but an ordinary property of the Mxui element: inheritable font settings and FlowDirection,
                // a text block's own TextDecorations, holding gestures, a popup's focus transfer,
                // and TextElement.Foreground on an element with its own Foreground (text block, templated control).
                if ((property[..dot] is "TextElement" && attached is "FontSize" or "FontFamily" or "FontWeight" or "FontStyle" or "FontStretch" or "FontFeatures" or "LetterSpacing" or "Foreground" ||
                    property[..dot] is "Visual" && attached is "FlowDirection" || property[..dot] is "Inline" && attached is "TextDecorations" ||
                    property[..dot] is "InputElement" && attached is "IsHoldingEnabled" or "IsHoldWithMouseEnabled" ||
                    property[..dot] is "Popup" && attached is "TakesFocusFromNativeControl" ||
                    property[..dot] is "TextInputOptions" && attached is "ContentType") &&
                    inventory.HasProperty(mxType, attached))
                {
                    if (ConvertValue(file, source, attribute.Value, property) is { } fontValue) { target.Add(new XAttribute(attached, fontValue)); report.Converted(); }
                    continue;
                }
                // Inheritable text settings on any other element: DrawingTextElement (descendant text blocks inherit them).
                if (property[..dot] is "TextElement" && attached is "Foreground" ||
                    property[..dot] is "TextBlock" && attached is "TextWrapping" or "TextTrimming" or "TextAlignment" or "MaxLines" or "LineHeight" or "LineSpacing" or "BaselineOffset")
                {
                    if (ConvertValue(file, source, attribute.Value, property) is { } ambientValue)
                    {
                        var key = attached switch { "TextWrapping" => "Wrapping", "TextTrimming" => "Trimming", _ => attached };
                        if (map.ValueRewrites.GetValueOrDefault(key)?.GetValueOrDefault(ambientValue) is { } rewritten) ambientValue = rewritten;
                        target.Add(new XAttribute("DrawingTextElement." + attached, ambientValue)); report.Converted();
                    }
                    continue;
                }
                // Standard KeyboardNavigation: TabNavigation is the DrawingKeyboardNavigation attached setting; IsTabStop and
                // TabIndex are every drawing element's own properties.
                if (property[..dot] is "KeyboardNavigation")
                {
                    var navigationName = attached == "TabNavigation" ? "DrawingKeyboardNavigation.TabNavigation" : attached is "IsTabStop" or "TabIndex" ? attached : null;
                    if (navigationName is null) { report.Dropped(file, source, property, "attached property has no Mxui counterpart"); continue; }
                    if (ConvertValue(file, source, attribute.Value, property) is { } navigationValue) { target.Add(new XAttribute(navigationName, navigationValue)); report.Converted(); }
                    continue;
                }
                // Standard RenderOptions.BitmapInterpolationMode: the inherited DrawingRenderOptions setting (ImageSampling).
                // Standard container query containers: DrawingContainer.Name / Sizing.
                if (property[..dot] is "Container" && attached is "Name" or "Sizing")
                {
                    if (ConvertValue(file, source, attribute.Value, property) is { } containerValue) { target.Add(new XAttribute("DrawingContainer." + attached, containerValue)); report.Converted(); }
                    continue;
                }
                // Standard TextSearch.Text / NotificationCard.CloseOnClick; TextSearch.TextBinding needs runtime evaluation (code: TextSelector).
                if (property[..dot] is "TextSearch" && attached == "Text" || property[..dot] is "NotificationCard" && attached == "CloseOnClick")
                {
                    var searchOwner = attached == "Text" ? "DrawingItemTextSearch" : "DrawingNotificationCard";
                    if (ConvertValue(file, source, attribute.Value, property) is { } searchValue) { target.Add(new XAttribute(searchOwner + "." + attached, searchValue)); report.Converted(); }
                    continue;
                }
                if (property[..dot] is "TextSearch" && attached == "TextBinding")
                { report.Dropped(file, source, property, "set the control's TextSelector in code (compiled item text, no runtime binding)"); continue; }
                // Standard window decoration roles: DrawingWindow.ChromeRole / CaptionButton / InputRole on the element.
                if (property[..dot] is "WindowDecorationProperties" && attached == "ElementRole" || property[..dot] is "Win32Properties" && attached == "NonClientHitTestResult")
                {
                    var (roleName, roleValue) = attribute.Value.Trim() switch
                    {
                        "TitleBar" or "Caption" => ("ChromeRole", "Drag"),
                        "None" or "User" or "DecorationsElement" or "Client" => ("ChromeRole", "Client"),
                        "ResizeN" or "Top" => ("ChromeRole", "Top"), "ResizeS" or "Bottom" => ("ChromeRole", "Bottom"),
                        "ResizeE" or "Right" => ("ChromeRole", "Right"), "ResizeW" or "Left" => ("ChromeRole", "Left"),
                        "ResizeNE" or "TopRight" => ("ChromeRole", "TopRight"), "ResizeNW" or "TopLeft" => ("ChromeRole", "TopLeft"),
                        "ResizeSE" or "BottomRight" => ("ChromeRole", "BottomRight"), "ResizeSW" or "BottomLeft" => ("ChromeRole", "BottomLeft"),
                        "CloseButton" or "Close" => ("CaptionButton", "Close"), "MinimizeButton" or "MinButton" => ("CaptionButton", "Minimize"),
                        "MaximizeButton" or "MaxButton" => ("CaptionButton", "Maximize"), "Nowhere" => ("InputRole", "Exclude"),
                        _ => (null, null)
                    };
                    if (roleName is null) { report.Dropped(file, source, property, "no Mxui window chrome role for " + attribute.Value); continue; }
                    target.Add(new XAttribute("DrawingWindow." + roleName, roleValue!)); report.Converted();
                    continue;
                }
                // Window / application level platform settings are set in code on the Mxui window or application.
                if (property[..dot] is "Win32Properties" && attached == "WindowCornerPreference" || property[..dot] is "WaylandProperties" && attached == "AppId" ||
                    property[..dot] is "NativeDock" && attached == "Menu" || property[..dot] is "X11Properties" && attached == "NetWmWindowType")
                {
                    report.Dropped(file, source, property, attached switch { "WindowCornerPreference" => "set Window.CornerPreference where the window is created",
                        "AppId" => "set Window.AppId where the window is created", "NetWmWindowType" => "set Window.NetWmWindowType where the window is created",
                        _ => "set MxuiApplication.DockMenu in the application" });
                    continue;
                }
                // Standard DragDrop.AllowDrop: DrawingDragDrop.AllowDrop (the drop itself is a DropCommand in the view model).
                if (property[..dot] is "DragDrop" && attached == "AllowDrop" || property[..dot] is "InputMethod" && attached == "IsInputMethodEnabled")
                {
                    if (ConvertValue(file, source, attribute.Value, property) is { } dropValue) { target.Add(new XAttribute((attached == "AllowDrop" ? "DrawingDragDrop." : "DrawingInputMethod.") + attached, dropValue)); report.Converted(); }
                    continue;
                }
                // Standard HotKeyManager.HotKey: DrawingHotKeyManager.HotKey (a button clicks, a command source executes).
                if (property[..dot] is "HotKeyManager" && attached == "HotKey")
                {
                    if (ConvertValue(file, source, attribute.Value, property) is { } hotKeyValue) { target.Add(new XAttribute("DrawingHotKeyManager.HotKey", hotKeyValue)); report.Converted(); }
                    continue;
                }
                // Standard XYFocus navigation modes and strategies: DrawingXYFocus (element targets need code: XYFocus.Left etc.).
                if (property[..dot] is "XYFocus" && attached is "IsFocusEngagementEnabled" or "IsFocusEngaged" or "NavigationModes" or "LeftNavigationStrategy" or "RightNavigationStrategy" or "UpNavigationStrategy" or "DownNavigationStrategy")
                {
                    if (ConvertValue(file, source, attribute.Value, property) is { } xyValue) { target.Add(new XAttribute("DrawingXYFocus." + attached, xyValue)); report.Converted(); }
                    continue;
                }
                // Standard AutomationProperties AccessibilityView / LiveSetting / IsOffscreenBehavior: DrawingAutomation settings.
                if (property[..dot] is "AutomationProperties" && attached is "AccessibilityView" or "LiveSetting" or "IsOffscreenBehavior" or "Name" or "HelpText" or "AutomationId" or
                    "AcceleratorKey" or "AccessKey" or "ItemStatus" or "ItemType" or "ClassNameOverride" or "HeadingLevel" or "LandmarkType" or "ControlTypeOverride" or
                    "IsControlElementOverride" or "IsColumnHeader" or "IsRowHeader" or "IsRequiredForForm" or "PositionInSet" or "SizeOfSet")
                {
                    if (ConvertValue(file, source, attribute.Value, property) is { } automationValue) { target.Add(new XAttribute("DrawingAutomation." + attached, automationValue)); report.Converted(); }
                    continue;
                }
                // Standard RenderOptions.EdgeMode and TextOptions: inherited DrawingRenderOptions settings with the same member names.
                if (property[..dot] is "RenderOptions" && attached is "EdgeMode" || property[..dot] is "TextOptions" or "RenderOptions" && attached is "TextRenderingMode" or "TextHintingMode" or "BaselinePixelAlignment")
                {
                    if (ConvertValue(file, source, attribute.Value, property) is { } edgeValue) { target.Add(new XAttribute("DrawingRenderOptions." + attached, edgeValue)); report.Converted(); }
                    continue;
                }
                if (property[..dot] is "RenderOptions" && attached == "BitmapInterpolationMode")
                {
                    var sampling = attribute.Value.Trim() switch { "None" => "Nearest", "LowQuality" or "MediumQuality" => "Linear", "HighQuality" => "HighQuality", _ => null };
                    if (sampling is null) { if (attribute.Value.Trim() != "Unspecified") report.Dropped(file, source, property, "unknown interpolation mode"); continue; }
                    target.Add(new XAttribute("DrawingRenderOptions.BitmapInterpolationMode", sampling)); report.Converted();
                    continue;
                }
                // TopLevel system-bar settings on content: DrawingWindow (the scene forwards them to its window).
                if (property[..dot] is "TopLevel" && attached is "SystemBarColor" or "AutoSafeAreaPadding")
                {
                    if (ConvertValue(file, source, attribute.Value, property) is { } barValue) { target.Add(new XAttribute("DrawingWindow." + attached, barValue)); report.Converted(); }
                    continue;
                }
                // ToolTip settings on the element: DrawingToolTip.TipPlacement / TipHorizontalOffset / TipVerticalOffset /
                // TipIsOpen / TipShouldUseOverlayLayer / TipCustomPopupPlacementCallback.
                if (property[..dot] is "ToolTip" && attached is "Placement" or "HorizontalOffset" or "VerticalOffset" or "IsOpen" or "ShouldUseOverlayLayer" or "CustomPopupPlacementCallback")
                {
                    if (attached == "Placement")
                    {
                        var placement = attribute.Value.Trim() switch
                        {
                            "Top" or "Bottom" or "Left" or "Right" => attribute.Value.Trim(),
                            "TopEdgeAlignedLeft" => "TopLeft", "TopEdgeAlignedRight" => "TopRight", "BottomEdgeAlignedLeft" => "BottomLeft",
                            "BottomEdgeAlignedRight" => "BottomRight", "LeftEdgeAlignedTop" => "LeftTop", "LeftEdgeAlignedBottom" => "LeftBottom",
                            "RightEdgeAlignedTop" => "RightTop", "RightEdgeAlignedBottom" => "RightBottom", _ => null,
                        };
                        if (placement is null) report.Dropped(file, source, property, "placement has no tooltip counterpart (Pointer / Center / custom)");
                        else { target.Add(new XAttribute(owner + ".TipPlacement", placement)); report.Converted(); }
                        continue;
                    }
                    attached = "Tip" + attached;
                }
                // ScrollViewer settings: the control's own property when it has one (DataGrid), else the attached setting that
                // configures the ScrollViewer in the control's template.
                if (property[..dot] is "ScrollViewer")
                {
                    if (attached == "AllowAutoHide") attached = "AutoHideScrollBars";
                    if (attached == "IsScrollInertiaEnabled") attached = "IsInertiaEnabled";
                    if (inventory.HasProperty(mxType, attached))
                    {
                        if (ConvertValue(file, source, attribute.Value, property) is { } ownValue) { target.Add(new XAttribute(attached, ownValue)); report.Converted(); }
                        continue;
                    }
                }
                if (owner is null || !inventory.HasAttachedProperty(attached)) { report.Dropped(file, source, property, "attached property has no Mxui counterpart"); continue; }
                if (ConvertValue(file, source, attribute.Value, property) is { } attachedValue) { target.Add(new XAttribute(owner + "." + attached, attachedValue)); report.Converted(); }
                continue;
            }
            // Brush colours are constructor data on the immutable Mxui brushes (not writable properties); the compiler takes them on
            // the element.
            if (mxType == "SolidColorBrush" && property == "Color" || mxType == "GradientStop" && property is "Color" or "Offset")
            {
                if (ConvertValue(file, source, attribute.Value, property) is { } brushValue) { target.Add(new XAttribute(property, brushValue)); report.Converted(); }
                continue;
            }
            // Gradient geometry is constructor data on the immutable Mxui brushes (not listed as properties): relative
            // points / radii ("25%,0%", "50%") become fractions; absolute coordinates have no Mxui form and are reported.
            if (mxType is "LinearGradientBrush" or "RadialGradientBrush" && property is "StartPoint" or "EndPoint" or "Center" or "GradientOrigin" or "RadiusX" or "RadiusY")
            {
                var parts = attribute.Value.Split(',').Select(part => part.Trim()).ToArray();
                if (parts.Length != (property.StartsWith("Radius", StringComparison.Ordinal) ? 1 : 2) || parts.Any(part => !part.EndsWith('%') ||
                    !double.TryParse(part[..^1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out _)))
                { report.Dropped(file, source, property, "absolute gradient coordinates have no Mxui form (use relative %)"); continue; }
                var fractions = parts.Select(part => (double.Parse(part[..^1], System.Globalization.CultureInfo.InvariantCulture) / 100).ToString("R", System.Globalization.CultureInfo.InvariantCulture));
                target.Add(new XAttribute(property == "GradientOrigin" ? "Origin" : property, string.Join(",", fractions))); report.Converted();
                continue;
            }
            // Standard PlacementMode on popups: plain sides are centred on the target (anchor + gravity), edge-aligned values
            // pick the corner pair, AnchorAndGravity uses the explicit anchor/gravity, Custom is the placement callback.
            if (property == "Placement" && inventory.HasProperty(mxType, "PlacementAnchorEdge"))
            {
                (string Placement, string? Edge, string? Gravity)? placement = attribute.Value.Trim() switch
                {
                    "Pointer" => ("Pointer", null, null), "Center" => ("Center", null, null), "AnchorAndGravity" => ("Relative", null, null),
                    "Bottom" => ("Bottom", "Bottom", "Bottom"), "Top" => ("Top", "Top", "Top"), "Left" => ("Left", "Left", "Left"), "Right" => ("Right", "Right", "Right"),
                    "TopEdgeAlignedLeft" => ("Top", null, null), "TopEdgeAlignedRight" => ("Top", "TopRight", "TopLeft"),
                    "BottomEdgeAlignedLeft" => ("Bottom", null, null), "BottomEdgeAlignedRight" => ("Bottom", "BottomRight", "BottomLeft"),
                    "LeftEdgeAlignedTop" => ("Left", null, null), "LeftEdgeAlignedBottom" => ("Left", "BottomLeft", "TopLeft"),
                    "RightEdgeAlignedTop" => ("Right", null, null), "RightEdgeAlignedBottom" => ("Right", "BottomRight", "TopRight"),
                    _ => null
                };
                if (placement is not { } mapped) { report.Dropped(file, source, property, attribute.Value == "Custom" ? "Custom placement is the CustomPopupPlacementCallback" : "unknown placement " + attribute.Value); continue; }
                target.SetAttributeValue("Placement", mapped.Placement);
                if (mapped.Edge is { } edge && source.Attribute("PlacementAnchor") is null) target.SetAttributeValue("PlacementAnchorEdge", edge);
                if (mapped.Gravity is { } gravity && source.Attribute("PlacementGravity") is null) target.SetAttributeValue("PlacementGravity", gravity);
                report.Converted();
                continue;
            }
            // A Window page's SizeToContent: the converted root forwards it to its hosting window.
            if (source.Name.LocalName is "Window" && property is "SizeToContent")
            {
                if (ConvertValue(file, source, attribute.Value, property) is { } sizeValue) { target.Add(new XAttribute("DrawingWindow.SizeToContent", sizeValue)); report.Converted(); }
                continue;
            }
            if (mxType is "GradientStop" && property is "Offset" or "Color")
            {
                if (ConvertValue(file, source, attribute.Value, property) is { } stopValue) { target.Add(new XAttribute(property, stopValue)); report.Converted(); }
                continue;
            }
            // Unqualified attached ScrollViewer settings on ScrollViewer itself (e.g. HorizontalScrollBarVisibility="Disabled").
            if (mxType == "DrawingScrollViewer")
            {
                var scrollProperty = property switch
                {
                    "AllowAutoHide" => "AutoHideScrollBars",
                    "IsScrollInertiaEnabled" => "IsInertiaEnabled",
                    _ => property
                };
                if (!inventory.HasProperty(mxType, scrollProperty) && inventory.HasAttachedProperty(scrollProperty))
                {
                    if (ConvertValue(file, source, attribute.Value, property) is { } scrollValue)
                    {
                        target.Add(new XAttribute("DrawingScrollViewer." + scrollProperty, scrollValue));
                        report.Converted();
                    }
                    continue;
                }
            }
            var mxProperty = seed.Properties.GetValueOrDefault(avaloniaType + "." + property) ?? seed.Properties.GetValueOrDefault("*." + property) ??
                (map.PropertyRenames.GetValueOrDefault(mxType)?.GetValueOrDefault(property) is [var renamed] ? renamed : null) ??
                (isLibrary && !inventory.HasProperty(mxType, property) ? seed.Properties.GetValueOrDefault(CanonicalAvaloniaType(mxType) + "." + property) : null) ??
                property;
            if (!inventory.HasProperty(mxType, mxProperty)) { report.Dropped(file, source, property, $"no Mxui property {mxType}.{mxProperty}"); continue; }
            if (ConvertValue(file, source, attribute.Value, property) is not { } value) continue;
            if (map.ValueRewrites.GetValueOrDefault(mxProperty)?.GetValueOrDefault(value) is { } rewrite) value = rewrite;
            else if (EnumMemberRename(mxType, mxProperty, value) is { } member) value = member;
            target.Add(new XAttribute(mxProperty, value));
            report.Converted();
        }
        if (classes.Count > 0) target.Add(new XAttribute("Classes", string.Join(' ', classes.Distinct())));
    }

    private static string CanonicalAvaloniaType(string mxType) => mxType switch
    {
        "DrawingSwitch" => "ToggleSwitch",
        "DrawingImageView" => "Image",
        "DrawingPathShape" => "Path",
        "DrawingStack" => "StackPanel",
        _ when mxType.StartsWith("Drawing", StringComparison.Ordinal) => mxType["Drawing".Length..],
        _ => mxType
    };

    [GeneratedRegex(@"^\{\s*(?<prefix>\w+):(?<ext>\w+)\s+(?<key>[\w.]+)\s*\}$")]
    private static partial Regex TokenReference();

    private EnumMemberRenamer? _enumMembers;
    /// <summary>Seed enumMembers for the value type of <paramref name="mxProperty"/> (see <see cref="EnumMemberRenamer"/>).</summary>
    private string? EnumMemberRename(string mxType, string mxProperty, string value)
        => (_enumMembers ??= new EnumMemberRenamer(seed, inventory)).Rename(mxType, mxProperty, value);
    // {Binding Name} / {Binding Path=Name, DataType=vm:Item} / {CompiledBinding Name, x:DataType={x:Type vm:Item}}
    [GeneratedRegex(@"^\{\s*(?:Binding|CompiledBinding)\s+(?:Path=)?(?<path>[\w.\[\]]+)(?:\s*,\s*(?:x:)?DataType=(?:\{x:Type\s+)?(?<type>[\w:.]+)\}?)?\s*\}$")]
    private static partial Regex DisplayMemberBindingPattern();
    [GeneratedRegex(@"^\{\s*(?<ext>[\w:]+)")]
    private static partial Regex Extension();

    [GeneratedRegex(@"^[A-Za-z_][A-Za-z0-9_-]*$")]
    private static partial Regex ValidStyleClass();
    [GeneratedRegex(@"#(?<name>[A-Za-z_][A-Za-z0-9_]*)\.(?<prop>[A-Za-z_][A-Za-z0-9_]*)")]
    private static partial Regex NamedElementBindingPath();

    private string? ConvertValue(string file, XElement element, string value, string property)
    {
        if (property == "Source" && (value.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || value.StartsWith("https://", StringComparison.OrdinalIgnoreCase)))
        {
            report.Dropped(file, element, property, "remote image URL is not supported in XAML (use asset: or file:)");
            return null;
        }
        var token = TokenReference().Match(value);
        if (token.Success && map.TokenExtensions.TryGetValue(token.Groups["ext"].Value, out var tokenPrefix))
        {
            var key = tokenPrefix + token.Groups["key"].Value;
            if (!map.Tokens.TryGetValue(key, out var resolved)) { report.Dropped(file, element, property, $"token {key} not resolved"); return null; }
            report.Token(key, resolved);
            return resolved.IsBrush ? "{DynamicResource " + map.BrushKeyPrefix + key + "}" : resolved.Value;
        }
        // {ResolveByName name}: an element reference, written {Binding ElementName=name} in Mxui.
        if (ResolveByName().Match(value) is { Success: true } byName) { report.Converted(); return "{Binding ElementName=" + byName.Groups[1].Value + "}"; }
        if (Extension().Match(value) is { Success: true } extension && !value.StartsWith("{}", StringComparison.Ordinal) &&
            extension.Groups["ext"].Value is not ("Binding" or "CompiledBinding" or "StaticResource" or "DynamicResource" or "x:Null" or "x:Static" or "TemplateBinding" or "RelativeSource" or "OnPlatform" or "OnFormFactor"))
        { report.Dropped(file, element, property, "markup extension " + extension.Groups["ext"].Value); return null; }
        return value.StartsWith('{') ? RewriteBindingExtras(element, RewriteTypeReferences(file, element, RewriteValidationPaths(value))) : value;
    }

    private string RewriteBindingExtras(XElement element, string value)
    {
        // Strip XAML {} escape prefix inside Binding StringFormat (Mxui expects raw C# string.Format text).
        value = value.Replace("StringFormat='{}", "StringFormat='", StringComparison.Ordinal)
                     .Replace("StringFormat=\"{}", "StringFormat=\"", StringComparison.Ordinal);

        // Apply library propertyRenames to #ElementName.Property bindings in the same document.
        if (value.Contains('#', StringComparison.Ordinal) && element.Document?.Root is { } docRoot)
        {
            value = NamedElementBindingPath().Replace(value, match =>
            {
                var targetName = match.Groups["name"].Value;
                var prop = match.Groups["prop"].Value;
                var named = docRoot.DescendantsAndSelf().FirstOrDefault(e =>
                    string.Equals((string?)e.Attribute(Xaml + "Name") ?? (string?)e.Attribute("Name"), targetName, StringComparison.Ordinal));
                if (named is null) return match.Value;
                var (mxType, _, _) = ResolveType(named.Name);
                if (mxType is not null && map.PropertyRenames.TryGetValue(mxType, out var renames) &&
                    renames.TryGetValue(prop, out var mapped) && mapped.Length > 0)
                    return "#" + targetName + "." + mapped[0];
                return match.Value;
            });
        }
        return value;
    }

    /// <summary>Binding paths to the attached validation state ((DataValidationErrors.HasErrors) / .Errors) become the
    /// validation members every Mxui element has (HasValidationErrors / ValidationErrors).</summary>
    private static string RewriteValidationPaths(string value) => value
        .Replace("(DataValidationErrors.HasErrors)", "HasValidationErrors", StringComparison.Ordinal)
        .Replace("(DataValidationErrors.Errors)", "ValidationErrors", StringComparison.Ordinal);

    // Avalonia bases that are not bases in Mxui (e.g. ListBox / ComboBox / TabControl / Menu / TreeView do not derive from
    // DrawingItemsControl): an ancestor lookup by such a type finds only the Mxui type itself.
    /// <summary>The n-th enclosing source element (or ControlTemplate target) of Avalonia type <paramref name="type"/> or a
    /// type deriving from it, as Avalonia's ancestor lookup would find it; null when the source does not show it (e.g. a
    /// keyed template in resources).</summary>
    private string? EnclosingAncestor(XElement element, string type, int level)
    {
        foreach (var ancestor in element.Ancestors())
        {
            if (ancestor.Name.Namespace != Avalonia || ancestor.Name.LocalName.Contains('.')) continue;
            var candidate = ancestor.Name.LocalName == "ControlTemplate"
                ? ((string?)ancestor.Attribute("TargetType"))?.Replace("{x:Type", "").Trim(' ', '}') : ancestor.Name.LocalName;
            if (candidate is null || candidate.Contains(':') || !inventory.AvaloniaDerives(candidate, type)) continue;
            if (--level == 0) return candidate;
        }
        return null;
    }
    // AncestorLevel=n in the binding, or $parent[Type;n].
    private static int AncestorLevel(string value, Match reference)
    {
        var level = reference.Value.StartsWith("$parent", StringComparison.Ordinal)
            ? Regex.Match(value[(reference.Index + reference.Length)..], @"^;\s*(\d+)")
            : Regex.Match(value, @"AncestorLevel\s*=\s*(\d+)");
        return level.Success && int.TryParse(level.Groups[1].Value, out var n) && n > 0 ? n : 1;
    }

    /// <summary>Avalonia control type names inside markup - AncestorType=X, $parent[X] / $parent[X;n], {x:Type X} - become
    /// the Mxui type names (prefixed and unknown names, e.g. view-model types, stay).</summary>
    private string RewriteTypeReferences(string file, XElement element, string value) =>
        TypeReference().Replace(value, match =>
        {
            var name = match.Groups["type"].Value;
            if (name.Contains(':') || ResolveType(Avalonia + name) is not { Mxui: { } mapped } || mapped == name) return match.Value;
            var group = match.Groups["type"];
            // Avalonia controls deriving from this type whose Mxui types are outside its Mxui hierarchy (e.g. ItemsControl:
            // ListBox, ComboBox, TabControl) are not found by a Mxui ancestor lookup or type test for the mapped type.
            if (ExpandIs(element, name) is { Count: > 1 } outside)
            {
                // An ancestor lookup takes the enclosing control of that kind in the source (a ControlTemplate counts as its
                // TargetType), so the binding finds the same element as in Avalonia.
                var ancestor = match.Value.StartsWith("AncestorType", StringComparison.Ordinal) || match.Value.StartsWith("$parent", StringComparison.Ordinal);
                if (ancestor && EnclosingAncestor(element, name, AncestorLevel(value, match)) is { } enclosing && ResolveType(Avalonia + enclosing).Mxui is { } concrete)
                {
                    if (concrete != mapped) report.Adjusted(file, name, $"ancestor type {mapped} -> {concrete} (the enclosing {enclosing})");
                    mapped = concrete;
                }
                else report.Drop(file, element, $"{name} in a type reference: Mxui {string.Join(", ", outside.Skip(1))} do not derive from {mapped}; " +
                    "use the concrete control type");
            }
            return match.Value[..(group.Index - match.Index)] + mapped + match.Value[(group.Index - match.Index + group.Length)..];
        });

    [GeneratedRegex(@"(?:AncestorType\s*=\s*(?:\{x:Type\s+)?|\$parent\[|\{x:Type\s+)(?<type>[A-Za-z_][\w:.]*)")]
    private static partial Regex TypeReference();
}

/// <summary>The Avalonia â Mxui type and property decisions in Data/mapping.seed.json.</summary>
internal sealed class MappingSeed
{
    public Dictionary<string, string> Types { get; } = new(StringComparer.Ordinal);
    public Dictionary<string, string> Properties { get; } = new(StringComparer.Ordinal);
    public Dictionary<string, Dictionary<string, string>> ValueRewrites { get; } = new(StringComparer.Ordinal);
    /// <summary>Avalonia enum name â Mxui enum name (seed valueTypes).</summary>
    public Dictionary<string, string> ValueTypes { get; } = new(StringComparer.Ordinal);
    /// <summary>Avalonia enum name â member renames (seed enumMembers).</summary>
    public Dictionary<string, Dictionary<string, string>> EnumMembers { get; } = new(StringComparer.Ordinal);
    /// <summary>"Type.PART_Name" â template part rule (seed templateParts).</summary>
    public Dictionary<string, (string Kind, string? Into, string? Note, string? Element)> TemplateParts { get; } = new(StringComparer.Ordinal);
    /// <summary>"MxuiType.Property" → value written on converted page elements that do not set it (seed sourceDefaults): Avalonia
    /// defaults that change behaviour or layout where Mxui's default differs.</summary>
    public Dictionary<string, string> SourceDefaults { get; } = new(StringComparer.Ordinal);
    /// <summary>"AvaloniaType:pseudo" -> how Mxui expresses the state (seed pseudoClassRenames).</summary>
    public Dictionary<string, string> PseudoClassRenames { get; } = new(StringComparer.Ordinal);

    public static MappingSeed Load(string path)
    {
        var seed = new MappingSeed();
        if (!File.Exists(path)) return seed;
        var root = JsonNode.Parse(File.ReadAllText(path), documentOptions: new() { CommentHandling = System.Text.Json.JsonCommentHandling.Skip, AllowTrailingCommas = true })!.AsObject();
        foreach (var (key, value) in root["types"] as JsonObject ?? []) seed.Types[key] = (string)value!;
        foreach (var (key, value) in root["properties"] as JsonObject ?? []) seed.Properties[key] = (string)value!;
        foreach (var (key, value) in root["valueRewrites"] as JsonObject ?? [])
            seed.ValueRewrites[key] = value!.AsObject().ToDictionary(pair => pair.Key, pair => (string)pair.Value!, StringComparer.Ordinal);
        foreach (var (key, value) in root["valueTypes"] as JsonObject ?? []) seed.ValueTypes[key] = (string)value!;
        foreach (var (key, value) in root["enumMembers"] as JsonObject ?? [])
            seed.EnumMembers[key] = value!.AsObject().ToDictionary(pair => pair.Key, pair => (string)pair.Value!, StringComparer.Ordinal);
        foreach (var (key, value) in root["templateParts"] as JsonObject ?? [])
            seed.TemplateParts[key] = ((string?)value?["kind"] ?? "", (string?)value?["into"], (string?)value?["note"], (string?)value?["element"]);
        foreach (var (key, value) in root["sourceDefaults"] as JsonObject ?? []) seed.SourceDefaults[key] = (string)value!;
        foreach (var (key, value) in root["pseudoClassRenames"] as JsonObject ?? []) seed.PseudoClassRenames[key] = (string)value!;
        return seed;
    }
}

internal sealed partial class PageConverter
{
    /// <summary>Mxui compiles control templates as keyed resources (with TargetType). An inline &lt;X.Template&gt;&lt;ControlTemplate&gt;
    /// on a page element moves into the page root's Resources under a generated key and the element references it.
    /// Templates inside styles, themes and other templates keep their place (the theme compiler handles them).</summary>
    private static void HoistInlineTemplates(XElement root)
    {
        var counter = 0;
        XElement? resources = null;
        foreach (var property in root.Descendants().Where(e => e.Name.LocalName.EndsWith(".Template", StringComparison.Ordinal)).ToList())
        {
            if (property.Elements().ToArray() is not [var template] || template.Name.LocalName != "ControlTemplate") continue;
            if (property.Ancestors().Any(a => a.Name.LocalName is "ControlTemplate" or "DataTemplate" or "ControlTheme" or "Style" or "Setter" or "ResourceDictionary" ||
                a.Name.LocalName.EndsWith(".Resources", StringComparison.Ordinal))) continue;
            var owner = property.Parent!;
            var key = "ConvertedTemplate" + ++counter;
            template.Remove();
            template.SetAttributeValue(Xaml + "Key", key);
            if (template.Attribute("TargetType") is null) template.SetAttributeValue("TargetType", owner.Name.LocalName);
            if (resources is null)
            {
                var name = root.Name.Namespace + (root.Name.LocalName + ".Resources");
                resources = root.Element(name) ?? new XElement(name);
                if (resources.Parent is null) root.AddFirst(resources);
            }
            (resources.Element(resources.Name.Namespace + "ResourceDictionary") ?? resources).Add(template);
            property.Remove();
            owner.SetAttributeValue("Template", "{StaticResource " + key + "}");
        }
    }

    /// <summary>The standard RenderTransformOrigin default is the element center; Mxui's is the top-left corner. Elements
    /// that set a render transform without an origin get "50%,50%" so rotations and scales keep their pivot.</summary>
    private static void ApplyRenderTransformOrigin(XElement root)
    {
        foreach (var element in root.DescendantsAndSelf().ToList())
        {
            if (element.Attribute("RenderTransformOrigin") is not null || element.Name.LocalName.Contains('.')) continue;
            var transformed = element.Attribute("RenderTransform") is not null || element.Attribute("RenderTransformSource") is not null ||
                element.Elements().Any(child => child.Name.LocalName.EndsWith(".RenderTransform", StringComparison.Ordinal) ||
                    child.Name.LocalName.EndsWith(".RenderTransformSource", StringComparison.Ordinal));
            if (transformed) element.SetAttributeValue("RenderTransformOrigin", "50%,50%");
        }
    }
}
