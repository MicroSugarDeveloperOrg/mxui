using MicroSugar.Mxui;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.HotReload;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace HotReloadTests;

public sealed partial class ReloadTests
{
    [TestMethod]
    public async Task EquivalentCompiledBackgroundDeclarationsRetainLiveResourceContributions()
    {
        using var dispatcher = new Dispatcher(); HotReloadService reload = null!; DrawingScene scene = null!;
        DrawingBorder target = null!; IDrawingStyle first = null!;
        DrawingStyleSheet Create() => new([new(DrawingStyleSelector.ForType<DrawingBorder>(), [
            DrawingCssBackground.CreateImageSetter(new DrawingCssBackgroundPart(null, true)),
            DrawingCssBackground.CreateColorSetter( new DrawingCssBackgroundPart(new DrawingStyleResourceReference("paper"), false)),
            new(DrawingElement.BackgroundProperty, DrawingCssBackground.Instance)])]);
        await dispatcher.InvokeAsync(() =>
        {
            scene = new(null); target = new(); scene.Content = target; scene.Resources["paper"] = Brushes.Blue;
            reload = new(dispatcher); reload.TrackScene(scene); reload.RegisterStyles("appearance", scene.Styles, Create); first = scene.Styles[0];
            Assert.AreEqual(Brushes.Blue, target.Background);
        });
        try
        {
            var result = await MetadataRefresh(reload, typeof(ReloadTests));
            await dispatcher.InvokeAsync(() =>
            {
                Assert.AreEqual(0, result.UpdatedTargets); Assert.AreSame(first, scene.Styles[0]);
                scene.Resources["paper"] = Brushes.Red; Assert.AreEqual(Brushes.Red, target.Background);
            });
        }
        finally { await dispatcher.InvokeAsync(() => { reload.Dispose(); scene.Dispose(); }); }
    }

    [TestMethod, DataRow("resource"), DataRow("image"), DataRow("shorthand"), DataRow("factory")]
    public async Task ChangedCompiledBackgroundInputsStillReplaceTheStyle(string change)
    {
        using var dispatcher = new Dispatcher(); HotReloadService reload = null!; DrawingScene scene = null!;
        IDrawingStyle first = null!; var next = false;
        DrawingStyleSheet Create() => new([new(DrawingStyleSelector.ForType<DrawingBorder>(), [DrawingCssBackground.CreateColorSetter(
            new DrawingCssBackgroundPart(change == "factory" ? new DrawingStyleValueFactory((_, _) => Brushes.Blue) :
                new DrawingStyleResourceReference(next && change == "resource" ? "other" : "paper"), next && change == "image", !(next && change == "shorthand"))),
            new(DrawingElement.BackgroundProperty, DrawingCssBackground.Instance)])]);
        await dispatcher.InvokeAsync(() =>
        {
            scene = new(null); scene.Content = new DrawingBorder(); scene.Resources["paper"] = Brushes.Blue; scene.Resources["other"] = Brushes.Red;
            reload = new(dispatcher); reload.TrackScene(scene); reload.RegisterStyles("appearance", scene.Styles, Create); first = scene.Styles[0]; next = true;
        });
        try
        {
            var result = await MetadataRefresh(reload, typeof(ReloadTests));
            await dispatcher.InvokeAsync(() => { Assert.AreEqual(1, result.UpdatedTargets); Assert.AreNotSame(first, scene.Styles[0]); });
        }
        finally { await dispatcher.InvokeAsync(() => { reload.Dispose(); scene.Dispose(); }); }
    }

    [TestMethod]
    public async Task EquivalentStaticStylesRetainLiveResourcesSelectorsOverridesAndSourceLocations()
    {
        using var dispatcher = new Dispatcher();
        HotReloadService reload = null!; DrawingScene scene = null!; DrawingButton button = null!;
        DrawingStyleSheet first = null!, beforeUnknown = null!; var generation = 0; var changes = 0;
        DrawingStyleSheet Create()
        {
            var sheet = new DrawingStyleSheet([
                new(DrawingStyleSelector.ForType<DrawingButton>().And(DrawingStyleSelector.ForClass("target")), [
                    new(DrawingElement.WidthProperty, new DrawingStyleVariableReference("--width", 10d)),
                    new(DrawingElement.BackgroundProperty, new SolidColorBrush(Colors.Blue))])],
                [new("--width", new DrawingStyleResourceReference("width"))]);
            var hash = new string(generation == 0 ? 'A' : 'B', 64);
            DrawingSourceMap.Set(sheet.Rules[0], new("style.mxcss", hash, ++generation, 0, generation, 4));
            return sheet;
        }
        await dispatcher.InvokeAsync(() =>
        {
            scene = new(null); scene.Resources["width"] = 50d;
            button = new() { Theme = null }; button.StyleClasses.Add("target"); scene.Children.Add(button);
            reload = new(dispatcher); reload.TrackScene(scene); reload.RegisterStyles("appearance", scene.Styles, Create);
            first = (DrawingStyleSheet)scene.Styles[0]; scene.Styles.CollectionChanged += (_, _) => changes++;
            Assert.AreEqual(50d, button.Width);
        });
        try
        {
            var result = await MetadataRefresh(reload, typeof(ReloadTests));
            await dispatcher.InvokeAsync(() =>
            {
                Assert.AreEqual(0, result.UpdatedTargets); Assert.AreEqual(0, changes);
                Assert.AreSame(first, scene.Styles[0]); Assert.AreEqual(2, DrawingSourceMap.Get(first.Rules[0])!.StartLine);
                Assert.AreEqual(new string('B', 64), DrawingSourceMap.Get(first.Rules[0])!.ContentHash);
                scene.Resources["width"] = 73d; Assert.AreEqual(73d, button.Width);
                button.StyleClasses.Remove("target"); Assert.IsTrue(double.IsNaN(button.Width));
                button.StyleClasses.Add("target"); Assert.AreEqual(73d, button.Width);
                button.Width = 91; scene.Resources["width"] = 82d; Assert.AreEqual(91d, button.Width);
                button.ClearValue(DrawingElement.WidthProperty); Assert.AreEqual(82d, button.Width);
                Refresh(reload); Assert.AreNotSame(first, scene.Styles[0], "Manual refresh retains the full replacement path.");
                beforeUnknown = (DrawingStyleSheet)scene.Styles[0];
            });
            await MetadataRefresh(reload); // Empty/unknown metadata keeps the same conservative fallback.
            await dispatcher.InvokeAsync(() => Assert.AreNotSame(beforeUnknown, scene.Styles[0]));
        }
        finally { await dispatcher.InvokeAsync(() => { reload.Dispose(); scene.Dispose(); }); }
    }

    [TestMethod]
    [DataRow("value")] [DataRow("selector-kind")] [DataRow("selector-property")]
    [DataRow("selector-combinator")] [DataRow("selector-position")] [DataRow("priority")]
    [DataRow("specificity")] [DataRow("variable")] [DataRow("fallback")]
    [DataRow("removed-rule")] [DataRow("factory")] [DataRow("template")] [DataRow("animation")]
    [DataRow("custom-value")] [DataRow("source-maps-disabled")]
    public async Task ChangedOrExecutableStyleDeclarationsKeepConservativeRefresh(string change)
    {
        using var dispatcher = new Dispatcher();
        HotReloadService reload = null!; DrawingScene scene = null!; DrawingStyleSheet first = null!;
        var next = false;
        var sharedFactory = new DrawingStyleValueFactory((_, _) => next ? 22d : 11d);
        var sharedTemplate = new DrawingControlTemplate(_ => new DrawingBorder());
        var animation = DrawingStyleAnimation.ForDouble(DrawingElement.OpacityProperty,
            new([new DrawingKeyframe<double>(0, 1), new DrawingKeyframe<double>(1, .5)], TimeSpan.FromSeconds(1)));
        var customValue = new EqualLookingValue();
        DrawingStyleSheet Create()
        {
            var selector = change switch
            {
                "selector-kind" when next => DrawingStyleSelector.OfType<DrawingButton>(),
                "selector-property" => DrawingStyleSelector.PropertyEquals(DrawingControl.IsEnabledProperty, !next),
                "selector-combinator" => next ? DrawingStyleSelector.ForType<DrawingButton>().ChildOf(DrawingStyleSelector.Scope) :
                    DrawingStyleSelector.ForType<DrawingButton>().DescendantOf(DrawingStyleSelector.Scope),
                "selector-position" => DrawingStyleSelector.ForType<DrawingButton>().And(DrawingStyleSelector.NthChild(2, next ? 1 : 0)),
                _ => DrawingStyleSelector.ForType<DrawingButton>()
            };
            object value = change switch
            {
                "factory" => sharedFactory,
                "variable" => new DrawingStyleVariableReference("--width"),
                "fallback" => new DrawingStyleVariableReference("--absent", next ? 22d : 11d),
                _ => next && change == "value" ? 22d : 11d
            };
            DrawingStyleRule[] rules = next && change == "removed-rule" ? [] : [new(selector,
                change == "template" ? [new(DrawingTemplatedControl.TemplateProperty, sharedTemplate)] :
                    change == "custom-value" ? [new(DrawingButton.ContentProperty, customValue)] : [new(DrawingElement.WidthProperty, value)],
                next && change == "priority" ? BindableValuePriority.StyleTrigger : BindableValuePriority.Style,
                animations: change == "animation" ? [animation] : null,
                useSelectorSpecificity: !(next && change == "specificity"))];
            var sheet = new DrawingStyleSheet(rules, change == "variable" ? [new("--width", next ? 22d : 11d)] : null);
            if (change == "source-maps-disabled" && !next)
                DrawingSourceMap.Set(sheet, new("style.mxcss", new string('A', 64), 0, 0, 0, 1));
            return sheet;
        }
        await dispatcher.InvokeAsync(() =>
        {
            scene = new(null); scene.Children.Add(new DrawingButton { Theme = null });
            reload = new(dispatcher); reload.TrackScene(scene); reload.RegisterStyles("appearance", scene.Styles, Create);
            first = (DrawingStyleSheet)scene.Styles[0]; next = true;
        });
        try
        {
            var result = await MetadataRefresh(reload, typeof(ReloadTests));
            await dispatcher.InvokeAsync(() =>
            {
                Assert.AreEqual(1, result.UpdatedTargets); Assert.AreNotSame(first, scene.Styles[0]);
                if (change is "value" or "factory" or "variable" or "fallback") Assert.AreEqual(22d, ((DrawingButton)scene.Children[0]).Width);
            });
        }
        finally { await dispatcher.InvokeAsync(() => { reload.Dispose(); scene.Dispose(); }); }
    }

    private sealed class EqualLookingValue
    {
        public override bool Equals(object? obj) => true;
        public override int GetHashCode() => 0;
    }
}
