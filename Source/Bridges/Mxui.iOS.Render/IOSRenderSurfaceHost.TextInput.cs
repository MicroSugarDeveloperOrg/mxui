using System.Globalization;
using System.Runtime.InteropServices;
using CoreGraphics;
using Foundation;
using ObjCRuntime;
using UIKit;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.iOS.Rendering;

public sealed partial class IOSRenderSurfaceHost
{
    // UITextField supplies the native responder/UITextInput registration. This bridge does
    // not write its private text storage as a second editor: document operations read or
    // change the live Core text box. The field paints nothing and does not take touches.
    //
    // ⚠ 本桥的自定义 UITextRange / UITextPosition 会被 UIKit 私下当成 NSTextRange /
    //   NSTextLocation **对象**使用（iOS 26.1 实测，见下）。类型搞错就是
    //   NSInvalidArgumentException，而异常在 UIKit 内部没人接住 → 直接 abort 整个进程。
    //
    // UIKit 有一条绕开 UITextInput 协议、直接吃我们 range 的私有路径（iOS 26.1 上实测）：
    //
    //   UIKBRTIPartner _addTextCheckingAnnotatedStringToDocumentState:
    //     → [UITextField annotatedSubstringForRange:range]        ← 唯一的响应者级入口
    //         → [UITextInputController annotatedSubstringForRange:]
    //             → [_UITextKit2LayoutController annotatedSubstringForRange:]
    //                 → [_UITextKit2LayoutController attributedTextInRange:range]
    //
    // 反汇编 [UIKitCore] -[_UITextKit2LayoutController attributedTextInRange:] 得到的实现：
    //
    //   id start = [[range unionTextRange] location];      // 期望 id<NSTextLocation> 对象
    //   id end   = [[range unionTextRange] endLocation];   // 同上
    //   [contentManager enumerateTextElementsFromLocation:start options:0 usingBlock:
    //       ^(NSTextElement *element) {
    //           if ([[element elementRange] containsLocation:start]) { … }
    //       }];
    //
    // 于是自定义 range 有两种死法，**都**是 NSInvalidArgumentException，且都在 UIKit 内部
    // 没人接住，最终 abort 整个 App：
    //
    //   1. 缺 -unionTextRange / -location / -endLocation ⇒ unrecognized selector。
    //      （键盘刚弹出、输入会话建立时就撞上：/_setupDelegate: 同一条路径。）
    //   2. 补上它们、但按"整数"返回 ⇒ TextKit2 要的是**对象**，从返回寄存器读出来是
    //      nil（文档区间从 0 开始，`location` 恰好返回 0）⇒ containsLocation:nil ⇒
    //      -[NSCountableTextLocation compare:] 抛 "receiving unmatching type (null)"。
    //      （表现：键盘弹得出来，**一打字就闪退** —— 打字才触发 RTI 的文档状态查询。）
    //
    // 自定义类无法满足第 2 点：NSCountableTextLocation.compare: 会校验实参类必须是
    // NSCountableTextLocation，返回我们自己的 UITextPosition 一样抛。所以只能在响应者层
    // 截断这条私有入口 —— 见下面 GetAnnotatedSubstring。
    //
    // ② 选区显示（iOS 17+ 的 UITextSelectionDisplayInteraction）也吃我们的 range：
    //
    //      -[UITextSelectionDisplayInteraction _visibleSelectionRectsForRange:range]
    //        → [range _NSTextRanges]                    ← 私有分类，问 NSTextRange 数组
    //        → [textInput _rangeForTextKitRanges:<数组>]
    //            → +[_UITextKitTextRange rangeWithTextContentManager:textRanges:…]
    //                 id first = [textRanges firstObject];
    //                 id last  = [textRanges lastObject];
    //                 … location: [first location]     // ← 同样是对象槽位
    //                     → +[_UITextKitTextPosition positionWithTextContentManager:location:…]
    //                         → -[NSTextContentStorage offsetFromLocation:toLocation:]
    //
    //    返回整数时这里拿到 nil，抛的是 "received invalid locations 0 (null)"。
    //    症状：键盘弹得出来，**一打字就闪退**（插入文字后 UIKit 更新选区显示）。
    //    这个不能靠截断解决，只能老老实实给真对象（NativeLocation / NSTextRanges）。
    //
    // 那么"真对象"到底要真到什么程度？反汇编 iOS 26.1 的 UIFoundation 之后，答案是：
    // **只要求 isKindOfClass，不需要任何"归属某个 contentManager"的关系** ——
    //
    //   -[NSTextContentStorage offsetFromLocation:toLocation:]（UIFoundation 0xa0848）：
    //       from = [fromLocation isEndOfDocument] ? [self.attributedString length]
    //                                            : [fromLocation characterIndex]
    //       to   = [toLocation   isEndOfDocument] ? … : [toLocation characterIndex]
    //       if (![fromLocation isKindOfClass:[NSCountableTextLocation class]]) raise
    //       if (![toLocation   isKindOfClass:[NSCountableTextLocation class]]) raise
    //       return to - from
    //
    //   -[NSCountableTextLocation isEndOfDocument]（0x7e824）：下标 > 0x7fff…fffe 才为真 ——
    //       即只有哨兵 NSIntegerMax 算"文末"；普通下标恒为 NO，于是走 characterIndex。
    //   -[NSCountableTextLocation initWithIndex:]（0x7e93c）：整数下标存进对象 +0x8，并按下标
    //       Intern（全局表 + -member: 去重），所以拿到的永远是同一族单例。
    //   -[NSCountableTextLocation compare:]（0x7ea38）：同类、或实现了 -characterIndex 的实参
    //       都能比；实参为 nil 才抛 "receiving unmatching type"。
    //   -[NSTextRange initWithLocation:endLocation:]（0x7d7bc）：只校验两个实参非 nil 且
    //       [location compare:endLocation] != Descending；-location / -endLocation 就是
    //       直接读 +0x8 / +0x10 两个 ivar。
    //
    // 结论：本桥的 Offset / From / To **就是** TextKit2 要的字符下标，根本不需要去借
    // UITextField 自己的那套存储；直接把下标铸成 NSCountableTextLocation / NSTextRange，
    // 既语义正确（下标就是我们的真实偏移），又能过全部合法性校验。见 NativeLocation /
    // NativeRange。
    private sealed class CoreTextInput : UITextField
    {
        private sealed class Position : UITextPosition
        {
            internal readonly CoreTextInput Owner;
            internal readonly int EditorId;
            internal readonly int Offset;
            internal Position(CoreTextInput owner, int editorId, int offset)
            { Owner = owner; EditorId = editorId; Offset = offset; }
            // ⚠ 这个槽位在 TextKit2 侧是 **id<NSTextLocation> 对象**，不是整数。返回 nint 只会
            // 让 UIKit 从返回寄存器里读出一个假指针（偏移为 0 时正好是 nil）。本桥的 Offset
            // 恰好就是 TextKit2 要的字符下标，所以直接把 Offset 铸成真的
            // NSCountableTextLocation —— 见 NativeLocation 与类头注释。
            [Export("location")]
            public NSObject? Location => Owner.NativeLocation(Offset);
        }

        private sealed class Range : UITextRange
        {
            internal readonly CoreTextInput Owner;
            internal readonly int EditorId;
            internal readonly int From;
            internal readonly int To;
            internal Range(CoreTextInput owner, int from, int to)
            { Owner = owner; EditorId = owner.ActiveId; From = from; To = to; }
            public override UITextPosition Start => new Position(Owner, EditorId, From);
            public override UITextPosition End => new Position(Owner, EditorId, To);
            public override bool IsEmpty => From == To;
            // 本桥的选区始终是单区间，自身与自身求并即自身。
            [Export("unionTextRange")]
            public UITextRange UnionTextRange() => this;
            // ⚠⚠ 下面两个是本题的修复点，别改回整数 —— 详见类头注释与 NativeLocation。
            // UIKit 私下把我们的 UITextRange 直接当 NSTextRange 用，按**对象**读
            // -location / -endLocation；而它的合法性校验只认 NSCountableTextLocation 这一族
            // 实例（isKindOfClass），自定义类型一定过不了。本桥的 From / To 就是字符下标，
            // 直接铸成真对象即可，语义也完全对得上。
            [Export("location")]
            public NSObject? Location => Owner.NativeLocation(From);
            [Export("endLocation")]
            public NSObject? EndLocation => Owner.NativeLocation(To);
            // 从未观察到被调用，保留以免哪天有人发这个选择器变成 unrecognized selector。
            // 它是整数形态（TextKit1 语义），和上面两个对象形态的槽位不同，别混淆。
            [Export("length")]
            public nint Length => To - From;
            // TextKit2 的选区显示路径（UITextSelectionDisplayInteraction
            // _visibleSelectionRectsForRange: → [textInput _rangeForTextKitRanges:]）会问这个：
            // 它取数组的 firstObject/lastObject，再读它们的 location/endLocation。返回空数组
            // 同样会走到 nil 上，所以必须给一个真对象。本桥的选区恒为单区间，一个元素就够。
            [Export("_NSTextRanges")]
            public NSArray NSTextRanges()
                => NSArray.FromNSObjects(Owner.NativeRange(From, To) is { } native
                    ? new NSObject[] { native } : Array.Empty<NSObject>());
        }

        private sealed class SelectionRect : UITextSelectionRect
        {
            private readonly CGRect _rect;
            private readonly bool _start, _end;
            internal SelectionRect(CGRect rect, bool start, bool end)
            { _rect = rect; _start = start; _end = end; }
            public override CGRect Rect => _rect;
            public override bool ContainsStart => _start;
            public override bool ContainsEnd => _end;
            public override bool IsVertical => false;
            public override CGAffineTransform Transform => CGAffineTransform.MakeIdentity();
            public override NSWritingDirection WritingDirection => NSWritingDirection.Natural;
        }

        private readonly WeakReference<IOSRenderSurfaceHost> _host;
        private IOSRenderSurfaceHost? Owner => _host.TryGetTarget(out var host) ? host : null;
        private readonly Action<TextInputEventArgs> _committed;
        private readonly Action<TextCompositionEventArgs> _composing;
        private UITextInputStringTokenizer? _tokenizer;
        private NSObject? _dictationPlaceholder;
        private Rect? _fallbackCaret;
        private bool _changing;
        private string _lastText = string.Empty;
        private TextSelection _lastSelection;
        private string? _boundaryText;
        private int[] _boundaries = [0];
        internal int ActiveId { get; private set; }

        internal CoreTextInput(IOSRenderSurfaceHost owner, Action<TextInputEventArgs> committed,
            Action<TextCompositionEventArgs> composing)
        { _host = new(owner); _committed = committed; _composing = composing;
            ShouldReturn = _ =>
            {
                if (MarkedTextRange is not null) return true;
                if (Owner?._textActions.Invoke() == true) return false;
                if (TryDocument(out var state, out var visible) && !state.IsReadOnly && (visible?.AcceptsReturn ?? state.AcceptsReturn))
                { InsertText("\n"); return false; }
                return true;
            }; }

        public override bool PointInside(CGPoint point, UIEvent? uievent) => false;

        private bool TryDocument(out DrawingSemanticTextState committed, out TextEditingState? visible)
        {
            if (ActiveId != 0 && Owner is { } host && host._semantics.TryGetTextState(ActiveId, out committed))
            {
                visible = host._semantics.TryGetTextEditorPart(ActiveId, out var editor)
                    ? editor.EditingState : null;
                return true;
            }
            committed = default;
            visible = null;
            return false;
        }

        private string CurrentText => TryDocument(out var committed, out var visible)
            ? visible?.Text ?? committed.Text : string.Empty;

        private TextSelection CurrentSelection
            => TryDocument(out var committed, out var visible)
                ? visible?.Selection ?? committed.Selection : default;

        // ── 给 UIKit 私下那条路铸"真"的 TextKit2 对象 ─────────────────────────────
        //
        // UITextRange / UITextPosition 上被 UIKit 私下问到的 -location / -endLocation
        // （以及 -_NSTextRanges）不是整数，而是 id<NSTextLocation> / NSTextRange 一族的
        // **对象**，而且校验只认 NSCountableTextLocation 那一族（isKindOfClass）。
        //
        // 反汇编（见类头注释 ③）表明这些"真对象"的门槛极低：没有任何"归属某个
        // contentManager"的绑定，NSCountableTextLocation 本身只是 -initWithIndex: 存下来的
        // 一个整数下标，偏移就是用 -characterIndex 读出来的。
        //
        // 所以这里**不借** UITextField 自己的存储（那份存储从不被本桥写入，借来的位置
        // 对我们没有语义），而是直接把本桥的逻辑偏移铸成真对象 —— 我们的偏移本来就等于
        // TextKit2 的字符下标，语义完全对得上，合法性也无懈可击。
        //
        // 唯一要紧的是**别返回 nil**：nil 会被 -[NSTextContentStorage offsetFromLocation:
        // toLocation:] 判为 "received invalid locations"，而那个异常在 NSTextContentManager
        // 内部没人接住，直接 abort 整个进程。
        //
        // 这里只用最朴素的无参转发（receiver + selector [+ args] → id），不走 Messaging：
        // Microsoft.iOS 26.2.10191 的 ref 里**根本没有** ObjCRuntime.Messaging 这个类型
        // （只有 __Internal 侧的 IntPtr_objc_msgSend_* 原生跳板名），所以没有现成重载表可用。
        // 形参只用到指针/整数，不涉及浮点与结构体，ABI 就是 x0..x3 传参、x0 收返回值。
        //
        // 库路径用 ObjCRuntime.Constants.ObjectiveCLibrary 的字面值 /usr/lib/libobjc.dylib
        // （该串就在 ref 程序集里）。这里写字面量而不是引用那个常量，是为了保证 DllImport
        // 拿到的是编译期常量 —— 万一那边将来改成 static readonly，编译就会整个挂掉。
        private const string ObjCLibrary = "/usr/lib/libobjc.dylib";

        private static readonly IntPtr CountableTextLocationClass =
            ResolveClassHandle("NSCountableTextLocation");
        private static readonly IntPtr NativeTextRangeClass = ResolveClassHandle("NSTextRange");
        private static readonly IntPtr AllocSelector = (IntPtr)new Selector("alloc").Handle;
        private static readonly IntPtr InitWithIndexSelector =
            (IntPtr)new Selector("initWithIndex:").Handle;
        private static readonly IntPtr InitWithLocationsSelector =
            (IntPtr)new Selector("initWithLocation:endLocation:").Handle;

        // 类找不到时让静态构造失败会把整个 CoreTextInput 类型一起带崩（TypeInitialization
        // Exception），比"返回 nil"更难查。这里退化成 0，交给下面各自判空。
        //
        // ⚠ 名字**不要**改成 ClassHandle：本类继承 UITextField，而 NSObject 上已有一个
        // static ClassHandle { get; }。同名会把它遮住（CS0108，Release 下 TreatWarningsAsErrors
        // 直接变错误），而且"ClassHandle 有时是属性、有时是方法"读起来是个陷阱。
        // 这里是"按名字去 ObjC 运行时查一个类的 handle"，与 NSObject 那个"我自己是什么类"
        // 是两件事，所以用不同的名字。
        private static IntPtr ResolveClassHandle(string name)
        {
            try { return ObjCRuntime.Class.GetHandle(name); }
            catch (Exception) { return IntPtr.Zero; }
        }

        [DllImport(ObjCLibrary, EntryPoint = "objc_msgSend")]
        private static extern IntPtr SendObjCMessage(IntPtr receiver, IntPtr selector);

        [DllImport(ObjCLibrary, EntryPoint = "objc_msgSend")]
        private static extern IntPtr SendObjCMessage(IntPtr receiver, IntPtr selector, nint argument);

        [DllImport(ObjCLibrary, EntryPoint = "objc_msgSend")]
        private static extern IntPtr SendObjCMessage(IntPtr receiver, IntPtr selector,
            IntPtr first, IntPtr second);

        // -initWithIndex: 在 UIFoundation 里是按下标 Intern 的（全局表 + -member: 去重），
        // 取到的永远是同一批单例。这里连托管壳一起缓存：既避免同一个下标反复铸造，也免得
        // 每次取用都给单例 +1（虽然单例被 Intern 表持有、不会析构，但没有必要累积引用计数）。
        private readonly Dictionary<int, NSObject> _nativeLocations = new();

        private NSObject? NativeLocation(int index)
        {
            if (CountableTextLocationClass == IntPtr.Zero) return null;
            if (_nativeLocations.TryGetValue(index, out var cached)) return cached;
            var handle = SendObjCMessage(SendObjCMessage(CountableTextLocationClass, AllocSelector),
                InitWithIndexSelector, index);
            if (handle == IntPtr.Zero) return null;
            var location = Runtime.GetNSObject(handle);
            if (location is not null) _nativeLocations[index] = location;
            return location;
        }

        private NSObject? NativeRange(int from, int to)
        {
            if (NativeTextRangeClass == IntPtr.Zero ||
                NativeLocation(from) is not { } start ||
                NativeLocation(to) is not { } end) return null;
            var handle = SendObjCMessage(SendObjCMessage(NativeTextRangeClass, AllocSelector),
                InitWithLocationsSelector, (IntPtr)start.Handle, (IntPtr)end.Handle);
            return handle == IntPtr.Zero ? null : Runtime.GetNSObject(handle);
        }

        internal void SetActiveId(int id)
        {
            if (ActiveId == id) return;
            var inputDelegate = InputDelegate;
            var wasChanging = _changing;
            _changing = true;
            try
            {
                inputDelegate?.TextWillChange(this);
                inputDelegate?.SelectionWillChange(this);
                ActiveId = id;
                CaptureSnapshot();
            }
            finally { _changing = wasChanging; }
            inputDelegate?.TextDidChange(this);
            inputDelegate?.SelectionDidChange(this);
        }

        internal void SetFallbackCaret(Rect? bounds)
        {
            if (_fallbackCaret == bounds) return;
            _fallbackCaret = bounds;
            if (IsFirstResponder && ActiveId != 0) InputDelegate?.SelectionDidChange(this);
        }

        internal void SynchronizeDocument()
        {
            if (_changing || ActiveId == 0 || Owner is not { } host) return;
            if (TryDocument(out var state, out var visible))
            {
                SecureTextEntry = visible?.IsPassword ?? state.IsPassword;
                // Document binding keeps autocorrection disabled. UIKit's own
                // replacement path expects TextKit ranges, while this field
                // exposes the Core document's UITextInput ranges.
                MicroSugar.Mxui.iOS.IOSTextInputContent.Apply(this, host.EffectiveContentType);
                ReturnKeyType = host._textActions.ReturnKey switch { TextInputReturnKey.Next => UIReturnKeyType.Next, TextInputReturnKey.Search => UIReturnKeyType.Search, TextInputReturnKey.Go => UIReturnKeyType.Go, TextInputReturnKey.Send => UIReturnKeyType.Send, TextInputReturnKey.Done => UIReturnKeyType.Done, _ => (visible?.AcceptsReturn ?? state.AcceptsReturn) ? UIReturnKeyType.Default : UIReturnKeyType.Done };
            }
            MirrorNativeFromCore();
            var text = CurrentText;
            var selection = CurrentSelection;
            var textChanged = text != _lastText;
            var selectionChanged = selection != _lastSelection;
            _lastText = text;
            _lastSelection = selection;
            if (textChanged) InputDelegate?.TextDidChange(this);
            if (selectionChanged) InputDelegate?.SelectionDidChange(this);
        }

        // ── 原生存储镜像（iOS 16+ 键盘直插管线的前提）────────────────────────────
        //
        // ⚠ 键盘的"直接插入"（字母/数字，非 IME 组合）在 iOS 16+ 上不调用协议的
        //   insertText:，而是写入 UITextField 自己的 TextKit2 文档，再经编辑事件回调。
        //   本桥此前从不写原生存储（永远是空文档），键盘读到空文档 + HasText=false
        //   后**静默丢弃插入** —— 症状：删除/中文 IME 正常，字母数字进不来。
        //   修复：原生存储作为 Core 文档的双向镜像 —— Core 变化经 base.Text 写入
        //   （程序化写入不触发 EditingChanged，无回环）；键盘直插经 EditingChanged
        //   回写 Core 文档与选区。Core 文档仍是唯一事实源，镜像只是 UIKit 的视图。
        private string NativeText => base.Text ?? string.Empty;
        private bool _suppressNative;

        private void MirrorNativeFromCore()
        {
            var core = CurrentText;
            if (NativeText == core) return;
            _suppressNative = true;
            try { base.Text = core; }
            finally { _suppressNative = false; }
        }

        internal void SyncNativeEditToCore()
        {
            if (_suppressNative || ActiveId == 0) return;
            if (MarkedTextRange is not null) return; // 组合中的暂态内容由 SetMarkedText 路径处理。
            if (!TryDocument(out var state, out _) || state.IsReadOnly)
            { MirrorNativeFromCore(); return; }
            var native = NativeText;
            _suppressNative = true;
            try
            {
                if (native != CurrentText) Owner?._semantics.ReplaceTextEditingRange(ActiveId, 0, CurrentText.Length, native);
                if (CurrentSelection != NativeSelection)
                {
                    if (Owner?._semantics.TryGetTextEditorPart(ActiveId, out var editor) == true)
                        editor.SelectText(NativeSelection.Start, NativeSelection.End);
                }
            }
            finally { _suppressNative = false; }
        }

        // 原生（TextKit2）侧选区，读经基类实现 —— 本桥的协议覆盖读的是 Core 选区。
        private TextSelection NativeSelection
        {
            get
            {
                if (base.SelectedTextRange is not { } range) return default;
                var start = (int)base.GetOffsetFromPosition(base.BeginningOfDocument, range.Start);
                var end = (int)base.GetOffsetFromPosition(base.BeginningOfDocument, range.End);
                return new TextSelection(start, end - start);
            }
        }

        private void CaptureSnapshot()
        {
            MirrorNativeFromCore();
            _lastText = CurrentText; _lastSelection = CurrentSelection;
        }

        private void Change(bool textChange, Action operation)
        {
            if (ActiveId == 0) return;
            var inputDelegate = InputDelegate;
            var wasChanging = _changing;
            _changing = true;
            try
            {
                if (textChange) inputDelegate?.TextWillChange(this);
                inputDelegate?.SelectionWillChange(this);
                operation();
                CaptureSnapshot();
            }
            finally { _changing = wasChanging; }
            if (textChange) inputDelegate?.TextDidChange(this);
            inputDelegate?.SelectionDidChange(this);
        }

        private Position? At(long offset)
            => offset < 0 || offset > CurrentText.Length ? null : new Position(this, ActiveId, (int)offset);

        private bool TryOffset(UITextPosition? position, out int offset)
        {
            if (position is Position value && ReferenceEquals(value.Owner, this) &&
                value.EditorId == ActiveId && value.Offset <= CurrentText.Length)
            { offset = value.Offset; return true; }
            offset = 0;
            return false;
        }

        private bool TryRange(UITextRange? range, out int start, out int end)
        {
            if (range is Range value && ReferenceEquals(value.Owner, this) &&
                value.EditorId == ActiveId && value.To <= CurrentText.Length)
            { start = value.From; end = value.To; return true; }
            start = end = 0;
            return false;
        }

        private Range? Between(int start, int end)
            => start < 0 || end < start || end > CurrentText.Length ? null : new Range(this, start, end);

        private bool IsTextElementBoundary(int offset)
            => offset == CurrentText.Length || Array.BinarySearch(Boundaries(), offset) >= 0;

        public override string? Text
        {
            get => CurrentText;
            set
            {
                if (value is not null && value.IndexOfAny(['\r', '\n']) < 0 &&
                    TryDocument(out var state, out _) &&
                    !state.IsReadOnly && value != state.Text)
                    Change(true, () => Owner?._semantics.SetText(ActiveId, value));
            }
        }

        public override bool HasText => CurrentText.Length != 0;
        public override bool Editable => TryDocument(out var state, out _) && !state.IsReadOnly;
        public override bool SupportsAdaptiveImageGlyph
        {
            get => false;
            set { }
        }
        public override NSAttributedString? AttributedText
        {
            get => new(CurrentText);
            set => Text = value?.Value ?? string.Empty;
        }
        public override UITextPosition BeginningOfDocument => new Position(this, ActiveId, 0);
        public override UITextPosition EndOfDocument => new Position(this, ActiveId, CurrentText.Length);
        public override NSObject WeakTokenizer => _tokenizer ??= new UITextInputStringTokenizer(this);

        public override UITextRange? SelectedTextRange
        {
            get
            {
                var selection = CurrentSelection;
                return Between(selection.Start, selection.End);
            }
            set
            {
                if (!TryRange(value, out var start, out var end)) return;
                if (CurrentSelection == new TextSelection(start, end - start)) return;
                Change(false, () =>
                {
                    if (Owner?._semantics.TryGetTextEditorPart(ActiveId, out var editor) == true)
                        editor.SelectText(start, end);
                });
            }
        }

        public override UITextRange MarkedTextRange
        {
            get => TryDocument(out _, out var visible) && visible?.Composition is { } range
                ? Between(range.Start, range.End)! : null!;
        }

        public override string TextInRange(UITextRange range)
        {
            return TryRange(range, out var start, out var end)
                ? CurrentText.Substring(start, end - start) : string.Empty;
        }

        public override void ReplaceText(UITextRange range, string text)
        {
            if (!TryRange(range, out var start, out var end) || text is null ||
                text.IndexOfAny(['\r', '\n']) >= 0 ||
                !TryDocument(out var state, out _) || state.IsReadOnly ||
                !IsTextElementBoundary(start) || !IsTextElementBoundary(end)) return;
            Change(true, () => Owner?._semantics.ReplaceTextEditingRange(
                ActiveId, start, end - start, text));
        }

        public override void InsertText(string text)
        {
            if (string.IsNullOrEmpty(text) || !TryDocument(out var state, out _) || state.IsReadOnly) return;
            Change(true, () => _committed(new TextInputEventArgs(text)));
        }

        public override void InsertText(string text, string[] alternatives,
            UITextAlternativeStyle style) => InsertText(text);

        public override void InsertAttributedText(NSAttributedString text)
        { if (text is not null) InsertText(text.Value ?? string.Empty); }

        public override NSAttributedString GetAttributedText(UITextRange range)
            => new(TextInRange(range));

        // ⚠ 这是本题的修复点。上面的公开覆盖**够不着**这条路径：UIKit 是先进 UITextField
        // 自己的实现（annotatedSubstringForRange: → UITextInputController → TextKit2），
        // 根本不会回调协议的 attributedTextInRange:。而 annotatedSubstringForRange: 在 SDK
        // 里没有公开声明（只有私有的 attributedTextInRange 是公开的），所以只能手工导出选择器，
        // 把这条路径在响应者层就截断，别让它把本桥的自定义 range 喂给 TextKit2（见类头注释）。
        // 语义上也完全对得上：这个 API 只向 RTI 汇报"文档里有哪些字（含拼写/语法标注）"，
        // 本桥没有任何标注，纯文本即答案。
        [Export("annotatedSubstringForRange:")]
        public NSAttributedString GetAnnotatedSubstring(UITextRange range)
        {
            var result = TryRange(range, out var start, out var end)
                ? CurrentText.Substring(start, end - start)
                : CurrentText;
            return new(result);
        }

        public override void ReplaceRange(UITextRange range, NSAttributedString replacementText)
        { if (replacementText is not null) ReplaceText(range, replacementText.Value ?? string.Empty); }

        public override void SetAttributedMarkedText(NSAttributedString? markedText,
            NSRange selectedRange) => SetMarkedText(markedText?.Value, selectedRange);

        public override void InsertDictationResult(NSArray dictationResult)
        {
            if (dictationResult is null) return;
            var parts = new List<string>();
            for (nuint i = 0; i < dictationResult.Count; i++)
                if (dictationResult.GetItem<UIDictationPhrase>(i)?.Text is { } part)
                    parts.Add(part);
            if (parts.Count != 0) InsertText(string.Concat(parts));
        }

        public override NSObject InsertDictationResultPlaceholder()
        {
            _dictationPlaceholder?.Dispose();
            return _dictationPlaceholder = new NSObject();
        }
        public override CGRect GetFrameForDictationResultPlaceholder(NSObject placeholder)
            => TryDocument(out var state, out var visible) &&
                TryCaret(visible?.Caret ?? state.Caret, out var caret) ? caret : CGRect.Empty;
        public override void RemoveDictationResultPlaceholder(NSObject placeholder,
            bool willInsertResult)
        {
            if (!ReferenceEquals(placeholder, _dictationPlaceholder)) return;
            _dictationPlaceholder = null;
            placeholder.Dispose();
        }
        public override UITextPlaceholder InsertTextPlaceholder(CGSize size) => new();
        public override void RemoveTextPlaceholder(UITextPlaceholder placeholder) { }
        public override void InsertInputSuggestion(UIInputSuggestion suggestion) { }
        public override void InsertAdaptiveImageGlyph(NSAdaptiveImageGlyph glyph,
            UITextRange replacementRange) { }

        public override void DeleteBackward()
        {
            if (!TryDocument(out var state, out _) || state.IsReadOnly) return;
            Change(true, () => _committed(new TextInputEventArgs(TextInputAction.DeleteBackward)));
        }

        public override void SetMarkedText(string? markedText, NSRange selectedRange)
        {
            if (!TryDocument(out var state, out _) || state.IsReadOnly) return;
            var value = markedText ?? string.Empty;
            var start = (int)Math.Clamp((long)selectedRange.Location, 0, value.Length);
            var end = (int)Math.Clamp((long)selectedRange.Location + (long)selectedRange.Length,
                start, value.Length);
            Change(true, () =>
            {
                _composing(new TextCompositionEventArgs(value, end));
                if (Owner?._semantics.TryGetTextEditorPart(ActiveId, out var editor) == true &&
                    editor.EditingState?.Composition is { } composition)
                    editor.SelectText(composition.Start + start, composition.Start + end);
            });
        }

        public override void UnmarkText()
        {
            // UIKit can request unmarking on touch. Only the owner of an active
            // Mxui keyboard preedit may commit that composition.
            if (Owner?._inputView is ITextInputPreeditTarget { HasOwnedPreedit: true }) return;
            if (!TryDocument(out var state, out var visible) || state.IsReadOnly ||
                visible?.Composition is not { } composition) return;
            var candidate = visible.Text.Substring(composition.Start, composition.Length);
            Change(true, () =>
            {
                if (candidate.Length != 0) _committed(new TextInputEventArgs(candidate));
                else _composing(new TextCompositionEventArgs(string.Empty));
            });
        }

        public override UITextRange GetTextRange(UITextPosition fromPosition, UITextPosition toPosition)
            => TryOffset(fromPosition, out var from) && TryOffset(toPosition, out var to)
                ? Between(Math.Min(from, to), Math.Max(from, to))! : null!;

        public override UITextPosition GetPosition(UITextPosition position, nint offset)
            => TryOffset(position, out var from) ? At((long)from + (long)offset)! : null!;

        public override UITextPosition GetPosition(UITextPosition position,
            UITextLayoutDirection direction, nint offset)
        {
            if (direction is UITextLayoutDirection.Up or UITextLayoutDirection.Down && TryOffset(position, out var from) &&
                Owner?._semantics.TryGetTextEditingGeometry(ActiveId, out var geometry) == true && geometry.TryGetCaretBounds(from, out var caret))
            {
                var lines = geometry.Boundaries.Select(value => geometry.TryGetCaretBounds(value, out var bounds) ? bounds : Rect.Zero)
                    .Select(bounds => (bounds.Top, bounds.Height)).Distinct().OrderBy(value => value.Top).ToArray();
                var index = Array.FindIndex(lines, value => value.Top == caret.Top);
                var delta = direction == UITextLayoutDirection.Up ? -(long)offset : (long)offset;
                var target = lines[(int)Math.Clamp(index + delta, 0, lines.Length - 1)];
                return At(geometry.HitTest(new Point(caret.X, target.Top + target.Height / 2)))!;
            }
            return GetPosition(position, direction == UITextLayoutDirection.Left ? -offset : offset);
        }

        public override NSComparisonResult ComparePosition(UITextPosition first, UITextPosition second)
        {
            if (!TryOffset(first, out var left) || !TryOffset(second, out var right))
                return NSComparisonResult.Same;
            return left < right ? NSComparisonResult.Ascending :
                left > right ? NSComparisonResult.Descending : NSComparisonResult.Same;
        }

        public override nint GetOffsetFromPosition(UITextPosition fromPosition, UITextPosition toPosition)
            => TryOffset(fromPosition, out var from) && TryOffset(toPosition, out var to)
                ? to - from : 0;

        public override UITextPosition GetPositionWithinRange(UITextRange range,
            UITextLayoutDirection direction)
            => TryRange(range, out var start, out var end)
                ? At(direction is UITextLayoutDirection.Left or UITextLayoutDirection.Up ? start : end)! : null!;

        public override UITextPosition GetPosition(UITextRange range, nint offset)
            => TryRange(range, out var start, out var end) &&
                offset >= 0 && offset <= end - start ? At((long)start + (long)offset)! : null!;

        public override nint GetCharacterOffsetOfPosition(UITextPosition position, UITextRange range)
            => TryOffset(position, out var offset) && TryRange(range, out var start, out _)
                ? offset - start : 0;

        private int[] Boundaries()
        {
            var text = CurrentText;
            if (text == _boundaryText) return _boundaries;
            var starts = StringInfo.ParseCombiningCharacters(text);
            var boundaries = new int[starts.Length + 1];
            Array.Copy(starts, boundaries, starts.Length);
            boundaries[^1] = text.Length;
            _boundaryText = text;
            return _boundaries = boundaries;
        }

        public override UITextRange GetCharacterRange(UITextPosition position,
            UITextLayoutDirection direction)
        {
            if (!TryOffset(position, out var offset)) return null!;
            var boundaries = Boundaries();
            if (boundaries.Length < 2) return Between(0, 0)!;
            var index = Array.BinarySearch(boundaries, offset);
            if (index < 0) index = ~index - 1;
            else if (direction is UITextLayoutDirection.Left or UITextLayoutDirection.Up && index > 0) index--;
            index = Math.Clamp(index, 0, boundaries.Length - 2);
            return Between(boundaries[index], boundaries[index + 1])!;
        }

        public override NSWritingDirection GetBaseWritingDirection(UITextPosition position,
            UITextStorageDirection direction) => NSWritingDirection.Natural;

        public override void SetBaseWritingDirectionforRange(NSWritingDirection writingDirection,
            UITextRange range) { }

        public override NSDictionary GetTextStyling(UITextPosition position,
            UITextStorageDirection direction) => new NSDictionary();

        private bool TryCaret(int offset, out CGRect rect)
        {
            if (Owner is { } host && host._semantics.TryGetTextEditingGeometry(ActiveId, out var geometry))
            {
                if (!geometry.TryGetCaretBounds(offset, out var local))
                {
                    var nearest = 0;
                    var distance = int.MaxValue;
                    foreach (var boundary in geometry.Boundaries)
                        if (Math.Abs(boundary - offset) < distance)
                        { nearest = boundary; distance = Math.Abs(boundary - offset); }
                    geometry.TryGetCaretBounds(nearest, out local);
                }
                if (host._semantics.TryMapTextBounds(ActiveId, local, out var root))
                { rect = ToNative(root); return true; }
            }
            if (_fallbackCaret is { } fallback && TryDocument(out var state, out var visible) &&
                offset == (visible?.Caret ?? state.Caret))
            { rect = ToNative(fallback); return true; }
            rect = CGRect.Empty;
            return false;
        }

        private static CGRect ToNative(Rect rect)
            => new(rect.X, rect.Y, rect.Width, rect.Height);

        public override CGRect GetCaretRectForPosition(UITextPosition? position)
            => TryOffset(position, out var offset) && TryCaret(offset, out var rect)
                ? rect : CGRect.Empty;

        public override CGRect GetFirstRectForRange(UITextRange range)
        {
            if (!TryRange(range, out var start, out var end)) return CGRect.Empty;
            if (start == end) return TryCaret(start, out var caret) ? caret : CGRect.Empty;
            if (Owner is not { } host || !host._semantics.TryGetTextEditingGeometry(ActiveId, out var geometry)) return CGRect.Empty;
            foreach (var local in geometry.GetVisibleRangeBounds(start, end - start))
                if (host._semantics.TryMapTextBounds(ActiveId, local, out var root))
                    return ToNative(root);
            return CGRect.Empty;
        }

        public override UITextSelectionRect[] GetSelectionRects(UITextRange range)
        {
            if (!TryRange(range, out var start, out var end) || start == end ||
                Owner is not { } host || !host._semantics.TryGetTextEditingGeometry(ActiveId, out var geometry))
                return Array.Empty<UITextSelectionRect>();
            var mapped = new List<CGRect>();
            foreach (var local in geometry.GetVisibleRangeBounds(start, end - start))
                if (host._semantics.TryMapTextBounds(ActiveId, local, out var root))
                    mapped.Add(ToNative(root));
            return mapped.Select((rect, index) => (UITextSelectionRect)new SelectionRect(rect,
                index == 0, index == mapped.Count - 1)).ToArray();
        }

        public override UITextPosition GetClosestPositionToPoint(CGPoint point)
        {
            if (Owner is { } host && host._semantics.TryGetTextEditingGeometry(ActiveId, out var geometry))
            {
                var nearest = 0;
                var verticalDistance = double.PositiveInfinity;
                var horizontalDistance = double.PositiveInfinity;
                foreach (var offset in geometry.Boundaries)
                {
                    if (!geometry.TryGetCaretBounds(offset, out var local) ||
                        !host._semantics.TryMapTextBounds(ActiveId, local, out var root)) continue;
                    var dx = Math.Abs(root.X - point.X);
                    var dy = Math.Max(0, Math.Max(root.Top - point.Y, point.Y - root.Bottom));
                    if (dy > verticalDistance || dy == verticalDistance && dx >= horizontalDistance) continue;
                    verticalDistance = dy;
                    horizontalDistance = dx;
                    nearest = offset;
                }
                if (!double.IsPositiveInfinity(verticalDistance)) return At(nearest)!;
            }
            return At(TryDocument(out var state, out var visible) ? visible?.Caret ?? state.Caret : 0)!;
        }

        public override UITextPosition GetClosestPositionToPoint(CGPoint point, UITextRange range)
        {
            if (!TryRange(range, out var start, out var end) ||
                !TryOffset(GetClosestPositionToPoint(point), out var offset)) return null!;
            return At(Math.Clamp(offset, start, end))!;
        }

        public override UITextRange GetCharacterRangeAtPoint(CGPoint point)
        {
            var position = GetClosestPositionToPoint(point);
            return position is null ? null! : GetCharacterRange(position, UITextLayoutDirection.Right);
        }

        public override bool ShouldChangeTextInRange(UITextRange range, string replacementText)
        {
            var result = TryRange(range, out var start, out var end) &&
                TryDocument(out var state, out _) &&
                !state.IsReadOnly && replacementText is not null &&
                replacementText.IndexOfAny(['\r', '\n']) < 0 &&
                IsTextElementBoundary(start) && IsTextElementBoundary(end);
            return result;
        }

        public override bool ResignFirstResponder()
        {
            var wasResponder = IsFirstResponder;
            var result = base.ResignFirstResponder();
            if (wasResponder && result && Owner is { } host && !host._transferringTextFocus &&
                host._textEditMenu is null)
                host._inputView?.OnLostFocus(EventArgs.Empty);
            return result;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _tokenizer?.Dispose();
                _tokenizer = null;
                _dictationPlaceholder?.Dispose();
                _dictationPlaceholder = null;
            }
            base.Dispose(disposing);
        }
    }
}
