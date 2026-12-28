namespace MicroSugar.Mxui;

/// <summary>Content placement inside a control; independent of its alignment in a parent slot.
/// Shared by native and drawing controls that expose content alignment.</summary>
public interface IContentAlignment
{
    HorizontalAlignment HorizontalContentAlignment { get; set; }
    VerticalAlignment VerticalContentAlignment { get; set; }
}
