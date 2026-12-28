# Steps 步骤条与 MVVM

`DrawingSteps` 展示一个流程的各个步骤，也可以让用户点击步骤来导航。外观参考 [Ant Design Steps 的设计规范](https://ant.design/components/steps/)，属性、命令、模板和生命周期采用 Mxui 自己的机制。

## 接入普通 ViewModel

数据源支持普通模型、字符串、可选的 DrawingStep 数据对象，或者不可变 DrawingStepInfo。业务模型不需要继承框架的 UI 类。下例使用 TypedBinding 和静态映射，绑定读取不依赖运行期反射：

```csharp
var steps = new DrawingSteps {
    IsNavigationEnabled = true,
    ItemSelector = static value => {
        var item = (MyStepModel)value!;
        return new DrawingStepInfo(item.Title, item.Description,
            Status: item.Status, IsEnabled: item.IsEnabled);
    }
};
steps.SetBinding(DrawingSteps.ItemsSourceProperty,
    new TypedBinding<MyViewModel, IEnumerable?>(model, static vm => vm.Steps,
        nameof(MyViewModel.Steps)));
steps.SetBinding(DrawingSteps.CurrentIndexProperty,
    new TypedBinding<MyViewModel, int>(model, static vm => vm.CurrentIndex,
        nameof(MyViewModel.CurrentIndex), BindingMode.TwoWay,
        static (vm, value) => vm.CurrentIndex = value));
steps.SetBinding(DrawingSteps.NavigateCommandProperty,
    new TypedBinding<MyViewModel, ICommand?>(model, static vm => vm.Navigate,
        nameof(MyViewModel.Navigate)));
```

ItemsSource 替换后会更新条目；INotifyCollectionChanged 驱动增删、移动与重置；INotifyPropertyChanged 驱动条目映射和内容变化。ItemSelector 是可绑定的静态映射委托，其返回值是一次数据快照；修改普通字段而不发送通知时，可以调用 RefreshItems。

ItemTemplate 接收原始数据对象，生成内容的 DataContext 也保持为原始模型。模板只替换标题/描述区域，步骤状态、图标、连接线和导航仍正常工作。Icon 和 IconTemplate 支持自定义图标数据及其模板；重复使用的图标应使用数据和模板工厂，避免把同一个视觉对象放入多个位置。

## 当前值与导航命令

CurrentIndex 和 CurrentItem 都提供默认双向绑定。可按 ViewModel 的结构选择绑定其中一个；同时绑定时，应保证两个源属性表达相同状态。当前对象可以先于数据源赋值，在该对象进入集合后解析索引。

CurrentIndex 从 0 开始，-1 表示尚无当前步骤，等于条目数量表示全部完成。索引不按当前集合长度强制截断，允许先绑定当前值再加载数据。条目移动、在当前项之前插入或删除时，跟随当前数据的原出现位置，并将新索引回写绑定。移除当前项时选取相邻位置。

默认只展示流程，IsNavigationEnabled = true 才允许用户导航。鼠标、触摸、方向键、Home/End、Enter/Space 以及辅助功能调用都进入同一个 RequestNavigation。横向导航遵循 RTL，键盘跳过禁用项与命令拒绝的项。

NavigateCommand 默认收到 DrawingStepNavigationRequest，包含目标 Index、Item 和变更前的 PreviousIndex、PreviousItem。NavigateCommandParameter 非 null 时改为传递指定参数。CanExecute 先于当前值改变进行检查，通过后回写当前值，再执行命令。命令拒绝时当前值保持不变；CanExecuteChanged 会更新可导航状态。

DrawingStep / DrawingStepInfo 还可分别提供条目 Command 与 CommandParameter；条目命令的默认参数是原始数据对象，全局与条目两级命令都必须允许操作。ViewModel 主动修改当前值不会触发这些用户操作命令，也不会受只读/禁用或 CanExecute 的限制。这样业务规则可以放在 ViewModel，控件不执行异步业务流程，也不依赖事件处理器决定业务状态。

CurrentChanged 事件仅作为普通事件接入的补充，MVVM 使用不需要订阅。绑定、集合和命令更新应在 UI 线程上进行。

## 状态和外观

当前项之前默认 Finish，当前项使用 Steps.Status（默认 Process），之后默认 Wait。单项 Status 为 null 时采用推导值，非 null 时覆盖该项；自动推导不会修改业务数据模型的 Status。支持 Wait / Process / Finish / Error。

| 属性 | 默认值 | 作用 |
| --- | --- | --- |
| Orientation | Horizontal | 横向或纵向 |
| Size | Medium | 32px 标准图标，Small 使用 24px |
| Type | Default | 标准、Dot 圆点、Navigation 导航 |
| Variant | Filled | 填充或 Outlined 描边 |
| TitlePlacement | Horizontal | 横向步骤的标题位置，可置于下方；Dot 在横向时使用下方标题 |
| Percent | null | 当前 Process 步骤的可选进度环，0～100，仅标准类型显示 |
| IsResponsive | true | 默认主题在可用宽度小于 532 时使用纵向布局 |

响应式布局不修改绑定的 Orientation 值；可关闭 IsResponsive，或者在第三方模板的 Presenter 中自定义断点。支持主题明暗配色、动态主色、标题、副标题、说明文本、错误图标、自定义图标和焦点提示。

## 控件、通用布局与样式的边界

Core 提供 IDrawingSteps、IDrawingStepsPresenter、IDrawingStepsPresentationContext 及数据快照类型。DrawControls 的 DrawingSteps 负责绑定状态、集合观察、导航、命令、键盘和辅助功能；DrawingStepsItem 暴露只读的派生状态并承载原始 DataContext。

DrawControls 的可选 DrawingStepsPresenter 负责生成和清理容器、通用布局和响应方向。DrawingStepLayout 按 Indicator、Header、Description、Content、Connector 等角色排版，尺寸、间距和连接线粗细由模板提供。

DrawingSteps.mxaml、AntDesignStepsIndicator 和 AntDesignStepsConnector 位于 Styles，提供设计系统特有的圆形、颜色、勾叉、连接线与进度环外观。第三方只需提供 Steps 和 StepsItem 的主题/模板即可使用通用 Presenter，也可以实现 IDrawingStepsPresenter 接口自行布局。它不需要引用 Ant Design 样式库。

颜色和进度变化使用样式层的属性过渡，无私有计时器；服从全局 DrawingAnimationsEnabled、场景 AnimationsEnabled 与减少动态效果偏好。更换模板、移除条目及 Dispose 会清理生成视觉对象和模板订阅；源模型、集合、命令及图标数据不会被控件 Dispose。

## 示例

示例入口为“导航 / Steps 步骤条”，用普通的 INotifyPropertyChanged ViewModel、ObservableCollection、TypedBinding 与 ICommand 实现前进、后退、命令校验、错误状态、标题更新和追加条目。

## 默认手势、命令、交互、请求事件

方向键、Home、End 使用移动命令，Space 与 Enter 使用 SelectStep 和 ConfirmStep，保留 Shift。详见[常规控件输入清单和替换示例](control-gestures.md)。
