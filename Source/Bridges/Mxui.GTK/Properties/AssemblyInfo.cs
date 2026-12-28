using System.Runtime.CompilerServices;

[assembly: InternalsVisibleTo("Mxui.GTK.Render")]
[assembly: InternalsVisibleTo("Mxui.GTK.Render.OpenGL")]

// 给 GTK3 的测试工程开放 internal —— 目前只有 MessageBoxButtonPlan
// （"按钮组合 → 文案数组 / response id 数组 / 默认按钮"那段纯函数）。
//
// 为什么它需要 internal 才能测：那段逻辑是本桥最容易错、且**错了不报错**的地方
// （把某个 response id 挂到错误的按钮上，GTK 只会在用户点「是」的时候回报「否」），
// 所以它是本平台唯一"能自动验"的部分。它刻意只碰 BCL 类型，
// 于是能在**没有 GTK 原生库**的机器上跑 —— 而这类逻辑不值得为它单独开一个测试工程，
// GTK.Render.Tests 本来就（经 Mxui.GTK.Render）引用了本工程。
//
[assembly: InternalsVisibleTo("GTK.Render.Tests")]
