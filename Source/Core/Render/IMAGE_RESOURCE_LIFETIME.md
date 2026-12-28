# Render 图片资源生命周期

## 所有权

`DrawingImage` 拥有一份不可变的托管 RGBA32 像素快照，不拥有文件、流或平台句柄，也不实现
`IDisposable`。调用方可以跨帧复用同一个实例。`IDrawingSession` 拥有该帧为了绘制图片而创建的
平台资源；调用方不得取得或缓存这些资源。

`FromRgba32` 在分配前验证正尺寸、字节数乘法溢出和精确数据长度，并复制调用方数组；
`CopyRgba32Pixels` 每次返回独立副本。`Decode` 将有效编码解码为同样的独立快照，null 使用
`ArgumentNullException("encoded")`，不支持或损坏的编码统一使用 `ArgumentException("encoded")`，
内部解码异常只作为 `InnerException` 保留。内存和平台资源异常不归类为参数错误。

同一会话中，以 `DrawingImage` 实例身份为键，只转换一次平台图片。直接绘制和图片画笔共享该缓存。
不同会话不共享平台图片：这使 DPI、表面代次、隐藏恢复和设备重建天然形成资源边界，也避免全局缓存
把业务图片无限期保活。

## 后端规则

| 后端 | 会话内资源 | 会话结束规则 |
| --- | --- | --- |
| WinForms | `Bitmap` | 逐项 `Dispose` 后清空字典 |
| GTK3/GTK4 | Cairo `ImageSurface` | 逐项 `Dispose` 后清空字典 |
| Android | `Bitmap` | 逐项 `Dispose` 后清空字典，再提交 Canvas |
| iOS/macOS | `CGBitmapContext` 与 `CGImage` | 两者逐项 `Dispose` 后清空字典 |
| WinUI | `WriteableBitmap` | 发布后的 Canvas 继续持有显示所需引用；会话立即清空自己的字典，旧 Canvas 被下一帧替换后由 XAML/GC 回收 |
| Wasm | 本次调用的 staging Canvas | 不写入 session；调用返回后即不再由 Mxui 持有 |

平台资源创建失败时，已经创建但尚未进入缓存的资源必须在异常路径释放。会话 `Dispose` 必须在正常绘制、
遗留 Save 状态和提交异常三种路径中释放或断开缓存引用，并且只通知宿主结束一次。
缓存构造遵循“完整构造后再插入”规则：WinForms 在 Bitmap 像素写入或字典插入失败时释放 Bitmap；Android
在 `CreateBitmap` 返回空值时明确失败，并在 `SetPixels` 或插入失败时释放 Bitmap；GTK3/GTK4 在插入前检查
Cairo surface 状态，GTK4 的填充或 `MarkDirty` 失败也会释放 surface；iOS/macOS 在生成 `CGImage` 或插入
失败时同时释放 `CGBitmapContext` 与已生成图像。WinUI 的 `WriteableBitmap` 没有显式释放契约，像素流完整
关闭后才插入会话字典，失败对象不进入字典并交由 WinRT/GC 回收。Wasm staging surface 的创建失败分支和
绘制 `finally` 都会归还活动资源计数。
会话释放使用共享的失败隔离器。状态栈成功关闭后才允许 WinUI/Apple 提交帧；无论关闭或提交是否失败，逐项
缓存释放、字典清空、基础原生状态恢复、会话自有对象释放和宿主结束通知都会继续执行。清理步骤之间也相互
隔离，全部结束后按原堆栈重新抛出最先发生的异常。会话在开始清理前即标记为已释放，因此重入或第二次
`Dispose` 不会重复释放资源或通知宿主。Apple 的单个缓存项同样分别尝试释放 `CGImage` 与
`CGBitmapContext`。

Wasm 的 JavaScript `end` 在首次调用时即标记结束，每个遗留 Save 层和 `begin` 保存的最外层状态均只尝试
Restore 一次。某层失败不会阻止其他层，最后抛出首次异常（包括 JavaScript 的 null/undefined 异常值）；
活动会话计数只扣减一次。显式 `restore` 同样在原生调用前消耗逻辑深度，与 C# `DrawingStateStack` 一致，
避免失败层在结束时被重复恢复。该语义保证清理尝试与逻辑计数，不保证恢复已失效原生上下文的实际状态。

图片画笔的投影、数值和 65,536 图块复杂度验证必须先于原生图片缓存创建。WinForms、GTK3/GTK4、
Android、iOS 和 macOS 已按该顺序调用；Wasm 不持有会话图片缓存，WinUI 也在完整图块及相对画刷变换
验证后才建立 `WriteableBitmap` 或添加 XAML 图元。验证失败不得留下新的缓存项、部分图元或绘图状态。
WinForms 与 Android 还在该边界内验证 float 图块源/目标、缩放和偏移；GTK3/GTK4 与 Apple 验证 double
缩放和组合偏移。WinForms 离屏回归确认 `brush`、`bounds`、`brushBounds` 三类失败及复杂度失败均不增加
缓存；GTK3/GTK4 的同类失败顺序、缓存计数和会话可继续使用测试源码已编译，其他后端 Bridge 已编译。

## 会话创建失败

八个宿主均在构造成功后才将返回对象写入 `_drawingSession`。构造失败不调用会话结束回调，也不发布帧；
宿主没有需要撤销的会话引用。构造阶段已经取得的资源由构造函数回滚：Android 尝试恢复并解锁 Canvas，
随后释放 Paint；GTK3/GTK4 将复制路径后的 Save 纳入保护范围，仅在 Save 成功后尝试 Restore，并始终
尝试释放路径；WinForms 恢复借用的 Graphics 状态；Apple 释放帧 bitmap context。回滚步骤失败不会阻断
后续清理，也不会覆盖原始构造异常及其堆栈。WinUI 的未发布 XAML 对象由运行时回收，借用的 CanvasDevice
不由会话释放。

Wasm 的初始化异常在 JavaScript `begin` 内恢复 Canvas 状态；计数仅在初始化成功后增加，Save 失败不会
误执行 Restore。Node 故障注入覆盖初始化失败后计数不变、正常回滚后可重试，以及回滚也失败时保留初始错误。
共享 C# 契约覆盖回滚步骤全部执行、首异常身份与原始堆栈。原生 API 自身失效时仅保证尝试清理，不能承诺
修复 Cairo 的粘滞错误或失效的设备上下文；Android、GTK 和 Apple 的原生故障注入仍需对应运行环境。

## 自动验证与真实运行

WinForms、GTK3 和 GTK4 的离屏测试重复执行直接绘制与图片画笔，断言同一图片在一帧内只占一个缓存项，
第二个实例增加一个缓存项，会话结束后缓存归零。Wasm 测试断言每次填充只创建一个 staging Canvas，
且 session 上没有图片或 staging surface 字段；模块诊断同时记录活动 session、staging Canvas、
ImageData、RAF、观察器和事件监听器，不把累计创建量误当成活动持有量。Core 生命周期测试还会使用同一个 `DrawingImage` 覆盖
同代隐藏恢复和隐藏期间 generation 切换：每帧建立独立 session，旧 session 结束后缓存归零；换代恢复时
重新查询新 generation 的绘图 feature，旧 feature 不再创建 session。这些测试验证所有权边界与引用
释放路径，但不能证明平台驱动、XAML 图形树或 GC 的驻留内存曲线。

WinForms 还以异常契约测试确认：非法图片画笔 bounds、路径、填充规则或 null brush 在建立/查询
原生 Bitmap 缓存前失败，失败后会话仍可绘制；合法空区域不会创建缓存项或改变 Graphics 状态。
直接图片同样在缓存前验证 `image`、`source`、`destination` 和 `sampling`，空源/目标矩形不建立缓存；
合法 Nearest 绘制只在调用期间修改 GDI+ 采样状态，恢复后同一会话可继续绘制。
该验证与空绘制顺序已统一到 Wasm、GTK3/GTK4、Android、WinUI、iOS 和 macOS；对应 Bridge 及
GTK3/GTK4 回归源码已编译，尚未执行的平台不得据此标记为原生运行通过。
原生数值转换以及缩放/偏移等派生变换同样属于缓存前验证；已缓存图片不得成为无效绘制调用的副作用。

2026-09-18 的 Chromium 压力检查连续绘制 30 秒，累计完成 2081 个 drawing session 并创建 4162 个
staging Canvas。停止后活动 session、staging Canvas、ImageData 与待处理 RAF 均为 0；两个表面的宿主、
观察器与事件监听器保持为 2、4、14，staging 同时活动峰值为 1。这个结果验证 Mxui 的显式强引用边界，
累计分配对象仍由浏览器 GC 决定。

真实运行仍需记录稳定场景下的进程私有内存和平台图形资源数量：持续重绘、隐藏/恢复、表面重建和图片
集合轮换各运行一段固定时间；停止重绘并等待平台正常回收后，资源应回落到有界稳态，不得随帧数持续增长。
WinUI 还需确认旧 Canvas/WriteableBitmap 在下一帧替换后可回收，Android 和 Apple 后端需确认设备/图层
重建不会保留上一代缓存。

## 宿主绘制回调异常恢复（2026-09-20）

八个宿主将绘制回调、会话释放和绘制标记/上下文清空纳入逐步清理范围。GTK3/GTK4 的原生 Save
也在此范围内，仅在保存成功后尝试 Restore。清理失败不会覆盖最初的回调异常，所有清理步骤结束后
按原堆栈重新抛出首个异常。WinForms 和 Wasm 同时拒绝重入帧，避免替换正在使用的会话。

Wasm 的 RAF 在刷新状态回调抛错时归还已消费请求的计数；如果回调已取消旧请求并创建新请求，则保留
新请求。WinForms 的两个离屏用例验证 StateChanged/Frame 抛错后释放遗留会话、拒绝帧外绘制，且下一帧
可绘制像素；完整测试 53/53 通过。Wasm 宿主 Node 测试 13/13、绘图 Node 测试 28/28 通过。

该契约允许后续明确请求的帧重新进入，不吞掉异常、不自动重试，也不承诺原生事件循环在未处理异常后
继续存活。GTK、Android、Apple 和 WinUI 的真实运行及原生故障注入仍待对应环境验证。

## 帧发布失败与旧画面（2026-09-20）

`IDrawingSession.Dispose` 结束绘制并清理资源，不是事务提交或回滚接口。绘制代码抛错后，调用方的
using 或宿主兜底释放仍可能发布已经画出的部分内容；当前没有 Abort/取消帧契约。

| 后端 | 失败时的画面边界 | 新帧资源所有权 |
| --- | --- | --- |
| WinForms、GTK3/GTK4、Wasm | 直接写入本帧原生目标，后续命令失败不撤销先前像素；Restore 只恢复绘图状态 | 会话结束清理缓存或 staging 引用，不保留旧像素备份 |
| Android | Canvas 释放仍尝试 UnlockCanvasAndPost，可能显示部分帧；提交失败后的显示结果由原生表面决定 | 解锁/提交尝试一次，其余清理仍继续 |
| WinUI | 新 Canvas 先挂载再移除旧 Canvas；挂载或旧节点移除失败时尝试撤回新 Canvas，成功后才更新宿主引用 | 已挂载树持有图元及图片；撤回后失去宿主引用的树由 XAML/GC 回收，调用方仍持有会话时可能延长存活 |
| iOS/macOS | ToImage 及代次检查失败时不替换图层内容；开始修改 Frame、ContentsScale、Contents 或 Commit 后，不承诺失败时仍显示原图 | 临时 CGImage 无论发布成败都尝试释放；成功赋值的 CALayer 自行保留图像，随后独立清理缓存及 bitmap context |

WinUI 回滚仅保证尝试移除候选 Canvas。如果原生旧节点移除在改变集合后抛错，或候选节点撤回本身失败，
不承诺恢复旧画面，也不将此状态报告为发布成功；宿主引用仅在全部发布步骤成功后更新。Apple 的
CATransaction 是图层更新分组，不提供这里所需的异常回滚；Commit 始终在 Begin 成功后尝试，Commit
或临时 CGImage 释放失败均不覆盖最初的发布异常。原生设备失效时不承诺实际回收成功。

共享发布顺序的六个故障回归覆盖首次/替换发布、挂载前后抛错、旧节点移除失败以及回滚再次失败。
Core 完整测试 514/514 通过。这些是托管流程验证，WinUI XAML 与 Apple CALayer 的原生故障和显示结果
仍需相应运行环境；不得据此宣称跨后端帧发布具有原子性。

## 宿主卸载与销毁异常（2026-09-20）

八个宿主的 Dispose 使用独立重入标记，先禁止重复销毁并使表面不可用，保留原生目标供 StateChanged
中的渲染器同步解绑，再逐步清理帧调度、事件订阅及自有平台对象。单步失败不阻止后续步骤，全部尝试后
重抛首个异常；销毁不自动重试失败的原生释放，也不吞掉异常。订阅的 StateChanged/Frame 委托在最后清空。
WinForms 同时拒绝绘制期间销毁，与其他宿主保持一致。

卸载仍允许后续重挂，区别于永久 Dispose。GTK、Android、Apple 与 WinUI 的卸载清理保留首异常；
WinForms、GTK3、Android、Apple 的原生卸载基类回调不会因先前通知失败而被跳过。Apple 的图层内容清除、
通知 token 注销/释放和调度器失效/释放分别尝试；WinUI 的各个可见性订阅分别尝试注销。

Wasm 在通知托管解绑前阻止新的 JS 调度和重入销毁，托管 Canvas 代理在通知期间仍可使用。通知失败后
仍尝试移除每个观察器、监听器和 DOM 节点，并断开 changed/frame 引用；迟到的 DPR 回调不再注册监听。
资源计数仅在观察器或监听器清理调用成功后递减；失败时保留可能泄漏的计数。activeHosts 代表尚未销毁的
逻辑宿主，不证明 DOM 移除成功。第二次 Dispose 不再次执行清理。原生 API 抛错前是否已经完成释放无法
统一判断，计数采取保守策略，不能替代浏览器或设备的资源诊断。

验证：WinForms 完整测试 55/55，新增销毁通知抛错/重入、计时器和控件释放、重复销毁及原生基类通知用例；
Wasm 宿主 Node 测试 16/16，覆盖 Error/undefined 通知异常、重入、延迟回调、观察器清理再次失败及首异常
身份。本轮没有新增原生设备或真实浏览器运行证据。

## 宿主初始化失败回滚（2026-09-20）

八个宿主增加初始化失败保护。原生宿主在失败时清空业务事件委托、标记表面不可用，然后通过可处理
部分初始化状态的 Dispose 尝试注销订阅、取消调度和释放已经取得的资源。构造失败不发送 Detach 通知；
后续清理异常不覆盖最初的构造异常。资源对象先赋给宿主再设置原生属性，避免属性初始化器失败时丢失
已经创建的控件引用。WinForms 控件与计时器创建移入构造保护范围。

Apple 的通知 token 在加入宿主列表失败时立即尝试注销并释放；之前成功登记的 token 由宿主构造回滚
统一清理。Wasm 的 C# 代理读取或初始状态读取失败时，独立清理 JS 宿主和已取得的 Canvas/state 代理。
如果底层构造函数在返回对象/句柄之前失败，内部半构造资源仍由该底层库负责，Mxui 无法释放未取得的句柄。

Wasm JS 创建过程按取得顺序登记撤销操作，失败后逆序尝试观察器断开和监听移除，并禁止排队回调继续
操作失败宿主；不调用托管状态/帧回调。资源计数随各项取得和成功撤销更新，回滚失败保留保守计数。
activeHosts 仅在完整创建成功后增加，初始化错误始终优先于回滚错误。

Wasm 宿主 Node 测试当前 24/24 通过，新增八个故障用例覆盖两类观察器构造/observe、窗口与 Canvas
监听挂载后抛错、DPR 查询失败、清理再次失败、迟到观察器回调以及失败后重新创建。WinForms 55/55
回归通过。原生构造故障注入和真实浏览器互操作仍未实测，不能把托管流程和 Node 测试视为实机验收。

## 帧调度注册失败恢复（2026-09-20）

Android 和 WinUI 在提交帧回调前设置 pending，注册抛错后通过 CancelFrame 先清空标记，再尝试移除
原生注册。iOS/macOS 的创建与加入运行循环整体受保护；失败时先清空宿主持有的调度对象，再分别尝试
Invalidate 与 Dispose。WinForms 的 Start 失败后尝试 Stop。各后端统一保留最初的注册异常，清理失败
不得替换该异常；不会自动重试或在失败路径调用业务 Frame。

GTK3/GTK4 的句柄字段只在注册调用正常返回后赋值，Wasm 的 RAF ID 和 pendingFrames 也只在正常返回后
更新，抛错不会留下新的逻辑待处理请求。没有取得句柄时无法取消底层库内部可能已经执行的部分注册。
如果原生取消/释放本身失败，仍不承诺底层请求已撤销、WinForms Timer.Enabled 已复原或资源已真正释放；
过期原生回调与后续新请求的隔离见下方专项记录，不据此声称所有底层调度故障均已恢复。

验证：Core 当前 518/518 通过，四个新增用例覆盖注册前/后失败、取消再次失败、首异常身份和显式重试；
Wasm 宿主 Node 25/25 通过，新增 RAF 注册失败后计数不变且下一请求正常触发的用例。
测试验证共享注册/回滚流程与 JS 调度状态，不代替 Android、Apple、WinUI 或 GTK 的原生故障注入。

## 过期帧回调隔离（2026-09-20）

GTK3/GTK4、iOS、WinUI 和 WinForms 为每次调度保存独立请求身份，取消先使身份失效，再尝试原生移除。
旧闭包即使仍被调用，也不能清空当前句柄、停止新计时器或触发新帧。GTK 注册失败同样使身份失效，避免
未返回句柄的失败注册随后回调。WinForms 每次请求绑定独立 Tick 委托，正常绘制消费请求时同步注销该委托。

Android 改为每次请求独立 Choreographer callback，不再让 SurfaceView 充当所有请求共同的 callback。
取消立即断开 callback 对宿主的委托引用；原生移除成功后释放 Java peer，移除失败后迟到的 callback
只执行自己的释放，不消费宿主新请求。移除失败且回调不再抵达时的实际回收仍取决于平台，不保证即时释放。
iOS 和 macOS 在 RefreshState 通知之后再次验证原请求身份，避免通知重入取消并重新调度后，旧调用栈消费
新请求。原生表面卸载使旧请求失效，重新加载后的请求使用新身份。

Wasm 使用独立请求对象而非数值 RAF ID 判断身份，涵盖浏览器 ID 复用。取消在调用浏览器前清空逻辑请求，
即使 cancelAnimationFrame 抛错，后续显式请求仍可进入，迟到旧回调不影响新请求。pendingFrames 统计
Mxui 尚待处理的逻辑请求数，不是浏览器底层队列条目数；原生取消失败后的旧队列可能仍存在。

验证：Core 520/520、WinForms 56/56、Wasm 宿主 Node 28/28 通过。新增用例覆盖取消后的替换请求、
状态通知重入后身份复验、迟到 Tick、取消失败后的旧 RAF、RAF ID 复用，以及卸载重挂后的新代次。
这些断言验证托管/JS 回调身份，不证明真实窗口消息、JNI peer 或浏览器原生队列的故障释放行为；
原生设备与真实浏览器的故障注入仍需相应环境。
