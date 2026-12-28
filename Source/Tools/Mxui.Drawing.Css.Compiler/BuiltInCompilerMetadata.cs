using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace MicroSugar.Mxui.Drawing.Css.Compiler;

/// <summary>Versioned, build-only metadata; never loads runtime control assemblies.</summary>
public static class BuiltInCompilerMetadata
{
    public const int Version = 1;
    public static JsonDocument Merge(string? extensions = null, IEnumerable<string>? metadataIndexes = null, JsonObject? discovered = null)
    {
        var user = extensions is null ? new JsonObject() : JsonNode.Parse(extensions) as JsonObject
            ?? throw new FormatException("Compiler symbols must be a JSON object.");
        var enabled = true;
        if (user.TryGetPropertyValue("useBuiltInSymbols", out var option))
        {
            if (option is not JsonValue flag || !flag.TryGetValue<bool>(out enabled))
                throw new FormatException("useBuiltInSymbols must be a Boolean.");
        }
        var result = enabled ? Create() : new JsonObject { ["types"] = new JsonObject(), ["properties"] = new JsonObject() };
        if (discovered is not null)
            foreach (var entry in discovered)
            {
                if (entry.Value is JsonObject additions)
                {
                    if (result[entry.Key] is not JsonObject table) result[entry.Key] = table = new JsonObject();
                    foreach (var addition in additions)
                        if (!table.ContainsKey(addition.Key)) table[addition.Key] = addition.Value?.DeepClone();
                        else if (entry.Key == "properties" && MxuiCompilerMetadata.TryCombineOwners(table[addition.Key], addition.Value, out var combined))
                            table[addition.Key] = combined;
                        else if (entry.Key == "properties" && table[addition.Key] is JsonObject ownedBuiltin && addition.Value is JsonObject ownedDiscovered &&
                            ownedBuiltin["owners"] is JsonObject builtinOwners && ownedDiscovered["owners"] is JsonObject discoveredOwners &&
                            ownedBuiltin["kind"]?.GetValue<string>() == ownedDiscovered["kind"]?.GetValue<string>())
                        {
                            // Inherited static field aliases may differ (Derived.ForegroundProperty vs its declaring base).
                            // Keep built-in contracts intact while admitting verified, previously unknown owners.
                            foreach (var owner in discoveredOwners)
                                if (!builtinOwners.ContainsKey(owner.Key))
                                {
                                    builtinOwners[owner.Key] = owner.Value?.DeepClone();
                                    if (ownedDiscovered["ownerKinds"] is JsonObject discoveredKinds)
                                    {
                                        if (ownedBuiltin["ownerKinds"] is not JsonObject kinds) ownedBuiltin["ownerKinds"] = kinds = new JsonObject();
                                        kinds[owner.Key] = discoveredKinds[owner.Key]?.DeepClone();
                                    }
                                    if (ownedDiscovered["ownerNullable"] is JsonObject discoveredOptional)
                                    {
                                        if (ownedBuiltin["ownerNullable"] is not JsonObject nullableOwners)
                                            ownedBuiltin["ownerNullable"] = nullableOwners = new JsonObject();
                                        nullableOwners[owner.Key] = discoveredOptional[owner.Key]?.DeepClone()
                                            ?? JsonValue.Create(ownedDiscovered["nullable"]?.GetValue<bool>() ?? false);
                                    }
                                    if (ownedDiscovered["ownerKeywords"]?[owner.Key] is { } discoveredKeywords)
                                    {
                                        if (ownedBuiltin["ownerKeywords"] is not JsonObject keywordOwners) ownedBuiltin["ownerKeywords"] = keywordOwners = new JsonObject();
                                        keywordOwners[owner.Key] = discoveredKeywords.DeepClone();
                                    }
                                }
                        }
                        else if (entry.Key == "properties" && table[addition.Key] is JsonObject standard && addition.Value is JsonObject discoveredProperty &&
                            standard["owners"] is null && discoveredProperty["owners"] is JsonObject)
                        {
                            // Discovery records each owner's CLR kind. A new Object-valued
                            // property must not hide existing String-valued owners of the same name.
                            standard["owners"] = discoveredProperty["owners"]?.DeepClone();
                            standard["ownerKinds"] = discoveredProperty["ownerKinds"]?.DeepClone();
                            if (discoveredProperty["ownerReadOnly"] is JsonObject readOnlyOwners)
                                standard["ownerReadOnly"] = readOnlyOwners.DeepClone();
                            if (discoveredProperty["ownerNullable"] is JsonObject optionalOwners)
                                standard["ownerNullable"] = optionalOwners.DeepClone();
                            if (discoveredProperty["ownerKeywords"] is JsonObject keywordDeclarations)
                                standard["ownerKeywords"] = keywordDeclarations.DeepClone();
                        }
                        else if (entry.Key == "nativeObjects" && table[addition.Key] is JsonObject nativeBuiltin && addition.Value is JsonObject nativeDiscovered &&
                            nativeBuiltin["type"]?.GetValue<string>() == nativeDiscovered["type"]?.GetValue<string>())
                        {
                            // Keep explicit built-in kinds, admitting verified inherited/new CLR properties.
                            // Otherwise short native names retain only the tiny bootstrap catalog while
                            // their using: aliases expose the full, statically discovered contract.
                            var members = nativeBuiltin["properties"]!.AsObject();
                            foreach (var member in nativeDiscovered["properties"] as JsonObject ?? new JsonObject())
                                if (!members.ContainsKey(member.Key)) members[member.Key] = member.Value?.DeepClone();
                            var optional = nativeBuiltin["nullableProperties"] as JsonArray ?? new JsonArray();
                            foreach (var member in nativeDiscovered["nullableProperties"] as JsonArray ?? new JsonArray())
                                if (member is JsonValue optionalName && optionalName.TryGetValue<string>(out var name) &&
                                    JsonNode.DeepEquals(members[name], nativeDiscovered["properties"]?[name]) &&
                                    !optional.Any(value => JsonNode.DeepEquals(value, member))) optional.Add(member.DeepClone());
                            nativeBuiltin["nullableProperties"] = optional;
                            var fields = new JsonObject();
                            foreach (var field in nativeDiscovered["fields"] as JsonObject ?? new JsonObject())
                                if (nativeBuiltin["properties"]?[field.Key] is { } kind &&
                                    JsonNode.DeepEquals(kind, nativeDiscovered["properties"]?[field.Key])) fields[field.Key] = field.Value?.DeepClone();
                            nativeBuiltin["fields"] = fields;
                        }
                        else if (entry.Key == "objects" && table[addition.Key] is JsonObject builtin && addition.Value is JsonObject discoveredObject &&
                            builtin["type"]?.GetValue<string>() == discoveredObject["type"]?.GetValue<string>())
                        {
                            if (builtin["properties"] is JsonArray existing && discoveredObject["properties"] is JsonArray more)
                                foreach (var property in more) if (!existing.Any(value => JsonNode.DeepEquals(value, property))) existing.Add(property?.DeepClone());
                            // Slot tables discovered from the compiled types (element collections, element-valued object slots,
                            // settable CLR literal properties) extend the built-in description.
                            foreach (var slotTable in new[] { "collections", "objectProperties", "clrProperties" })
                                if (discoveredObject[slotTable] is JsonObject discoveredSlots)
                                {
                                    if (builtin[slotTable] is not JsonObject slots) builtin[slotTable] = slots = new JsonObject();
                                    foreach (var slot in discoveredSlots) if (!slots.ContainsKey(slot.Key)) slots[slot.Key] = slot.Value?.DeepClone();
                                }
                        }
                }
                else if (entry.Value is JsonArray array)
                {
                    if (result[entry.Key] is not JsonArray values) result[entry.Key] = values = new JsonArray();
                    foreach (var value in array) if (!values.Any(existing => JsonNode.DeepEquals(existing, value))) values.Add(value?.DeepClone());
                }
            }
        // Grid attached properties are defined on DrawingElement, not a frozen list of built-in controls.
        if (enabled && result["objects"] is JsonObject drawingObjects && result["attachedProperties"] is JsonObject attached)
            foreach (var name in new[] { "Row", "Column", "RowSpan", "ColumnSpan" })
                if (attached["DrawingGrid." + name] is JsonObject grid && grid["targets"] is JsonArray owners)
                    foreach (var owner in drawingObjects.Select(p => p.Key))
                        if (!owners.Any(p => p?.GetValue<string>() == owner)) owners.Add(owner);
        var imported = MxuiCompilerMetadata.ReadIndexes(metadataIndexes ?? [], user);
        foreach (var entry in imported)
        {
            if (result[entry.Key] is JsonObject table && entry.Value is JsonObject additions)
                foreach (var addition in additions)
                    table[addition.Key] = entry.Key == "properties" && MxuiCompilerMetadata.TryCombineOwners(table[addition.Key], addition.Value, out var owners)
                        ? owners : addition.Value?.DeepClone();
            else if (result[entry.Key] is JsonArray definitions && entry.Value is JsonArray importedDefinitions)
                foreach (var definition in importedDefinitions) definitions.Add(definition?.DeepClone());
            else result[entry.Key] = entry.Value?.DeepClone();
        }
        foreach (var entry in user)
        {
            if (entry.Key == "useBuiltInSymbols") continue;
            if (entry.Key is "types" or "properties" or "objects" or "nativeObjects" or "borrowedObjects" or
                "attachedProperties" or "bindingSources" or "bindingConverters" or "staticMembers" or "resourceFactories" or "effects")
            {
                if (entry.Value is not JsonObject) throw new FormatException("Symbol table must be an object: " + entry.Key);
            }
            if (entry.Key is "xmlnsDefinitions" or "xmlnsAssemblies" && entry.Value is not JsonArray)
                throw new FormatException("Namespace metadata must be an array: " + entry.Key);
            if (result[entry.Key] is JsonObject table && entry.Value is JsonObject additions)
                foreach (var addition in additions) table[addition.Key] = addition.Value?.DeepClone();
            else if (entry.Key == "xmlnsDefinitions" && result[entry.Key] is JsonArray definitions && entry.Value is JsonArray extraDefinitions)
                foreach (var definition in extraDefinitions) definitions.Add(definition?.DeepClone());
            else result[entry.Key] = entry.Value?.DeepClone();
        }
        return JsonDocument.Parse(result.ToJsonString());
    }

    private static JsonObject Create()
    {
        const string drawing = "global::MicroSugar.Mxui.DrawControls.";
        var types = new JsonObject();
        var properties = new JsonObject();
        var objects = new JsonObject();
        var native = new JsonObject();
        var common = new[] { "Width", "Height", "MinWidth", "MinHeight", "MaxWidth", "MaxHeight", "Margin", "HorizontalAlignment", "VerticalAlignment", "Background", "BorderBrush", "BorderThickness", "CornerRadius", "FontFamily", "FontSize", "FontWeight", "FontStyle", "Opacity", "IsVisible", "IsHitTestVisible", "Focusable", "RenderTransform", "RenderTransformOrigin", "Effects", "ZIndex", "Transitions", "CacheMode", "cache-mode" };
        void Property(string name, string owner, string kind, params string[] aliases)
        {
            var entry = new JsonObject { ["field"] = drawing + owner + "." + name + "Property", ["kind"] = kind };
            properties[name] = entry;
            foreach (var alias in aliases) properties[alias] = entry.DeepClone();
        }
        void Owned(string name, string kind, params string[] owners)
        {
            var fields = new JsonObject();
            foreach (var owner in owners) fields[drawing + owner] = drawing + owner + "." + name + "Property";
            var entry = new JsonObject { ["field"] = "", ["kind"] = kind, ["owners"] = fields };
            properties[name] = entry;
            properties[Regex.Replace(name, "([a-z])([A-Z])", "$1-$2").ToLowerInvariant()] = entry.DeepClone();
        }
        foreach (var name in new[] { "Width", "Height", "MinWidth", "MinHeight", "MaxWidth", "MaxHeight", "FontSize" })
            Property(name, "DrawingElement", "Double", Regex.Replace(name, "([a-z])([A-Z])", "$1-$2").ToLowerInvariant());
        // DrawingElement size keywords preserve the distinction between automatic, unbounded and zero.
        foreach (var (name, keywords) in new[] { ("Width", "NaN,Invalid"), ("Height", "NaN,Invalid"), ("MaxWidth", "PositiveInfinity,PositiveInfinity"), ("MaxHeight", "PositiveInfinity,PositiveInfinity") })
            foreach (var key in new[] { name, Regex.Replace(name, "([a-z])([A-Z])", "$1-$2").ToLowerInvariant() })
                ((JsonObject)properties[key]!)["keywords"] = keywords;
        foreach (var name in new[] { "Background", "BorderBrush" })
            Property(name, "DrawingElement", "Brush", Regex.Replace(name, "([a-z])([A-Z])", "$1-$2").ToLowerInvariant());
        foreach (var name in new[] { "IsVisible", "IsHitTestVisible", "Focusable" }) Property(name, "DrawingElement", "Boolean");
        Property("CornerRadius", "DrawingElement", "CornerRadius", "corner-radius", "border-radius");
        Property("BoxShadow", "DrawingBorder", "BoxShadow", "box-shadow");
        properties["background-position-x"] = new JsonObject { ["field"] = drawing + "DrawingCssBackground.PositionXProperty", ["kind"] = "BrushPositionList" };
        properties["background-color"] = new JsonObject { ["field"] = drawing + "DrawingCssBackground.ColorMotionProperty", ["kind"] = "Brush", ["nullable"] = true };
        properties["background-position-y"] = new JsonObject { ["field"] = drawing + "DrawingCssBackground.PositionYProperty", ["kind"] = "BrushPositionList" };
        properties["background-position"] = new JsonObject { ["field"] = drawing + "DrawingCssBackground.PositionProperty", ["kind"] = "BrushPositionList" };
        properties["background-size"] = new JsonObject { ["field"] = drawing + "DrawingCssBackground.SizeProperty", ["kind"] = "BrushSizeList" };
        Property("Margin", "DrawingElement", "Thickness", "margin");
        Property("BorderThickness", "DrawingElement", "Thickness", "border-thickness");
        Property("RowDefinitions", "DrawingGrid", "RowDefinitions");
        Property("ColumnDefinitions", "DrawingGrid", "ColumnDefinitions");
        Property("HorizontalAlignment", "DrawingElement", "HorizontalAlignment", "horizontal-alignment");
        Property("VerticalAlignment", "DrawingElement", "VerticalAlignment", "vertical-alignment");
        Property("Opacity", "DrawingElement", "Opacity", "opacity");
        Property("RenderTransform", "DrawingElement", "Transform", "transform");
        Property("RenderTransformOrigin", "DrawingElement", "RelativePoint", "transform-origin");
        Property("Transitions", "DrawingElement", "Transitions", "transitions");
        Property("CacheMode", "DrawingElement", "CacheMode", "cache-mode");
        foreach (var key in new[] { "CacheMode", "cache-mode" }) properties[key]!["nullable"] = true;
        properties["Transitions"]!["nullable"] = true;
        properties["transitions"]!["nullable"] = true;
        Property("Effects", "DrawingElement", "Effects", "effects");
        foreach (var name in new[] { "FontFamily", "FontWeight", "FontStyle" })
            Property(name, "DrawingElement", name, Regex.Replace(name, "([a-z])([A-Z])", "$1-$2").ToLowerInvariant());
        Owned("Content", "Object", "DrawingContentControl", "DrawingButton", "DrawingToggleButton", "DrawingCheckBox", "DrawingRadioButton", "DrawingContentPresenter", "DrawingButtonPresenter", "DrawingBorder");
        Owned("HorizontalContentAlignment", "HorizontalAlignment", "DrawingButton", "DrawingToggleButton", "DrawingCheckBox", "DrawingRadioButton", "DrawingContentControl", "DrawingTextBox", "DrawingContentPresenter", "DrawingButtonPresenter", "DrawingBorder");
        Owned("VerticalContentAlignment", "VerticalAlignment", "DrawingButton", "DrawingToggleButton", "DrawingCheckBox", "DrawingRadioButton", "DrawingContentControl", "DrawingTextBox", "DrawingContentPresenter", "DrawingButtonPresenter", "DrawingBorder");
        Owned("IsChecked", "Boolean", "DrawingToggleButton", "DrawingCheckBox", "DrawingRadioButton", "DrawingCheckIndicator");
        ((JsonObject)properties["IsChecked"]!)["nullable"] = true;
        ((JsonObject)properties["is-checked"]!)["nullable"] = true;
        ((JsonObject)properties["IsChecked"]!)["defaultBindingMode"] = "TwoWay";
        ((JsonObject)properties["is-checked"]!)["defaultBindingMode"] = "TwoWay";
        Property("IsThreeState", "DrawingToggleButton", "Boolean", "is-three-state");
        Property("IsRound", "DrawingCheckIndicator", "Boolean", "is-round");
        Property("GroupName", "DrawingRadioButton", "String", "group-name");
        Owned("ContentTemplate", "DataTemplate", "DrawingContentControl", "DrawingButton", "DrawingToggleButton", "DrawingCheckBox", "DrawingRadioButton", "DrawingContentPresenter", "DrawingButtonPresenter", "DrawingBorder");
        ((JsonObject)properties["ContentTemplate"]!)["nullable"] = true;
        ((JsonObject)properties["content-template"]!)["nullable"] = true;
        Owned("Text", "String", "DrawingTextBox", "DrawingTextBlock", "DrawingAccessText");
        foreach (var key in new[] { "Text", "text" })
            properties[key]!["ownerBindingModes"] = new JsonObject { [drawing + "DrawingTextBox"] = "TwoWay", [drawing + "DrawingTextBlock"] = "OneWay", [drawing + "DrawingAccessText"] = "OneWay" };
        foreach (var key in new[] { "Text", "text" })
            ((JsonObject)properties[key]!)["ownerNullable"] = new JsonObject
            { [drawing + "DrawingTextBlock"] = true, [drawing + "DrawingAccessText"] = true, [drawing + "DrawingTextBox"] = false };
        Owned("Foreground", "Brush", "DrawingButton", "DrawingToggleButton", "DrawingCheckBox", "DrawingRadioButton", "DrawingContentControl", "DrawingContentPresenter", "DrawingButtonPresenter", "DrawingBorder", "DrawingTextBox", "DrawingTextBlock", "DrawingAccessText", "DrawingCheckIndicator");
        Owned("RecognizesAccessKey", "Boolean", "DrawingContentPresenter", "DrawingButtonPresenter", "DrawingBorder");
        Property("ShowAccessKey", "DrawingAccessText", "Boolean", "show-access-key");
        Owned("Padding", "Thickness", "DrawingButton", "DrawingToggleButton", "DrawingCheckBox", "DrawingRadioButton", "DrawingContentControl", "DrawingContentPresenter", "DrawingButtonPresenter", "DrawingBorder", "DrawingTextBox");
        Owned("AutomationName", "String", "DrawingButton", "DrawingTextBox");
        Property("Placeholder", "DrawingTextBox", "String", "placeholder");
        Property("IsReadOnly", "DrawingTextBox", "Boolean", "is-read-only");
        Property("IsSelectable", "DrawingTextBlock", "Boolean", "is-selectable");
        Owned("IsSelectionMagnifierEnabled", "Boolean", "DrawingTextBlock", "DrawingTextBox");
        Owned("IsSelectionHandlesEnabled", "Boolean", "DrawingTextBlock", "DrawingTextBox", "DrawingAccessText");
        Owned("SelectionHandleBrush", "Brush", "DrawingTextBlock", "DrawingTextBox", "DrawingAccessText");
        Owned("SelectionHandleSize", "Double", "DrawingTextBlock", "DrawingTextBox", "DrawingAccessText");
        Owned("SelectionHandleHitTestPadding", "Thickness", "DrawingTextBlock", "DrawingTextBox", "DrawingAccessText");
        Owned("SelectionHandlePresenter", "Object", "DrawingTextBlock", "DrawingTextBox", "DrawingAccessText");
        Property("IsEnabled", "DrawingControl", "Boolean", "is-enabled");
        Property("FocusIndicatorBrush", "DrawingButton", "Brush", "focus-indicator-brush", "button-focus-brush");
        foreach (var name in new[] { "CaretBrush", "PlaceholderBrush" })
            Property(name, "DrawingTextBox", "Brush", Regex.Replace(name, "([a-z])([A-Z])", "$1-$2").ToLowerInvariant());
        Owned("SelectionBrush", "Brush", "DrawingTextBox", "DrawingTextBlock", "DrawingAccessText");
        Property("Spacing", "DrawingStack", "Double", "spacing");
        Property("Orientation", "DrawingStack", "Orientation", "orientation");
        Property("ZIndex", "DrawingElement", "Integer", "z-index");
        Property("RowSpacing", "DrawingGrid", "Double", "row-spacing");
        Property("ColumnSpacing", "DrawingGrid", "Double", "column-spacing");
        Property("Source", "DrawingImageView", "ImageSource", "source");
        Property("AlternativeText", "DrawingImageView", "String", "alternative-text");
        foreach (var key in new[] { "Content", "content", "Placeholder", "placeholder", "AutomationName", "automation-name",
            "AlternativeText", "alternative-text" })
            ((JsonObject)properties[key]!)["nullable"] = true;
        Property("IsDecorative", "DrawingImageView", "Boolean", "is-decorative");
        Property("LoadAsynchronously", "DrawingImageView", "Boolean", "load-asynchronously");
        foreach (var name in new[] { "DecodePixelWidth", "DecodePixelHeight" })
            Property(name, "DrawingImageView", "Integer", Regex.Replace(name, "([a-z])([A-Z])", "$1-$2").ToLowerInvariant());
        Property("Stretch", "DrawingImageView", "ImageStretch", "stretch");
        Property("Sampling", "DrawingImageView", "ImageSampling", "sampling");
        foreach (var (name, kind) in new[] { ("Wrapping", "TextLayoutWrapping"), ("TextAlignment", "TextLayoutAlignment"),
            ("Trimming", "TextLayoutTrimming"), ("Direction", "TextLayoutDirection") })
            Property(name, "DrawingTextBlock", kind, Regex.Replace(name, "([a-z])([A-Z])", "$1-$2").ToLowerInvariant());
        foreach (var (name, kind) in new[] { ("MaxLines", "Integer"), ("LineHeight", "Double"), ("Language", "String") })
        {
            var alias = Regex.Replace(name, "([a-z])([A-Z])", "$1-$2").ToLowerInvariant();
            Property(name, "DrawingTextBlock", kind, alias);
            ((JsonObject)properties[name]!)["nullable"] = true;
            ((JsonObject)properties[alias]!)["nullable"] = true;
        }
        // Legacy aliases deliberately remain unambiguous even in class-only CSS selectors.
        properties["button-foreground"] = new JsonObject { ["field"] = drawing + "DrawingButton.ForegroundProperty", ["kind"] = "Brush" };
        properties["editor-foreground"] = new JsonObject { ["field"] = drawing + "DrawingTextBox.ForegroundProperty", ["kind"] = "Brush" };
        properties["text-foreground"] = new JsonObject { ["field"] = drawing + "DrawingTextBlock.ForegroundProperty", ["kind"] = "Brush" };
        foreach (var (alias, owner) in new[] { ("button-padding", "DrawingButton"), ("content-padding", "DrawingContentControl") })
            properties[alias] = new JsonObject { ["field"] = drawing + owner + ".PaddingProperty", ["kind"] = "Thickness" };
        // All currently registered Brush and ImageSource properties are nullable at runtime.
        foreach (var entry in properties)
            if (((JsonObject)entry.Value!)["kind"]!.GetValue<string>() is "Brush" or "ImageSource")
                ((JsonObject)entry.Value!)["nullable"] = true;

        void Object(string name, string content, params string[] specific)
        {
            types[name] = drawing + name;
            var allowed = common.Concat(specific).ToHashSet(StringComparer.Ordinal);
            if (name != "DrawingScene") { allowed.Add("IsEnabled"); allowed.Add("is-enabled"); }
            foreach (var property in properties)
            {
                var canonical = ((JsonObject)property.Value!)["field"]!.GetValue<string>().Split('.').Last().Replace("Property", "");
                var field = ((JsonObject)property.Value!)["field"]!.GetValue<string>();
                if (allowed.Contains(canonical) && (field.StartsWith(drawing + "DrawingElement.", StringComparison.Ordinal) ||
                    field.StartsWith(drawing + name + ".", StringComparison.Ordinal))) allowed.Add(property.Key);
            }
            // Owner-aware aliases have no global field; authorize them explicitly.
            foreach (var key in new[] { "foreground", "text", "padding", "automation-name", "content", "content-template" })
                if (allowed.Contains(key switch { "foreground" => "Foreground", "text" => "Text", "padding" => "Padding", "content" => "Content", "content-template" => "ContentTemplate", _ => "AutomationName" })) allowed.Add(key);
            objects[name] = new JsonObject { ["type"] = drawing + name, ["content"] = content,
                ["properties"] = new JsonArray(allowed.OrderBy(p => p, StringComparer.Ordinal).Select(p => (JsonNode?)JsonValue.Create(p)).ToArray()) };
        }
        Object("DrawingScene", "Children");
        Object("DrawingPanel", "Children");
        Object("DrawingUserControl", "Children");
        Object("DrawingStack", "Children", "Spacing", "Orientation");
        Object("DrawingGrid", "Children", "RowSpacing", "ColumnSpacing", "RowDefinitions", "ColumnDefinitions");
        Object("DrawingButton", "Content", "Content", "ContentTemplate", "Foreground", "Padding", "FocusIndicatorBrush", "IsEnabled", "AutomationName", "HorizontalContentAlignment", "VerticalContentAlignment", "horizontal-content-alignment", "vertical-content-alignment");
        Object("DrawingTextBox", "None", "Text", "Foreground", "Placeholder", "IsReadOnly", "CaretBrush", "SelectionBrush", "PlaceholderBrush", "AutomationName", "Padding", "IsSelectionMagnifierEnabled", "SelectionHandleBrush", "SelectionHandleSize", "SelectionHandleHitTestPadding", "SelectionHandlePresenter", "HorizontalContentAlignment", "VerticalContentAlignment", "horizontal-content-alignment", "vertical-content-alignment");
        Object("DrawingTextBlock", "None", "Text", "Foreground", "Wrapping", "TextAlignment", "Trimming", "Direction", "MaxLines", "LineHeight", "Language", "IsSelectable", "SelectionBrush", "IsSelectionHandlesEnabled", "SelectionHandleBrush", "SelectionHandleSize", "SelectionHandleHitTestPadding", "SelectionHandlePresenter", "IsSelectionMagnifierEnabled");
        types["DrawingAccessText"] = drawing + "DrawingAccessText";
        objects["DrawingAccessText"] = objects["DrawingTextBlock"]!.DeepClone();
        ((JsonObject)objects["DrawingAccessText"]!)["type"] = drawing + "DrawingAccessText";
        ((JsonArray)objects["DrawingAccessText"]!["properties"]!).Add("ShowAccessKey");
        ((JsonArray)objects["DrawingAccessText"]!["properties"]!).Add("show-access-key");
        types["AccessText"] = drawing + "DrawingAccessText";
        objects["AccessText"] = objects["DrawingAccessText"]!.DeepClone();
        Object("DrawingImageView", "None", "Source", "AlternativeText", "IsDecorative", "LoadAsynchronously", "Stretch", "Sampling", "DecodePixelWidth", "DecodePixelHeight");
        Object("DrawingButtonPresenter", "None");
        Object("DrawingTextBoxPresenter", "None");
        Object("DrawingContentPresenter", "Content", "Content", "ContentTemplate", "Foreground", "Padding", "HorizontalContentAlignment", "VerticalContentAlignment", "horizontal-content-alignment", "vertical-content-alignment", "RecognizesAccessKey", "recognizes-access-key");
        ((JsonObject)objects["DrawingContentPresenter"]!)["contentProperty"] = drawing + "DrawingContentPresenter.ContentProperty";
        ((JsonObject)objects["DrawingContentPresenter"]!)["contentNullable"] = true;
        Object("DrawingContentControl", "Content", "Content", "ContentTemplate", "Foreground", "Padding", "HorizontalContentAlignment", "VerticalContentAlignment", "horizontal-content-alignment", "vertical-content-alignment");
        foreach (var key in new[] { "Content", "ContentTemplate", "Foreground", "Padding", "HorizontalContentAlignment", "VerticalContentAlignment" })
        {
            var property = (JsonObject)properties[key]!;
            ((JsonObject)property["owners"]!)[drawing + "DrawingTransitionContentControl"] =
                drawing + "DrawingTransitionContentControl." + key + "Property";
            properties[Regex.Replace(key, "([a-z])([A-Z])", "$1-$2").ToLowerInvariant()] = property.DeepClone();
        }
        Property("PageTransition", "DrawingTransitionContentControl", "PageTransition", "page-transition");
        Property("TransitionDuration", "DrawingTransitionContentControl", "TimeSpan", "transition-duration");
        Property("IsTransitionReversed", "DrawingTransitionContentControl", "Boolean", "is-transition-reversed");
        Property("SlideEffect", "DrawingTransitionContentControl", "SlideNavigationTransitionEffect", "slide-effect");
        Object("DrawingTransitionContentControl", "Content", "Content", "ContentTemplate", "Foreground", "Padding",
            "HorizontalContentAlignment", "VerticalContentAlignment", "horizontal-content-alignment", "vertical-content-alignment",
            "PageTransition", "TransitionDuration", "IsTransitionReversed", "SlideEffect");
        Object("DrawingCheckIndicator", "None", "IsChecked", "is-checked", "IsRound", "Foreground");
        foreach (var name in new[] { "DrawingToggleButton", "DrawingCheckBox", "DrawingRadioButton" })
        {
            types[name] = drawing + name;
            var button = (JsonObject)objects["DrawingButton"]!.DeepClone();
            button["type"] = drawing + name;
            foreach (var property in new[] { "IsChecked", "is-checked", "IsThreeState", "is-three-state" }) ((JsonArray)button["properties"]!).Add(property);
            if (name == "DrawingRadioButton") foreach (var property in new[] { "GroupName", "group-name" }) ((JsonArray)button["properties"]!).Add(property);
            objects[name] = button;
        }
        objects["DrawingButtonPresenter"] = objects["DrawingContentPresenter"]!.DeepClone();
        ((JsonObject)objects["DrawingButtonPresenter"]!)["type"] = drawing + "DrawingButtonPresenter";
        types["DrawingBorder"] = drawing + "DrawingBorder";
        objects["DrawingBorder"] = objects["DrawingContentPresenter"]!.DeepClone();
        ((JsonObject)objects["DrawingBorder"]!)["type"] = drawing + "DrawingBorder";
        ((JsonObject)objects["DrawingBorder"]!)["content"] = "Content";
        ((JsonObject)objects["DrawingBorder"]!)["contentProperty"] = drawing + "DrawingBorder.ChildProperty";
        ((JsonObject)objects["DrawingBorder"]!)["contentPropertyName"] = "Child";
        ((JsonObject)objects["DrawingBorder"]!)["contentNullable"] = true;
        foreach (var property in new[] { "BoxShadow", "box-shadow" }) ((JsonArray)objects["DrawingBorder"]!["properties"]!).Add(property);
        foreach (var name in new[] { "DrawingButton", "DrawingToggleButton", "DrawingCheckBox", "DrawingRadioButton" })
        {
            ((JsonObject)objects[name]!)["contentProperty"] = drawing + "DrawingContentControl.ContentProperty";
            ((JsonObject)objects[name]!)["contentNullable"] = true;
        }
        var contentObject = (JsonObject)objects["DrawingContentControl"]!;
        contentObject["contentProperty"] = drawing + "DrawingContentControl.ContentProperty";
        contentObject["contentNullable"] = true;
        ((JsonObject)objects["DrawingTransitionContentControl"]!)["contentProperty"] = drawing + "DrawingContentControl.ContentProperty";
        ((JsonObject)objects["DrawingTransitionContentControl"]!)["contentNullable"] = true;
        void Native(string name, string type, string content, params (string Name, string Kind)[] entries)
        {
            var members = new JsonObject();
            foreach (var (member, kind) in entries) members[member] = kind;
            native[name] = new JsonObject { ["type"] = type, ["content"] = content, ["properties"] = members };
        }
        Native("Window", "global::MicroSugar.Mxui.Window", "Content", ("Title", "String"), ("Width", "Double"), ("Height", "Double"),
            ("MinWidth", "Double"), ("MinHeight", "Double"), ("MaxWidth", "Double"), ("MaxHeight", "Double"),
            ("ShowInTaskbar", "Boolean"));
        Native("UserControl", "global::MicroSugar.Mxui.UserControl", "Content");
        Native("StackPanel", "global::MicroSugar.Mxui.StackPanel", "Children", ("Spacing", "Double"), ("Orientation", "Orientation"));
        Native("Grid", "global::MicroSugar.Mxui.Grid", "Children", ("Width", "Double"), ("Height", "Double"), ("RowSpacing", "Double"), ("ColumnSpacing", "Double"));
        Native("Button", "global::MicroSugar.Mxui.Button", "None", ("Content", "String"), ("Width", "Double"), ("Height", "Double"));
        Native("DrawingContentView", "global::MicroSugar.Mxui.Rendering.Hosting.DrawingContentView", "DrawingContent", ("Width", "Double"), ("Height", "Double"));
        var attached = new JsonObject();
        foreach (var name in new[] { "Row", "Column", "RowSpan", "ColumnSpan" })
        {
            attached["DrawingGrid." + name] = new JsonObject { ["field"] = drawing + "DrawingGrid." + name + "Property", ["kind"] = "Integer",
                ["targets"] = new JsonArray(objects.Select(entry => (JsonNode?)JsonValue.Create(entry.Key)).ToArray()) };
            var property = new JsonObject { ["field"] = drawing + "DrawingGrid." + name + "Property", ["kind"] = "Integer" };
            properties["DrawingGrid." + name] = property;
            properties["grid-" + Regex.Replace(name, "([a-z])([A-Z])", "$1-$2").ToLowerInvariant()] = property.DeepClone();
        }
        return new JsonObject { ["types"] = types, ["properties"] = properties, ["objects"] = objects, ["nativeObjects"] = native, ["attachedProperties"] = attached,
            ["staticMembers"] = new JsonObject {
                ["DrawingTextSelectionHandlePresenter.Default"] = new JsonObject { ["type"] = drawing + "DrawingTextSelectionHandlePresenter", ["member"] = "Default", ["kind"] = "Object" } },
            ["xmlnsDefinitions"] = new JsonArray(new JsonObject { ["xmlNamespace"] = "urn:mxui:render", ["clrNamespace"] = "MicroSugar.Mxui.Rendering.Hosting" }) };
    }
}

internal static class DrawingCompilerProperties
{
    internal static IReadOnlyDictionary<string, DrawingCssPropertySymbol> ForOwner(
        IReadOnlyDictionary<string, DrawingCssPropertySymbol> properties, string owner)
        => properties.ToDictionary(p => p.Key, p => p.Value.ForOwner(owner), StringComparer.Ordinal);

    internal static IReadOnlyDictionary<string, DrawingCssPropertySymbol> ForSelector(
        IReadOnlyDictionary<string, DrawingCssPropertySymbol> properties, string selector,
        IReadOnlyDictionary<string, string> types)
    {
        var type = DrawingCssCompiler.TerminalSelectorType(selector, types);
        return type is not null ? ForOwner(properties, type) :
            Regex.IsMatch(selector.Trim(), @"[\s>]") ? ForOwner(properties, "") : properties;
    }
}
