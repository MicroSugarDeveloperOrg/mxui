using System.Text.RegularExpressions;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>Standard XAML geometry objects lower at build time onto DrawingGeometry (no runtime geometry object types).</summary>
[TestClass]
public class XamlGeometryObjectContractTests
{
    private const string Head = """<DrawingStack xmlns="urn:mxui:drawing" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">""";

    private static string CompileOk(string body)
    {
        var result = TemplatePartAliasContractTests.Compile(Head + body + "</DrawingStack>");
        Assert.AreEqual(0, result.Code, result.Errors);
        // Every generated path string must be valid for the runtime parser.
        foreach (Match match in Regex.Matches(result.Generated, "DrawingGeometry\\.Parse\\(\"((?:[^\"\\\\]|\\\\.)*)\"\\)"))
            if (match.Groups[1].Value.Length != 0) Assert.IsNotNull(DrawingGeometry.Parse(Regex.Unescape(match.Groups[1].Value)));
        return result.Generated;
    }

    [TestMethod]
    public void ShapesUseTheGeometryFactories()
    {
        var code = CompileOk("""
            <DrawingPathShape><DrawingPathShape.Data><EllipseGeometry Center="50,40" RadiusX="20" RadiusY="10" /></DrawingPathShape.Data></DrawingPathShape>
            <DrawingPathShape><DrawingPathShape.Data><RectangleGeometry Rect="0,0,30,20" RadiusX="4" RadiusY="4" /></DrawingPathShape.Data></DrawingPathShape>
            <DrawingPathShape><DrawingPathShape.Data><LineGeometry StartPoint="0,0" EndPoint="10,5" /></DrawingPathShape.Data></DrawingPathShape>
            <DrawingPathShape><DrawingPathShape.Data><PolylineGeometry Points="0,0 10,0 10,10" IsFilled="True" /></DrawingPathShape.Data></DrawingPathShape>
            """);
        StringAssert.Contains(code, "DrawingGeometry.Ellipse(new global::MicroSugar.Mxui.Rect(30,30,40,20))");
        StringAssert.Contains(code, "DrawingGeometry.Rectangle(new global::MicroSugar.Mxui.Rect(0, 0, 30, 20), new global::MicroSugar.Mxui.CornerRadius(4))");
        StringAssert.Contains(code, "DrawingGeometry.Parse(\"M0,0 L10,5\")");
        StringAssert.Contains(code, "DrawingGeometry.Parse(\"M0,0 L10,0 L10,10 Z\")");
    }

    [TestMethod]
    public void PathFiguresAndSegmentsBecomePathData()
    {
        var code = CompileOk("""
            <DrawingPathShape><DrawingPathShape.Data>
              <PathGeometry FillRule="NonZero">
                <PathFigure StartPoint="10,10" IsClosed="True">
                  <LineSegment Point="50,10" />
                  <BezierSegment Point1="60,10" Point2="70,20" Point3="70,30" />
                  <QuadraticBezierSegment Point1="70,40" Point2="60,50" />
                  <ArcSegment Point="20,50" Size="25,25" RotationAngle="0" IsLargeArc="False" SweepDirection="Clockwise" />
                  <PolyLineSegment Points="10,40 10,30" />
                </PathFigure>
                <PathFigure StartPoint="0,0"><PathFigure.Segments><PolyBezierSegment Points="1,1 2,2 3,3" /></PathFigure.Segments></PathFigure>
              </PathGeometry>
            </DrawingPathShape.Data></DrawingPathShape>
            <DrawingPathShape><DrawingPathShape.Data><PathGeometry Figures="M0,0 L5,5" /></DrawingPathShape.Data></DrawingPathShape>
            """);
        StringAssert.Contains(code, "\"F1 M10,10 L50,10 C60,10 70,20 70,30 Q70,40 60,50 A25,25 0 0,1 20,50 L10,40 L10,30 Z M0,0 C1,1 2,2 3,3\"");
        StringAssert.Contains(code, "\"F0 M0,0 L5,5\"");
    }

    [TestMethod]
    public void GroupsCombinationsTransformsAndClipCompile()
    {
        var code = CompileOk("""
            <DrawingPathShape><DrawingPathShape.Data>
              <GeometryGroup FillRule="NonZero"><EllipseGeometry Rect="0,0,10,10" /><RectangleGeometry Rect="5,5,10,10" /></GeometryGroup>
            </DrawingPathShape.Data></DrawingPathShape>
            <DrawingPathShape><DrawingPathShape.Data>
              <CombinedGeometry GeometryCombineMode="Exclude">
                <CombinedGeometry.Geometry1><RectangleGeometry Rect="0,0,20,20" /></CombinedGeometry.Geometry1>
                <CombinedGeometry.Geometry2><EllipseGeometry Center="10,10" RadiusX="5" RadiusY="5" /></CombinedGeometry.Geometry2>
              </CombinedGeometry>
            </DrawingPathShape.Data></DrawingPathShape>
            <DrawingBorder Width="40" Height="40"><DrawingBorder.Clip>
              <EllipseGeometry Rect="0,0,40,40"><EllipseGeometry.Transform><RotateTransform Angle="45" /></EllipseGeometry.Transform></EllipseGeometry>
            </DrawingBorder.Clip></DrawingBorder>
            """);
        StringAssert.Contains(code, "DrawingGeometry.Group(new global::MicroSugar.Mxui.Rendering.IDrawingGeometry[] {");
        StringAssert.Contains(code, "DrawingFillRule.NonZero)");
        StringAssert.Contains(code, ".Combine(");
        StringAssert.Contains(code, "DrawingPathBooleanOperation.Difference)");
        StringAssert.Contains(code, ".Transform((new global::MicroSugar.Mxui.Rendering.RotateTransform { Angle = 45");
    }

    [TestMethod]
    public void ConicGradientBrushLowersToTheCssConicPaint()
    {
        static string Paint(string generated) => Regex.Match(generated, @"ApplyLocal\([^,]+, [^,]+, (.*)\);").Groups[1].Value;
        var element = CompileOk("""
            <DrawingBorder Width="40" Height="40"><DrawingBorder.Background>
              <ConicGradientBrush Center="50%,25%" Angle="90"><GradientStop Offset="0" Color="Red" /><GradientStop Offset="1" Color="Blue" /></ConicGradientBrush>
            </DrawingBorder.Background></DrawingBorder>
            """);
        var css = CompileOk("""<DrawingBorder Width="40" Height="40" Background="conic-gradient(from 90deg at 50% 25%, Red 0%, Blue 100%)" />""");
        Assert.AreNotEqual("", Paint(element), "The conic brush is applied as a size-aware paint.");
        Assert.AreEqual(Paint(css), Paint(element), "Same paint as the CSS conic-gradient value.");
    }

    [TestMethod]
    public void ConvertedEffectChainsCompile()
    {
        // Converter output for Effect="blur(6)", DropShadowEffect (Opacity 0.5) and DropShadowDirectionEffect (315°, depth 5).
        var code = CompileOk("""
            <DrawingBorder Effects="blur(3)" />
            <DrawingBorder Effects="drop-shadow(4, 4, 4, #80000000)" />
            <DrawingBorder Effects="drop-shadow(3, 3.536, 3.536, #FF0000)" />
            """);
        StringAssert.Contains(code, "DrawingBlurEffect(3d)");
        StringAssert.Contains(code, "DrawingDropShadowEffect(3d, 3.536d, 3.536d");
    }

    [TestMethod]
    public void ConvertedVectorPictureCompiles()
    {
        // Converter output for <Image><Image.Source><DrawingImage> with a transformed DrawingGroup, a Pen with a DashStyle
        // and an ImageDrawing.
        var code = CompileOk("""
            <DrawingViewbox Width="24" Height="24">
              <DrawingGrid HorizontalAlignment="Left" VerticalAlignment="Top" Opacity="0.8">
                <DrawingPathShape HorizontalAlignment="Left" VerticalAlignment="Top" Fill="Red">
                  <DrawingPathShape.Data><PathGeometry Figures="M0,0 L10,0 L10,10 Z"><PathGeometry.Transform><ScaleTransform ScaleX="2" ScaleY="2" /></PathGeometry.Transform></PathGeometry></DrawingPathShape.Data>
                </DrawingPathShape>
                <DrawingPathShape HorizontalAlignment="Left" VerticalAlignment="Top" Fill="Transparent" Stroke="Blue" StrokeThickness="2" StrokeLineCap="Round" StrokeDashArray="4,2" StrokeDashOffset="2">
                  <DrawingPathShape.Data>
                    <GeometryGroup FillRule="NonZero">
                      <EllipseGeometry Center="6,6" RadiusX="5" RadiusY="5"><EllipseGeometry.Transform><RotateTransform Angle="10" /></EllipseGeometry.Transform></EllipseGeometry>
                      <GeometryGroup.Transform><TransformGroup><ScaleTransform ScaleX="2" ScaleY="2" /><TranslateTransform X="1" Y="1" /></TransformGroup></GeometryGroup.Transform>
                    </GeometryGroup>
                  </DrawingPathShape.Data>
                </DrawingPathShape>
                <DrawingImageView Stretch="Fill" HorizontalAlignment="Left" VerticalAlignment="Top" Source="asset:a" Margin="0,0,0,0" Width="8" Height="8" RenderTransformOrigin="-0,-0">
                  <DrawingImageView.RenderTransform><ScaleTransform ScaleX="2" ScaleY="2" /></DrawingImageView.RenderTransform>
                </DrawingImageView>
              </DrawingGrid>
            </DrawingViewbox>
            """);
        StringAssert.Contains(code, "DrawingGeometry.Group(");
        StringAssert.Contains(code, ".Transform((new global::MicroSugar.Mxui.Rendering.TransformGroup");
    }

    [TestMethod]
    public void GeometryResourcesAndErrors()
    {
        var code = CompileOk("""
            <DrawingStack.Resources><EllipseGeometry x:Key="Dot" Rect="0,0,8,8" /></DrawingStack.Resources>
            <DrawingPathShape Data="{StaticResource Dot}" />
            """);
        StringAssert.Contains(code, "DrawingGeometry.Ellipse(");
        Assert.AreNotEqual(0, TemplatePartAliasContractTests.Compile(Head + """
            <DrawingPathShape><DrawingPathShape.Data><PathGeometry><PathFigure><BogusSegment /></PathFigure></PathGeometry></DrawingPathShape.Data></DrawingPathShape></DrawingStack>
            """).Code, "Unknown segments are build errors.");
        Assert.AreNotEqual(0, TemplatePartAliasContractTests.Compile(Head + """
            <DrawingBorder><DrawingBorder.Background><EllipseGeometry Rect="0,0,1,1" /></DrawingBorder.Background></DrawingBorder></DrawingStack>
            """).Code, "A geometry needs a geometry property.");
    }
}
