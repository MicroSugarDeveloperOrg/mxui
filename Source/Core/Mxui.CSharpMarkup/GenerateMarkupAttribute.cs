using System;
using MicroSugar.Mxui.DrawControls;
[assembly: MicroSugar.Mxui.CSharpMarkup.GenerateMarkupAssembly(typeof(DrawingElement))]
namespace MicroSugar.Mxui.CSharpMarkup;

/// <summary>Generate direct-construction factories and fluent CLR setters. No runtime scanning.</summary>
[AttributeUsage(AttributeTargets.Assembly, AllowMultiple = true)]
public sealed class GenerateMarkupAttribute : Attribute
{
    public GenerateMarkupAttribute(Type controlType) => ControlType = controlType;
    public Type ControlType { get; }
    public string Namespace { get; set; } = "MicroSugar.Mxui.CSharpMarkup";
    public string ClassName { get; set; } = "CustomUI";
    public string? FactoryName { get; set; }
    /// <summary>Include inherited setters for an opted-in third-party control.</summary>
    public bool IncludeInherited { get; set; } = true;
}

/// <summary>Generate factories/setters for public drawing types in an anchor's assembly.</summary>
[AttributeUsage(AttributeTargets.Assembly, AllowMultiple = true)]
public sealed class GenerateMarkupAssemblyAttribute : Attribute
{
    public GenerateMarkupAssemblyAttribute(Type anchorType) => AnchorType = anchorType;
    public Type AnchorType { get; }
    public string Namespace { get; set; } = "MicroSugar.Mxui.CSharpMarkup";
    public string ClassName { get; set; } = "UI";
}
