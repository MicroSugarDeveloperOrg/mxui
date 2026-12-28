using MicroSugar.Mxui.Rendering;
using Role = MicroSugar.Mxui.DrawControls.DrawingSemanticRole;
using static MicroSugar.Mxui.HarmonyOS.Native.Abi;

namespace MicroSugar.Mxui.HarmonyOS.Rendering;

internal sealed unsafe partial class OhosAccessibilityProvider
{
    private struct NativeAction { public AccessibilityAction Type; public nint Description; }
    private struct GridItem
    {
        public byte Heading, Selected;
        public int Column, Row, ColumnSpan, RowSpan;
    }

    private static byte Flag(bool value) => value ? (byte)1 : (byte)0;

    internal static string Component(Role role) => role switch
    {
        Role.Button or Role.ColumnHeader => "Button",
        Role.Image => "Image",
        Role.TextBox => "TextInput",
        Role.ToggleButton => "Toggle",
        Role.CheckBox => "Checkbox",
        Role.RadioButton => "Radio",
        Role.DataGrid or Role.TreeGrid => "Grid",
        Role.Cell => "GridItem",
        Role.Row => "Row",
        Role.Slider => "Slider",
        Role.ScrollBar => "ScrollBar",
        Role.ProgressBar => "Progress",
        Role.SpinButton => "Counter",
        Role.List or Role.Tree => "List",
        Role.ListItem or Role.TreeItem => "ListItem",
        Role.Tab => "Tabs",
        Role.TabItem => "TabContent",
        Role.Expander => "Button",
        Role.ScrollViewer => "Scroll",
        Role.ComboBox => "Select",
        _ => "Column"
    };

    // ArkUI adds the XComponent origin when merging this child tree into its window.
    internal static void SurfaceRect(Rect rect, RenderSurfaceInfo surface, Span<int> result)
    {
        result[0] = (int)Math.Floor(rect.Left * surface.ScaleX);
        result[1] = (int)Math.Floor(rect.Top * surface.ScaleY);
        result[2] = (int)Math.Ceiling(rect.Right * surface.ScaleX);
        result[3] = (int)Math.Ceiling(rect.Bottom * surface.ScaleY);
    }

    internal static DrawingSemanticNode RootNode(Size size) =>
        new(0, RootParent, Role.Group, string.Empty, true, false, false, new Rect(0, 0, size.Width, size.Height));

    private bool Fill(nint info, int id)
    {
        if (info == 0) return false;
        var surface = _host.Info;
        DrawingSemanticNode node;
        if (id == 0)
            node = RootNode(surface.LogicalSize);
        else if (!_tree.Bridge.TryGetNode(id, out node)) return false;

        if (OH_ArkUI_AccessibilityElementInfoSetElementId(info, id) != 0 ||
            OH_ArkUI_AccessibilityElementInfoSetParentId(info, node.ParentId) != 0) return false;
        var count = _tree.Bridge.GetPresentedChildCount(id);
        if (count > 0)
        {
            Span<long> children = count <= 64 ? stackalloc long[count] : new long[count];
            for (int i = 0; i < count; i++) children[i] = _tree.Bridge.GetPresentedChild(id, i);
            fixed (long* ids = children)
                if (OH_ArkUI_AccessibilityElementInfoSetChildNodeIds(info, count, (nint)ids) != 0) return false;
        }

        var bounds = stackalloc int[4];
        SurfaceRect(node.Bounds, surface, new Span<int>(bounds, 4));
        OH_ArkUI_AccessibilityElementInfoSetScreenRect(info, (nint)bounds);
        var actions = _tree.Actions(node);
        OH_ArkUI_AccessibilityElementInfoSetEnabled(info, Flag(node.IsEnabled));
        OH_ArkUI_AccessibilityElementInfoSetVisible(info, Flag(!node.IsOffscreen));
        OH_ArkUI_AccessibilityElementInfoSetFocusable(info, Flag(node.IsFocusable));
        OH_ArkUI_AccessibilityElementInfoSetFocused(info, Flag(node.IsFocused));
        OH_ArkUI_AccessibilityElementInfoSetAccessibilityFocused(info, Flag(id > 0 && _tree.FocusId == id));
        OH_ArkUI_AccessibilityElementInfoSetSelected(info, Flag(node.IsSelected));
        OH_ArkUI_AccessibilityElementInfoSetCheckable(info, Flag(node.IsCheckable));
        OH_ArkUI_AccessibilityElementInfoSetChecked(info, Flag(node.IsChecked == true));
        OH_ArkUI_AccessibilityElementInfoSetClickable(info, Flag((actions & AccessibilityAction.Click) != 0));
        OH_ArkUI_AccessibilityElementInfoSetScrollable(info, Flag((actions & AccessibilityAction.Forward) != 0));
        OH_ArkUI_AccessibilityElementInfoSetEditable(info, Flag((actions & AccessibilityAction.SetText) != 0));

        var contents = node.ValueState?.Value ?? node.Name;
        var component = Component(node.Role);
        if (_tree.Bridge.TryGetTextState(id, out var text))
        {
            if (text.AcceptsReturn) component = "TextArea";
            contents = text.Text; // SemanticTextState already masks passwords.
            OH_ArkUI_AccessibilityElementInfoSetIsPassword(info, Flag(text.IsPassword));
            OH_ArkUI_AccessibilityElementInfoSetSelectedTextStart(info, text.Selection.Start);
            OH_ArkUI_AccessibilityElementInfoSetSelectedTextEnd(info, text.Selection.End);
        }
        WithString(component, p => OH_ArkUI_AccessibilityElementInfoSetComponentType(info, p));
        WithString(contents, p => OH_ArkUI_AccessibilityElementInfoSetContents(info, p));
        if (!string.IsNullOrEmpty(node.Name))
            WithString(node.Name, p => OH_ArkUI_AccessibilityElementInfoSetAccessibilityText(info, p));
        if (node.Automation?.HelpText is { } help)
            WithString(help, p => OH_ArkUI_AccessibilityElementInfoSetHintText(info, p));
        if (node.Automation?.ItemStatus is { } status)
            WithString(status, p => OH_ArkUI_AccessibilityElementInfoSetAccessibilityDescription(info, p));
        if (node.RangeState is { HasValue: true, IsIndeterminate: false } range)
        {
            var values = stackalloc double[3] { range.Minimum, range.Maximum, range.Value };
            OH_ArkUI_AccessibilityElementInfoSetRangeInfo(info, (nint)values);
        }
        if (node.ItemCount >= 0) OH_ArkUI_AccessibilityElementInfoSetItemCount(info, node.ItemCount);
        if (node.ItemIndex >= 0) OH_ArkUI_AccessibilityElementInfoSetCurrentItemIndex(info, node.ItemIndex);
        if (node.RowCount >= 0 && node.ColumnCount >= 0)
        {
            var grid = stackalloc int[3] { node.RowCount, node.ColumnCount, node.CanSelectMultiple ? 2 : 1 };
            OH_ArkUI_AccessibilityElementInfoSetGridInfo(info, (nint)grid);
        }
        if (node.TableId > 0)
        {
            var cell = new GridItem
            {
                Heading = Flag(node.Role == Role.ColumnHeader || node.Automation?.HeadingLevel > 0),
                Selected = Flag(node.IsSelected), Column = node.ColumnIndex, Row = node.RowIndex,
                ColumnSpan = node.ColumnSpan, RowSpan = node.RowSpan
            };
            OH_ArkUI_AccessibilityElementInfoSetGridItemInfo(info, (nint)(&cell));
        }
        if (actions == 0) return true;
        var operations = stackalloc NativeAction[32];
        var length = 0;
        fixed (byte* empty = "\0"u8)
        {
            while (actions != 0)
            {
                var bit = actions & (AccessibilityAction)(-(int)actions);
                operations[length++] = new NativeAction { Type = bit, Description = (nint)empty };
                actions ^= bit;
            }
            return OH_ArkUI_AccessibilityElementInfoSetOperationActions(info, length, (nint)operations) == 0;
        }
    }
}
