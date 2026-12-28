using System;

namespace MicroSugar.Mxui.Data;

/// <summary>What a XAML keyword assigns to a double property.</summary>
public enum XamlKeywordValue
{
    /// <summary>The keyword has no meaning for the property; it is a build error.</summary>
    Invalid,
    /// <summary>0, a legacy property's own "automatic" or "no limit".</summary>
    Zero,
    /// <summary>double.NaN, the property's own "not set" (e.g. Canvas.Left).</summary>
    NaN,
    /// <summary>null, for a nullable property whose null means "automatic" or "no limit".</summary>
    Null,
    /// <summary>No value is assigned; the property keeps its default or theme value (e.g. DataGrid.RowHeight).</summary>
    Unset,
    /// <summary>double.PositiveInfinity, an explicitly unbounded size.</summary>
    PositiveInfinity,
}

/// <summary>Declares how the standard XAML keywords of a double property compile: <c>NaN</c> / <c>Auto</c> ("automatic", "not set")
/// and <c>Infinity</c> ("no limit"), as written in Avalonia, WPF or Mxui XAML. A property without the declaration accepts them only
/// when it is nullable (NaN / Auto as null); elsewhere they are build errors, never a silent 0. Read at build time (no reflection
/// at run time).</summary>
[AttributeUsage(AttributeTargets.Field, AllowMultiple = false)]
public sealed class XamlKeywordsAttribute : Attribute
{
    /// <summary>The meaning of NaN and Auto.</summary>
    public XamlKeywordValue Auto { get; set; }
    /// <summary>The meaning of Infinity.</summary>
    public XamlKeywordValue Unlimited { get; set; }
}
