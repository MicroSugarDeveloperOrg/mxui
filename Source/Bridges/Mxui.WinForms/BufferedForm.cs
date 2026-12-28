using System.Runtime.InteropServices;

namespace MicroSugar.Mxui.WinForms;

/// <summary>
/// 开了双缓冲、并在尺寸变化时自动重绘的 <see cref="Form"/>。
///
/// <para>
/// 与 <c>BufferedPanel</c> 是同一个东西的两种宿主：窗口客户区一旦要自绘背景
/// （渐变没有"一个属性就能收下"的落点，只能挂 <c>Paint</c> 画），就必须同时解决两件事：
/// <list type="bullet">
/// <item><b>闪烁</b> —— 默认绘制路径下"擦背景 + 画前景"是两次可见的写屏，
/// 于是尺寸一变就能看到底色一闪。要开 <see cref="Control.DoubleBuffered"/>。</item>
/// <item><b>尺寸变化不重绘</b> —— <c>Paint</c> 只在系统认为"需要重绘"时触发，
/// 拉伸窗口未必触发。要开 <see cref="Control.ResizeRedraw"/>。</item>
/// </list>
/// 这两个开关都是 <c>protected</c>，所以必须有一个派生类才能打开它们 ——
/// 此外，顶层窗口需要让 Windows 线性换算跨屏时的外窗尺寸，不能采用 WinForms
/// 在 <c>AutoScaleMode.None</c> 下为它计算的候选尺寸（见 <see cref="WndProc"/>）。
/// 本类型不持有画笔，也不参与属性映射。
/// 为什么不能像某些做法那样用反射写 protected 属性：那会在目标框架改名时静默失效，
/// 而且这种"派生一个类"的成本本来就是零。
/// </para>
/// </summary>
internal sealed partial class BufferedForm : Form, IWinFormsWindowAlphaHost
{
    const int WM_NCCALCSIZE = 0x0083;
    const int WM_GETMINMAXINFO = 0x0024;
    const int WM_GETDPISCALEDSIZE = 0x02E4;

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        // Mxui may create the handle before StartPosition and the final size are mapped.
        // Form reapplies native centering on load for modal dialogs. Ordinary windows
        // need the same placement after their initial content sizing.
        if (IsDisposed || Modal || WindowState != FormWindowState.Normal) return;
        if (StartPosition == FormStartPosition.CenterScreen)
            CenterToScreen();
        else if (StartPosition == FormStartPosition.CenterParent && Owner is not null)
            CenterToParent();
    }

    bool _inputTransparent;
    private WindowInputRegion? _inputRegion;
    private PlatformInput.WindowsIndependentInputRegion? _independentInput;
    internal bool UsesIndependentSoftwareInput => _perPixelAlpha && !UsesGpuComposition && _inputRegion is not null;
    internal void RecoverPresentation()
    {
        if (Disposing || IsDisposed || !IsHandleCreated) throw new InvalidOperationException("The window is no longer available.");
        ApplyInputTransparent(); _independentInput?.RecreatePresentation();
        if (!UsesGpuComposition) ComposeSoftware();
    }
    private WindowShape? _windowShape;
    internal void SetWindowShape(WindowShape? shape)
    {
        _windowShape = shape;
        if (UsesGpuComposition || UsesIndependentSoftwareInput) ApplyInputTransparent();
    }
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal WindowInputRegion? InputRegion
    {
        get => _inputRegion;
        set
        {
            if (ReferenceEquals(value, _inputRegion)) return;
            var previous = UsesIndependentSoftwareInput;
            _inputRegion = value;
            if (UsesIndependentSoftwareInput) { Opacity = 1; AllowTransparency = false; }
            if (previous != UsesIndependentSoftwareInput && IsHandleCreated && !Disposing && !IsDisposed)
            {
                RecreateHandle();
                if (_softwareComposite is not null && _perPixelAlpha && !UsesGpuComposition)
                { EnsureSoftwareAlpha(); ComposeSoftware(); }
            }
            ApplyInputTransparent();
        }
    }
    internal void DetachInputRegion()
    {
        _independentInput?.Dispose(); _independentInput = null;
        InputRegion = null; _inputTransparent = false;
        if (!UsesGpuComposition && !Disposing && !IsDisposed) ApplyInputTransparent();
    }
    private bool _perPixelAlpha, _alphaPresented;
    internal bool HasAlphaPresentation => _alphaPresented;
    private double _alphaOpacity = 1;
    private bool _gpuPresenter;
    internal bool UsesGpuComposition => (_gpuPresenter || _alphaSurfaces.Values.Any(s => s.Gpu)) && _perPixelAlpha;
    bool IWinFormsWindowAlphaHost.UsesGpuComposition => UsesGpuComposition;
    double IWinFormsWindowAlphaHost.AlphaOpacity => _alphaOpacity;
    public event EventHandler? AlphaChanged;
    void IWinFormsWindowAlphaHost.SetGpuPresenter(bool enabled)
    {
        var previous = UsesGpuComposition;
        _gpuPresenter = enabled;
        if (UsesGpuComposition || UsesIndependentSoftwareInput) { Opacity = 1; AllowTransparency = false; }
        if (previous != UsesGpuComposition && IsHandleCreated && !Disposing && !IsDisposed) RecreateHandle();
    }
    nint IWinFormsWindowAlphaHost.GetCompositionWindow(Control surface)
    {
        // HWND creation can relocate the form. Establish its native client origin
        // before comparing it with the child's PointToScreen result.
        if (UsesGpuComposition) _ = Handle;
        if (!UsesGpuComposition || FormBorderStyle != FormBorderStyle.None || surface.FindForm() != this)
            throw new NotSupportedException("GPU transparency requires a borderless window and a mounted drawing surface.");
        ApplyInputTransparent();
        return _independentInput!.PresentationWindow;
    }
    bool IWinFormsWindowAlphaHost.UsesPerPixelAlpha => _perPixelAlpha;
    internal void SetPerPixelAlpha(bool enabled, double opacity)
    {
        if (enabled && _alphaSurfaces.Values.Any(s => s.Gpu) && _alphaSurfaces.Values.Any(s => !s.Gpu))
            throw new NotSupportedException("A transparent window cannot mix software and GPU surface modes.");
        var changed = _perPixelAlpha != enabled;
        var gpuBefore = UsesGpuComposition;
        var softwareBefore = UsesIndependentSoftwareInput;
        var opacityChanged = _alphaOpacity != Math.Clamp(opacity, 0, 1);
        _perPixelAlpha = enabled;
        _alphaOpacity = Math.Clamp(opacity, 0, 1);
        if (changed && _alphaPresented && IsHandleCreated && !UsesIndependentSoftwareInput)
        {
            // Reset any SetLayeredWindowAttributes state before UpdateLayeredWindow.
            var style = User32Interop.GetWindowLongPtr(Handle, User32Interop.GWL_EXSTYLE);
            User32Interop.SetWindowLongPtr(Handle, User32Interop.GWL_EXSTYLE, style & ~0x80000);
            if (enabled) User32Interop.SetWindowLongPtr(Handle, User32Interop.GWL_EXSTYLE, style | 0x80000);
        }
        if (!enabled) _alphaPresented = false;
        if (UsesGpuComposition || UsesIndependentSoftwareInput) { Opacity = 1; AllowTransparency = false; }
        if ((gpuBefore != UsesGpuComposition || softwareBefore != UsesIndependentSoftwareInput) && IsHandleCreated && !Disposing && !IsDisposed) RecreateHandle();
        if (changed || opacityChanged) AlphaChanged?.Invoke(this, EventArgs.Empty);
        Invalidate(true);
    }
    void IWinFormsWindowAlphaHost.PresentAlpha(System.Drawing.Bitmap bitmap, Control surface)
    {
        if (!_perPixelAlpha || UsesGpuComposition) throw new InvalidOperationException("Software alpha presentation is not enabled for this window.");
        if (FormBorderStyle != FormBorderStyle.None || surface.FindForm() != this || bitmap.Size != surface.ClientSize)
            throw new NotSupportedException("Software alpha requires a borderless window and an exact-size surface bitmap.");
        EnsureSoftwareAlpha();
        StoreAlpha(bitmap, surface);
    }
    private void EnsureSoftwareAlpha()
    {
        _ = Handle;
        if (!_alphaPresented)
        {
            // Only the drawing presenter activates per-pixel layering. A native-only
            // window keeps its existing uniform-opacity path and never becomes invisible.
            if (!UsesIndependentSoftwareInput)
            {
                var style = User32Interop.GetWindowLongPtr(Handle, User32Interop.GWL_EXSTYLE);
                User32Interop.SetWindowLongPtr(Handle, User32Interop.GWL_EXSTYLE, style & ~0x80000);
                User32Interop.SetWindowLongPtr(Handle, User32Interop.GWL_EXSTYLE, style | 0x80000);
            }
            _alphaPresented = true;
        }
    }
    internal void PreparePopupPresentation()
    {
        // A layered HWND starts invisible until UpdateLayeredWindow publishes its first
        // complete bitmap. Do not show a normal Form background before that frame.
        if (_perPixelAlpha && !UsesGpuComposition && !UsesIndependentSoftwareInput) EnsureSoftwareAlpha();
    }

    /// <summary>
    /// 自定义标题栏（无边框 + 客户区行布局）激活时为 <c>true</c>。
    /// 见 <see cref="CreateParams"/> 与 <see cref="WndProc"/>。
    /// 与 <see cref="InputTransparent"/> 同理：运行时行为开关，不进设计器序列化。
    /// </summary>
    // WFO1000：WinForms 分析器要求 Control 派生类的每个属性都声明序列化意图。
    [System.ComponentModel.DesignerSerializationVisibility(
        System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal bool TitleBarMode
    {
        get => _titleBarMode;
        set
        {
            if (_titleBarMode == value) return;
            _titleBarMode = value;
            if (!IsHandleCreated) return;
            UpdateStyles();
            // An already maximized window keeps its old native outer frame
            // after a style update. Fit the custom client to the work area.
            if (value && !FullScreenMode && WindowState == FormWindowState.Maximized && MaximizedBounds.IsEmpty)
                User32Interop.ResizeFrame(Handle, Screen.FromHandle(Handle).WorkingArea);
        }
    }
    private bool _titleBarMode;
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal bool FullScreenMode { get; set; }
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal bool PopupNoActivate { get; set; }
    protected override bool ShowWithoutActivation
        => PopupNoActivate || (!Modal && (!AllowsActivation || !ActivatesOnShow));

    public BufferedForm()
    {
        DoubleBuffered = true;
        ResizeRedraw = true;
        // Form's cached default color can predate SetColorMode. Establish the
        // actual system surface before WindowHandler first requests the HWND.
        BackColor = System.Drawing.SystemColors.Control;
    }

    /// <summary>
    /// 整窗不吃鼠标键盘（点击穿透）。<c>true</c> 时给窗口挂上
    /// <c>WS_EX_TRANSPARENT</c> 与已初始化 Alpha 的分层窗口配合，保留外观并穿透到其他进程。
    ///
    /// <para>
    /// 刻意是 <c>internal</c>：<c>BufferedForm</c> 是本 Bridge 的内部宿主，
    /// 这个开关只由 <c>WindowHandler</c> 映射驱动，不该出现在设计器或用户的可见面上。
    /// （做成 public 还会触发 WFO1000 —— 设计器序列化分析器要求为可序列化属性补特性，
    /// 那正是"这个东西不该暴露"的信号。）
    /// </para>
    /// </summary>
    // WFO1000：WinForms 分析器要求 Control 派生类的每个属性都声明序列化意图。
    // 这里是运行时行为开关，不参与设计器序列化，故显式 Hidden（而不是靠 SuppressMessage 捂住）。
    [System.ComponentModel.DesignerSerializationVisibility(
        System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal bool InputTransparent
    {
        get => _inputTransparent;
        set
        {
            if (_inputTransparent == value) return;
            _inputTransparent = value;
            ApplyInputTransparent();
        }
    }

    private const int NoActivateStyle = 0x08000000;
    internal bool AllowsActivation { get; private set; } = true;
    internal bool ActivatesOnShow { get; private set; } = true;

    internal void PrepareActivation(bool canActivate, bool showActivated)
    {
        ActivatesOnShow = showActivated;
        if (AllowsActivation == canActivate) return;
        AllowsActivation = canActivate;
        if (!IsHandleCreated) return;
        var style = User32Interop.GetWindowLongPtr(Handle, User32Interop.GWL_EXSTYLE);
        User32Interop.SetWindowLongPtr(Handle, User32Interop.GWL_EXSTYLE,
            canActivate ? style & ~NoActivateStyle : style | NoActivateStyle);
    }

    private bool _mappedTopMost;

    internal void SetMappedTopMost(bool topMost)
    {
        if (_mappedTopMost == topMost) return;
        _mappedTopMost = topMost;

        // Form.TopMost requests activation during placement and focuses its active
        // control during SetVisibleCore, even when ShowWithoutActivation is true.
        // Leaving the topmost band must not demote sibling windows that still request it.
        if (IsHandleCreated)
            PlatformInput.WindowsTopMostBand.Set(Handle, topMost, () => User32Interop.SetTopMostWithoutActivation(Handle, topMost));
    }

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            if (!AllowsActivation && !Modal) cp.ExStyle |= NoActivateStyle;
            if (_mappedTopMost) cp.ExStyle |= User32Interop.WS_EX_TOPMOST;
            // 必须写在 CreateParams 里，不能只靠 SetWindowLongPtr：
            // WinForms 在改某些属性时会重建句柄（RecreateHandle），
            // 新句柄的扩展样式取自 CreateParams —— 只有这里带上，重建后才不会丢。
            if (_inputTransparent) cp.ExStyle |= User32Interop.WS_EX_TRANSPARENT;
            if (UsesGpuComposition || UsesIndependentSoftwareInput)
            {
                cp.ExStyle = (cp.ExStyle & ~(0x80000 | User32Interop.WS_EX_TRANSPARENT)) | 0x00200000;
            }
            else if (_alphaPresented || _inputTransparent) cp.ExStyle |= 0x80000; // WS_EX_LAYERED

            // 自定义标题栏：无边框形态下必须补回 WS_THICKFRAME，否则窗口不能拖拽缩放
            // （FormBorderStyle.None 会把缩放边框一起撤掉）。样式位必须在 CreateParams
            // 里补 —— 与 WS_EX_TRANSPARENT 同一条理由：句柄重建后新样式只从这里来。
            if (TitleBarMode && !FullScreenMode)
            {
                cp.Style |= User32Interop.WS_THICKFRAME
                          | User32Interop.WS_MAXIMIZEBOX
                          | User32Interop.WS_MINIMIZEBOX;
            }
            return cp;
        }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        NativeApplicationAppearance.Refresh(this);
        ApplyInputTransparent();
    }
    protected override void OnHandleDestroyed(EventArgs e)
    {
        _independentInput?.Dispose(); _independentInput = null;
        _alphaPresented = false;
        base.OnHandleDestroyed(e);
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x21 && !Modal && !AllowsActivation) // WM_MOUSEACTIVATE
        {
            m.Result = 3; // MA_NOACTIVATE still delivers the click.
            return;
        }
        // WM_CREATE precedes managed HandleCreated and the first nonclient paint.
        // Applying DWM color only after base.OnHandleCreated leaves an initial light caption frame.
        if (m.Msg == 0x0001) NativeApplicationAppearance.InitializeWindow(m.HWnd);
        // The registered Win32 class can retain its light background brush. Erase an
        // opaque client using the already-selected color, including before the first managed Paint.
        // Transparent software/GPU windows keep their independent presentation routes.
        if (m.Msg == 0x0014 && !_perPixelAlpha && m.WParam != 0 && BackColor.A == 255)
        {
            using var graphics = System.Drawing.Graphics.FromHdc(m.WParam);
            using var brush = new System.Drawing.SolidBrush(BackColor);
            graphics.FillRectangle(brush, ClientRectangle);
            m.Result = 1; return;
        }
        // Core 的窗口/子控件尺寸均为逻辑像素，桥按当前 DPI 转成物理像素；
        // 顶层窗口跨屏时必须按新旧 DPI 线性缩放，才能保持逻辑尺寸稳定。
        // .NET WinForms 即使 AutoScaleMode=None 仍会处理 WM_GETDPISCALEDSIZE，
        // 并返回非线性候选尺寸；反复跨屏会把误差累积到窗口尺寸里。
        // 返回 0 = 不提供特殊候选尺寸，让 Windows 使用默认的线性 DPI 缩放。
        // 这只影响顶层窗口的尺寸建议，不开启 WinForms 对子控件的自动缩放。
        if (m.Msg == WM_GETDPISCALEDSIZE && AutoScaleMode == AutoScaleMode.None)
        {
            m.Result = nint.Zero;
            return;
        }

        // WM_NCCALCSIZE：把整个窗口矩形声明成客户区（即"没有非客户区"）。
        //
        // 无边框窗口（WS_POPUP）在 Vista+ 上仍会被系统留出一圈隐藏的 resize 边、
        // 顶部还会吃掉 caption 高度，于是客户区左上角不是 (0,0) —— 表现为标题带
        // 上方多出一条约 8px 的空白（或标题带被顶下去一截）。
        // 把 result 置 0（= 所有矩形都等于窗口矩形）即客户区铺满整窗，
        // 布局权威重新回到 Core。
        if (m.Msg == WM_NCCALCSIZE && TitleBarMode && m.WParam != nint.Zero)
        {
            // 直接返回 0 = "客户区就是窗口矩形"，非客户区为零。
            // 这里<b>不</b>还 base.WndProc：基类会把默认的非客户区算进来
            //（那正是我们要去掉的那一圈）。
            m.Result = nint.Zero;
            return;
        }

        base.WndProc(ref m);
        if (m.Msg == WM_GETMINMAXINFO && TitleBarMode && !FullScreenMode && MaximizedBounds.IsEmpty && m.LParam != 0)
        {
            // The custom client fills the whole HWND. Use the monitor work area
            // without the overhanging resize border used by a native caption.
            var screen = Screen.FromHandle(m.HWnd);
            var workArea = screen.WorkingArea;
            var bounds = screen.Bounds;
            var info = Marshal.PtrToStructure<MinMaxInfo>(m.LParam);
            info.MaxPosition = new(workArea.Left - bounds.Left, workArea.Top - bounds.Top);
            info.MaxSize = new(workArea.Width, workArea.Height);
            Marshal.StructureToPtr(info, m.LParam, false);
            m.Result = 0;
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MinMaxInfo
    {
        public System.Drawing.Point Reserved, MaxSize, MaxPosition, MinTrackSize, MaxTrackSize;
    }

    [System.Runtime.InteropServices.DllImport("user32.dll", SetLastError = true)]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
    private static extern bool SetLayeredWindowAttributes(nint window, uint key, byte alpha, uint flags);

    internal void ApplyInputTransparent()
    {
        // 句柄还没建出来 → 不用动手，CreateParams 会在首次创建时把样式带上。
        // 在这里强行创建句柄会打乱 WindowHandler 的初始化顺序，绝不那么做。
        if (!IsHandleCreated) return;

        if (UsesGpuComposition || UsesIndependentSoftwareInput)
        {
            // Keep the GPU target stable when InputRegion changes at runtime.
            _independentInput ??= new(Handle, softwarePresentation: UsesIndependentSoftwareInput);
            _independentInput.Configure(_inputRegion, _inputTransparent, _windowShape);
            return;
        }

        var ex = User32Interop.GetWindowLongPtr(Handle, User32Interop.GWL_EXSTYLE);
        if (_inputTransparent) ex |= User32Interop.WS_EX_TRANSPARENT | 0x80000;
        else
        {
            ex &= ~User32Interop.WS_EX_TRANSPARENT;
            if (!_alphaPresented && _alphaOpacity >= 1) ex &= ~0x80000;
        }

        User32Interop.SetWindowLongPtr(Handle, User32Interop.GWL_EXSTYLE, ex);
        if (_inputTransparent && !_alphaPresented)
            SetLayeredWindowAttributes(Handle, 0, (byte)Math.Round(_alphaOpacity * 255), 2);
        User32Interop.RefreshFrame(Handle);
    }

}
