using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.GallerySample;

/// <summary>A list and its details in one place. The colored picture moves between them.</summary>
internal sealed class ConnectedAnimationExample : DrawingBorder
{
    private static readonly (string Name, Color Color)[] Items =
        [("海蓝", Color.FromRgb(22, 119, 255)), ("珊瑚", Color.FromRgb(255, 122, 69)), ("松绿", Color.FromRgb(19, 168, 118))];

    public ConnectedAnimationExample() { Height = 200; ShowList(null); }

    private static DrawingBorder Picture(int index, double width, double height, double radius) => new()
    {
        Width = width, Height = height, CornerRadius = new CornerRadius(radius), Background = new SolidColorBrush(Items[index].Color),
        HorizontalAlignment = HorizontalAlignment.Left
    };

    private void ShowList(int? from)
    {
        var row = new DrawingSpace { Spacing = 16, Wrap = true, VerticalAlignment = VerticalAlignment.Top };
        DrawingBorder? target = null;
        for (var index = 0; index < Items.Length; index++)
        {
            var item = index; var picture = Picture(item, 84, 56, 8);
            if (item == from) target = picture;
            row.Children.Add(new DrawingButton
            {
                AutomationName = Items[item].Name, Height = 96, Content = new DrawingStack { Spacing = 6, Children = { picture, new DrawingTextBlock { Text = Items[item].Name } } },
                Command = new Command(() => { DrawingConnectedAnimation.Prepare("picture", picture); ShowDetails(item); })
            });
        }
        Child = row;
        if (target is not null) Start(target);
    }

    private void ShowDetails(int item)
    {
        var picture = Picture(item, 220, 140, 16);
        var text = new DrawingStack
        {
            Spacing = 12, VerticalAlignment = VerticalAlignment.Top,
            Children =
            {
                new DrawingTextBlock { Text = Items[item].Name, FontSize = 24 },
                new DrawingButton { Content = "返回列表", HorizontalAlignment = HorizontalAlignment.Left,
                    Command = new Command(() => { DrawingConnectedAnimation.Prepare("picture", picture); ShowList(item); }) }
            }
        };
        Child = new DrawingSpace { Spacing = 20, Wrap = true, VerticalAlignment = VerticalAlignment.Top, Children = { picture, text } };
        Start(picture, text);
    }

    private static void Start(DrawingElement target, params DrawingElement[] others)
        => DrawingConnectedAnimation.TryStart("picture", target, new() { CoordinatedElements = others });
}
