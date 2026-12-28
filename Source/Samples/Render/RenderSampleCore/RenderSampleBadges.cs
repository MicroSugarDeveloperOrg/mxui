using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.RenderSample;

/// <summary>Self-drawn badge variants; shared by every renderer/platform gallery.</summary>
public sealed class RenderSampleBadges : DrawingStack
{
    public RenderSampleBadges()
    {
        Spacing = 22;
        Children.Add(new DrawingTextBlock { Text = "数字 / 小号 / 红点 / 状态 / 彩色 / Ribbon；切换明暗主题可比较外观。", Wrapping = TextLayoutWrapping.Wrap });
        DrawingWrapPanel Row() { var row = new DrawingWrapPanel { ItemSpacing = 32, LineSpacing = 24, Margin = new Thickness(12), ClipToBounds = false }; Children.Add(row); return row; }
        DrawingBadge Annotate(int? count, BadgeSize size = BadgeSize.Default, bool dot = false) => new()
        { Count = count, Size = size, Dot = dot, Content = new DrawingButton { Content = "消息", Width = 72, Height = 40 } };
        var counts = Row();
        counts.Children.Add(Annotate(5)); counts.Children.Add(Annotate(108)); counts.Children.Add(Annotate(9, BadgeSize.Small)); counts.Children.Add(Annotate(null, dot: true));
        var zeros = Row();
        zeros.Children.Add(new DrawingBadge { Count = 0, ShowZero = true });
        zeros.Children.Add(new DrawingBadge { Count = 1000, OverflowCount = 999 });
        zeros.Children.Add(new DrawingBadge { Count = 6, Background = Brushes.White, Foreground = Brushes.Gray, BorderBrush = Brushes.Gray });
        zeros.Children.Add(new DrawingBadge { Count = 12, Background = new SolidColorBrush(Color.FromArgb(255, 135, 208, 104)) });
        var statuses = Row();
        foreach (var status in new[] { BadgeStatus.Success, BadgeStatus.Error, BadgeStatus.Default, BadgeStatus.Processing, BadgeStatus.Warning })
            statuses.Children.Add(new DrawingBadge { Status = status, Text = status.ToString() });
        var colors = Row();
        foreach (var color in new[] { "pink", "red", "volcano", "orange", "gold", "yellow", "lime", "green", "cyan", "blue", "geekblue", "purple" })
        { var badge = new DrawingBadge { Dot = true, Text = color, Status = BadgeStatus.Default }; badge.StyleClasses.Add(color); colors.Children.Add(badge); }
        var dynamicRow = Row(); var dynamicBadge = Annotate(5); dynamicRow.Children.Add(dynamicBadge);
        var increase = new DrawingButton { Content = "+1", Width = 64, Height = 36 }; increase.Click += (_, _) => dynamicBadge.Count = dynamicBadge.Count.GetValueOrDefault() + 1;
        var decrease = new DrawingButton { Content = "−1", Width = 64, Height = 36 }; decrease.Click += (_, _) => dynamicBadge.Count = Math.Max(0, dynamicBadge.Count.GetValueOrDefault() - 1);
        var toggle = new DrawingButton { Content = "切换红点", Width = 110, Height = 36 }; toggle.Click += (_, _) => dynamicBadge.Dot = !dynamicBadge.Dot;
        dynamicRow.Children.Add(increase); dynamicRow.Children.Add(decrease); dynamicRow.Children.Add(toggle);
        var offset = Annotate(7); offset.Offset = new Point(10, 8); dynamicRow.Children.Add(offset);
        var ribbons = Row();
        foreach (var placement in new[] { BadgeRibbonPlacement.Start, BadgeRibbonPlacement.End })
            ribbons.Children.Add(new DrawingBadgeRibbon { Text = "推荐 / Ribbon", Placement = placement,
                Content = new DrawingContentControl { Content = "自绘卡片", Width = 210, Height = 96, HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center } });
        var rtl = new DrawingBadgeRibbon { Text = "RTL · End", FlowDirection = DrawingFlowDirection.RightToLeft,
            Content = new DrawingContentControl { Content = "RTL 卡片", Width = 210, Height = 96, HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center } };
        rtl.StyleClasses.Add("purple"); ribbons.Children.Add(rtl);
    }
}
