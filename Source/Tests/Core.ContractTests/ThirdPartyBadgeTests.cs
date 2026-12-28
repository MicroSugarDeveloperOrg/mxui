using System.ComponentModel;
using MicroSugar.Mxui;
using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.ThirdPartyBadgeTests;

[TestClass]
public sealed class ThirdPartyBadgeTests
{
    private static void Check(bool condition, string message)
    { if (!condition) throw new InvalidOperationException(message); }
    [TestMethod]
    public void ThirdPartyTemplateUsesPublicLayoutAndRetiresBorrowedContent()
    {
        using var scene = new DrawingScene();
        scene.Resources.MergedDictionaries.Add(ThirdPartyBadge.Create());
        using var content = new DrawingPanel { Width = 80, Height = 40 };
        using var badge = new DrawingBadge { Content = content, Count = 108 };
        scene.Children.Add(badge);
        badge.Measure(800, 600); badge.Arrange(new Rect(0, 0, 80, 40));
        var marker = badge.TemplateNameScope!.Get<DrawingContentPresenter>("marker");
        Check(badge.DisplayCount == "99+" && marker.Content as string == "99+", "Count and template binding");
        Check(badge.DesiredSize == new Size(80, 40), "Overlay must not consume content space");
        Check(marker.LayoutRect == new Rect(68, -9, 24, 18), "Independent template overlay geometry");
        badge.Offset = new Point(4, 3); badge.UpdateLayout();
        Check(marker.LayoutRect == new Rect(72, -6, 24, 18), "Live offset");
        badge.FlowDirection = DrawingFlowDirection.RightToLeft; badge.UpdateLayout();
        Check(marker.LayoutRect.X == -16, "Logical overlay follows RTL");
        badge.Count = 0; Check(!badge.IsIndicatorVisible && !marker.IsVisible, "Zero hides");
        badge.ShowZero = true; Check(marker.IsVisible && badge.DisplayCount == "0", "Show zero");
        badge.Count = null; badge.Status = BadgeStatus.Processing;
        Check(badge.IsDot && badge.IsIndicatorVisible && badge.DisplayCount == "", "Status without theme behavior");
        var oldRoot = badge.TemplateRoot!;
        // A custom layout reads only the public data interface, without the built-in presenter.
        badge.Template = new DrawingControlTemplate(owner => new InterfaceLayout((IDrawingBadge)owner));
        badge.Count = 12; Check(((InterfaceLayout)badge.TemplateRoot!).Value == "12", "Custom layout sees live interface state");
        Check(oldRoot.IsDisposed && !content.IsDisposed && content.VisualParent is null, "Template cleanup preserves user content");
        badge.Theme = null; badge.Template = null;
        Check(content.LogicalParent == badge && content.VisualParent is null, "Lookless content ownership");
        using var ribbon = new DrawingBadgeRibbon { Content = new DrawingPanel { Width = 80, Height = 40 } };
        DrawingContentPresenter? ribbonMarker = null;
        ribbon.Template = new DrawingControlTemplate(_ =>
        {
            var root = new DrawingBadgePresenter { RibbonInset = 7, ClipToBounds = false };
            var body = new DrawingContentPresenter(); DrawingBadgePresenter.SetPart(body, BadgePresenterPart.Content);
            ribbonMarker = new DrawingContentPresenter { Width = 30, Height = 20 }; DrawingBadgePresenter.SetPart(ribbonMarker, BadgePresenterPart.Indicator);
            root.Children.Add(body); root.Children.Add(ribbonMarker); return root;
        }, context => context.PresentContent((DrawingContentPresenter)((DrawingBadgePresenter)context.Root).Children[0]));
        ribbon.Measure(800, 600); ribbon.Arrange(new Rect(0, 0, 80, 40));
        Check(ribbonMarker!.LayoutRect.X == 57, "Independent ribbon end");
        ribbon.Placement = BadgeRibbonPlacement.Start; ribbon.UpdateLayout(); Check(ribbonMarker.LayoutRect.X == -7, "Independent ribbon start");
        ribbon.FlowDirection = DrawingFlowDirection.RightToLeft; ribbon.UpdateLayout(); Check(ribbonMarker.LayoutRect.X == 57, "Independent ribbon RTL start");
    }
    private sealed class InterfaceLayout : DrawingPanel
    {
        private readonly IDrawingBadge _badge;
        private readonly INotifyPropertyChanged _notifications;
        public string Value { get; private set; }
        public InterfaceLayout(IDrawingBadge badge)
        { _badge = badge; _notifications = (INotifyPropertyChanged)badge; Value = badge.DisplayCount; _notifications.PropertyChanged += Changed; }
        private void Changed(object? sender, PropertyChangedEventArgs e) { Value = _badge.DisplayCount; InvalidateMeasure(); }
        protected override void OnDispose() { _notifications.PropertyChanged -= Changed; base.OnDispose(); }
    }
}
