using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Standard NotificationCard.CloseOnClick on content: clicking a button inside a notification card closes the card
/// (the card's own <see cref="DrawingNotification.CloseOnClick"/> closes it on any click of the card).</summary>
public static class DrawingNotificationCard
{
    public static readonly BindableProperty<DrawingElement, bool> CloseOnClickProperty =
        BindableProperty<DrawingElement, bool>.CreateAttached(typeof(DrawingNotificationCard), "NotificationCardCloseOnClick", false,
            propertyChanged: static (element, _, close) =>
            {
                if (element is not DrawingButton button) return;
                button.Click -= Clicked;
                if (close) button.Click += Clicked;
            });
    public static bool GetCloseOnClick(DrawingElement element) => element.GetValue(CloseOnClickProperty);
    public static void SetCloseOnClick(DrawingElement element, bool value) => element.SetValue(CloseOnClickProperty, value);

    private static void Clicked(object? sender, ClickEventArgs e)
    {
        for (var node = sender as IDrawingElement; node is not null; node = node.LogicalParent ?? node.VisualParent)
            if (node is DrawingNotification card) { card.Close(); return; }
    }
}
