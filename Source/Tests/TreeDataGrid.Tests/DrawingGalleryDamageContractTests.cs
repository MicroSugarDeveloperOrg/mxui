extern alias GalleryFeature;

using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.DrawControls.TreeDataGrid.Styles;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using GalleryFeature::MicroSugar.Mxui.GallerySample;
using GalleryFeature::MicroSugar.Mxui.GallerySample.ViewModels;

namespace MicroSugar.Mxui.ContractTests;

[TestClass, DoNotParallelize]
public sealed partial class DrawingGalleryDamageContractTests
{
    [TestMethod]
    public void GalleryHoverAndNavigationPreservePartialDamage()
    {
        var application = TestAppContext.EnsureInitialized();
        var savedTheme = application.RequestedThemeVariant;
        application.RequestedThemeVariant = ThemeVariant.Light;
        using var scene = new DrawingScene();
        scene.Styles.Add(new AntDesignTheme());
        scene.Styles.Add(new AntDesignTreeDataGridTheme());
        var vm = new GalleryWindowViewModel();
        using var shell = new GalleryShell();
        shell.Attach(vm);
        scene.Content = new DrawingInputPaneAvoidance { Child = shell };
        var appearance = GalleryAppearance.Create().AttachScope(scene);

        var host = new DamageSurfaceHost();
        using var controller = new RenderSurfaceController(host) { Renderer = scene.CreateRenderer() };
        var phase = "init";
        EventHandler onInvalidated = (_, _) =>
        {
            if (!scene.HasPendingDamage) controller.InvalidateContinuation();
            else if (scene.PendingDamage is { } damage) controller.InvalidateVisual(damage);
            else controller.InvalidateVisual();
        };
        scene.Invalidated += onInvalidated;
        var fullReasons = new List<string>();
        var prevSink = RenderPerformanceDiagnostics.Sink;
        RenderPerformanceDiagnostics.Sink = (stage, subject, _) =>
        {
            if (stage == "Scene.Damage.Full") fullReasons.Add($"{phase}: {subject}");
        };

        try
        {
            void Step(string name, Action act)
            {
                phase = name;
                act();
                host.RenderPending(controller);
            }

            Step("frame1", () => scene.OnLoaded());
            Step("frame2", () => { });

            // Hover over 3 menu items in left sidebar must stay partial (sidebar/item bounds, not 1280x800 full).
            Step("hover1", () => scene.OnPointerMoved(new PointerEventArgs(PointerPhase.Moved, PointerDeviceType.Mouse) { X = 100, Y = 120 }));
            Assert.IsNotNull(host.RenderedDamage, "First hover must retain bounded partial damage.");
            Assert.IsTrue(host.RenderedDamage!.Value.Width < 300, $"Expected sidebar partial width, got {host.RenderedDamage}");

            Step("hover2", () => scene.OnPointerMoved(new PointerEventArgs(PointerPhase.Moved, PointerDeviceType.Mouse) { X = 100, Y = 160 }));
            Assert.IsNotNull(host.RenderedDamage, "Hover transition must retain bounded partial damage.");
            Assert.IsTrue(host.RenderedDamage!.Value.Width < 300 && host.RenderedDamage.Value.Height < 100,
                $"Expected menu item partial damage, got {host.RenderedDamage}");

            Step("hover3", () => scene.OnPointerMoved(new PointerEventArgs(PointerPhase.Moved, PointerDeviceType.Mouse) { X = 100, Y = 200 }));
            Assert.IsNotNull(host.RenderedDamage, "Hover movement must retain bounded partial damage.");
            Assert.IsTrue(host.RenderedDamage!.Value.Width < 300 && host.RenderedDamage.Value.Height < 200,
                $"Expected menu item pair partial damage, got {host.RenderedDamage}");

            // Switch to Button page
            Step("button-page", () => vm.SelectedKey = "button");

            // Wheel scroll on main content
            Step("wheel", () => scene.OnPointerWheelChanged(new PointerEventArgs(PointerPhase.WheelChanged, PointerDeviceType.Mouse) { X = 600, Y = 300, DeltaY = -300 }));
            Assert.IsNotNull(host.RenderedDamage, "Wheel scroll must retain bounded content-area damage.");

            // Switch to Avatar page (with badges + interaction borders) & hover
            Step("avatar-page", () => vm.SelectedKey = "avatar");
            Assert.IsNotNull(host.RenderedDamage, "Avatar page with DrawingBadge/AntDesignInteractionBorder must retain bounded damage.");
            Assert.IsFalse(fullReasons.Any(reason => reason.StartsWith("avatar-page:", StringComparison.Ordinal)),
                "Avatar page must not trigger Unbounded element fallbacks.");

            Step("avatar-hover", () => scene.OnPointerMoved(new PointerEventArgs(PointerPhase.Moved, PointerDeviceType.Mouse) { X = 100, Y = 240 }));
        }
        finally
        {
            RenderPerformanceDiagnostics.Sink = prevSink;
            scene.Invalidated -= onInvalidated;
            appearance.Dispose();
            application.RequestedThemeVariant = savedTheme;
        }
    }
}
