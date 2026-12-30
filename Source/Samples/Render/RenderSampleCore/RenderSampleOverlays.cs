using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.RenderSample;

/// <summary>Same-surface overlays use the selected software/GPU backend and the live global theme.</summary>
public sealed class RenderSampleOverlays : DrawingStack
{
    private readonly DrawingDrawer _drawer;
    private readonly DrawingOverlayMessageBox _message;
    private readonly DrawingStack _body;
    private readonly DrawingTextBlock _status;
    private readonly List<DrawingNotification> _notices = new();
    public RenderSampleOverlays()
    {
        Spacing = 16;
        Children.Add(new DrawingTextBlock { Text = "抽屉、通知与消息框绘制在当前场景内；切换明暗主题或主色会实时生效。", Wrapping = TextLayoutWrapping.Wrap });
        var openPopup = new DrawingButton { Content = "打开普通弹层", Height = 40 };
        var popupContent = new DrawingStack { Spacing = 8, Margin = new Thickness(12) };
        popupContent.Children.Add(new DrawingTextBox { AutomationName = "普通弹层输入", Width = 280, Height = 36 });
        var popup = new DrawingPopup { PlacementTarget = openPopup, PresentationMode = DrawingPopupPresentationMode.Scene,
            MatchTargetWidth = false, Width = 320, MaxWidth = 320, Content = popupContent };
        popupContent.Children.Add(new DrawingButton { Content = "关闭普通弹层", Command = new Command(() => popup.Close()) });
        openPopup.Command = new Command(() => popup.IsOpen = true);
        Children.Add(openPopup);
        Children.Add(new DrawingTextBox { AutomationName = "弹层外部输入", Placeholder = "验证弹层关闭后的焦点", Height = 36 });
        var openLightModal = new DrawingButton { Content = "打开可轻关闭模态", Height = 40 };
        var lightModal = new DrawingOverlayPopup { Title = "可轻关闭模态", IsCloseButtonVisible = false,
            IsLightDismissEnabled = true, Width = 320, Content = "按 Escape 或点击遮罩关闭。" };
        openLightModal.Command = new Command(() => lightModal.Show(openLightModal));
        var move = new DrawingCheckBox { Content = "允许拖动对话框标题" };
        move.Command = new Command(() => lightModal.CanMove = move.IsChecked == true);
        Children.Add(move);
        Children.Add(openLightModal);
        _body = new DrawingStack { Spacing = 16 };
        _body.Children.Add(new DrawingTextBlock { Text = "保留当前页面上下文，可以在抽屉内编辑。", Wrapping = TextLayoutWrapping.Wrap });
        _body.Children.Add(new DrawingTextBox { AutomationName = "抽屉中的输入框", Placeholder = "抽屉中的输入框" });
        var finish = new DrawingButton { Content = "完成并关闭", Height = 40 }; finish.StyleClasses.Add("primary");
        _body.Children.Add(finish);
        _drawer = new DrawingDrawer { Title = "抽屉 / Drawer", Content = _body, CanResize = true, MinExtent = 280 }; // drag the inner edge
        finish.Command = _drawer.CloseCommand;
        var nestedBody = new DrawingStack { Spacing = 8 };
        nestedBody.Children.Add(new DrawingTextBlock { Text = "按 Escape 或点击遮罩关闭此消息框，并返回抽屉按钮。", Wrapping = TextLayoutWrapping.Wrap });
        nestedBody.Children.Add(new DrawingTextBox { AutomationName = "消息框中的输入框" });
        var nestedMessage = new DrawingOverlayMessageBox { Title = "抽屉中的确认框", Content = nestedBody,
            Buttons = MessageBoxButtons.OkCancel, IsLightDismissEnabled = true };
        var nestedButton = new DrawingButton { Content = "抽屉内打开消息框" };
        nestedButton.Command = new Command(() => { if (!nestedMessage.IsOpen) nestedMessage.Show(nestedButton); });
        _body.Children.Add(nestedButton);
        foreach (var edge in new[] { DrawerEdge.Left, DrawerEdge.Top, DrawerEdge.Right, DrawerEdge.Bottom })
        {
            var open = new DrawingButton { Content = "打开抽屉：" + edge, Height = 40 };
            open.Click += (_, _) => { _drawer.StyleClasses.Remove("large"); _drawer.Edge = edge; _drawer.Show(open); }; Children.Add(open);
        }
        var largeDrawer = new DrawingButton { Content = "大尺寸抽屉 / 736", Command = new Command(() => { _drawer.StyleClasses.Add("large"); _drawer.Edge = DrawerEdge.Right; _drawer.Show(this); }) }; Children.Add(largeDrawer);
        var noticeButton = new DrawingButton { Content = "通知：多次点击可验证堆叠和自动关闭", Height = 40 };
        var nextKind = 0;
        noticeButton.Click += (_, _) =>
        {
            var notice = new DrawingNotification { Title = "Notification " + (nextKind + 1),
                ShowProgress = true, Content = "超过 3 条折叠，悬停展开。4.5 秒后关闭；鼠标悬停或键盘焦点位于通知内时暂停。", Kind = (NotificationKind)(nextKind++ % 4) };
            _notices.Add(notice);
            notice.Closed += (_, _) => { _notices.Remove(notice); };
            if (!notice.Show(noticeButton)) { _notices.Remove(notice); }
        };
        Children.Add(noticeButton);
        Children.Add(new DrawingButton { Content = "一次添加 5 条堆叠通知（含倒计时进度）", Command = new Command(() => { for (var i = 0; i < 5; i++) noticeButton.OnClick(); }) });
        Children.Add(new DrawingButton { Content = "从业务状态切换全部通知展开 / 收起", Command = new Command(() => { var expanded = !_notices.Any(n => n.IsStackExpanded); foreach (var notice in _notices) notice.IsStackExpanded = expanded; }) });
        foreach (var position in new[] { NotificationPlacement.TopLeft, NotificationPlacement.TopRight, NotificationPlacement.BottomLeft, NotificationPlacement.BottomRight })
        {
            var showNotice = new DrawingButton { Content = "通知位置：" + position };
            showNotice.Command = new Command(() => { var notice = new DrawingNotification { Title = "Notification / " + position, Content = "类型图标、换行正文与关闭按钮；停留暂停倒计时。", Position = position, Kind = NotificationKind.Success }; _notices.Add(notice); notice.Closed += (_, _) => { _notices.Remove(notice); }; if (!notice.Show(showNotice)) { _notices.Remove(notice); } }); Children.Add(showNotice);
        }
        _message = new DrawingOverlayMessageBox { Title = "确认操作 / Overlay MessageBox",
            Content = "该消息框不创建原生窗口。Tab / Shift+Tab 在框内循环；Escape 或关闭按钮返回 None。", Buttons = MessageBoxButtons.YesNoCancel };
        _status = new DrawingTextBlock { Text = "选择消息框结果后在这里显示。" };
        var messageButton = new DrawingButton { Content = "打开消息框：是 / 否 / 取消", Height = 40 };
        messageButton.Click += async (_, _) =>
        {
            if (_message.IsOpen) return;
            var result = await _message.ShowAsync(messageButton);
            if (MxuiApplication.SharedApplication?.Dispatcher is { } dispatcher)
                dispatcher.Invoke(() => { if (!IsDisposed) _status.Text = "Result: " + result; });
            else if (!IsDisposed) _status.Text = "Result: " + result;
        };
        Children.Add(messageButton);
        Children.Add(new DrawingButton { Content = "Modal 居中 / 顶部 100", Command = new Command(() => _message.IsCentered = !_message.IsCentered) });
        Children.Add(new DrawingTextBlock { Text = "Drawer 四个方向均有滑入/滑出；Modal 支持顶部或居中。统一关闭动效后交互与结果仍有效。", Wrapping = TextLayoutWrapping.Wrap }); Children.Add(_status);
    }
}
