using System.Reflection;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>
/// <see cref="PropertyMapper"/> / <see cref="CommandMapper"/> 的<b>注册契约</b>回归护栏。
///
/// <para>
/// 这些测试锁的是"以后往映射表里加键时不许踩的几条线"，而不是某个具体功能的正确性：
/// <list type="bullet">
/// <item>同一个 mapper 内重复注册同名键必须是<b>响亮</b>的失败（不能静默覆盖）。</item>
/// <item>"子覆盖上游"必须<b>仍然允许</b>（这是设计内的模式，不能被上一条误伤）。</item>
/// <item>缺失的键必须是<b>可降级</b>的（返回 null / false），不能改成抛异常。</item>
/// <item><see cref="ViewHandler.ViewMapper"/> 的键空间必须保持最小 ——
/// 它是八个平台共享的上游，加一个键就会在所有 handler 上生效。</item>
/// </list>
/// </para>
///
/// <para>
/// <b>为什么不需要加载平台程序集</b>：上面几条都是 <c>Core</c> 层的语义，
/// 与平台无关。各桥接的 mapper 只在"键空间是否与全局上游同名"这一件事上有关，
/// 而那件事由下面的 <see cref="ViewMapper_键空间必须保持最小"/> 从全局一侧兜住，
/// 不必为了它去引用 WinForms / Android / iOS 等程序集。
/// </para>
/// </summary>
[TestClass]
public class MapperContractTests
{
    /// <summary>只实现 <see cref="IVirtualView"/> 的两个属性，用来验证映射动作是否真的被调用。</summary>
    sealed class StubVirtualView : IVirtualView
    {
        public IViewHandler? Handler { get; set; }
        public IVirtualView? Parent { get; set; }
    }

    const string Key = "ContractTestKey";

    // —— 1. 重复注册 ——

    [TestMethod]
    public void 属性mapper_同一实例重复注册同名键必须抛异常()
    {
        // 这条是 A1 的核心：以前是 _mapper[key] = action 静默覆盖，
        // 而合并快照又对键名做 Distinct() 去重，于是"被丢掉的到底是哪一个"从外部看不出来。
        Assert.ThrowsExactly<InvalidOperationException>(() =>
        {
            _ = new PropertyMapper<IVirtualView, IViewHandler>
            {
                [Key] = (_, _) => { },
                [Key] = (_, _) => { },
            };
        });
    }

    [TestMethod]
    public void 命令mapper_同一实例重复注册同名键必须抛异常()
    {
        Assert.ThrowsExactly<InvalidOperationException>(() =>
        {
            _ = new CommandMapper<IVirtualView, IViewHandler>
            {
                [Key] = (_, _, _) => { },
                [Key] = (_, _, _) => { },
            };
        });
    }

    [TestMethod]
    public void 属性mapper_注册null映射必须抛异常而不是被静默吞掉()
    {
        var mapper = new PropertyMapper<IVirtualView, IViewHandler>();

        // 以前 null 会被 Add 里的 action?.Invoke 吞掉：键存在、永远不生效。
        Assert.ThrowsExactly<ArgumentNullException>(() => mapper.Add(Key, null!));
    }

    // —— 2. 子覆盖上游（不能被上一条误伤）——

    [TestMethod]
    public void 属性mapper_子mapper覆盖上游同名键必须允许()
    {
        var upstream = new PropertyMapper<IVirtualView, IViewHandler>
        {
            [Key] = (_, _) => { },
        };

        // 上游在另一个实例里，子实例注册同名键属于设计内的覆盖模式。
        var child = new PropertyMapper<IVirtualView, IViewHandler>(upstream) { [Key] = (_, _) => { } };

        // 合并后的键列表必须仍然只有一个该键（去重后由子 mapper 提供）。
        CollectionAssert.AreEqual(new[] { Key }, child.GetKeys().ToArray());
    }

    [TestMethod]
    public void 属性mapper_同名键解析到子mapper而不是上游()
    {
        string? hit = null;

        var upstream = new PropertyMapper<IVirtualView, IViewHandler>
        {
            [Key] = (_, _) => hit = "upstream",
        };
        var child = new PropertyMapper<IVirtualView, IViewHandler>(upstream)
        {
            [Key] = (_, _) => hit = "child",
        };

        // 直接取合并后的映射来执行：应当命中子 mapper 的那一个。
        child.GetProperty(Key)!(null!, new StubVirtualView());

        Assert.AreEqual("child", hit);
    }

    // —— 3. 缺失键是可降级能力 ——

    [TestMethod]
    public void 属性mapper_查不到的键返回null而不是抛异常()
    {
        var mapper = new PropertyMapper<IVirtualView, IViewHandler>();

        Assert.IsNull(mapper.GetProperty("NoSuchKey"));
        Assert.AreEqual(0, mapper.GetKeys().Count());
    }

    [TestMethod]
    public void 命令mapper_查不到的键返回null而不是抛异常()
    {
        var mapper = new CommandMapper<IVirtualView, IViewHandler>();

        Assert.IsNull(mapper.GetCommand("NoSuchCommand"));
    }

    // —— 4. 全局上游的键空间 ——

    [TestMethod]
    public void ViewMapper_键空间必须保持最小()
    {
        // ViewMapper 是八个平台每一个 handler 的共同上游。
        // 往这里加键 = 在所有平台、所有控件上无条件生效，
        // 所以本测试的期望值是一份"必须同步更新"的白名单：
        // 看到这条测试红了，先去确认新键在八个平台上含义一致，再来改这个数组。
        //
        // 现有四个键都是"所有视图共有、且语义与视图类型无关"的：
        //   Background   —— 我这一块填什么（默认 null = 不干预）
        //   ClipToBounds —— 我这一块要不要裁到自己的边界（默认 true = 一个明确主张，
        //                   因为交给平台默认会让八平台分裂成两种相反行为）
        //   Cursor       —— 我这一块用什么光标（默认 null = 不干预，框架侧收敛到 Default 再下发）
        //   Focusable    —— 我能不能被聚焦（默认 false；Button 构造里翻 true）。
        //                   入选理由（2026-09-20）：焦点状态要 Core ↔ 平台双向同步，
        //                   "原生默认不可聚焦"的宿主（GTK 容器、WinForms Panel）必须能
        //                   被打开这个位；且布尔属性、无形态、八平台含义一致 ——
        //                   满足全局键门槛。见 IFocusSetter 与 ViewHandler.MapFocusable。
        var expected = new[]
        {
            nameof(IView.Background), nameof(IView.ClipToBounds),
            nameof(IView.Cursor), nameof(IView.Focusable),
        };

        // 用 AreEquivalent 而不是 AreEqual：本测试锁的是**键的集合**（多一个少一个都算失败），
        // 而 Dictionary 的枚举顺序是实现的细节、不是契约 —— 拿它当断言条件会让这条闸门
        // 在将来某次无关的重构后假红。
        CollectionAssert.AreEquivalent(expected, ViewHandler.ViewMapper.GetKeys().ToArray(),
            "ViewHandler.ViewMapper 是全局共享的映射上游，键空间必须保持最小；" +
            "新增全局键前请确认它在所有平台含义一致，并同步更新本测试。");
    }

    [TestMethod]
    public void ViewCommandMapper_全局命令上游必须保持为空()
    {
        // 布局类命令各平台落地方式不同，由各桥自己的平台级 mapper 提供。
        // 全局上游一旦有键，八个平台的所有 handler 都会执行它 —— 保持空是有意的。
        foreach (var key in new[]
                 {
                     LayoutCommands.Add, LayoutCommands.Insert, LayoutCommands.Remove,
                     LayoutCommands.Clear, LayoutCommands.SetFrame,
                 })
        {
            Assert.IsNull(ViewHandler.ViewCommandMapper.GetCommand(key),
                $"ViewHandler.ViewCommandMapper 不应注册 '{key}'：该命令应由各平台的 CommandMapper 提供。");
        }
    }

    [TestMethod]
    public void 全局上游必须是static_readonly的()
    {
        // 全局上游必须在任何人取合并快照之前定型：PropertyMapper.Chained 的缓存
        // 失效是单向的，下游不会因上游后置变更而失效（见该属性上的注释）。
        // 声明成 readonly 让"整体换掉一个上游实例"这件事在类型层面就不可能。
        foreach (var fieldName in new[] { nameof(ViewHandler.ViewMapper), nameof(ViewHandler.ViewCommandMapper) })
        {
            var field = typeof(ViewHandler).GetField(fieldName, BindingFlags.Public | BindingFlags.Static);
            Assert.IsNotNull(field, $"ViewHandler.{fieldName} 应当仍是一个 public static 字段。");
            Assert.IsTrue(field.IsInitOnly,
                $"ViewHandler.{fieldName} 必须是 readonly —— 它是所有 handler 链式上游的根，" +
                "不能允许在运行期被整体替换。");
        }
    }
}
