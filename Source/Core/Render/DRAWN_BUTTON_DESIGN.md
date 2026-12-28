# 自绘树与区域级 DrawingScene

此文件取代早期“DrawnButton 继承 Button、每个按钮配一个 Host”的方案。
用户确认：DrawControls 必须与 Controls 独立，自绘控件不接 IViewHandler。

## 已落地的分层

1. DrawControls：IDrawingElement、DrawingElement（BindableObject）、IDrawingButton、DrawingButton。
2. DrawingPanel：自绘父子树和局部矩形布局，不使用 IVirtualView.Parent。
3. DrawingScene：一棵自绘树的根，多个自绘控件共享表面、帧调度、绘制、命中、焦点与捕获。
4. Render/Hosting：通过 IDrawingContent 接入自绘内容，只为区域 DrawingContentView 实现 Handler。
5. Mxui.WinForms.Render/Hosting：直接将 Scene 挂到现有 WinForms 容器，无 MxObject / IViewHandler。

具体 API、所有权与使用方式见 [DrawControls README](../DrawControls/README.md)。

## 两种区域用法

- 普通区域：Native Stack/Grid 中 Native 控件与一个或多个自绘 Scene 分别占据区域。
- 覆盖区域：在 Native 容器内放前置自绘 Scene。当前 WinForms 是不透明子表面置顶，
  不能将其当作支持透明 WebView 合成或点击穿透；这些是后续单独的平台能力。

## 尚未完成

自绘 Stack/Grid 自动布局、任意变换命中、事件冒泡、多活动指针、主题、无障碍、
WebView 透明覆盖和穿透、Wasm/其他平台适配，以及各平台真实窗口/浏览器验收。
