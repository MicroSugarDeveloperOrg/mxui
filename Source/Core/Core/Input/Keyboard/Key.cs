namespace MicroSugar.Mxui.Input;

// 注意：Key 不带 [Flags] —— 它是"单选键位"，不是位组合；
// 组合状态（Ctrl+Shift 同时按着）归 ModifierKeys 管。

/// <summary>
/// 键盘按键。<b>成员名对齐 WPF 的 <c>System.Windows.Input.Key</c>，数值对齐 Win32 虚拟键码</b>
/// （<c>A = 65</c>、<c>Return = 13</c>）—— 这使 WinForms 桥可以用 <c>(Key)keys</c> 直接换算
/// （<c>System.Windows.Forms.Keys</c> 与 Win32 VK 同值），其余平台各自查表。
///
/// <para>
/// <b>译不出报 <see cref="None"/>，不猜</b> —— 与 <see cref="ModifierKeys"/>、
/// <c>ClickEventArgs.IsKeyboardOriginated</c> 同一立场：宁可漏报也不误报，
/// 否则基于按键的快捷键分支会在错误的前提下执行。
/// </para>
///
/// <para>
/// <b>与 WPF 的差异（刻意）</b>：
/// <list type="bullet">
/// <item>若干高频键提供别名成员，与 WPF 主名<b>同值并存</b>（<see cref="Enter"/> = <see cref="Return"/>、
/// <see cref="PageUp"/> = <see cref="Prior"/>、<see cref="PageDown"/> = <see cref="Next"/>、
/// <see cref="Backspace"/> = <see cref="Back"/>、<see cref="PrintScreen"/> = <see cref="Snapshot"/>、
/// <see cref="CapsLock"/> = <see cref="Capital"/>）—— 语义完全相同，按习惯选用即可，
/// 比较时两者相等。</item>
/// <item>不收录 WPF 的 <c>System</c> 与 <c>DeadCharProcessed</c>：那是 WPF 事件管件里
/// 给 IME 处理中按键准备的内部标记位，不是物理键，且其数值无法与 Win32 VK 对齐 ——
/// 收录进来只会让各桥映射表多出两条"永远映射不到"的死键。</item>
/// <item>方向键与左右修饰键严格区分（<see cref="Left"/> 是方向键，<see cref="LeftShift"/> /
/// <see cref="LeftCtrl"/> / <see cref="LeftAlt"/> 是修饰键的物理左右；不区分左右时用
/// <see cref="ShiftKey"/> / <see cref="ControlKey"/> / <see cref="Menu"/>）。</item>
/// </list>
/// </para>
///
/// <para>
/// <b>IME / 文本输入不在按键通道里</b>：组合中的输入法按键（如中文拼音过程）平台多半报
/// <see cref="ImeProcessed"/> 或干脆不报 —— 文本录入走独立的
/// <see cref="TextInputEventArgs"/> 通道，不能从按键码猜测。
/// </para>
/// </summary>
public enum Key
{
    /// <summary>无按键 / 平台译不出（见类型注释：不猜）。</summary>
    None = 0,

    /// <summary>Cancel（Win32 VK_CANCEL，某些键盘上的 Ctrl+Break 专用键）。</summary>
    Cancel = 3,

    /// <summary>退格键（Win32 VK_BACK）。别名 <see cref="Backspace"/> 同值。</summary>
    Back = 8,

    /// <summary>Tab 键（Win32 VK_TAB）—— 焦点遍历键，见 <see cref="MicroSugar.Mxui.IView.Focusable"/>。</summary>
    Tab = 9,

    /// <summary>换行（Win32 VK_LINEFEED，小键盘 Ctrl+Enter）。</summary>
    LineFeed = 10,

    /// <summary>清屏（Win32 VK_CLEAR，小键盘 5 在 NumLock 关闭时）。</summary>
    Clear = 12,

    /// <summary>回车键（Win32 VK_RETURN）。别名 <see cref="Enter"/> 同值。</summary>
    Return = 13,

    /// <summary>Shift 不区分左右时的键（Win32 VK_SHIFT）。</summary>
    ShiftKey = 16,

    /// <summary>Ctrl 不区分左右时的键（Win32 VK_CONTROL）。</summary>
    ControlKey = 17,

    /// <summary>Alt 不区分左右时的键（Win32 VK_MENU —— 名字来自菜单助记符的历史）。</summary>
    Menu = 18,

    /// <summary>Pause 键（Win32 VK_PAUSE）。</summary>
    Pause = 19,

    /// <summary>大写锁定键（Win32 VK_CAPITAL —— 名字即"大写"）。别名 <see cref="CapsLock"/> 同值。</summary>
    Capital = 20,

    /// <summary>韩文模式（Win32 VK_HANGUL / VK_KANA）。</summary>
    HangulMode = 21,

    /// <summary>日文 Junja 模式（Win32 VK_JUNJA）。</summary>
    JunjaMode = 23,

    /// <summary>终态模式（Win32 VK_FINAL）。</summary>
    FinalMode = 24,

    /// <summary>韩文汉字模式（Win32 VK_HANJA）。</summary>
    HanjaMode = 25,

    /// <summary>日文汉字模式（Win32 VK_KANJI）。</summary>
    KanjiMode = 25,

    /// <summary>Esc 键（Win32 VK_ESCAPE）。</summary>
    Escape = 27,

    /// <summary>IME 转换键（Win32 VK_CONVERT，日文 IME）。</summary>
    ImeConvert = 28,

    /// <summary>IME 非转换键（Win32 VK_NONCONVERT，日文 IME）。</summary>
    ImeNonConvert = 29,

    /// <summary>IME 接受键（Win32 VK_ACCEPT）。</summary>
    ImeAccept = 30,

    /// <summary>IME 模式变更（Win32 VK_MODECHANGE）。</summary>
    ImeModeChange = 31,

    /// <summary>空格键（Win32 VK_SPACE）。</summary>
    Space = 32,

    /// <summary>上一页（Win32 VK_PRIOR）。别名 <see cref="PageUp"/> 同值。</summary>
    Prior = 33,

    /// <summary>下一页（Win32 VK_NEXT）。别名 <see cref="PageDown"/> 同值。</summary>
    Next = 34,

    /// <summary>End 键（Win32 VK_END）。</summary>
    End = 35,

    /// <summary>Home 键（Win32 VK_HOME）。</summary>
    Home = 36,

    /// <summary>左方向键（Win32 VK_LEFT）—— 注意与修饰键 <see cref="LeftShift"/> 等无关。</summary>
    Left = 37,

    /// <summary>上方向键（Win32 VK_UP）。</summary>
    Up = 38,

    /// <summary>右方向键（Win32 VK_RIGHT）。</summary>
    Right = 39,

    /// <summary>下方向键（Win32 VK_DOWN）。</summary>
    Down = 40,

    /// <summary>选择键（Win32 VK_SELECT）。</summary>
    Select = 41,

    /// <summary>打印键（Win32 VK_PRINT）。</summary>
    Print = 42,

    /// <summary>执行键（Win32 VK_EXECUTE）。</summary>
    Execute = 43,

    /// <summary>截屏键（Win32 VK_SNAPSHOT）。别名 <see cref="PrintScreen"/> 同值。</summary>
    Snapshot = 44,

    /// <summary>插入键（Win32 VK_INSERT）。</summary>
    Insert = 45,

    /// <summary>删除键（Win32 VK_DELETE）。</summary>
    Delete = 46,

    /// <summary>帮助键（Win32 VK_HELP）。</summary>
    Help = 47,

    /// <summary>数字 0（主键盘区，Win32 '0' = 0x30）。</summary>
    D0 = 48,
    /// <summary>数字 1（主键盘区）。</summary>
    D1 = 49,
    /// <summary>数字 2（主键盘区）。</summary>
    D2 = 50,
    /// <summary>数字 3（主键盘区）。</summary>
    D3 = 51,
    /// <summary>数字 4（主键盘区）。</summary>
    D4 = 52,
    /// <summary>数字 5（主键盘区）。</summary>
    D5 = 53,
    /// <summary>数字 6（主键盘区）。</summary>
    D6 = 54,
    /// <summary>数字 7（主键盘区）。</summary>
    D7 = 55,
    /// <summary>数字 8（主键盘区）。</summary>
    D8 = 56,
    /// <summary>数字 9（主键盘区）。</summary>
    D9 = 57,

    /// <summary>字母 A（Win32 'A' = 0x41）。</summary>
    A = 65,
    /// <summary>字母 B。</summary>
    B = 66,
    /// <summary>字母 C。</summary>
    C = 67,
    /// <summary>字母 D。</summary>
    D = 68,
    /// <summary>字母 E。</summary>
    E = 69,
    /// <summary>字母 F。</summary>
    F = 70,
    /// <summary>字母 G。</summary>
    G = 71,
    /// <summary>字母 H。</summary>
    H = 72,
    /// <summary>字母 I。</summary>
    I = 73,
    /// <summary>字母 J。</summary>
    J = 74,
    /// <summary>字母 K。</summary>
    K = 75,
    /// <summary>字母 L。</summary>
    L = 76,
    /// <summary>字母 M。</summary>
    M = 77,
    /// <summary>字母 N。</summary>
    N = 78,
    /// <summary>字母 O。</summary>
    O = 79,
    /// <summary>字母 P。</summary>
    P = 80,
    /// <summary>字母 Q。</summary>
    Q = 81,
    /// <summary>字母 R。</summary>
    R = 82,
    /// <summary>字母 S。</summary>
    S = 83,
    /// <summary>字母 T。</summary>
    T = 84,
    /// <summary>字母 U。</summary>
    U = 85,
    /// <summary>字母 V。</summary>
    V = 86,
    /// <summary>字母 W。</summary>
    W = 87,
    /// <summary>字母 X。</summary>
    X = 88,
    /// <summary>字母 Y。</summary>
    Y = 89,
    /// <summary>字母 Z。</summary>
    Z = 90,

    /// <summary>左 Windows 键（Win32 VK_LWIN）。</summary>
    LWin = 91,

    /// <summary>右 Windows 键（Win32 VK_RWIN）。</summary>
    RWin = 92,

    /// <summary>应用键（键盘上的菜单键，Win32 VK_APPS）。</summary>
    Apps = 93,

    /// <summary>睡眠键（Win32 VK_SLEEP）。</summary>
    Sleep = 95,

    /// <summary>小键盘 0（Win32 VK_NUMPAD0）。</summary>
    NumPad0 = 96,
    /// <summary>小键盘 1。</summary>
    NumPad1 = 97,
    /// <summary>小键盘 2。</summary>
    NumPad2 = 98,
    /// <summary>小键盘 3。</summary>
    NumPad3 = 99,
    /// <summary>小键盘 4。</summary>
    NumPad4 = 100,
    /// <summary>小键盘 5。</summary>
    NumPad5 = 101,
    /// <summary>小键盘 6。</summary>
    NumPad6 = 102,
    /// <summary>小键盘 7。</summary>
    NumPad7 = 103,
    /// <summary>小键盘 8。</summary>
    NumPad8 = 104,
    /// <summary>小键盘 9。</summary>
    NumPad9 = 105,

    /// <summary>小键盘乘号（Win32 VK_MULTIPLY）。</summary>
    Multiply = 106,

    /// <summary>小键盘加号（Win32 VK_ADD）。</summary>
    Add = 107,

    /// <summary>小键盘分隔符（Win32 VK_SEPARATOR）。</summary>
    Separator = 108,

    /// <summary>小键盘减号（Win32 VK_SUBTRACT）。</summary>
    Subtract = 109,

    /// <summary>小键盘小数点（Win32 VK_DECIMAL）。</summary>
    Decimal = 110,

    /// <summary>小键盘除号（Win32 VK_DIVIDE）。</summary>
    Divide = 111,

    /// <summary>功能键 F1（Win32 VK_F1）。</summary>
    F1 = 112,
    /// <summary>功能键 F2。</summary>
    F2 = 113,
    /// <summary>功能键 F3。</summary>
    F3 = 114,
    /// <summary>功能键 F4。</summary>
    F4 = 115,
    /// <summary>功能键 F5。</summary>
    F5 = 116,
    /// <summary>功能键 F6。</summary>
    F6 = 117,
    /// <summary>功能键 F7。</summary>
    F7 = 118,
    /// <summary>功能键 F8。</summary>
    F8 = 119,
    /// <summary>功能键 F9。</summary>
    F9 = 120,
    /// <summary>功能键 F10。</summary>
    F10 = 121,
    /// <summary>功能键 F11。</summary>
    F11 = 122,
    /// <summary>功能键 F12。</summary>
    F12 = 123,
    /// <summary>功能键 F13。</summary>
    F13 = 124,
    /// <summary>功能键 F14。</summary>
    F14 = 125,
    /// <summary>功能键 F15。</summary>
    F15 = 126,
    /// <summary>功能键 F16。</summary>
    F16 = 127,
    /// <summary>功能键 F17。</summary>
    F17 = 128,
    /// <summary>功能键 F18。</summary>
    F18 = 129,
    /// <summary>功能键 F19。</summary>
    F19 = 130,
    /// <summary>功能键 F20。</summary>
    F20 = 131,
    /// <summary>功能键 F21。</summary>
    F21 = 132,
    /// <summary>功能键 F22。</summary>
    F22 = 133,
    /// <summary>功能键 F23。</summary>
    F23 = 134,
    /// <summary>功能键 F24。</summary>
    F24 = 135,

    /// <summary>数字锁定键（Win32 VK_NUMLOCK）。</summary>
    NumLock = 144,

    /// <summary>滚动锁定键（Win32 VK_SCROLL）。</summary>
    Scroll = 145,

    /// <summary>左 Shift（Win32 VK_LSHIFT）。</summary>
    LeftShift = 160,

    /// <summary>右 Shift（Win32 VK_RSHIFT）。</summary>
    RightShift = 161,

    /// <summary>左 Ctrl（Win32 VK_LCONTROL）。</summary>
    LeftCtrl = 162,

    /// <summary>右 Ctrl（Win32 VK_RCONTROL）。</summary>
    RightCtrl = 163,

    /// <summary>左 Alt（Win32 VK_LMENU）。</summary>
    LeftAlt = 164,

    /// <summary>右 Alt / AltGr（Win32 VK_RMENU）。</summary>
    RightAlt = 165,

    /// <summary>浏览器后退（Win32 VK_BROWSER_BACK）。</summary>
    BrowserBack = 166,

    /// <summary>浏览器前进（Win32 VK_BROWSER_FORWARD）。</summary>
    BrowserForward = 167,

    /// <summary>浏览器刷新（Win32 VK_BROWSER_REFRESH）。</summary>
    BrowserRefresh = 168,

    /// <summary>浏览器停止（Win32 VK_BROWSER_STOP）。</summary>
    BrowserStop = 169,

    /// <summary>浏览器搜索（Win32 VK_BROWSER_SEARCH）。</summary>
    BrowserSearch = 170,

    /// <summary>浏览器收藏夹（Win32 VK_BROWSER_FAVORITES）。</summary>
    BrowserFavorites = 171,

    /// <summary>浏览器主页（Win32 VK_BROWSER_HOME）。</summary>
    BrowserHome = 172,

    /// <summary>静音（Win32 VK_VOLUME_MUTE）。</summary>
    VolumeMute = 173,

    /// <summary>音量减（Win32 VK_VOLUME_DOWN）。</summary>
    VolumeDown = 174,

    /// <summary>音量加（Win32 VK_VOLUME_UP）。</summary>
    VolumeUp = 175,

    /// <summary>媒体下一曲（Win32 VK_MEDIA_NEXT_TRACK）。</summary>
    MediaNextTrack = 176,

    /// <summary>媒体上一曲（Win32 VK_MEDIA_PREV_TRACK）。</summary>
    MediaPreviousTrack = 177,

    /// <summary>媒体停止（Win32 VK_MEDIA_STOP）。</summary>
    MediaStop = 178,

    /// <summary>媒体播放/暂停（Win32 VK_MEDIA_PLAY_PAUSE）。</summary>
    MediaPlayPause = 179,

    /// <summary>启动邮件（Win32 VK_LAUNCH_MAIL）。</summary>
    LaunchMail = 180,

    /// <summary>选择媒体（Win32 VK_LAUNCH_MEDIA_SELECT）。</summary>
    SelectMedia = 181,

    /// <summary>启动应用 1（Win32 VK_LAUNCH_APP1）。</summary>
    LaunchApplication1 = 182,

    /// <summary>启动应用 2（Win32 VK_LAUNCH_APP2）。</summary>
    LaunchApplication2 = 183,

    /// <summary>分号（Win32 VK_OEM_1，US 布局 ";"）。</summary>
    OemSemicolon = 186,

    /// <summary>等号（Win32 VK_OEM_PLUS，US 布局 "="）。</summary>
    OemPlus = 187,

    /// <summary>逗号（Win32 VK_OEM_COMMA，US 布局 ","）。</summary>
    OemComma = 188,

    /// <summary>减号（Win32 VK_OEM_MINUS，US 布局 "-"）。</summary>
    OemMinus = 189,

    /// <summary>句号（Win32 VK_OEM_PERIOD，US 布局 "."）。</summary>
    OemPeriod = 190,

    /// <summary>问号（Win32 VK_OEM_2，US 布局 "/?"）。</summary>
    OemQuestion = 191,

    /// <summary>波浪号（Win32 VK_OEM_3，US 布局 "`~"）。</summary>
    OemTilde = 192,

    /// <summary>巴西 ABNT 键盘 K1（Win32 VK_ABNT_C1）。</summary>
    AbntC1 = 193,

    /// <summary>巴西 ABNT 键盘 K2（Win32 VK_ABNT_C2）。</summary>
    AbntC2 = 194,

    /// <summary>左方括号（Win32 VK_OEM_4，US 布局 "[{"）。</summary>
    OemOpenBrackets = 219,

    /// <summary>竖线（Win32 VK_OEM_5，US 布局 "\|"）。</summary>
    OemPipe = 220,

    /// <summary>右方括号（Win32 VK_OEM_6，US 布局 "]}"）。</summary>
    OemCloseBrackets = 221,

    /// <summary>引号（Win32 VK_OEM_7，US 布局 "'\""）。</summary>
    OemQuotes = 222,

    /// <summary>OEM 8（Win32 VK_OEM_8，各布局含义不一）。</summary>
    Oem8 = 223,

    /// <summary>反斜杠（Win32 VK_OEM_102，US 布局 "\|"，102 键键盘第二排的那个）。</summary>
    OemBackslash = 226,

    /// <summary>IME 处理中的按键（Win32 VK_PROCESSKEY）——
    /// 平台把组合中的输入法按键归到这里，文本结果不在这条通道上。</summary>
    ImeProcessed = 229,

    // 日文键盘的 OEM 键（Win32 VK_OEM_ATTN … VK_OEM_BACKTAB；WPF 的 Dbe* 是它们的别名）。
    // WinForms / WinUI 按虚拟键直通；其余平台目前不单独上报日文输入法键（与 ImeConvert、KanjiMode 相同）。

    /// <summary>Win32 VK_OEM_ATTN（日文键盘：英数，WPF DbeAlphanumeric）。</summary>
    OemAttn = 240,
    /// <summary>Win32 VK_OEM_FINISH（日文键盘：片假名，WPF DbeKatakana）。</summary>
    OemFinish = 241,
    /// <summary>Win32 VK_OEM_COPY（日文键盘：平假名，WPF DbeHiragana）。</summary>
    OemCopy = 242,
    /// <summary>Win32 VK_OEM_AUTO（日文键盘：半角，WPF DbeSbcsChar）。</summary>
    OemAuto = 243,
    /// <summary>Win32 VK_OEM_ENLW（日文键盘：全角，WPF DbeDbcsChar）。</summary>
    OemEnlw = 244,
    /// <summary>Win32 VK_OEM_BACKTAB（日文键盘：罗马字，WPF DbeRoman）。</summary>
    OemBackTab = 245,

    /// <summary>ATTN 键（Win32 VK_ATTN，IBM 3270 遗留）。</summary>
    Attn = 246,

    /// <summary>CRSEL 键（Win32 VK_CRSEL，IBM 3270 遗留）。</summary>
    Crsel = 247,

    /// <summary>EXSEL 键（Win32 VK_EXSEL，IBM 3270 遗留）。</summary>
    Exsel = 248,

    /// <summary>EOF 清除键（Win32 VK_EREOF，IBM 3270 遗留）。</summary>
    EraseEof = 249,

    /// <summary>播放键（Win32 VK_PLAY）。</summary>
    Play = 250,

    /// <summary>缩放键（Win32 VK_ZOOM）。</summary>
    Zoom = 251,

    /// <summary>保留无名键（Win32 VK_NONAME）。</summary>
    NoName = 252,

    /// <summary>PA1 键（Win32 VK_PA1，IBM 3270 遗留）。</summary>
    Pa1 = 253,

    /// <summary>OEM 清除（Win32 VK_OEM_CLEAR）。</summary>
    OemClear = 254,

    // ---- 别名（与主名同值，见类型注释）----

    /// <summary><see cref="Return"/> 的别名，同值（13）。</summary>
    Enter = 13,

    /// <summary><see cref="Back"/> 的别名，同值（8）。</summary>
    Backspace = 8,

    /// <summary><see cref="Prior"/> 的别名，同值（33）。</summary>
    PageUp = 33,

    /// <summary><see cref="Next"/> 的别名，同值（34）。</summary>
    PageDown = 34,

    /// <summary><see cref="Snapshot"/> 的别名，同值（44）。</summary>
    PrintScreen = 44,

    /// <summary><see cref="Capital"/> 的别名，同值（20）。</summary>
    CapsLock = 20,
}
