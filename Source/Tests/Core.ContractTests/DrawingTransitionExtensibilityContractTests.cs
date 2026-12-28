using System;
using System.IO;
using System.Text.Json.Nodes;
using MicroSugar.Mxui.Animations;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Drawing.Css.Compiler;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MicroSugar.Mxui.Core.ContractTests;

public enum CustomContractSpringPreset
{
    Snappy,
    Smooth
}

public class CustomContractTransformTransition : DrawingTransformTransition
{
    private CustomContractSpringPreset _spring = CustomContractSpringPreset.Snappy;

    public CustomContractTransformTransition()
    {
        Duration = TimeSpan.FromMilliseconds(320);
        EasingFunction = new SpringEasing(4.5, 0.72);
    }

    public CustomContractSpringPreset Spring
    {
        get => _spring;
        set
        {
            _spring = value;
            Duration = value == CustomContractSpringPreset.Snappy
                ? TimeSpan.FromMilliseconds(260)
                : TimeSpan.FromMilliseconds(420);
            EasingFunction = value == CustomContractSpringPreset.Snappy
                ? new SpringEasing(5.0, 0.75)
                : new SpringEasing(3.0, 0.85);
        }
    }

    public double VisualDuration { get; set; }
}

[TestClass]
public class DrawingTransitionExtensibilityContractTests
{
    [TestMethod]
    public void BrushAndColorTransitionsUsePremultipliedAlphaWithoutTransparentFlashAndSupportNullEndpoints()
    {
        var transparentWhite = Color.FromArgb(0, 255, 255, 255);
        var darkSurface = Color.FromArgb(255, 30, 30, 34);

        var colorTransition = new ColorTransition();
        Assert.IsTrue(colorTransition.TryCreate(transparentWhite, darkSurface, out var colorMid));
        var midColor = (Color)colorMid(0.5)!;
        Assert.AreEqual((byte)128, midColor.A);
        Assert.AreEqual((byte)30, midColor.R, "Premultiplied mix from transparent white must not flash white/gray.");
        Assert.AreEqual((byte)30, midColor.G);
        Assert.AreEqual((byte)34, midColor.B);

        // Opaque colors preserve exact midpoint
        Assert.IsTrue(colorTransition.TryCreate(Color.FromArgb(255, 255, 0, 0), Color.FromArgb(255, 0, 0, 255), out var opaqueMid));
        Assert.AreEqual(Color.FromArgb(255, 128, 0, 128), (Color)opaqueMid(0.5)!);

        // BrushTransition uses premultiplied alpha for Transparent <-> SolidColorBrush without white/gray flash
        var brushTransition = new BrushTransition();
        Assert.IsTrue(brushTransition.TryCreate(new SolidColorBrush(transparentWhite), new SolidColorBrush(darkSurface), out var fromTransparent));
        var fromTransparentMid = ((SolidColorBrush)fromTransparent(0.5)!).Color;
        Assert.AreEqual((byte)128, fromTransparentMid.A);
        Assert.AreEqual((byte)30, fromTransparentMid.R);
        Assert.AreEqual((byte)30, fromTransparentMid.G);
        Assert.AreEqual((byte)34, fromTransparentMid.B);
    }

    [TestMethod]
    public void BuiltInTransitionsAreSubclassableAndCompilableInMxaml()
    {
        var custom = new CustomContractTransformTransition
        {
            Property = DrawingElement.RenderTransformProperty,
            Spring = CustomContractSpringPreset.Smooth
        };
        Assert.AreEqual(TimeSpan.FromMilliseconds(420), custom.Duration);
        Assert.IsInstanceOfType<SpringEasing>(custom.EasingFunction);

        var transitionTypes = new JsonObject
        {
            ["{using:MicroSugar.Mxui.Core.ContractTests}CustomContractTransformTransition"] = new JsonObject
            {
                ["type"] = "MicroSugar.Mxui.Core.ContractTests.CustomContractTransformTransition",
                ["valueKind"] = "Transform",
                ["properties"] = new JsonObject
                {
                    ["Spring"] = new JsonObject
                    {
                        ["kind"] = "Enum",
                        ["enumType"] = "MicroSugar.Mxui.Core.ContractTests.CustomContractSpringPreset",
                        ["members"] = new JsonArray("Snappy", "Smooth")
                    },
                    ["VisualDuration"] = new JsonObject { ["kind"] = "Double" }
                }
            }
        };

        var xaml = """
            <ControlTheme xmlns="urn:mxui:drawing-theme"
                          xmlns:d="using:MicroSugar.Mxui.DrawControls"
                          xmlns:c="using:MicroSugar.Mxui.Core.ContractTests"
                          TargetType="DrawingButton">
              <Setter Property="Transitions">
                <d:Transitions>
                  <c:CustomContractTransformTransition Property="RenderTransform" Spring="Smooth" VisualDuration="0.35" />
                </d:Transitions>
              </Setter>
            </ControlTheme>
            """;

        var symbols = new DrawingCompilerSymbols("custom-trans-test", null, [], null, "TestTheme");
        using var scope = DrawingXamlTransitionScope.Enter(transitionTypes);
        using var transitionScope = DrawingXamlTransitionCompiler.Enter(symbols.properties, symbols.mappedTypes);
        var generated = DrawingXamlThemeCompiler.Compile(xaml, "TestNs", "TestTheme",
            symbols.mappedTypes, symbols.properties, symbols.staticMembers);

        StringAssert.Contains(generated, "new global::MicroSugar.Mxui.Core.ContractTests.CustomContractTransformTransition");
        StringAssert.Contains(generated, "Property = global::MicroSugar.Mxui.DrawControls.DrawingElement.RenderTransformProperty");
        StringAssert.Contains(generated, "Spring = global::MicroSugar.Mxui.Core.ContractTests.CustomContractSpringPreset.Smooth");
        StringAssert.Contains(generated, "VisualDuration = 0.35d");
        Assert.IsFalse(generated.Contains("Duration = global::System.TimeSpan.FromTicks(0L)", StringComparison.Ordinal),
            "Custom transition without explicit Duration must not clobber constructor/property Duration with 0.");
    }

    [TestMethod]
    public void TemplatedControlForegroundInheritsIntoTemplateTextAndContentPresenterPreservesInheritedForeground()
    {
        var accent = new SolidColorBrush(Color.FromArgb(255, 16, 185, 129));
        var button = new DrawingButton
        {
            Foreground = accent,
            Template = new DrawingControlTemplate(_ =>
            {
                var presenter = new DrawingContentPresenter { Content = "Inherited" };
                return new DrawingBorder { Child = presenter };
            })
        };

        using var scene = new DrawingScene(null) { Width = 200, Height = 60 };
        scene.OnLoaded();
        scene.Content = button;
        scene.Measure(200, 60);
        scene.Arrange(new Rect(0, 0, 200, 60));
        scene.UpdateLayout();

        Assert.AreSame(accent, DrawingTextElement.GetForeground(button), "DrawingTemplatedControl.Foreground must sync to DrawingTextElement.Foreground.");
        var border = (DrawingBorder)button.Children[0];
        var presenter = (DrawingContentPresenter)border.Child!;
        var text = (DrawingTextBlock)presenter.PresentedContent!;
        Assert.AreSame(accent, text.EffectiveForeground, "DrawingContentPresenter with unset local Foreground must preserve inherited Foreground.");

        var updated = new SolidColorBrush(Color.FromArgb(255, 244, 63, 94));
        button.Foreground = updated;
        Assert.AreSame(updated, DrawingTextElement.GetForeground(button));
        Assert.AreSame(updated, text.EffectiveForeground);
    }

    [TestMethod]
    public void TemplatedControlForegroundMirrorKeepsLocalTextForegroundAndNotifiesOnce()
    {
        var accent = new SolidColorBrush(Color.FromArgb(255, 16, 185, 129));
        var local = new SolidColorBrush(Color.FromArgb(255, 99, 102, 241));
        using var button = new DrawingButton { Theme = null };
        var names = new List<string?>();
        button.PropertyChanged += (_, args) => names.Add(args.PropertyName);

        button.Foreground = accent;
        Assert.AreSame(accent, DrawingTextElement.GetForeground(button));
        CollectionAssert.AreEqual(new[] { nameof(DrawingButton.Foreground) }, names.Where(n => n == nameof(DrawingButton.Foreground)).ToArray(),
            "The control and its text mirror share one name; the change is reported once.");

        DrawingTextElement.SetForeground(button, local);
        button.Foreground = new SolidColorBrush(Color.FromArgb(255, 244, 63, 94));
        Assert.AreSame(local, DrawingTextElement.GetForeground(button), "An application's local text foreground outranks the mirror.");
        button.ClearValue(DrawingTextElement.ForegroundProperty);
        Assert.AreSame(button.Foreground, DrawingTextElement.GetForeground(button));

        button.Foreground = null;
        Assert.IsNull(DrawingTextElement.GetForeground(button), "Clearing the control's Foreground withdraws the mirror.");
    }
}
