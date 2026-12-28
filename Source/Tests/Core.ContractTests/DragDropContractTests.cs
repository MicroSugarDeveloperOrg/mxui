using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>
/// 拖拽引擎（<see cref="DragDrop"/> 应用内 v1）的契约护栏：用<b>真实视图 + 已知几何</b>
/// 合成指针序列，验证整条状态机 —— 阈值起拖、数据随行、Enter/Over/Leave/Drop 生命周期、
/// 目标切换、不冒泡、<see cref="IDropTarget.AllowDrop"/> 门、空数据放弃。
///
/// <para>
/// 几何全部用 <see cref="View.Arrange"/> 摆到已知矩形（引擎读 <see cref="IView.LayoutRect"/>
/// 做父链平移）；指针序列用公开的 <see cref="IPointerTarget.OnPointerPressed"/> 系路由点合成 ——
/// 与平台桥的喂入路径完全一致。
/// </para>
/// </summary>
[TestClass]
public class DragDropContractTests
{
    sealed class Recorder
    {
        public List<string> Events = new();
        public DragData? Dropped;

        public void Hook(DropController c, string name)
        {
            c.DragEnter += (_, e) => Events.Add($"{name}:Enter({e.X:0.#},{e.Y:0.#})");
            c.DragOver += (_, e) => Events.Add($"{name}:Over({e.X:0.#},{e.Y:0.#})");
            c.DragLeave += (_, e) => Events.Add($"{name}:Leave");
            c.Drop += (_, e) => { Events.Add($"{name}:Drop({e.X:0.#},{e.Y:0.#})"); Dropped = e.Data; };
        }
    }

    /// <summary>标准两视图场景：根 (0,0,300×300)，源按钮 (10,10,80×30)，目标面板 (150,10,100×40)。</summary>
    sealed class Scene
    {
        public Panel Root = null!;
        public Button Source = null!;
        public Panel Target = null!;
        public Recorder Rec = new();
        public DragSourceController SourceController = null!;

        public static Scene Build()
        {
            TestAppContext.EnsureInitialized();
            var root = new Panel();
            var source = new Button();
            var target = new Panel();
            root.Children.Add(source);
            root.Children.Add(target);

            root.Arrange(new Rect(0, 0, 300, 300));
            source.Arrange(new Rect(10, 10, 80, 30));
            target.Arrange(new Rect(150, 10, 100, 40));

            var scene = new Scene { Root = root, Source = source, Target = target };
            source.EnableDragDropSource();
            scene.SourceController = source.EnableDragDropSource();
            scene.Rec.Hook(target.EnableDropTarget(), "T");
            return scene;
        }

        /// <summary>源本地的指针坐标 → 视图路由点。根坐标 = 源本地 + 源 LayoutRect 偏移 (10,10)。</summary>
        public void Press(double x, double y) => Source.OnPointerPressed(At(x, y, PointerPhase.Pressed));
        public void Move(double x, double y) => Source.OnPointerMoved(At(x, y, PointerPhase.Moved));
        public void Release(double x, double y) => Source.OnPointerReleased(At(x, y, PointerPhase.Released));
    }

    static PointerEventArgs At(double x, double y, PointerPhase phase) =>
        new(phase, PointerDeviceType.Mouse) { X = x, Y = y };

    [TestMethod]
    public void 超阈值起拖_数据随行_目标坐标系正确_松手即Drop()
    {
        var scene = Scene.Build();
        var starting = 0;
        scene.SourceController.DragStarting += (_, e) => { starting++; e.Data.Text = "hello"; };

        // 按下 (5,5)（源本地，即根 (15,15)）→ 超阈值移动（根 (40,35)，目标外）
        // → 移到目标上方（源本地 (180,10) = 根 (190,20) = 目标本地 (40,10)）→ 松手
        scene.Press(5, 5);
        scene.Move(30, 25);
        scene.Move(180, 10);
        scene.Release(180, 10);

        Assert.AreEqual(1, starting, "阈值跨越时 DragStarting 恰好一次。");
        CollectionAssert.Contains(scene.Rec.Events, "T:Enter(40,10)");
        CollectionAssert.Contains(scene.Rec.Events, "T:Over(40,10)");
        CollectionAssert.Contains(scene.Rec.Events, "T:Drop(40,10)");
        Assert.IsFalse(scene.Rec.Events.Any(e => e.Contains("Leave")), "直接在目标上松手不发 Leave。");
        Assert.IsNotNull(scene.Rec.Dropped);
        Assert.AreEqual("hello", scene.Rec.Dropped!.Text, "数据必须随会话到达 Drop。");
        Assert.IsTrue(scene.Rec.Events.IndexOf("T:Enter(40,10)") < scene.Rec.Events.IndexOf("T:Drop(40,10)"),
            "生命周期顺序：Enter 先于 Drop。");
    }


    [TestMethod]
    public void 未超阈值_不起拖_点击路径不受影响()
    {
        var scene = Scene.Build();
        var starting = 0;
        scene.SourceController.DragStarting += (_, e) => starting++;

        scene.Press(5, 5);
        scene.Move(6, 6);    // 位移 ~1.4 DIP < 4
        scene.Release(6, 6);

        Assert.AreEqual(0, starting, "未超阈值不得触发 DragStarting。");
        Assert.AreEqual(0, scene.Rec.Events.Count, "未起拖不得有任何目标事件。");
    }

    [TestMethod]
    public void 空数据或Cancel_放弃起拖()
    {
        foreach (var leaveEmpty in new[] { true, false })
        {
            var scene = Scene.Build();
            scene.SourceController.DragStarting += (_, e) =>
            {
                if (!leaveEmpty) e.Cancel = true;
                // leaveEmpty = true 时数据留空
            };

            scene.Press(5, 5);
            scene.Move(60, 60);   // 远超阈值
            scene.Release(60, 60);

            Assert.AreEqual(0, scene.Rec.Events.Count,
                leaveEmpty ? "空数据必须放弃起拖。" : "Cancel 必须放弃起拖。");
        }
    }

    [TestMethod]
    public void 目标切换_先Leave后Enter_事件只发各自命中的目标()
    {
        TestAppContext.EnsureInitialized();
        var root = new Panel();
        var source = new Button();
        var targetA = new Panel();
        var targetB = new Panel();
        root.Children.Add(source);
        root.Children.Add(targetA);
        root.Children.Add(targetB);

        root.Arrange(new Rect(0, 0, 400, 300));
        source.Arrange(new Rect(10, 10, 80, 30));
        targetA.Arrange(new Rect(120, 10, 100, 40));
        targetB.Arrange(new Rect(250, 10, 100, 40));

        var srcController = source.EnableDragDropSource();
        srcController.DragStarting += (_, e) => e.Data.Text = "x";
        var recA = new Recorder(); var recB = new Recorder();
        recA.Hook(targetA.EnableDropTarget(), "A");
        recB.Hook(targetB.EnableDropTarget(), "B");

        // 根坐标：源本地 + (10,10)。A 在根 (130,20..)，B 在根 (260,20..)。
        source.OnPointerPressed(At(5, 5, PointerPhase.Pressed));
        source.OnPointerMoved(At(140, 20, PointerPhase.Moved));  // 根 (150,30) → A 本地 (30,20)
        source.OnPointerMoved(At(270, 20, PointerPhase.Moved));  // 根 (280,30) → B 本地 (30,20)
        source.OnPointerReleased(At(270, 20, PointerPhase.Released));

        CollectionAssert.Contains(recA.Events, "A:Enter(30,20)", "A实际: " + string.Join(";", recA.Events));
        CollectionAssert.Contains(recA.Events, "A:Leave");
        CollectionAssert.Contains(recB.Events, "B:Enter(30,20)", "B实际: " + string.Join(";", recB.Events));
        CollectionAssert.Contains(recB.Events, "B:Drop(30,20)");
        StringAssert.Contains(recA.Events.Last(e => e.Contains(":Over")), "A", "切走后 A 不得再收 Over。");
    }

    [TestMethod]
    public void EventsBubbleToTheParentsUntilOneHandlesThem()
    {
        TestAppContext.EnsureInitialized();
        var root = new Panel(); var outer = new Panel(); var middle = new Panel(); var inner = new Panel();
        root.Children.Add(outer); outer.Children.Add(middle); middle.Children.Add(inner);
        root.Arrange(new Rect(0, 0, 300, 300)); outer.Arrange(new Rect(10, 10, 200, 200)); middle.Arrange(new Rect(5, 5, 100, 100)); inner.Arrange(new Rect(20, 20, 50, 50));
        var log = new List<string>(); var handle = false;
        var outside = outer.EnableDropTarget(); var inside = inner.EnableDropTarget();
        outside.AllowDrop = false; // only decides who can be the target, as in WPF
        inside.Drop += (_, e) => { log.Add($"inner {e.X},{e.Y} {e.Modifiers} {e.AllowedEffects}"); Assert.AreEqual(new Point(5, 6), e.GetPosition(inner)); e.Effect = DragEffect.Move; e.Handled = handle; };
        outside.Drop += (_, e) => { log.Add($"outer {e.X},{e.Y}"); Assert.AreEqual(new Point(5, 6), e.GetPosition(inner)); Assert.IsNull(e.Source); };
        DragEffect Drop() => DragDrop.RouteSurface(DragPhase.Drop, root, 40, 41, "x", null, null, ModifierKeys.Shift, DragEffect.Copy | DragEffect.Move);

        Assert.AreEqual(DragEffect.Move, Drop());
        CollectionAssert.AreEqual(new[] { "inner 5,6 Shift Copy, Move", "outer 30,31" }, log); log.Clear(); handle = true;
        Assert.AreEqual(DragEffect.Move, Drop());
        Assert.AreEqual(1, log.Count, "A handled event stops.");
        Assert.AreEqual(DragEffect.None, DragDrop.RouteSurface(DragPhase.Drop, root, 40, 41, "x", null, null, ModifierKeys.None, DragEffect.Link), "The source does not permit a move.");
        Assert.AreEqual(DragEffect.Copy, DragDrop.RouteSurface(DragPhase.Over, root, 40, 41, "x", null, null, ModifierKeys.None, DragEffect.Copy), "A target that only listens to Drop can still get it.");
        Assert.AreEqual(DragEffect.None, DragDrop.RouteSurface(DragPhase.Over, root, 290, 290, "x", null, null, ModifierKeys.None, DragEffect.Copy));
    }

    [TestMethod]
    public void AllowDrop_false_时视图不成目标()
    {
        var scene = Scene.Build();
        var drop = scene.Target.EnableDropTarget();
        drop.AllowDrop = false;
        scene.Rec.Hook(drop, "T");
        scene.SourceController.DragStarting += (_, e) => e.Data.Text = "x";

        scene.Press(5, 5);
        scene.Move(180, 10);
        scene.Release(180, 10);

        Assert.AreEqual(0, scene.Rec.Events.Count, "AllowDrop=false 的视图不得收到任何拖放事件。");
    }

    // ————————————————— OS 级表面路由（RouteSurface*） —————————————————

    [TestMethod]
    public void OS级拖入_经RouteSurface_到达EnableDropTarget的同一控制器()
    {
        var scene = Scene.Build();
        scene.SourceController.DragStarting += (_, e) => e.Data.Text = "应用内"; // 不用，占位防混淆

        // 根坐标：目标在根 (150,10,100×40) → 根坐标 (200,30) = 目标本地 (50,20)
        DragDrop.RouteSurfaceEnter(scene.Root, 200, 30, "来自资源管理器");
        DragDrop.RouteSurfaceOver(scene.Root, 210, 35, "来自资源管理器");
        DragDrop.RouteSurfaceLeave(scene.Root);
        DragDrop.RouteSurfaceEnter(scene.Root, 200, 30, "第二次进入");
        DragDrop.RouteSurfaceDrop(scene.Root, 200, 30, "第二次进入");

        CollectionAssert.Contains(scene.Rec.Events, "T:Enter(50,20)");
        CollectionAssert.Contains(scene.Rec.Events, "T:Over(60,25)");
        CollectionAssert.Contains(scene.Rec.Events, "T:Leave");
        CollectionAssert.Contains(scene.Rec.Events, "T:Enter(50,20)");  // 二次进入（列表含两条）
        CollectionAssert.Contains(scene.Rec.Events, "T:Drop(50,20)");
        Assert.AreEqual(2, scene.Rec.Events.Count(e => e.Contains("T:Enter")));
        Assert.IsNotNull(scene.Rec.Dropped);
        Assert.AreEqual("第二次进入", scene.Rec.Dropped!.Text, "Drop 的数据取投放时刻的文本。");
    }

    [TestMethod]
    public void OS级拖入_未命中目标_不产生事件()
    {
        var scene = Scene.Build();
        DragDrop.RouteSurfaceEnter(scene.Root, 20, 20, "x");   // 根 (20,20) 在源按钮上（非目标）
        DragDrop.RouteSurfaceOver(scene.Root, 20, 20, "x");
        DragDrop.RouteSurfaceDrop(scene.Root, 20, 20, "x");
        Assert.AreEqual(0, scene.Rec.Events.Count);
    }

    // ————————————————— v1.1 Files 载荷 —————————————————

    [TestMethod]
    public void OS级拖入_文件载荷_经RouteSurface到达目标()
    {
        var scene = Scene.Build();
        var files = new DragFile[]
        {
            new("a.txt", @"C:\temp\a.txt"),
            new("blob.bin", null, () => new MemoryStream(new byte[] { 1, 2, 3 })),
        };
        DragDrop.RouteSurfaceDrop(scene.Root, 200, 30, null, files);

        var dropped = scene.Rec.Dropped;
        Assert.IsNotNull(dropped, "命中的目标收到 Drop。");
        CollectionAssert.AreEqual(new[] { "a.txt", "blob.bin" },
            dropped.Files.Select(f => f.Name).ToArray(), "Files 随 Drop 到达。");
        Assert.IsTrue(dropped.Files[0].HasPath, "桌面来源的项带路径。");
        Assert.IsFalse(dropped.Files[1].HasPath, "流来源的项无路径。");
        using var stream = dropped.Files[1].OpenRead();
        Assert.AreEqual(3, stream.Length, "流工厂可用。");
    }

    [TestMethod]
    public void OS级拖入_文件在Enter阶段携带_Drop沿用最后一份()
    {
        var scene = Scene.Build();
        var files = new[] { new DragFile("only.txt", @"C:\temp\only.txt") };
        DragDrop.RouteSurfaceEnter(scene.Root, 200, 30, null, files);
        DragDrop.RouteSurfaceOver(scene.Root, 210, 35, null, files);
        DragDrop.RouteSurfaceDrop(scene.Root, 200, 30, null, files);

        var dropped = scene.Rec.Dropped;
        Assert.IsNotNull(dropped);
        Assert.AreEqual(1, dropped.Files.Count);
        Assert.AreEqual("only.txt", dropped.Files[0].Name);
    }

    [TestMethod]
    public void DragFile_无内容来源_OpenRead抛InvalidOperationException()
    {
        var file = new DragFile("empty.txt");
        Assert.IsFalse(file.CanOpenRead);
        Assert.ThrowsExactly<InvalidOperationException>(file.OpenRead);
    }

    [TestMethod]
    public void DragData_带文件时_IsEmpty为false_引擎不放弃起拖()
    {
        var data = new DragData { Files = new[] { new DragFile("x.txt", @"C:\x.txt") } };
        Assert.IsFalse(data.IsEmpty, "只有 Files 也算非空载荷。");
    }

    // ————————————————— Provider 通道（UseDragDrop） —————————————————

    [TestMethod]
    public void 未注册_UseDragDrop_时_拖放服务必须降级而不是抛()
    {
        var previous = MxuiApplication.SharedApplication;
        try
        {
            TestAppContext.CreateBuilder().Build();
            Assert.IsFalse(MxuiApplication.SharedApplication.DragDrop.IsSupported,
                "未注册 Provider ⇒ IsSupported=false（桥据此不接原生拖放）。");
        }
        finally
        {
            MxuiApplication.SharedApplication = previous;
        }
    }

    [TestMethod]
    public void 经_ApplicationBuilder_注册的拖放必须到达应用()
    {
        var previous = MxuiApplication.SharedApplication;
        try
        {
            var app = TestAppContext.CreateBuilder()
                .UseDragDrop(() => new FakeDragDropProvider())
                .Build();

            Assert.IsTrue(app.DragDrop.IsSupported,
                "UseDragDrop 注册的实现必须经 Build() 到达应用。");
        }
        finally
        {
            MxuiApplication.SharedApplication = previous;
        }
    }

    sealed class FakeDragDropProvider : IDragDropProvider
    {
        public bool IsSupported => true;
    }
}
