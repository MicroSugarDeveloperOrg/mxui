using System;
using System.Runtime.InteropServices;

namespace MicroSugar.Mxui.GTK.Native.Atk;

internal enum Role { CheckBox = 7, ColumnHeader = 10, ComboBox = 11, Entry = 77, Heading = 81, Image = 26, Landmark = 108, ListBox = 96, ListItem = 31, PageTab = 36, PageTabList = 37, Panel = 38, ProgressBar = 41, PushButton = 42, RadioButton = 43, ScrollBar = 47, ScrollPane = 48, Slider = 50, SpinButton = 52, Table = 54, TableCell = 55, TableRow = 88, ToggleButton = 61, Tree = 64, TreeItem = 89 }
internal enum StateType { Checked = 4, Editable = 6, Enabled = 7, Expandable = 8, Expanded = 9, Focused = 11, Indeterminate = 30, MultiLine = 15, Multiselectable = 16, ReadOnly = 42, Selectable = 20, Selected = 21, SingleLine = 24 }
internal enum Layer { Widget = 3 }
internal enum CoordType { Screen = 0, Window = 1 }
internal enum TextGranularity { Char = 0, Line = 3, Paragraph = 4, Sentence = 2, Word = 1 }
internal enum TextBoundary { Char = 0, SentenceEnd = 4, SentenceStart = 3, WordEnd = 2, WordStart = 1 }

[StructLayout(LayoutKind.Sequential)]
internal struct TextRectangle { public int X, Y, Width, Height; }

internal interface IAction
{
    int NActions { get; }
    bool DoAction(int index);
    string GetName(int index);
    string GetDescription(int index);
    string GetKeybinding(int index);
    string GetLocalizedName(int index);
}

internal interface IComponent
{
    bool Contains(int x, int y, CoordType coords);
    Object? RefAccessibleAtPoint(int x, int y, CoordType coords);
    void GetExtents(out int x, out int y, out int width, out int height, CoordType coords);
    bool GrabFocus();
    Layer Layer { get; }
    int MdiZorder { get; }
    double Alpha { get; }
}

internal interface ISelection
{
    int SelectionCount { get; }
    Object RefSelection(int index);
    bool AddSelection(int index);
    bool IsChildSelected(int index);
    bool RemoveSelection(int index);
    bool ClearSelection();
    bool SelectAllSelection();
}

internal interface IValue
{
    double Current { get; }
    double Maximum { get; }
    double Minimum { get; }
    double Increment { get; }
    bool SetCurrentValue(double value);
}

internal interface IText
{
    int CharacterCount { get; }
    int CaretOffset { get; }
    int NSelections { get; }
    string GetText(int start, int end);
    string GetTextAtOffset(int offset, TextBoundary boundary, out int start, out int end);
    string GetTextAfterOffset(int offset, TextBoundary boundary, out int start, out int end);
    string GetTextBeforeOffset(int offset, TextBoundary boundary, out int start, out int end);
    string GetStringAtOffset(int offset, TextGranularity unit, out int start, out int end);
    string GetSelection(int index, out int start, out int end);
    void GetCharacterExtents(int offset, out int x, out int y, out int width, out int height, CoordType coords);
    int GetOffsetAtPoint(int x, int y, CoordType coords);
    bool AddSelection(int start, int end);
    bool RemoveSelection(int index);
    bool SetSelection(int index, int start, int end);
    bool SetCaretOffset(int offset);
    TextRectangle GetRangeExtents(int start, int end, CoordType coords);
}

internal interface IEditableText
{
    string TextContents { set; }
    void InsertText(string text, ref int position);
    void CopyText(int start, int end);
    void CutText(int start, int end);
    void DeleteText(int start, int end);
    void PasteText(int position);
}
